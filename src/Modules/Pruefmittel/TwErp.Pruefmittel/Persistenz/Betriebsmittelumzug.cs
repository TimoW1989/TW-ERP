using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>
/// Holt die Messmittel aus den Betriebsmitteln, beim Update schon im Schritt <c>migrieren</c>, sonst beim Start. Erst anlegen, dann bestätigen: Bricht es dazwischen ab, macht der nächste Start weiter, und nichts entsteht doppelt.
/// </summary>
internal sealed partial class Betriebsmittelumzug(IServiceProvider dienste, DatenbankOptionen optionen, ILogger<Betriebsmittelumzug> log) : IHostedService, IMigrationsnacharbeit
{
    private const string Quelle = "Umzug aus den Betriebsmitteln";

    public Task StartAsync(CancellationToken cancellationToken) => optionen.IstKonfiguriert ? NacharbeitenAsync(cancellationToken) : Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task NacharbeitenAsync(CancellationToken ct = default)
    {
        try
        {
            IReadOnlyList<Mandant> mandanten;
            await using (var scope = dienste.CreateAsyncScope())
            {
                mandanten = await scope.ServiceProvider.GetRequiredService<IMandantVerzeichnis>().AlleAsync(ct);
            }
            foreach (var mandant in mandanten)
            {
                await using var scope = Systemkontext.Beginnen(dienste, mandant.Nummer, Quelle);
                var anzahl = await UmziehenAsync(scope.ServiceProvider.GetRequiredService<PruefmittelDbContext>(), scope.ServiceProvider.GetRequiredService<IBetriebsmitteluebergabe>(), ct);
                if (anzahl > 0)
                {
                    Umgezogen(log, anzahl, mandant.Nummer);
                }
            }
        }
        catch (Exception e) when (e is DbException or DbUpdateException or InvalidOperationException)
        {
            // Die Messmittel bleiben bis dahin bei den Betriebsmitteln.
            Fehlgeschlagen(log, e.GetType().Name);
        }
    }

    internal static async Task<int> UmziehenAsync(PruefmittelDbContext db, IBetriebsmitteluebergabe uebergabe, CancellationToken ct)
    {
        var offen = await uebergabe.OffeneAsync(Betriebsmittelart.Pruefmittel, ct);
        if (offen.Count == 0)
        {
            return 0;
        }
        var nummern = offen.Select(b => b.Nummer).ToList();
        var da = (await db.Pruefmittel.AsNoTracking().Where(p => nummern.Contains(p.Nummer)).Select(p => p.Nummer).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var jetzt = DateTimeOffset.UtcNow;
        foreach (var b in offen.Where(b => !da.Contains(b.Nummer)))
        {
            Uebernehmen(db, b, jetzt);
        }
        await db.SaveChangesAsync(ct);
        await uebergabe.BestaetigenAsync(nummern, ct);
        return offen.Count - da.Count;
    }

    private static void Uebernehmen(PruefmittelDbContext db, Uebergabesatz b, DateTimeOffset jetzt)
    {
        var p = new PruefmittelEintrag
        {
            Id = Guid.CreateVersion7(),
            Nummer = b.Nummer,
            Umgezogen = true,
            Bezeichnung = b.Bezeichnung,
            Klasse = Pruefmittelklasse.Ueberwacht,
            Weg = Kalibrierweg.Intern,
            UebernommeneFrist = b.FaelligAm,
            Arbeitsplatz = b.Arbeitsplatz,
            Standort = b.Standort,
            Eigentum = b.Eigentum == Eigentum.Kunde ? Pruefmitteleigentum.Kunde : Pruefmitteleigentum.Eigen,
            Kunde = b.Kunde,
            Partner = b.Partner,
            Fremdkennzeichnung = b.Kundenkennzeichnung,
            AnschaffungswertEuro = b.AnschaffungswertEuro,
            Bemerkung = b.Bemerkung,
            ErstelltVon = Systemkontext.Benutzername,
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
        var akte = new Akte(p, [], []);
        if (b.Status is Betriebsmittelstatus.Gesperrt or Betriebsmittelstatus.Wartung)
        {
            var m = new MeldungEintrag
            {
                Id = Guid.CreateVersion7(),
                PruefmittelId = p.Id,
                Grund = Sperrgrund.Sonstiges,
                Text = b.Status == Betriebsmittelstatus.Wartung ? "War bei der Übernahme in Wartung" : "War bei der Übernahme gesperrt",
                Tag = Betriebsuhr.Tag(jetzt),
                Zeit = jetzt,
                Von = Systemkontext.Benutzername,
            };
            akte.Meldungen.Add(m);
            db.Meldungen.Add(m);
        }
        Pruefmitteldienst.NeuRechnen(akte);
        p.Status = b.Status switch
        {
            Betriebsmittelstatus.Extern => Pruefmittelstatus.AusserHaus,
            Betriebsmittelstatus.Ausgemustert => Pruefmittelstatus.Ausgemustert,
            _ => p.Status,
        };
        db.Pruefmittel.Add(p);
        Aenderungsprotokoll.Hinweis(db, PruefmittelEintrag.Objektart, p.Nummer, "Aus den Betriebsmitteln übernommen. Typ, Seriennummer, Messbereich und Intervall fehlen noch.");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Prüfmittel: {Anzahl} aus den Betriebsmitteln übernommen (Mandant {Mandant}).")]
    private static partial void Umgezogen(ILogger log, int anzahl, string mandant);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Prüfmittel: Umzug aus den Betriebsmitteln nicht möglich ({Fehler}); der nächste Start versucht es wieder.")]
    private static partial void Fehlgeschlagen(ILogger log, string fehler);
}

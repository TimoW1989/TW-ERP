using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Fremdleistungen;
using TwErp.Kernel.Data;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Migrationen M4 und M5 (Konzept Kalkulation-Ausbau 7): je Mandant das Schema STANDARD 1; Kalkulationen aus der Zeit vor dem Rechenkern (Regelwerk 1) bekommen
/// einmalig ihren Schnappschuss „Stand von damals“, gerechnet mit dem eingefrorenen <see cref="Regelwerk1"/>. Läuft beim
/// Start nach den Migrationen (Hosted Service), je Mandant im Systemkontext und ohne Änderungsprotokoll (keine
/// Benutzeränderung, Version bleibt). Mehrfach aufrufbar; fehlt die Datenbank oder ist sie nicht migriert, nur ein Log-Eintrag
/// – die Endpunkte rechnen den Schnappschuss dann beim Lesen (gleiches Ergebnis, Regelwerk 1 und Altdaten sind unverändert).
/// </summary>
internal sealed partial class AltbestandSchnappschuesse(
    IServiceProvider dienste,
    DatenbankOptionen optionen,
    IConfiguration konfiguration,
    ILogger<AltbestandSchnappschuesse> log) : IHostedService
{
    public const string Schalter = "Kalkulation:AltbestandBeimStart";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!optionen.IstKonfiguriert || !konfiguration.GetValue(Schalter, true))
        {
            return;
        }
        try
        {
            var anzahl = await SchreibenAsync(dienste, cancellationToken);
            if (anzahl > 0)
            {
                Geschrieben(log, anzahl);
            }
        }
        catch (Exception e) when (e is NpgsqlException or InvalidOperationException or DbUpdateException)
        {
            Fehlgeschlagen(log, e.GetType().Name);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Schreibt fehlende Schnappschüsse aller Mandanten (Regelwerk 1 für den Altbestand, Regelwerk 2 für Kalkulationen aus
    /// Paket 1 ohne Schnappschuss) und legt je Mandant das Schema STANDARD 1 an (Migration M5); liefert die Anzahl Schnappschüsse.
    /// </summary>
    public static async Task<int> SchreibenAsync(IServiceProvider dienste, CancellationToken ct = default)
    {
        List<string> mandanten;
        await using (var scope = dienste.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KalkulationDbContext>();
            mandanten = await db.Kalkulationen.IgnoreQueryFilters()
                .Where(k => k.Schnappschuss == null)
                .Select(k => k.MandantNummer).Distinct().ToListAsync(ct);
            var mitSchema = await db.Schemata.IgnoreQueryFilters().Select(s => s.MandantNummer).Distinct().ToListAsync(ct);
            var alle = scope.ServiceProvider.GetService<IMandantVerzeichnis>() is { } verzeichnis
                ? (await verzeichnis.AlleAsync(ct)).Select(m => m.Nummer)
                : [];
            mandanten = [.. mandanten.Union(alle.Except(mitSchema)).Distinct()];
        }

        var anzahl = 0;
        foreach (var mandant in mandanten)
        {
            await using var scope = Systemkontext.Beginnen(dienste, mandant, "Kalkulationsschema und Schnappschüsse");
            scope.ServiceProvider.GetRequiredService<Protokollschalter>().Aus = true;
            var db = scope.ServiceProvider.GetRequiredService<KalkulationDbContext>();
            await Schemabestand.SicherstellenAsync(db, ct);
            var schemata = await Schemabestand.AlleAsync(db, ct);
            var offen = await db.Kalkulationen.Include(k => k.Arbeitsgaenge).Include(k => k.Einmalkosten).Include(k => k.Materialpositionen).AsSplitQuery()
                .Where(k => k.Schnappschuss == null)
                .ToListAsync(ct);
            foreach (var k in offen)
            {
                var auftrag = k.ZuAuftrag();
                if (k.Regelwerk == Regelwerk1.Nummer)
                {
                    k.SchreibeSchnappschuss(Regelwerk1.Schnappschuss(auftrag, k.GeaendertAm));
                }
                else if (schemata.GetValueOrDefault(auftrag.Schema!) is { } schema)
                {
                    k.SchreibeSchnappschuss(Schnappschuss.Aus(Kalkulationsrechnung.Berechne(auftrag, schema), schema.Bezug, k.GeaendertAm, Systemkontext.Benutzername));
                }
            }
            await db.SaveChangesAsync(ct);
            anzahl += offen.Count;
        }
        return anzahl;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Kalkulation: {Anzahl} Schnappschüsse für den Bestand geschrieben.")]
    private static partial void Geschrieben(ILogger log, int anzahl);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kalkulation: Schnappschüsse Regelwerk 1 nicht geschrieben ({Fehler}); sie werden beim Lesen gerechnet.")]
    private static partial void Fehlgeschlagen(ILogger log, string fehler);
}

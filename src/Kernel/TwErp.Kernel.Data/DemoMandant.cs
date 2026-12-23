using TwErp.Kernel.Betrieb;
using TwErp.Kernel.Data.Betrieb;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data;

public enum DemoErgebnis
{
    Zurueckgesetzt,
    MandantUnbekannt,
    KeinDemomandant,
}

/// <summary>Legt den Demomandanten 900 samt Demodaten aller Module an, ergänzt Zusatzpakete und setzt Demomandanten zurück.</summary>
public sealed class DemoMandant(KernDbContext kern, MandantKontext kontext, IEnumerable<IDemodaten> module, IEnumerable<IDemozusatz> zusaetze, UmgebungOptionen umgebung, Protokollschalter protokoll)
{
    /// <summary>Zusatzpakete für diesen Mandanten; leer außerhalb des Demomandanten und immer in Prod.</summary>
    public async Task<IReadOnlyList<IDemozusatz>> ZusaetzeAsync(string nummer, CancellationToken ct = default) =>
        umgebung.Kennung != UmgebungOptionen.Prod && await kern.Mandanten.AnyAsync(m => m.Nummer == nummer && m.IstDemo, ct) ? [.. zusaetze] : [];

    /// <summary>Ergänzt ein Zusatzpaket; null, wenn es das für diesen Mandanten nicht gibt.</summary>
    public async Task<Demozusatzergebnis?> ZusatzAnlegenAsync(string nummer, string kennung, CancellationToken ct = default)
    {
        if ((await ZusaetzeAsync(nummer, ct)).FirstOrDefault(z => z.Kennung == kennung) is not { } zusatz)
        {
            return null;
        }
        kontext.Setze(nummer);
        // Wie beim Zurücksetzen: eine Zeile im Protokoll statt einer je Artikel.
        var vorher = protokoll.Aus;
        protokoll.Aus = true;
        Demozusatzergebnis ergebnis;
        try
        {
            ergebnis = await zusatz.AnlegenAsync(nummer, ct);
        }
        finally
        {
            protokoll.Aus = vorher;
        }
        Aenderungsprotokoll.Hinweis(kern, "Mandant", nummer, $"Testdaten „{zusatz.Bezeichnung}“ ergänzt: {ergebnis.Angelegt} angelegt, {ergebnis.Vorhanden} schon vorhanden");
        await kern.SaveChangesAsync(ct);
        return ergebnis;
    }

    /// <summary>Idempotent: fehlender Mandant und fehlende Demodaten werden angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(CancellationToken ct = default)
    {
        var demo = Mandant.Demo;
        kontext.Setze(demo.Nummer);

        if (!await kern.Mandanten.AnyAsync(m => m.Nummer == demo.Nummer, ct))
        {
            kern.Mandanten.Add(new MandantEintrag { Nummer = demo.Nummer, Name = demo.Name, IstDemo = true });
            await kern.SaveChangesAsync(ct);
        }

        foreach (var modul in module)
        {
            await modul.AnlegenAsync(demo.Nummer, ct);
        }
    }

    /// <summary>Löscht alle Daten des Mandanten in allen Modulen und legt die Demodaten neu an. Nur für Demomandanten.</summary>
    public async Task<DemoErgebnis> ZuruecksetzenAsync(string nummer, CancellationToken ct = default)
    {
        var mandant = await kern.Mandanten.FirstOrDefaultAsync(m => m.Nummer == nummer, ct);
        if (mandant is null)
        {
            return DemoErgebnis.MandantUnbekannt;
        }
        if (!mandant.IstDemo)
        {
            return DemoErgebnis.KeinDemomandant;
        }

        kontext.Setze(nummer);
        // Demodaten protokollieren nicht (Konzept 3.4), dafür eine Zeile „Demomandant zurückgesetzt“.
        var vorher = protokoll.Aus;
        protokoll.Aus = true;
        try
        {
            foreach (var modul in module)
            {
                await modul.ZuruecksetzenAsync(nummer, ct);
            }
        }
        finally
        {
            protokoll.Aus = vorher;
        }
        Aenderungsprotokoll.Hinweis(kern, "Mandant", nummer, "Demomandant zurückgesetzt");
        await kern.SaveChangesAsync(ct);
        return DemoErgebnis.Zurueckgesetzt;
    }
}

/// <summary>
/// Beim Start: Migrationen anwenden, mitgelieferte Rollen abgleichen, Demomandant samt Demobenutzern anlegen
/// (je nach <see cref="DatenbankOptionen"/>), Entwickler anlegen (nur Development) und ohne Systemverwalter den Einrichtungscode erzeugen.
/// </summary>
public static partial class DatenbankStart
{
    public static async Task BereiteDatenbankVorAsync(this IServiceProvider dienste, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dienste);
        var optionen = dienste.GetRequiredService<DatenbankOptionen>();
        var log = dienste.GetRequiredService<ILoggerFactory>().CreateLogger("TwErp.Datenbank");

        if (!optionen.IstKonfiguriert)
        {
            KeineDatenbank(log, DatenbankOptionen.Verbindungsname);
            return;
        }

        // Umgebungsmarke vor allem anderen: ein Dev-Host migriert nie eine Prod-Datenbank (und umgekehrt).
        Installation.MarkePruefen(dienste.GetRequiredService<UmgebungOptionen>(), await Installation.MarkeLesenAsync(optionen, ct));

        await using var scope = dienste.CreateAsyncScope();
        // Start (Rollenabgleich, Demodaten, Entwickler) ist keine Benutzeränderung: nicht protokollieren.
        scope.ServiceProvider.GetRequiredService<Protokollschalter>().Aus = true;
        if (optionen.MigrationBeimStart)
        {
            // Kern zuerst, dann die Module in Katalogreihenfolge (Registrierungsreihenfolge).
            foreach (var datenbank in scope.ServiceProvider.GetServices<IModulDatenbank>())
            {
                var offen = await datenbank.AusstehendeMigrationenAsync(ct);
                if (offen.Count > 0)
                {
                    Migriere(log, datenbank.Schema, offen);
                    await datenbank.MigrierenAsync(ct);
                }
            }
        }

        var benutzer = scope.ServiceProvider.GetRequiredService<BenutzerStart>();
        await benutzer.RollenAbgleichenAsync(ct);

        if (optionen.DemoBeimStart)
        {
            await scope.ServiceProvider.GetRequiredService<DemoMandant>().AnlegenAsync(ct);
            DemoBereit(log, Mandant.DemoNummer);
        }

        await benutzer.EntwicklerAsync(ct);
        await benutzer.EinrichtungPruefenAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Keine Datenbank konfiguriert (ConnectionStrings:{Name}). Berechnungen laufen, Persistenz-Endpunkte antworten 503.")]
    private static partial void KeineDatenbank(ILogger log, string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Schema {Schema}: wende Migrationen an: {Migrationen}")]
    private static partial void Migriere(ILogger log, string schema, IReadOnlyList<string> migrationen);

    [LoggerMessage(Level = LogLevel.Information, Message = "Demomandant {Mandant} bereit.")]
    private static partial void DemoBereit(ILogger log, string mandant);
}

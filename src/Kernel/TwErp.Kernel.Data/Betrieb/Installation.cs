using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using TwErp.Kernel.Betrieb;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Persistenz;

namespace TwErp.Kernel.Data.Betrieb;

/// <summary>Zustand der Umgebungsmarke <c>kern.installation</c>.</summary>
/// <param name="SchemaVorhanden">Schema kern existiert (Datenbank wird schon benutzt).</param>
/// <param name="Umgebung">Gesetzte Marke oder null.</param>
public sealed record Umgebungsmarke(bool SchemaVorhanden, string? Umgebung);

/// <summary>Start verweigert: Umgebungsmarke fehlt oder passt nicht zur Konfiguration.</summary>
public sealed class UmgebungsmarkeException(string message) : InvalidOperationException(message);

/// <summary>Ergebnis von <c>TwErp.Host migrieren</c>.</summary>
public sealed record Migrationsergebnis(int Angewendet, bool MarkeGesetzt);

/// <summary>Ergebnis des Health-Checks: <c>ok</c>, <c>nicht konfiguriert</c> oder <c>fehler</c>.</summary>
public sealed record Gesundheit(string Datenbank, int AusstehendeMigrationen, string? Fehler = null)
{
    public bool Gesund => Datenbank != "fehler" && AusstehendeMigrationen == 0;
}

/// <summary>
/// Umgebungsmarke, Migrieren-Befehl und Health-Check (docs/konzepte/installation-betrieb.md 2 und 4.4).
/// Strikte Trennung: Ein Host startet nur gegen eine Datenbank seiner Umgebung; ein Host ohne Kennung
/// (Entwicklung, Testversion) nur gegen eine Datenbank ohne Marke.
/// </summary>
public static partial class Installation
{
    public static async Task<Umgebungsmarke> MarkeLesenAsync(DatenbankOptionen optionen, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(optionen);
        await using var verbindung = new NpgsqlConnection(optionen.Verbindung);
        await verbindung.OpenAsync(ct);
        var schema = optionen.Schema(KernDbContext.LogischerName);
        await using (var befehl = new NpgsqlCommand("select to_regnamespace(@s) is not null, to_regclass(@t) is not null", verbindung))
        {
            befehl.Parameters.AddWithValue("s", '"' + schema + '"');
            befehl.Parameters.AddWithValue("t", '"' + schema + "\".installation");
            await using var leser = await befehl.ExecuteReaderAsync(ct);
            await leser.ReadAsync(ct);
            var schemaDa = leser.GetBoolean(0);
            if (!leser.GetBoolean(1))
            {
                return new Umgebungsmarke(schemaDa, null);
            }
        }
        await using var marke = new NpgsqlCommand($"select umgebung from \"{schema}\".installation where id = {InstallationEintrag.EinzigeId}", verbindung);
        return new Umgebungsmarke(true, await marke.ExecuteScalarAsync(ct) as string);
    }

    /// <summary>Prüft die Marke gegen <c>Umgebung:Kennung</c>; wirft <see cref="UmgebungsmarkeException"/>, wenn der Start verweigert wird.</summary>
    public static void MarkePruefen(UmgebungOptionen umgebung, Umgebungsmarke marke, bool einrichtung = false)
    {
        ArgumentNullException.ThrowIfNull(umgebung);
        ArgumentNullException.ThrowIfNull(marke);
        if (marke.Umgebung is { } gesetzt)
        {
            if (gesetzt != umgebung.Kennung)
            {
                throw new UmgebungsmarkeException(umgebung.Kennung is null
                    ? $"Start verweigert: Die Datenbank gehört zur Umgebung '{gesetzt}', der Host hat keine Umgebung:Kennung (Entwicklung). Verbindung prüfen."
                    : $"Start verweigert: Der Host ist für die Umgebung '{umgebung.Kennung}' konfiguriert, die Datenbank gehört zur Umgebung '{gesetzt}'. Verbindung in der Konfiguration prüfen.");
            }
            return;
        }
        if (!umgebung.IstInstallation)
        {
            return;
        }
        if (!einrichtung)
        {
            throw new UmgebungsmarkeException(
                $"Start verweigert: Die Datenbank hat keine Umgebungsmarke (kern.installation). Für die Umgebung '{umgebung.Kennung}' zuerst die Einrichtung ausführen (twerp-betrieb einrichten).");
        }
        if (marke.SchemaVorhanden)
        {
            throw new UmgebungsmarkeException(
                "Einrichtung verweigert: Die Datenbank wird schon benutzt (Schema kern vorhanden), hat aber keine Umgebungsmarke. Eine Umgebung braucht eine leere, eigene Datenbank.");
        }
    }

    /// <summary>
    /// <c>TwErp.Host migrieren</c>: Marke prüfen, alle Migrationen anwenden (kern → benutzer → Module), bei der Einrichtung
    /// (<paramref name="markeSetzen"/>, nur auf leerer Datenbank) die Marke setzen.
    /// </summary>
    public static async Task<Migrationsergebnis> MigrierenAsync(this IServiceProvider dienste, bool markeSetzen, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dienste);
        var optionen = dienste.GetRequiredService<DatenbankOptionen>();
        var umgebung = dienste.GetRequiredService<UmgebungOptionen>();
        var log = dienste.GetRequiredService<ILoggerFactory>().CreateLogger("TwErp.Migrieren");
        if (!optionen.IstKonfiguriert)
        {
            throw new InvalidOperationException($"Keine Datenbank konfiguriert (ConnectionStrings:{DatenbankOptionen.Verbindungsname}).");
        }
        var marke = await MarkeLesenAsync(optionen, ct);
        MarkePruefen(umgebung, marke, einrichtung: markeSetzen);

        await using var scope = dienste.CreateAsyncScope();
        var angewendet = 0;
        foreach (var datenbank in scope.ServiceProvider.GetServices<IModulDatenbank>())
        {
            var offen = await datenbank.AusstehendeMigrationenAsync(ct);
            if (offen.Count > 0)
            {
                Migriere(log, datenbank.Schema, offen);
                await datenbank.MigrierenAsync(ct);
                angewendet += offen.Count;
            }
        }

        foreach (var nacharbeit in scope.ServiceProvider.GetServices<IMigrationsnacharbeit>())
        {
            await nacharbeit.NacharbeitenAsync(ct);
        }

        var gesetzt = false;
        if (markeSetzen && marke.Umgebung is null && umgebung.Kennung is { } kennung)
        {
            var kern = scope.ServiceProvider.GetRequiredService<KernDbContext>();
            kern.Installation.Add(new InstallationEintrag { Umgebung = kennung, AngelegtAm = DateTimeOffset.UtcNow, InstallationsId = Guid.NewGuid() });
            await kern.SaveChangesAsync(ct);
            MarkeNeu(log, kennung);
            gesetzt = true;
        }
        return new Migrationsergebnis(angewendet, gesetzt);
    }

    /// <summary>Health-Check: Datenbank erreichbar, keine ausstehenden Migrationen.</summary>
    public static async Task<Gesundheit> GesundheitAsync(this IServiceProvider dienste, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dienste);
        if (!dienste.GetRequiredService<DatenbankOptionen>().IstKonfiguriert)
        {
            return new Gesundheit("nicht konfiguriert", 0);
        }
        try
        {
            await using var scope = dienste.CreateAsyncScope();
            var offen = 0;
            foreach (var datenbank in scope.ServiceProvider.GetServices<IModulDatenbank>())
            {
                offen += (await datenbank.AusstehendeMigrationenAsync(ct)).Count;
            }
            return new Gesundheit("ok", offen);
        }
        catch (Exception e) when (e is NpgsqlException or InvalidOperationException or TimeoutException)
        {
            return new Gesundheit("fehler", 0, e.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Schema {Schema}: wende Migrationen an: {Migrationen}")]
    private static partial void Migriere(ILogger log, string schema, IReadOnlyList<string> migrationen);

    [LoggerMessage(Level = LogLevel.Information, Message = "Umgebungsmarke '{Umgebung}' gesetzt.")]
    private static partial void MarkeNeu(ILogger log, string umgebung);
}

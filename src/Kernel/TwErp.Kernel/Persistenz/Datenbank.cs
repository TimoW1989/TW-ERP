using TwErp.Kernel.Modules;

namespace TwErp.Kernel.Persistenz;

/// <summary>
/// Datenbankeinstellungen des Hosts. Ohne Verbindungszeichenfolge startet das System trotzdem:
/// Rechen-Endpunkte arbeiten, Persistenz-Endpunkte antworten 503.
/// </summary>
/// <param name="Verbindung">Verbindungszeichenfolge <c>ConnectionStrings:TwErp</c> (User Secrets), sonst null.</param>
/// <param name="SchemaPraefix">Präfix vor jedem Schemanamen (<c>Datenbank:SchemaPraefix</c>), nur für Tests.</param>
/// <param name="MigrationBeimStart">Migrationen beim Start anwenden (<c>Datenbank:MigrationBeimStart</c>).</param>
/// <param name="DemoBeimStart">Demomandant beim Start anlegen (<c>Datenbank:DemoBeimStart</c>).</param>
public sealed record DatenbankOptionen(
    string? Verbindung,
    string SchemaPraefix = "",
    bool MigrationBeimStart = false,
    bool DemoBeimStart = false)
{
    public const string Verbindungsname = "TwErp";

    public bool IstKonfiguriert => !string.IsNullOrWhiteSpace(Verbindung);

    /// <summary>Physischer Schemaname, z. B. "kalkulation" oder im Test "t_1a2b3c4d_kalkulation".</summary>
    public string Schema(string logisch) => SchemaPraefix + logisch;
}

/// <summary>Die Datenbank eines Moduls (bzw. des Kerns): eigenes Schema, eigene Migrationen.</summary>
public interface IModulDatenbank
{
    /// <summary>Physischer Schemaname.</summary>
    string Schema { get; }

    Task MigrierenAsync(CancellationToken ct = default);

    Task<IReadOnlyList<string>> AusstehendeMigrationenAsync(CancellationToken ct = default);
}

/// <summary>
/// Lange Nacharbeit an vorhandenen Daten nach einer Migration (Erweiterungspunkt), z. B. neue Schlüssel berechnen. <c>TwErp.Host migrieren</c> wartet darauf ohne
/// Zeitgrenze; erst beim Start erledigt, hielte sie den Health-Check des Updates auf, und der dreht nach 60 s zurück. Ein Abbruch ist
/// erlaubt: Der nächste Start holt den Rest nach.
/// </summary>
[Erweiterungspunkt]
public interface IMigrationsnacharbeit
{
    Task NacharbeitenAsync(CancellationToken ct = default);
}

/// <summary>
/// Demodaten eines Moduls. Der Kern legt den Demomandanten an und ruft danach jedes Modul auf (Erweiterungspunkt).
/// </summary>
[Erweiterungspunkt]
public interface IDemodaten
{
    /// <summary>Legt fehlende Demodaten an; mehrfach aufrufbar ohne Doppel.</summary>
    Task AnlegenAsync(string mandant, CancellationToken ct = default);

    /// <summary>Löscht alle Daten des Mandanten in diesem Modul und legt die Demodaten neu an.</summary>
    Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default);
}

/// <summary>Was ein Zusatzpaket getan hat.</summary>
/// <param name="Vorhanden">Gab es schon gleichwertig; unverändert gelassen.</param>
/// <param name="Hinweise">Was sich nicht anlegen ließ, mit Grund.</param>
public sealed record Demozusatzergebnis(int Angelegt, int Vorhanden, IReadOnlyList<string> Hinweise);

/// <summary>
/// Zusätzliche Testdaten, die der Benutzer im Demomandanten selbst auslöst (Mandanten, SCC4). Kommen nie von allein: weder beim Start noch
/// beim Zurücksetzen. Nur ergänzen, nie löschen oder ändern, was der Benutzer angelegt hat; mehrfach aufrufbar ohne Doppel.
/// </summary>
[Erweiterungspunkt]
public interface IDemozusatz
{
    string Kennung { get; }

    string Bezeichnung { get; }

    string Beschreibung { get; }

    Task<Demozusatzergebnis> AnlegenAsync(string mandant, CancellationToken ct = default);
}

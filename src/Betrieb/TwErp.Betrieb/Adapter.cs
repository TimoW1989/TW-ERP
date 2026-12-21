namespace TwErp.Betrieb;

/// <summary>Fachlicher Fehler im Ablauf: kurze deutsche Meldung für das Fenster, Exit-Code für Skripte.</summary>
public sealed class BetriebsException(string message, int exitCode = 1) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}

/// <summary>Windows-Dienst bzw. systemd-Unit, die das Werkzeug anlegt.</summary>
/// <param name="Name">z. B. <c>TwErp-dev</c> oder <c>TwErp-dev-pg</c>.</param>
/// <param name="Programm">Pfad zur exe (über die Verknüpfung <c>aktuell</c>).</param>
/// <param name="Argumente">Argumente, z. B. <c>--konfig …</c>.</param>
/// <param name="Konto">Dienstkonto, z. B. <c>NT SERVICE\TwErp-dev</c>.</param>
/// <param name="Abhaengig">Dienst, der vorher laufen muss (PostgreSQL).</param>
public sealed record DienstDefinition(string Name, string Anzeigename, string Programm, string Argumente, string? Konto, string? Abhaengig);

/// <summary>Dienststeuerung (Windows: sc.exe, Linux: systemctl). Im Test simuliert.</summary>
public interface IDienste
{
    Task<bool> ExistiertAsync(string name, CancellationToken ct = default);

    Task AnlegenAsync(DienstDefinition dienst, CancellationToken ct = default);

    Task StartenAsync(string name, CancellationToken ct = default);

    Task StoppenAsync(string name, CancellationToken ct = default);

    /// <summary>Kurzer Zustand, z. B. „läuft“, „gestoppt“, „fehlt“.</summary>
    Task<string> ZustandAsync(string name, CancellationToken ct = default);
}

/// <summary>Verbindungsdaten einer Umgebungsdatenbank (aus <c>ConnectionStrings:TwErp</c> der Konfiguration).</summary>
public sealed record Datenbankzugang(string Host, int Port, string Datenbank, string Benutzer, string Passwort);

/// <summary>PostgreSQL-Werkzeuge (initdb, pg_ctl, psql, pg_dump, pg_restore). Im Test simuliert.</summary>
public interface IPostgres
{
    /// <summary>Cluster vorhanden (Datenordner mit PG_VERSION).</summary>
    bool ClusterVorhanden(string datenordner);

    /// <summary>initdb (scram-sha-256, nur localhost, Port) und Registrierung als Dienst.</summary>
    Task ClusterAnlegenAsync(string datenordner, int port, string superuserPasswort, string dienstname, CancellationToken ct = default);

    /// <summary>Rolle (ohne Superuser) und Datenbank anlegen, falls sie fehlen; CONNECT nur für diese Rolle. True, wenn etwas angelegt wurde.</summary>
    Task<bool> DatenbankEinrichtenAsync(int port, string superuserPasswort, Datenbankzugang zugang, CancellationToken ct = default);

    /// <summary><c>pg_dump -Fc</c> in die Zieldatei.</summary>
    Task SichernAsync(Datenbankzugang zugang, string zieldatei, CancellationToken ct = default);

    /// <summary>Lesetest <c>pg_restore --list</c>; wirft bei unlesbarer Sicherung.</summary>
    Task SicherungPruefenAsync(string datei, CancellationToken ct = default);

    /// <summary>Spielt die Sicherung zurück (<c>pg_restore --clean --if-exists</c>).</summary>
    Task RuecksichernAsync(Datenbankzugang zugang, string datei, CancellationToken ct = default);
}

/// <summary>Ergebnis von <c>TwErp.Host migrieren</c>.</summary>
public sealed record Migrationslauf(int ExitCode, int Angewendet, string Meldung);

/// <summary>Aufrufe des Hosts als Einmal-Befehl. Im Test simuliert.</summary>
public interface IHostProgramm
{
    /// <summary><c>TwErp.Host --version</c>.</summary>
    Task<string> VersionAsync(string releaseOrdner, CancellationToken ct = default);

    /// <summary><c>TwErp.Host migrieren [--marke-setzen] --konfig …</c>.</summary>
    Task<Migrationslauf> MigrierenAsync(string releaseOrdner, string konfig, bool markeSetzen, CancellationToken ct = default);
}

/// <summary>Antwort von <c>GET /health</c>; null, wenn der Host nicht antwortet.</summary>
public sealed record Gesundheitsantwort(int Status, string? Version, string? Umgebung, string? Datenbank, int AusstehendeMigrationen)
{
    public bool Gesund(string version, string umgebung) =>
        Status == 200 && Version == version && Umgebung == umgebung && Datenbank == "ok" && AusstehendeMigrationen == 0;
}

public interface IGesundheit
{
    Task<Gesundheitsantwort?> AbfragenAsync(Uri adresse, CancellationToken ct = default);
}

/// <summary>Herkunft der Release-Pakete: GitHub (<c>gh release download</c>) oder ein lokaler Ordner.</summary>
public interface IReleaseQuelle
{
    /// <summary>Lädt Paket und <c>SHA256SUMS</c> nach <paramref name="zielordner"/>; liefert den Pfad des Pakets.</summary>
    Task<string> HolenAsync(string version, string paketname, string zielordner, CancellationToken ct = default);
}

/// <summary>Dateirechte (Windows: icacls). Im Test simuliert.</summary>
public interface IRechte
{
    /// <summary>Ordner nur für Administratoren und SYSTEM (Vererbung aus), z. B. Konfiguration mit Passwörtern.</summary>
    Task SchuetzenAsync(string ordner, CancellationToken ct = default);

    /// <summary>Dem Dienstkonto Lesen bzw. Ändern erlauben (nach dem Anlegen des Dienstes, vorher gibt es das Konto nicht).</summary>
    Task ErlaubenAsync(string ordner, string konto, bool schreiben, CancellationToken ct = default);

    /// <summary>Datenordner des Clusters für das Konto des PostgreSQL-Dienstes freigeben.</summary>
    Task PgOrdnerFreigebenAsync(string ordner, CancellationToken ct = default);
}

/// <summary>Verzeichnisverknüpfung <c>aktuell</c>/<c>vorher</c> (Windows: Junction, Linux: Symlink).</summary>
public interface IVerknuepfung
{
    void Setzen(string link, string ziel);

    /// <summary>Ziel der Verknüpfung oder null, wenn es sie nicht gibt.</summary>
    string? Ziel(string link);

    void Entfernen(string link);
}

/// <summary>Wartezeit für den Health-Check (im Test sofort).</summary>
public interface IWarten
{
    Task WartenAsync(TimeSpan dauer, CancellationToken ct = default);
}

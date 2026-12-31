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
/// <param name="Sofortstart">Startet gleich beim Hochfahren statt verzögert (Betriebsdienst: räumt vor den Hosts auf).</param>
/// <param name="NeustartNachMs">Wartezeit, bis Windows den beendeten Dienst neu startet.</param>
public sealed record DienstDefinition(
    string Name, string Anzeigename, string Programm, string Argumente, string? Konto, string? Abhaengig, bool Sofortstart = false, int NeustartNachMs = 60_000);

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

    /// <summary>Was in einer Sicherung steht, Tabelle für Tabelle gezählt und mit Prüfsumme (liest die ganze Datei).</summary>
    Task<Sicherungsinhalt> InhaltAsync(string datei, CancellationToken ct = default);

    /// <summary>
    /// Stellt genau den Stand der Sicherung her: prüft sie, entfernt alle eigenen Schemas (auch Tabellen, die eine neuere
    /// Version angelegt hat) und spielt sie ein. Ein abgebrochener Aufruf lässt sich wiederholen.
    /// </summary>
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

    /// <summary><c>twerp-betrieb version</c>: lässt sich der Betriebsdienst aus diesem Ordner starten?</summary>
    Task<string> BetriebsversionAsync(string ordner, CancellationToken ct = default);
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

    /// <summary>
    /// Datenordner des Clusters für das Konto des PostgreSQL-Dienstes und – nur bis <see cref="PgOrdnerAbsichernAsync"/> – für
    /// den ausführenden Benutzer freigeben (initdb läuft ohne dessen Verwaltergruppe).
    /// </summary>
    Task PgOrdnerFreigebenAsync(string ordner, CancellationToken ct = default);

    /// <summary>Datenordner nur für Administratoren, SYSTEM und das Konto des PostgreSQL-Dienstes.</summary>
    Task PgOrdnerAbsichernAsync(string ordner, CancellationToken ct = default);

    /// <summary>
    /// Wurzel der Installation: ändern dürfen nur Administratoren und SYSTEM, Benutzer lesen und starten. Neue Ordner unter
    /// <c>C:\</c> erben sonst Änderungsrechte für jeden angemeldeten Benutzer – auch auf Programme, die Dienste starten.
    /// </summary>
    /// <returns>True, wenn die Rechte vorher weiter waren.</returns>
    Task<bool> WurzelAbsichernAsync(string wurzel, CancellationToken ct = default);

    /// <summary>Ordner, auf Wunsch samt Inhalt: Besitzer Administratoren, nur geerbte Rechte. Lehnt Verknüpfungen darin ab.</summary>
    Task ProgrammordnerAbsichernAsync(string ordner, bool mitInhalt = true, CancellationToken ct = default);

    /// <summary>Auftragsordner: <paramref name="konto"/> darf nur neue Dateien anlegen – nicht auflisten, lesen, löschen oder Rechte ändern.</summary>
    Task AuftragsordnerAsync(string ordner, string konto, CancellationToken ct = default);

    /// <summary>
    /// Kann ein niedriger berechtigtes Konto <paramref name="pfad"/> austauschen? Prüft Rechte und Besitzer von Pfad (auf Wunsch samt
    /// Inhalt) und übergeordneten Ordnern bis <paramref name="wurzel"/>, darüber nur das Austauschen des Ordners selbst.
    /// </summary>
    /// <returns>Null = sicher, sonst die beanstandete Stelle in Klartext.</returns>
    string? UnsichereStelle(string pfad, string? wurzel, bool mitInhalt);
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

/// <summary>Liste der veröffentlichten Versionen (fest eingestellte Bezugsquelle). Im Test simuliert.</summary>
public interface IVeroeffentlichungen
{
    Task<IReadOnlyList<Vertrag.Veroeffentlichung>> LadenAsync(CancellationToken ct = default);
}

/// <summary>Liest eine Auftragsdatei, ohne Verknüpfungen zu folgen.</summary>
public interface IAuftragsablage
{
    /// <summary>Inhalt (höchstens <paramref name="maxBytes"/> + 1 Byte), null, solange noch jemand darauf schreibt.</summary>
    /// <exception cref="BetriebsException">Keine gewöhnliche Datei (Verknüpfung, Mehrfachverweis, Ordner).</exception>
    byte[]? Lesen(string datei, int maxBytes);
}

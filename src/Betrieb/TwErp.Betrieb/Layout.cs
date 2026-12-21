using System.Runtime.InteropServices;

namespace TwErp.Betrieb;

/// <summary>
/// Feste Einstellungen je Umgebung (docs/konzepte/installation-betrieb.md 2): Ports, Hostname, Dienste, Rolle.
/// Prod und Dev unterscheiden sich in allem, was verwechselt werden könnte.
/// </summary>
public sealed record Umgebungsprofil(string Kennung, int PgPort, int HostPort, string Hostname, bool Demo)
{
    public static Umgebungsprofil Fuer(string kennung) => kennung switch
    {
        "prod" => new("prod", 5433, 5100, "twerp.localhost", Demo: false),
        "dev" => new("dev", 5434, 5200, "dev.twerp.localhost", Demo: true),
        _ => throw new BetriebsException($"Unbekannte Umgebung '{kennung}': erlaubt sind prod und dev.", 2),
    };

    public string HostDienst => "TwErp-" + Kennung;

    public string PgDienst => "TwErp-" + Kennung + "-pg";

    /// <summary>Virtuelles Dienstkonto (Windows) bzw. Systembenutzer (Linux).</summary>
    public string Dienstkonto => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? @"NT SERVICE\" + HostDienst : "twerp-" + Kennung;

    public string Rolle => "twerp_" + Kennung;

    public string Datenbank => "twerp_" + Kennung;

    /// <summary>Adresse im Browser.</summary>
    public Uri Adresse => new($"http://{Hostname}:{HostPort}");

    /// <summary>Health-Check direkt auf 127.0.0.1 (der Host bindet nur dort).</summary>
    public Uri Health => new($"http://127.0.0.1:{HostPort}/health");
}

/// <summary>
/// Ordnerlogik einer Installation (Konzept 3): <c>releases\&lt;version&gt;</c> nur lesen, je Umgebung
/// <c>aktuell</c>/<c>vorher</c> als Verknüpfung, <c>konfig</c>, <c>pg</c>, <c>logs</c>, <c>sicherungen</c>.
/// </summary>
public sealed class Layout(string wurzel)
{
    public static string StandardWurzel => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? @"C:\TW-ERP" : "/opt/twerp";

    public static string Plattform => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "win-x64" : "linux-x64";

    public static string HostExe => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "TwErp.Host.exe" : "TwErp.Host";

    public string Wurzel { get; } = Path.GetFullPath(wurzel);

    public string Releases => Path.Combine(Wurzel, "releases");

    public string Release(string version) => Path.Combine(Releases, version);

    public string Downloads => Path.Combine(Wurzel, "downloads");

    /// <summary>Lokaler Freigabestatus (Konzept 4.3): welche Version lief in Dev, welche scheiterte.</summary>
    public string Freigaben => Path.Combine(Wurzel, "freigaben.json");

    public string Umgebung(string kennung) => Path.Combine(Wurzel, kennung);

    public string Aktuell(string kennung) => Path.Combine(Umgebung(kennung), "aktuell");

    public string Vorher(string kennung) => Path.Combine(Umgebung(kennung), "vorher");

    public string KonfigOrdner(string kennung) => Path.Combine(Umgebung(kennung), "konfig");

    public string Konfig(string kennung) => Path.Combine(KonfigOrdner(kennung), "twerp.json");

    /// <summary>Nur Administratoren (der TW-ERP-Dienst liest hier nicht).</summary>
    public string AdminOrdner(string kennung) => Path.Combine(Umgebung(kennung), "admin");

    /// <summary>Superuser-Passwort des Clusters (nur Administratoren), für spätere Wartung.</summary>
    public string Superuser(string kennung) => Path.Combine(AdminOrdner(kennung), "pg-superuser.txt");

    /// <summary>Ordner, in den der Host schreiben darf (Einrichtungscode, später Dateiablage).</summary>
    public string Daten(string kennung) => Path.Combine(Umgebung(kennung), "daten");

    public string Einrichtungscode(string kennung) => Path.Combine(Daten(kennung), "einrichtung.txt");

    public string PgDaten(string kennung) => Path.Combine(Umgebung(kennung), "pg");

    public string Logs(string kennung) => Path.Combine(Umgebung(kennung), "logs");

    public string Sicherungen(string kennung) => Path.Combine(Umgebung(kennung), "sicherungen");

    /// <summary>Lauf-Marke während eines Updates (Startwächter räumt beim nächsten Aufruf auf).</summary>
    public string UpdateLaeuft(string kennung) => Path.Combine(Umgebung(kennung), "update-laeuft.json");

    public string UpdateErgebnis(string kennung) => Path.Combine(Umgebung(kennung), "update-ergebnis.json");

    public static string Paketname(string version) =>
        $"TW-ERP-{version}-{Plattform}" + (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ".zip" : ".tar.gz");
}

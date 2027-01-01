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

    /// <summary>Linux: Benutzer des Datenbankdienstes, getrennt vom Host und von der anderen Umgebung.</summary>
    public string PgBenutzer => PgKonto(PgDienst);

    /// <summary><c>TwErp-prod-pg</c> → <c>twerp-prod-pg</c>.</summary>
    public static string PgKonto(string pgDienst)
    {
        ArgumentNullException.ThrowIfNull(pgDienst);
        return pgDienst.ToLowerInvariant();
    }

    /// <summary>Linux: Dienst und Zeitgeber der nächtlichen Sicherung.</summary>
    public string Sicherungsdienst => HostDienst + "-sicherung";

    /// <summary>Linux: Dienst und Zeitgeber, die das öffentliche Zertifikat verlängern.</summary>
    public string Zertifikatsdienst => HostDienst + "-zertifikat";

    /// <summary>Linux: Selbsttest des Leseprogramms unter der Härtung des Hosts.</summary>
    public string Selbsttestdienst => HostDienst + "-selbsttest";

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

    public static string BetriebExe => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "twerp-betrieb.exe" : "twerp-betrieb";

    /// <summary>Windows-Dienst, der Update-Aufträge ausführt; läuft als SYSTEM.</summary>
    public const string Betriebsdienst = "TwErp-Betrieb";

    /// <summary>Umgebungen, die eine Installation haben kann; Reihenfolge = Reihenfolge der Freigabe.</summary>
    public static IReadOnlyList<string> Kennungen { get; } = ["dev", "prod"];

    public string Wurzel { get; } = Path.GetFullPath(wurzel);

    public string Releases => Path.Combine(Wurzel, "releases");

    public string Release(string version) => Path.Combine(Releases, version);

    public string Downloads => Path.Combine(Wurzel, "downloads");

    /// <summary>Lokaler Freigabestatus (Konzept 4.3): welche Version lief in Dev, welche scheiterte.</summary>
    public string Freigaben => Path.Combine(Wurzel, "freigaben.json");

    public string Umgebung(string kennung) => Path.Combine(Wurzel, kennung);

    /// <summary>Ordner des Betriebsdienstes, für den Host nicht beschreibbar (bis auf seinen Auftragsordner).</summary>
    public string Betrieb => Path.Combine(Wurzel, Vertrag.Betriebsordner.Name);

    /// <summary>Eigene Programmkopien des Betriebsdienstes je Version, getrennt von <see cref="Releases"/>.</summary>
    public string BetriebProgramme => Path.Combine(Betrieb, "programme");

    /// <summary>Verknüpfung auf die Programmkopie, die der Dienst beim nächsten Start benutzt.</summary>
    public string BetriebAktuell => Path.Combine(Betrieb, "aktuell");

    /// <summary>Bezugsquelle und Grenzen (nur Administratoren), siehe <see cref="Dienstkonfiguration"/>.</summary>
    public string BetriebKonfig => Path.Combine(Betrieb, "konfig", "betriebsdienst.json");

    /// <summary>Gedächtnis des Dienstes: ausgeführte Kennungen, letzter Lauf je Umgebung (nur Administratoren).</summary>
    public string BetriebGedaechtnis => Path.Combine(Betrieb, "intern", "gedaechtnis.json");

    /// <summary>Gesperrt, solange ein Ablauf die Installation ändert (Dienst oder Befehl von Hand).</summary>
    public string Laufsperre => Path.Combine(Betrieb, "intern", "lauf.sperre");

    public string BetriebLog => Path.Combine(Betrieb, "intern", "dienst.log");

    /// <summary>Linux: Entwicklungsumgebung auf einer anderen Maschine, deren Erfolg hier als „in Dev gelaufen“ gilt.</summary>
    public string DevMaschine => Path.Combine(Betrieb, "konfig", "dev-maschine.json");

    /// <summary>Gemerktes Stammzertifikat der anderen Maschine.</summary>
    public string DevStammzertifikat => Path.Combine(Betrieb, "konfig", "dev-stammzertifikat.crt");

    /// <summary>Linux: Stammzertifikat des Reverse Proxy ohne Schlüssel, für jeden zum Laden.</summary>
    public string Stammzertifikat => Path.Combine(Wurzel, "oeffentlich", "stammzertifikat.crt");

    /// <summary>Linux: öffentliches Zertifikat samt Kette und Schlüssel in einer Datei, damit beides immer zusammenpasst. Den Ordner liest nur der Reverse Proxy.</summary>
    public string Zertifikat(string kennung) => Path.Combine(Wurzel, "zertifikate", kennung, "zertifikat.pem");

    /// <summary>Gibt es die Datei, benutzt die Umgebung ein öffentliches Zertifikat (<see cref="Zertifikatwahl"/>).</summary>
    public string ZertifikatwahlDatei(string kennung) => Path.Combine(Betrieb, "konfig", $"zertifikat-{kennung}.json");

    /// <summary>Zugangsdaten des DNS-Anbieters, für beide Umgebungen (nur root).</summary>
    public string DnszugangDatei => Path.Combine(Betrieb, "konfig", "dns-zugang.json");

    /// <summary>Programm, das Zertifikate holt, je Fassung ein Ordner (nur root).</summary>
    public string Zertifikatprogramme => Path.Combine(Betrieb, "lego");

    /// <summary>Konto beim Zertifikatsdienst und Arbeitsdateien beim Abruf (nur root).</summary>
    public string Acme => Path.Combine(Betrieb, "intern", "acme");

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

    /// <summary>Zeitpunkt der letzten gescheiterten nächtlichen Sicherung; die nächste gelungene löscht ihn.</summary>
    public string SicherungGescheitert(string kennung) => Path.Combine(Umgebung(kennung), "sicherung-gescheitert.txt");

    /// <summary>Lauf-Marke während eines Updates (Startwächter räumt beim nächsten Aufruf auf).</summary>
    public string UpdateLaeuft(string kennung) => Path.Combine(Umgebung(kennung), "update-laeuft.json");

    public string UpdateErgebnis(string kennung) => Path.Combine(Umgebung(kennung), "update-ergebnis.json");

    public static string Paketname(string version) =>
        $"TW-ERP-{version}-{Plattform}" + (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ".zip" : ".tar.gz");
}

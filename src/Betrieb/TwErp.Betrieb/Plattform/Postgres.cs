using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace TwErp.Betrieb.Plattform;

/// <summary>
/// PostgreSQL-Werkzeuge aus dem Installationsordner (Windows: <c>C:\Program Files\PostgreSQL\18\bin</c>).
/// Passwörter gehen nur über <c>PGPASSWORD</c>, eine kurzlebige pwfile bzw. die Standardeingabe von psql – nie über die Befehlszeile.
/// </summary>
public sealed class Postgres(IProzess prozess, string bin) : IPostgres
{
    /// <summary>Auf beiden Systemen gleich, sonst stünden Listen nach dem Umzug in anderer Reihenfolge.</summary>
    private static readonly string[] Sortierung = ["--locale-provider=icu", "--icu-locale=de-DE", "--locale=C"];

    public static string StandardBin => RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
        ? @"C:\Program Files\PostgreSQL\18\bin"
        : "/usr/lib/postgresql/18/bin";

    private string Programm(string name) =>
        Path.Combine(bin, RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? name + ".exe" : name);

    private static Dictionary<string, string> Passwort(string passwort) => new() { ["PGPASSWORD"] = passwort };

    private static string[] Verbindung(Datenbankzugang z) =>
        ["-h", z.Host, "-p", z.Port.ToString(CultureInfo.InvariantCulture), "-U", z.Benutzer, "-d", z.Datenbank];

    public bool ClusterVorhanden(string datenordner) => File.Exists(Path.Combine(datenordner, "PG_VERSION"));

    public async Task ClusterAnlegenAsync(string datenordner, int port, string superuserPasswort, string dienstname, CancellationToken ct = default)
    {
        if (OperatingSystem.IsLinux())
        {
            await ClusterUnterLinuxAsync(datenordner, port, superuserPasswort, dienstname, ct);
            return;
        }
        var pwfile = Path.Combine(Path.GetTempPath(), $"twerp-pw-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(pwfile, superuserPasswort, ct);
        try
        {
            (await prozess.AusfuehrenAsync(Programm("initdb"),
                ["-D", datenordner, "-U", "postgres", "--pwfile=" + pwfile, "-A", "scram-sha-256", "-E", "UTF8", .. Sortierung, "--no-instructions"], ct: ct)).Pruefen("initdb");
        }
        finally
        {
            File.Delete(pwfile);
        }
        // Eigener Port, nur localhost (Konzept 2: Cluster je Umgebung getrennt).
        await File.AppendAllTextAsync(Path.Combine(datenordner, "postgresql.conf"),
            $"{Environment.NewLine}# TW-ERP (twerp-betrieb){Environment.NewLine}port = {port}{Environment.NewLine}listen_addresses = 'localhost'{Environment.NewLine}", ct);
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            (await prozess.AusfuehrenAsync(Programm("pg_ctl"), ["register", "-N", dienstname, "-D", datenordner, "-S", "auto", "-w"], ct: ct))
                .Pruefen("pg_ctl register");
        }
    }

    /// <summary>
    /// PostgreSQL startet nie als root: Der Datenordner gehört dem Benutzer des Dienstes, und <c>initdb</c> läuft unter ihm. Verbindungen gibt es
    /// nur über den eigenen Rechner mit Passwort; der übliche Unix-Socket läge in einem Ordner des Systems und wird nicht gebraucht.
    /// </summary>
    [SupportedOSPlatform("linux")]
    private async Task ClusterUnterLinuxAsync(string datenordner, int port, string superuserPasswort, string dienstname, CancellationToken ct)
    {
        var konto = Umgebungsprofil.PgKonto(dienstname);
        var (benutzer, gruppe) = Linux.Konto(konto) ?? throw new BetriebsException($"Systembenutzer {konto} fehlt.");
        var pwfile = Path.Combine(Path.GetTempPath(), $"twerp-pw-{Guid.NewGuid():N}.txt");
        try
        {
            await using (var datei = new FileStream(pwfile, new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            }))
            {
                await datei.WriteAsync(Encoding.UTF8.GetBytes(superuserPasswort), ct);
            }
            Linux.BesitzerSetzen(pwfile, benutzer, gruppe);
            Linux.BesitzerSetzen(datenordner, benutzer, gruppe);
            File.SetUnixFileMode(datenordner, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            (await prozess.AusfuehrenAsync("env",
                ["-C", "/", "setpriv", $"--reuid={konto}", $"--regid={konto}", "--clear-groups", "--no-new-privs", Programm("initdb"), "-D", datenordner, "-U", "postgres", "--pwfile=" + pwfile,
                 "-A", "scram-sha-256", "-E", "UTF8", .. Sortierung, "--data-checksums", "--no-instructions"], ct: ct)).Pruefen("initdb");
        }
        finally
        {
            File.Delete(pwfile);
        }
        await File.AppendAllTextAsync(Path.Combine(datenordner, "postgresql.conf"),
            $"\n# TW-ERP (twerp-betrieb)\nport = {port.ToString(CultureInfo.InvariantCulture)}\nlisten_addresses = 'localhost'\nunix_socket_directories = ''\n", ct);
    }

    public async Task<bool> DatenbankEinrichtenAsync(int port, string superuserPasswort, Datenbankzugang zugang, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(zugang);
        var admin = zugang with { Benutzer = "postgres", Datenbank = "postgres", Port = port };
        var vorhanden = (await prozess.AusfuehrenAsync(Programm("psql"), [.. Verbindung(admin), "-v", "ON_ERROR_STOP=1", "-tA"],
            Passwort(superuserPasswort),
            PostgresSql.VorhandenAbfrage(zugang.Benutzer, zugang.Datenbank), ct))
            .Pruefen("psql").Ausgabe.Trim();
        if (vorhanden == "11")
        {
            return false;
        }
        var sql = vorhanden[0] == '1' ? "" : $"CREATE ROLE \"{zugang.Benutzer}\" LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD '{zugang.Passwort}';\n";
        if (vorhanden.Length < 2 || vorhanden[1] == '0')
        {
            sql += $"CREATE DATABASE \"{zugang.Datenbank}\" OWNER \"{zugang.Benutzer}\" ENCODING 'UTF8' TEMPLATE template0;\n" +
                   $"REVOKE CONNECT ON DATABASE \"{zugang.Datenbank}\" FROM PUBLIC;\n" +
                   $"GRANT CONNECT ON DATABASE \"{zugang.Datenbank}\" TO \"{zugang.Benutzer}\";\n";
        }
        (await prozess.AusfuehrenAsync(Programm("psql"), [.. Verbindung(admin), "-v", "ON_ERROR_STOP=1", "-q"], Passwort(superuserPasswort), sql, ct))
            .Pruefen("Rolle/Datenbank anlegen");
        return true;
    }

    public async Task SichernAsync(Datenbankzugang zugang, string zieldatei, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(zugang);
        Directory.CreateDirectory(Path.GetDirectoryName(zieldatei)!);
        (await prozess.AusfuehrenAsync(Programm("pg_dump"), [.. Verbindung(zugang), "-Fc", "-f", zieldatei], Passwort(zugang.Passwort), ct: ct))
            .Pruefen("pg_dump");
    }

    public async Task SicherungPruefenAsync(string datei, CancellationToken ct = default) =>
        (await prozess.AusfuehrenAsync(Programm("pg_restore"), ["--list", datei], ct: ct)).Pruefen("Lesetest der Sicherung (pg_restore --list)");

    public async Task<Sicherungsinhalt> InhaltAsync(string datei, CancellationToken ct = default)
    {
        var leser = new Inhaltsleser();
        // Ein Mitlauf statt einer Zwischendatei: Mit den abgelegten Dokumenten ist der Text ein Mehrfaches der Sicherung.
        (await prozess.MitlesenAsync(Programm("pg_restore"), ["--data-only", "--file=-", datei], leser.Lesen, ct)).Pruefen("Sicherung lesen (pg_restore)");
        return leser.Fertig();
    }

    public async Task RuecksichernAsync(Datenbankzugang zugang, string datei, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(zugang);
        await SicherungPruefenAsync(datei, ct);
        (await prozess.AusfuehrenAsync(Programm("psql"), [.. Verbindung(zugang), "-X", "-v", "ON_ERROR_STOP=1", "-q", "--single-transaction"],
            Passwort(zugang.Passwort), PostgresSql.EigeneSchemasEntfernen, ct)).Pruefen("Datenbank für die Sicherung leeren");
        (await prozess.AusfuehrenAsync(Programm("pg_restore"),
            [.. Verbindung(zugang), "--clean", "--if-exists", "--no-owner", "--single-transaction", "--exit-on-error", datei],
            Passwort(zugang.Passwort), ct: ct)).Pruefen("pg_restore");
    }
}

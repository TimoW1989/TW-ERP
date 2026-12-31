using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using TwErp.Betrieb.Plattform;

namespace TwErp.Betrieb.Tests;

/// <summary>Unter macOS liegt PostgreSQL 18 zum Entwickeln bei Homebrew; dort installiert das Betriebswerkzeug nichts, deshalb kennt es den Ordner nicht.</summary>
internal static class PgProgramme
{
    public static string Ordner { get; } = OperatingSystem.IsMacOS() ? "/opt/homebrew/opt/postgresql@18/bin" : Postgres.StandardBin;
}

/// <summary>Braucht nur die installierten PostgreSQL-Programme; legt einen eigenen Wegwerf-Cluster im Temp-Ordner an, keinen Dienst.</summary>
public sealed class PostgresProgrammeFactAttribute : FactAttribute
{
    public PostgresProgrammeFactAttribute()
    {
        if (!File.Exists(Path.Combine(PgProgramme.Ordner, OperatingSystem.IsWindows() ? "initdb.exe" : "initdb")))
        {
            Skip = $"PostgreSQL-Programme fehlen in {PgProgramme.Ordner}.";
        }
    }
}

/// <summary>
/// Sichern und Zurückspielen mit den echten Programmen. Anlass: <c>pg_restore --clean</c> scheiterte, sobald die neue Version eine
/// Tabelle angelegt hatte („cannot drop schema … because other objects depend on it“) – der Rückfall blieb dann stehen.
/// </summary>
public sealed class PostgresEchtTests : IDisposable
{
    private readonly string _ordner = Directory.CreateTempSubdirectory("twerp-pg-").FullName;
    private readonly Prozess _prozess = new();
    private readonly int _port = FreierPort();
    private bool _gestartet;

    private static int FreierPort()
    {
        using var horcher = new TcpListener(IPAddress.Loopback, 0);
        horcher.Start();
        return ((IPEndPoint)horcher.LocalEndpoint).Port;
    }

    public void Dispose()
    {
        if (_gestartet)
        {
            PgCtl("stop", "-m", "immediate");
        }
        Directory.Delete(_ordner, recursive: true);
    }

    private static string Programm(string name) => Path.Combine(PgProgramme.Ordner, OperatingSystem.IsWindows() ? name + ".exe" : name);

    private async Task<string> SqlAsync(string benutzer, string datenbank, string sql)
    {
        var ergebnis = await _prozess.AusfuehrenAsync(Programm("psql"),
            ["-X", "-h", "localhost", "-p", $"{_port}", "-U", benutzer, "-d", datenbank, "-v", "ON_ERROR_STOP=1", "-tAq"], eingabe: sql);
        return ergebnis.ExitCode == 0 ? ergebnis.Ausgabe.Trim() : throw new InvalidOperationException(ergebnis.Fehler);
    }

    private async Task StartenAsync()
    {
        var daten = Path.Combine(_ordner, "daten");
        var init = await _prozess.AusfuehrenAsync(Programm("initdb"), ["-D", daten, "-U", "postgres", "-A", "trust", "-E", "UTF8", "--locale=C", "--no-instructions"]);
        Assert.True(init.ExitCode == 0, init.Fehler);
        await File.AppendAllTextAsync(Path.Combine(daten, "postgresql.conf"), $"\nport = {_port}\nlisten_addresses = 'localhost'\nunix_socket_directories = ''\nfsync = off\n");
        _gestartet = true;
        var protokoll = Path.Combine(_ordner, "server.log");
        if (PgCtl("start", "-l", protokoll, "-t", "120") != 0)
        {
            await using var datei = new FileStream(protokoll, FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite);
            Assert.Fail("PostgreSQL startet nicht: " + await new StreamReader(datei).ReadToEndAsync());
        }
        await SqlAsync("postgres", "postgres", "create role twerp_test login");
        await SqlAsync("postgres", "postgres", "create database twerp_test owner twerp_test template template0");
    }

    /// <summary>
    /// Über pg_ctl, weil es unter Windows Administratorrechte vorher abgibt; der Server selbst verweigert damit den Start. Ohne umgeleitete Ausgabe: Der Server erbte sie,
    /// und das Warten auf ihr Ende hörte nie auf.
    /// </summary>
    private int PgCtl(string befehl, params string[] weitere)
    {
        using var lauf = Process.Start(new ProcessStartInfo(Programm("pg_ctl"), [befehl, "-s", "-w", "-D", Path.Combine(_ordner, "daten"), .. weitere]) { UseShellExecute = false, CreateNoWindow = true })!;
        lauf.WaitForExit();
        return lauf.ExitCode;
    }

    [PostgresProgrammeFact]
    public async Task Ruecksichern_stellt_den_Stand_auch_nach_neuen_Tabellen_und_Schemas_her_und_ist_wiederholbar()
    {
        await StartenAsync();
        var postgres = new Postgres(_prozess, PgProgramme.Ordner);
        var zugang = new Datenbankzugang("localhost", _port, "twerp_test", "twerp_test", "egal");
        await SqlAsync("twerp_test", "twerp_test", "create schema kern; create table kern.mandant(nummer text primary key); insert into kern.mandant values ('100');");
        var sicherung = Path.Combine(_ordner, "vor-update.dump");
        await postgres.SichernAsync(zugang, sicherung);
        // Was eine neuere Version tut: Tabelle und Schema anlegen, Daten ändern.
        await SqlAsync("twerp_test", "twerp_test", "create table kern.neu(nr text references kern.mandant); create schema modul; create table modul.x(i int); update kern.mandant set nummer = '200';");

        await postgres.RuecksichernAsync(zugang, sicherung);
        await postgres.RuecksichernAsync(zugang, sicherung);

        Assert.Equal("100", await SqlAsync("twerp_test", "twerp_test", "select nummer from kern.mandant"));
        Assert.Equal("kern", await SqlAsync("twerp_test", "twerp_test", "select string_agg(nspname, ',') from pg_namespace where nspowner = 'twerp_test'::regrole"));
        Assert.Equal("t", await SqlAsync("twerp_test", "twerp_test", "select to_regclass('kern.neu') is null"));

        // Unlesbare Sicherung: nichts wird vorher gelöscht.
        await File.WriteAllTextAsync(sicherung, "kaputt");
        await Assert.ThrowsAsync<BetriebsException>(() => postgres.RuecksichernAsync(zugang, sicherung));
        Assert.Equal("100", await SqlAsync("twerp_test", "twerp_test", "select nummer from kern.mandant"));
    }

    /// <summary>
    /// Der Trigramm-Index der Suchspalten braucht <c>pg_trgm</c>. Die Rolle der Installation ist kein Superuser, aber Eigentümerin der
    /// Datenbank: das muss zum Anlegen reichen, und Sichern und Zurückspielen (auch auf einen Stand davor) müssen damit weiter gehen.
    /// </summary>
    [PostgresProgrammeFact]
    public async Task Trigramm_Erweiterung_geht_ohne_Superuser_und_uebersteht_Sichern_und_Rueckfall()
    {
        await StartenAsync();
        // Wie die Einrichtung: Rolle ohne Sonderrechte, Datenbank mit ihr als Eigentümerin (Postgres.DatenbankEinrichtenAsync).
        var postgres = new Postgres(_prozess, PgProgramme.Ordner);
        var zugang = new Datenbankzugang("localhost", _port, "twerp_prod", "twerp_prod", "geheim");
        Assert.True(await postgres.DatenbankEinrichtenAsync(_port, "egal", zugang));
        Task<string> Sql(string sql) => SqlAsync("twerp_prod", "twerp_prod", sql);
        Assert.Equal("f", await Sql("select rolsuper from pg_roles where rolname = current_user"));

        await Sql("create schema material; create table material.artikel(nr text, suche text generated always as (lower(nr)) stored); insert into material.artikel(nr) values ('Rundstahl C45');");
        var davor = Path.Combine(_ordner, "davor.dump");
        await postgres.SichernAsync(zugang, davor);

        await Sql("create extension if not exists pg_trgm with schema public; create index ix_suche on material.artikel using gin (suche gin_trgm_ops);");
        var danach = Path.Combine(_ordner, "danach.dump");
        await postgres.SichernAsync(zugang, danach);

        await postgres.RuecksichernAsync(zugang, danach);
        Assert.Equal("Rundstahl C45", await Sql("set enable_seqscan = off; select nr from material.artikel where suche like '%stahlc45%' or suche like '%c45%'"));
        Assert.Equal("1", await Sql("select count(*) from pg_indexes where indexname = 'ix_suche'"));

        // Rückfall auf die Version davor und danach wieder ein Update.
        await postgres.RuecksichernAsync(zugang, davor);
        Assert.Equal("0", await Sql("select count(*) from pg_indexes where indexname = 'ix_suche'"));
        await Sql("create extension if not exists pg_trgm with schema public; create index ix_suche on material.artikel using gin (suche gin_trgm_ops);");
        await postgres.RuecksichernAsync(zugang, danach);
        Assert.Equal("1", await Sql("select count(*) from pg_indexes where indexname = 'ix_suche'"));
    }

    /// <summary>
    /// Update, dessen Migration mittendrin scheitert: echter Host, echte Datenbank, echte Sicherung. Fertigung ist schon angelegt, wenn Prüfmittel auf eine
    /// Tabelle trifft, die im Weg steht. Danach gilt wieder genau der Stand von vorher.
    /// </summary>
    [PostgresProgrammeFact]
    public async Task Fehler_mitten_in_der_Migration_spielt_die_Sicherung_zurueck()
    {
        const string kennwort = "Geheim-4711";
        await StartenAsync();
        Task<string> Sql(string sql) => SqlAsync("twerp_test", "twerp_test", sql);
        using var t = new Testinstallation();
        await t.EingerichtetAsync("dev");
        var konfig = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(t.Layout.Konfig("dev")))!;
        konfig["ConnectionStrings"]!["TwErp"] = $"Host=localhost;Port={_port};Database=twerp_test;Username=twerp_test;Password={kennwort}";
        await File.WriteAllTextAsync(t.Layout.Konfig("dev"), konfig.ToJsonString());
        var host = new EchteMigration(new HostProgramm(_prozess), t.Host, () => Sql(Schemas));
        var erste = await host.MigrierenAsync("", t.Layout.Konfig("dev"), markeSetzen: true);
        Assert.True(erste.ExitCode == 0, erste.Meldung);
        // Der Stand vor zwei neuen Modulen, mit einer Tabelle, die dem zweiten im Weg steht.
        await Sql("drop schema fertigung cascade; drop schema pruefmittel cascade; create schema pruefmittel; create table pruefmittel.pruefmittel(nr text); insert into pruefmittel.pruefmittel values ('Messschieber');");
        var vorher = await Sql(Schemas);
        Assert.DoesNotContain("fertigung", vorher, StringComparison.Ordinal);
        t.Veroeffentlichen("2026.12.2");
        var ablauf = new Betriebsablauf(t.Layout, t.Werkzeuge with { Postgres = new Postgres(_prozess, PgProgramme.Ordner), Host = host }, t.Ausgabe.Add);

        var fehler = await Assert.ThrowsAsync<BetriebsException>(() => ablauf.AktualisierenAsync("dev", "2026.12.2"));

        Assert.Equal(Betriebsablauf.ExitRueckfall, fehler.ExitCode);
        Assert.Contains("fertigung", host.Danach, StringComparison.Ordinal);
        Assert.Contains("(Code 42P07)", fehler.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(kennwort, string.Join('\n', t.Ausgabe) + fehler.Message, StringComparison.Ordinal);
        Assert.Equal(vorher, await Sql(Schemas));
        Assert.Equal("Messschieber", await Sql("select nr from pruefmittel.pruefmittel"));
        Assert.Equal("dev", await Sql("select umgebung from kern.installation"));
        Assert.Equal("2026.12.1", t.Aktiv("dev"));
        Assert.True(t.Dienste.Laufend["TwErp-dev"]);
        Assert.False(File.Exists(t.Layout.UpdateLaeuft("dev")));
    }

    /// <summary>
    /// Einspielen samt Abgleich mit den echten Programmen, auf jedem System: Der Leser muss verstehen, was <c>pg_restore</c> hier schreibt (Zeilenenden,
    /// Zeitzone), und merken, wenn nach dem Einspielen ein Buchstabe, eine Zeile oder ein Zähler anders ist.
    /// </summary>
    [PostgresProgrammeFact]
    public async Task Einspielen_mit_Abgleich_stellt_her_und_bemerkt_jeden_Unterschied()
    {
        await StartenAsync();
        Task<string> Sql(string sql) => SqlAsync("twerp_test", "twerp_test", sql);
        using var t = new Testinstallation();
        await t.EingerichtetAsync("dev");
        var konfig = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(t.Layout.Konfig("dev")))!;
        konfig["ConnectionStrings"]!["TwErp"] = $"Host=localhost;Port={_port};Database=twerp_test;Username=twerp_test;Password=egal";
        await File.WriteAllTextAsync(t.Layout.Konfig("dev"), konfig.ToJsonString());
        await Sql("""
            create schema kern; create schema dms;
            create table kern.installation(id int primary key, umgebung text); insert into kern.installation values (1, 'dev');
            create table kern.__ef_migrations_history(migration_id text primary key, product_version text); insert into kern.__ef_migrations_history values ('1_Start', '10');
            create table kern."Beleg"(id int generated by default as identity primary key, "Text" text, am timestamptz, leer text);
            insert into kern."Beleg"("Text", am) values (E'Zeile 1\r\nZeile 2\tTab \\ M\u00fcller', '2026-07-01 12:00:00.5+02'), ('', '0001-01-01 00:00:00+00');
            create table dms.datei(id int primary key, inhalt bytea); insert into dms.datei select 1, decode(repeat('0d0a5c2e00ff', 50000), 'hex');
            """);
        var echt = new Postgres(_prozess, Postgres.StandardBin);
        var stand = "select (select string_agg(b::text, '|' order by id) from kern.\"Beleg\" b) || (select md5(inhalt) from dms.datei) || (select last_value from kern.\"Beleg_id_seq\")";
        var vorlage = Path.Combine(_ordner, "umzug.dump");
        await echt.SichernAsync(new Datenbankzugang("localhost", _port, "twerp_test", "twerp_test", "egal"), vorlage);
        var alt = await Sql(stand);
        // Beide Rechner können in verschiedenen Zeitzonen stehen.
        await SqlAsync("postgres", "postgres", "alter database twerp_test set timezone = 'Asia/Kolkata'");
        await Sql("""insert into kern."Beleg"("Text") values ('danach'); create table kern.neu(i int);""");
        var danach = await Sql(stand);
        var beschaedigung = "";
        var ablauf = new Betriebsablauf(t.Layout, t.Werkzeuge with { Postgres = new Beschaedigt(echt, () => beschaedigung.Length == 0 ? Task.CompletedTask : Sql(beschaedigung)) }, t.Ausgabe.Add);

        foreach (var (sql, meldung) in new[]
        {
            ("delete from kern.\"Beleg\" where id = 2", "kern.Beleg: 1 statt 2 Zeilen"),
            ("update kern.\"Beleg\" set leer = '' where id = 2", "kern.Beleg: Inhalt weicht ab"),
            ("update dms.datei set inhalt = set_byte(inhalt, 299999, 1)", "dms.datei: Inhalt weicht ab"),
            ("select setval('kern.\"Beleg_id_seq\"', 1)", "Zähler kern.Beleg_id_seq"),
            ("drop table dms.datei", "dms.datei: fehlt"),
        })
        {
            beschaedigung = sql;
            var fehler = await Assert.ThrowsAsync<BetriebsException>(() => ablauf.RuecksichernAsync("dev", vorlage, bestaetigt: true));
            Assert.True(fehler.ExitCode == Betriebsablauf.ExitRueckfall, fehler.Message);
            Assert.True(fehler.Message.Contains(meldung, StringComparison.Ordinal), fehler.Message);
            Assert.Equal(danach, await Sql(stand));
        }

        beschaedigung = "";
        await ablauf.RuecksichernAsync("dev", vorlage, bestaetigt: true);

        Assert.Contains(t.Ausgabe, z => z.Contains("alles angekommen – 4 Tabellen, 5 Zeilen, 1 abgelegte Dateien", StringComparison.Ordinal));
        await SqlAsync("postgres", "postgres", "alter database twerp_test reset timezone");
        Assert.Equal(alt, await Sql(stand));
        Assert.Equal("t", await Sql("select to_regclass('kern.neu') is null"));
    }

    /// <summary>Echte Programme; nach dem Einspielen der Vorlage geht noch etwas schief.</summary>
    private sealed class Beschaedigt(Postgres echt, Func<Task> danach) : IPostgres
    {
        public bool ClusterVorhanden(string datenordner) => echt.ClusterVorhanden(datenordner);

        public Task ClusterAnlegenAsync(string datenordner, int port, string superuserPasswort, string dienstname, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<bool> DatenbankEinrichtenAsync(int port, string superuserPasswort, Datenbankzugang zugang, CancellationToken ct = default) => throw new NotSupportedException();

        public Task SichernAsync(Datenbankzugang zugang, string zieldatei, CancellationToken ct = default) => echt.SichernAsync(zugang, zieldatei, ct);

        public Task SicherungPruefenAsync(string datei, CancellationToken ct = default) => echt.SicherungPruefenAsync(datei, ct);

        public Task<Sicherungsinhalt> InhaltAsync(string datei, CancellationToken ct = default) => echt.InhaltAsync(datei, ct);

        public async Task RuecksichernAsync(Datenbankzugang zugang, string datei, CancellationToken ct = default)
        {
            await echt.RuecksichernAsync(zugang, datei, ct);
            if (Path.GetFileName(datei) == "umzug.dump")
            {
                await danach();
            }
        }
    }

    /// <summary>Alle eigenen Tabellen mit ihrem Schema.</summary>
    private const string Schemas = "select string_agg(schemaname || '.' || tablename, ',' order by schemaname, tablename) from pg_tables where schemaname not in ('pg_catalog', 'information_schema')";

    /// <summary>Migriert mit dem gebauten Host; Versionen kommen weiter aus den Testpaketen.</summary>
    private sealed class EchteMigration(HostProgramm echt, FakeHost versionen, Func<Task<string>> stand) : IHostProgramm
    {
        /// <summary>Tabellen gleich nach dem Migrieren, vor einem Rückfall.</summary>
        public string Danach { get; private set; } = "";

        /// <summary>Gleiche Bauart und Zielplattform wie dieses Testprojekt: <c>bin/Release/net10.0</c>.</summary>
        private static string Ordner()
        {
            var ziel = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
            var wurzel = ziel.Parent!.Parent!.Parent!.Parent!.Parent!.FullName;
            return Path.Combine(wurzel, "src", "Host", "TwErp.Host", "bin", ziel.Parent.Name, ziel.Name);
        }

        public async Task<Migrationslauf> MigrierenAsync(string releaseOrdner, string konfig, bool markeSetzen, CancellationToken ct = default)
        {
            var lauf = await echt.MigrierenAsync(Ordner(), konfig, markeSetzen, ct);
            Danach = await stand();
            return lauf;
        }

        public Task<string> VersionAsync(string releaseOrdner, CancellationToken ct = default) => versionen.VersionAsync(releaseOrdner, ct);

        public Task<string> BetriebsversionAsync(string ordner, CancellationToken ct = default) => versionen.BetriebsversionAsync(ordner, ct);
    }
}

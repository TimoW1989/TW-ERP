using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using TwErp.Betrieb.Plattform;

namespace TwErp.Betrieb.Tests;

/// <summary>Braucht nur die installierten PostgreSQL-Programme; legt einen eigenen Wegwerf-Cluster im Temp-Ordner an, keinen Dienst.</summary>
public sealed class PostgresProgrammeFactAttribute : FactAttribute
{
    public PostgresProgrammeFactAttribute()
    {
        if (!File.Exists(Path.Combine(Postgres.StandardBin, OperatingSystem.IsWindows() ? "initdb.exe" : "initdb")))
        {
            Skip = $"PostgreSQL-Programme fehlen in {Postgres.StandardBin}.";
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
    private Process? _server;

    private static int FreierPort()
    {
        using var horcher = new TcpListener(IPAddress.Loopback, 0);
        horcher.Start();
        return ((IPEndPoint)horcher.LocalEndpoint).Port;
    }

    public void Dispose()
    {
        if (_server is not null)
        {
            _server.Kill(entireProcessTree: true);
            _server.WaitForExit(10_000);
            _server.Dispose();
        }
        Directory.Delete(_ordner, recursive: true);
    }

    private static string Programm(string name) => Path.Combine(Postgres.StandardBin, OperatingSystem.IsWindows() ? name + ".exe" : name);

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
        _server = Process.Start(new ProcessStartInfo(Programm("postgres"), ["-D", daten, "-p", $"{_port}", "-c", "listen_addresses=localhost", "-c", "unix_socket_directories=", "-c", "fsync=off"])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        for (var i = 0; ; i++)
        {
            try
            {
                await SqlAsync("postgres", "postgres", "create role twerp_test login; create database twerp_test owner twerp_test template template0;");
                return;
            }
            catch (InvalidOperationException) when (i < 60)
            {
                await Task.Delay(500);
            }
        }
    }

    [PostgresProgrammeFact]
    public async Task Ruecksichern_stellt_den_Stand_auch_nach_neuen_Tabellen_und_Schemas_her_und_ist_wiederholbar()
    {
        await StartenAsync();
        var postgres = new Postgres(_prozess, Postgres.StandardBin);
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
        var postgres = new Postgres(_prozess, Postgres.StandardBin);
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
}

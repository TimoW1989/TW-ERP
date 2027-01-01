using TwErp.Betrieb.Plattform;

namespace TwErp.Betrieb.Tests;

/// <summary>Texte für systemd und den Reverse Proxy; ob sie wirken, prüft server.yml auf echten Maschinen.</summary>
public sealed class SystemdTests
{
    private static DienstDefinition Host(string programm = "/opt/twerp/prod/aktuell/TwErp.Host") => new(
        "TwErp-prod", "TW-ERP (prod)", programm, "--konfig \"/opt/twerp/prod/konfig/twerp.json\"", "twerp-prod", "TwErp-prod-pg",
        Schreibt: ["/opt/twerp/prod/daten", "/opt/twerp/betrieb/auftraege/prod"]);

    private static List<string> Zeilen(string unit) => [.. unit.ReplaceLineEndings("\n").Split('\n')];

    [Fact]
    public void Host_laeuft_als_eigener_Benutzer_und_eingeschraenkt()
    {
        var zeilen = Zeilen(SystemdUnits.Dienst(Host()));

        Assert.Contains("User=twerp-prod", zeilen);
        Assert.Contains("WorkingDirectory=/opt/twerp/prod/aktuell", zeilen);
        Assert.Contains("ExecStart=/opt/twerp/prod/aktuell/TwErp.Host --konfig \"/opt/twerp/prod/konfig/twerp.json\"", zeilen);
        Assert.Contains("Requires=TwErp-prod-pg.service", zeilen);
        Assert.Contains("NoNewPrivileges=yes", zeilen);
        Assert.Contains("CapabilityBoundingSet=", zeilen);
        Assert.Contains("ProtectSystem=strict", zeilen);
        Assert.Contains("IPAddressDeny=any", zeilen);
        Assert.Contains("ReadWritePaths=/opt/twerp/prod/daten /opt/twerp/betrieb/auftraege/prod", zeilen);
        // .NET übersetzt zur Laufzeit, und der Leseprozess sperrt sich selbst weiter ein.
        Assert.DoesNotContain(zeilen, z => z.StartsWith("MemoryDenyWriteExecute", StringComparison.Ordinal));
        // Der Host erkennt systemd an /proc/1; ohne das meldet er nie, dass er bereit ist.
        Assert.DoesNotContain(zeilen, z => z.StartsWith("ProtectProc", StringComparison.Ordinal));
        Assert.Contains("SystemCallFilter=@system-service @sandbox", zeilen);
    }

    [Fact]
    public void Selbsttest_haengt_beide_Teile_an_eine_frische_Ausgabe()
    {
        var zeilen = Zeilen(SystemdUnits.Selbsttest("x", Umgebungsprofil.Fuer("dev"), "/a", "/b", "/c")).ToList();

        Assert.Contains("StandardOutput=append:/run/x.txt", zeilen);
        Assert.Equal(["ExecStartPre=+/bin/rm -f /run/x.txt", "ExecStart=/a/twerp-auslesen selbsttest", "ExecStart=/a/twerp-auslesen schutzprobe /b /c"], zeilen.Where(z => z.StartsWith("Exec", StringComparison.Ordinal)));
    }

    [Fact]
    public void Selbsttest_hat_genau_die_Haertung_des_Hosts()
    {
        static IEnumerable<string> Haertung(string unit) => Zeilen(unit).SkipWhile(z => z != "ProtectSystem=strict").TakeWhile(z => !z.StartsWith("ReadWritePaths", StringComparison.Ordinal));
        var test = SystemdUnits.Selbsttest("TwErp-prod-selbsttest", Umgebungsprofil.Fuer("prod"), "/opt/twerp/prod/aktuell", "/opt/twerp/prod/konfig/twerp.json", "/opt/twerp/prod/daten");

        Assert.NotEmpty(Haertung(test));
        Assert.Equal(Haertung(SystemdUnits.Dienst(Host())), Haertung(test));
    }

    [Theory]
    [InlineData(true, "PDF: gut, Texterkennung: gut, Schutz: wirksam", "nichts")]
    [InlineData(false, "PDF: gut, Texterkennung: gut, Schutz: nur beim Start durch TW-ERP", "nichts")]
    [InlineData(false, "PDF: gut, Texterkennung: gut, Schutz: wirksam", "gelesen")]
    [InlineData(false, "PDF: gut, Texterkennung: gut, Schutz: wirksam")]
    [InlineData(false)]
    public void Schutz_gilt_nur_mit_Selbsttest_und_Gegenprobe(bool wirksam, params string[] ausgabe) => Assert.Equal(wirksam, SystemdUnits.SchutzWirksam(ausgabe));

    [Theory]
    [InlineData("/opt/tw erp/prod/aktuell/TwErp.Host")]
    [InlineData("/opt/50%/prod/aktuell/TwErp.Host")]
    public void Pfade_die_systemd_anders_liest_werden_abgelehnt(string programm) =>
        Assert.Equal(2, Assert.Throws<BetriebsException>(() => SystemdUnits.Dienst(Host(programm))).ExitCode);

    [Fact]
    public void Nennt_wer_die_Anschluesse_des_Proxys_belegt()
    {
        const string proxy = "LISTEN 0 4096 *:443 *:* users:((\"caddy\",pid=7,fd=8))\n";
        const string andere = "LISTEN 0 511 0.0.0.0:80 0.0.0.0:* users:((\"nginx\",pid=5,fd=6),(\"nginx\",pid=6,fd=6))\nLISTEN 0 5 [::]:443 [::]:*\n";

        Assert.Null(Proxytexte.FremdeBelegung(""));
        Assert.Null(Proxytexte.FremdeBelegung(proxy));
        Assert.Equal("nginx auf 0.0.0.0:80, unbekannt auf [::]:443", Proxytexte.FremdeBelegung(proxy + andere));
    }

    [Fact]
    public void Fremde_Einstellungen_des_Proxy_bleiben_unveraendert()
    {
        var eigene = Proxytexte.Hauptdatei(null)!;

        Assert.Contains("admin off", eigene, StringComparison.Ordinal);
        Assert.Null(Proxytexte.Hauptdatei(eigene));
        Assert.Equal(eigene, Proxytexte.Hauptdatei("# The Caddyfile is an easy way to configure your Caddy web server.\n:80 {\n}\n"));
        Assert.Null(Proxytexte.Hauptdatei("andere.example {\n}\nimport /etc/caddy/twerp/*.caddy\n"));
        Assert.Throws<BetriebsException>(() => Proxytexte.Hauptdatei("andere.example {\n}\n"));
    }

    [Fact]
    public void Ueber_HTTP_gibt_es_nur_das_Stammzertifikat_und_die_Umleitung()
    {
        var text = Proxytexte.Umgebung("erp.example", 5100, "/opt/twerp/oeffentlich", "stammzertifikat.crt").ReplaceLineEndings("\n");

        Assert.Contains("https://erp.example {\n\ttls internal\n\treverse_proxy 127.0.0.1:5100\n}", text, StringComparison.Ordinal);
        Assert.Contains("redir https://erp.example{uri} permanent", text, StringComparison.Ordinal);
        Assert.Single(text.Split("reverse_proxy").Skip(1));
    }

    [Fact]
    public void Mit_oeffentlichem_Zertifikat_leitet_HTTP_nur_noch_um()
    {
        var text = Proxytexte.Umgebung("erp.firma.example", 5200, "/opt/twerp/oeffentlich", "stammzertifikat.crt", "/opt/twerp/zertifikate/dev/zertifikat.pem").ReplaceLineEndings("\n");

        Assert.Contains("https://erp.firma.example {\n\ttls /opt/twerp/zertifikate/dev/zertifikat.pem /opt/twerp/zertifikate/dev/zertifikat.pem\n\treverse_proxy 127.0.0.1:5200\n}", text, StringComparison.Ordinal);
        Assert.Contains("http://erp.firma.example {\n\tredir https://erp.firma.example{uri} permanent\n}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("internal", text, StringComparison.Ordinal);
        Assert.DoesNotContain("stammzertifikat", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Verlaengert_wird_taeglich_versetzt_und_nur_mit_Schreibrecht_fuer_Installation_und_Proxy()
    {
        var (prod, dev) = (Umgebungsprofil.Fuer("prod"), Umgebungsprofil.Fuer("dev"));
        var dienst = Zeilen(SystemdUnits.Verlaengerung(prod.Zertifikatsdienst, prod, "/opt/twerp/betrieb/aktuell/twerp-betrieb", "/opt/twerp"));

        Assert.Equal("TwErp-prod-zertifikat", prod.Zertifikatsdienst);
        Assert.Contains("ExecStart=/opt/twerp/betrieb/aktuell/twerp-betrieb zertifikat --umgebung prod --wurzel /opt/twerp", dienst);
        Assert.Contains("ReadWritePaths=/opt/twerp", dienst);
        Assert.Contains("ProtectSystem=strict", dienst);
        // Lauten die Einstellungen des Reverse Proxy nach einem Update anders, schreibt sie auch die Verlängerung.
        Assert.Contains("ReadWritePaths=-/etc/caddy", dienst);
        // Kein zweiter Versuch gleich danach: Die Zertifikatsdienste begrenzen die Zahl.
        Assert.DoesNotContain(dienst, z => z.StartsWith("Restart", StringComparison.Ordinal));
        Assert.Contains("OnCalendar=*-*-* 03:10:00", Zeilen(SystemdUnits.Verlaengerungszeit("x", prod)));
        Assert.Contains("OnCalendar=*-*-* 04:10:00", Zeilen(SystemdUnits.Verlaengerungszeit("x", dev)));
        Assert.Contains("Persistent=true", Zeilen(SystemdUnits.Verlaengerungszeit("x", dev)));
    }

    [Fact]
    public void Konto_wird_genau_nach_Namen_gefunden()
    {
        string[] passwd = ["root:x:0:0:root:/root:/bin/bash", "twerp-prod-pg:x:998:997::/nonexistent:/usr/sbin/nologin", "twerp-prod:x:999:996::/nonexistent:/usr/sbin/nologin"];

#pragma warning disable CA1416 // Reine Textauswertung, läuft überall.
        Assert.Equal((999u, 996u), Linux.KontoAus(passwd, "twerp-prod"));
        Assert.Null(Linux.KontoAus(passwd, "twerp"));
#pragma warning restore CA1416
    }
}

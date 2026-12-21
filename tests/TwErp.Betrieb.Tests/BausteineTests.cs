using TwErp.Betrieb.Plattform;

namespace TwErp.Betrieb.Tests;

public sealed class BausteineTests
{
    [Theory]
    [InlineData("prod", "2026.12.2", false, false, true)]
    [InlineData("prod", "2026.12.2", true, false, false)]
    [InlineData("prod", "2026.12.1", false, false, false)]
    [InlineData("dev", "2026.12.2", false, false, false)]
    [InlineData("dev", "2026.12.0", false, false, true)]
    [InlineData("dev", "2026.12.0", false, true, false)]
    public void Freigaberegel(string umgebung, string version, bool ohneDev, bool erneut, bool abgelehnt)
    {
        var freigaben = new Freigaben();
        freigaben.Stand("2026.12.1").DevErfolgreich = DateTimeOffset.UtcNow;
        freigaben.Stand("2026.12.0").Verlassen.Add("dev");
        freigaben.Stand("2026.12.0").DevErfolgreich = DateTimeOffset.UtcNow;

        Assert.Equal(abgelehnt, freigaben.Ablehnung(umgebung, version, ohneDev, erneut) is not null);
    }

    [Fact]
    public void Freigaben_ueberstehen_Speichern_und_Laden()
    {
        var datei = Path.Combine(Path.GetTempPath(), $"twerp-freigaben-{Guid.NewGuid():N}.json");
        try
        {
            var freigaben = new Freigaben();
            freigaben.Stand("2026.12.1").Gescheitert.Add("dev");
            freigaben.Speichern(datei);

            Assert.Equal(["dev"], Freigaben.Laden(datei).Versionen["2026.12.1"].Gescheitert);
            Assert.Empty(Freigaben.Laden(datei + ".fehlt").Versionen);
        }
        finally
        {
            File.Delete(datei);
        }
    }

    [Fact]
    public void Pruefsummen_lesen_sha256sum_Format()
    {
        var a = new string('a', 64);
        var b = new string('B', 64);

        var summen = Pruefsummen.Lesen($"{a}  TW-ERP-1-win-x64.zip\r\n{b} *TW-ERP-1-linux-x64.tar.gz\nunsinn\n");

        Assert.Equal(a, summen["TW-ERP-1-win-x64.zip"]);
        Assert.Equal(b.ToLowerInvariant(), summen["TW-ERP-1-linux-x64.tar.gz"]);
        Assert.Equal(2, summen.Count);
    }

    [Fact]
    public void Pruefsumme_fehlt_oder_weicht_ab()
    {
        var ordner = Directory.CreateTempSubdirectory("twerp-summe-").FullName;
        try
        {
            var paket = Path.Combine(ordner, "paket.zip");
            File.WriteAllText(paket, "inhalt");
            var summen = Path.Combine(ordner, "SHA256SUMS");

            File.WriteAllText(summen, $"{Pruefsummen.Berechnen(paket)}  paket.zip\n");
            Pruefsummen.Pruefen(paket, summen);

            File.WriteAllText(summen, $"{new string('0', 64)}  paket.zip\n");
            Assert.Equal(4, Assert.Throws<BetriebsException>(() => Pruefsummen.Pruefen(paket, summen)).ExitCode);
            File.WriteAllText(summen, $"{new string('0', 64)}  anderes.zip\n");
            Assert.Contains("Keine Prüfsumme", Assert.Throws<BetriebsException>(() => Pruefsummen.Pruefen(paket, summen)).Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(ordner, recursive: true);
        }
    }

    [Fact]
    public void Verknuepfung_schaltet_um_und_loescht_nie_das_Ziel()
    {
        var ordner = Directory.CreateTempSubdirectory("twerp-link-").FullName;
        var verknuepfung = new Verknuepfung(new Prozess());
        var link = Path.Combine(ordner, "dev", "aktuell");
        try
        {
            var a = Directory.CreateDirectory(Path.Combine(ordner, "releases", "1")).FullName;
            var b = Directory.CreateDirectory(Path.Combine(ordner, "releases", "2")).FullName;
            File.WriteAllText(Path.Combine(b, "datei.txt"), "b");

            Assert.Null(verknuepfung.Ziel(link));
            verknuepfung.Setzen(link, a);
            Assert.Equal(a, verknuepfung.Ziel(link));
            verknuepfung.Setzen(link, b);
            Assert.Equal(b, verknuepfung.Ziel(link));
            Assert.Equal("b", File.ReadAllText(Path.Combine(link, "datei.txt")));

            verknuepfung.Entfernen(link);
            Assert.Null(verknuepfung.Ziel(link));
            Assert.True(File.Exists(Path.Combine(b, "datei.txt")));

            Directory.CreateDirectory(link);
            Assert.Throws<BetriebsException>(() => verknuepfung.Ziel(link));
        }
        finally
        {
            verknuepfung.Entfernen(link);
            Directory.Delete(ordner, recursive: true);
        }
    }

    [Fact]
    public void Dienst_wird_mit_virtuellem_Konto_Abhaengigkeit_und_Konfig_angelegt()
    {
        var dienst = new DienstDefinition("TwErp-dev", "TW-ERP (dev)", @"C:\TW-ERP\dev\aktuell\TwErp.Host.exe", "--konfig \"C:\\TW-ERP\\dev\\konfig\\twerp.json\"", @"NT SERVICE\TwErp-dev", "TwErp-dev-pg");

        var argumente = ScArgumente.Anlegen(dienst);

        Assert.Equal(
            ["create", "TwErp-dev", "binPath=", "\"C:\\TW-ERP\\dev\\aktuell\\TwErp.Host.exe\" --konfig \"C:\\TW-ERP\\dev\\konfig\\twerp.json\"",
             "start=", "delayed-auto", "DisplayName=", "TW-ERP (dev)", "obj=", @"NT SERVICE\TwErp-dev", "depend=", "TwErp-dev-pg"],
            argumente);
    }

    [Theory]
    [InlineData(new[] { "aktualisieren", "--umgebung", "dev", "--version", "2026.12.2", "--ohne-dev" }, "aktualisieren", "dev", true)]
    [InlineData(new[] { "STATUS", "--umgebung", "prod" }, "status", "prod", false)]
    public void Argumente_lesen(string[] args, string befehl, string umgebung, bool ohneDev)
    {
        var a = Argumente.Lesen(args);

        Assert.Equal(befehl, a.Befehl);
        Assert.Equal(umgebung, a.Wert("--umgebung"));
        Assert.Equal(ohneDev, a.Schalter("--ohne-dev"));
        Assert.Equal(2, Assert.Throws<BetriebsException>(() => Argumente.Lesen(["status", "--umgebung"])).ExitCode);
    }

    [Fact]
    public void Profile_trennen_Ports_Namen_und_Dienste()
    {
        var prod = Umgebungsprofil.Fuer("prod");
        var dev = Umgebungsprofil.Fuer("dev");

        Assert.Equal(new Uri("http://twerp.localhost:5100"), prod.Adresse);
        Assert.Equal(new Uri("http://dev.twerp.localhost:5200"), dev.Adresse);
        Assert.Equal(("TwErp-prod-pg", 5433, "twerp_prod"), (prod.PgDienst, prod.PgPort, prod.Rolle));
        Assert.Equal(("TwErp-dev-pg", 5434, "twerp_dev"), (dev.PgDienst, dev.PgPort, dev.Rolle));
        Assert.Equal(new Uri("http://127.0.0.1:5200/health"), dev.Health);
    }
}

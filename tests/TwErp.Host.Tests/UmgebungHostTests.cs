using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using TwErp.Kernel.Data;
using TwErp.Kernel.Betrieb;
using TwErp.Kernel.Sicherheit;
using Npgsql;
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Umgebung Prod/Dev ohne Datenbank: /api/system, /health, Cookie- und Data-Protection-Namen, Befehlszeile.</summary>
public sealed class UmgebungHostTests
{
    private static WebApplicationFactory<Program> Host(string? kennung, string? partner = null) => new OhneDatenbankFactory().WithWebHostBuilder(b =>
        b.ConfigureAppConfiguration((_, k) => k.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Umgebung:Kennung"] = kennung,
            ["Umgebung:Partner:Adresse"] = partner,
        })));

    private static async Task<JsonElement> Json(HttpClient client, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        using var antwort = await client.GetAsync(new Uri(pfad, UriKind.Relative));
        Assert.Equal(erwartet, antwort.StatusCode);
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        return dokument.RootElement.Clone();
    }

    [Theory]
    [InlineData(null, "twerp.sitzung", "TW-ERP")]
    [InlineData("prod", "twerp.sitzung", "TW-ERP-prod")]
    [InlineData("dev", "twerp-dev.sitzung", "TW-ERP-dev")]
    public async Task Umgebung_bestimmt_Cookie_DataProtection_und_api_system(string? kennung, string cookie, string anwendung)
    {
        using var factory = Host(kennung);
        using var client = factory.CreateClient();

        var system = await Json(client, "/api/system");
        var health = await Json(client, "/health");

        Assert.Equal(kennung, system.GetProperty("umgebung").GetString());
        Assert.Equal(kennung?.ToUpperInvariant(), system.GetProperty("umgebungName").GetString());
        Assert.Equal(kennung, health.GetProperty("umgebung").GetString());
        Assert.Equal(cookie, factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(Anmeldeschemas.Cookie).Cookie.Name);
        Assert.Equal(anwendung, factory.Services.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator);
    }

    [Theory]
    [InlineData("prod", "http://dev.twerp.localhost:5200", "dev", "DEV", "http://dev.twerp.localhost:5200/")]
    [InlineData("dev", "http://twerp.localhost:5100/", "prod", "PROD", "http://twerp.localhost:5100/")]
    public async Task Api_system_liefert_die_Partnerumgebung_fuer_die_Umgebungswahl(string kennung, string adresse, string partner, string name, string erwartet)
    {
        using var factory = Host(kennung, adresse);
        using var client = factory.CreateClient();

        var system = await Json(client, "/api/system");

        var p = system.GetProperty("partner");
        Assert.Equal(partner, p.GetProperty("kennung").GetString());
        Assert.Equal(name, p.GetProperty("name").GetString());
        Assert.Equal(erwartet, p.GetProperty("adresse").GetString());
    }

    [Theory]
    [InlineData("prod", null)]
    [InlineData(null, "http://dev.twerp.localhost:5200")]
    public async Task Ohne_Partneradresse_oder_ohne_Umgebung_gibt_es_keinen_Partner(string? kennung, string? adresse)
    {
        using var factory = Host(kennung, adresse);
        using var client = factory.CreateClient();

        var system = await Json(client, "/api/system");

        Assert.Equal(JsonValueKind.Null, system.GetProperty("partner").ValueKind);
    }

    [Theory]
    [InlineData("dev.twerp.localhost:5200")]
    [InlineData("ftp://dev.twerp.localhost:5200")]
    [InlineData("http://admin:geheim@dev.twerp.localhost:5200")]
    [InlineData("http://dev.twerp.localhost:5200/?benutzer=demo")]
    [InlineData("http://dev.twerp.localhost:5200/#/t/SU01")]
    public void Ungueltige_Partneradresse_verhindert_den_Start(string adresse)
    {
        using var factory = Host("prod", adresse);

        var fehler = Assert.ThrowsAny<InvalidOperationException>(() => factory.CreateClient().Dispose());

        Assert.Contains("Umgebung:Partner:Adresse", fehler.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Partnername_ist_konfigurierbar()
    {
        var umgebung = UmgebungOptionen.Lesen(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Umgebung:Kennung"] = "dev",
            ["Umgebung:Partner:Adresse"] = " https://erp.example.test ",
            ["Umgebung:Partner:Name"] = "Betrieb",
        }).Build());

        Assert.Equal(new UmgebungPartner("prod", "Betrieb", new Uri("https://erp.example.test")), umgebung.Partner);
    }

    [Fact]
    public async Task Health_ohne_Datenbank_meldet_Version_und_nicht_konfiguriert()
    {
        using var factory = Host(null);
        using var client = factory.CreateClient();

        var health = await Json(client, "/health");

        Assert.Equal("ok", health.GetProperty("status").GetString());
        Assert.Equal("nicht konfiguriert", health.GetProperty("datenbank").GetString());
        Assert.Equal(0, health.GetProperty("ausstehendeMigrationen").GetInt32());
        Assert.Equal(Befehlszeile.Version, health.GetProperty("version").GetString());
    }

    [Fact]
    public void Unbekannte_Umgebung_verhindert_den_Start()
    {
        using var factory = Host("test");

        var fehler = Assert.ThrowsAny<InvalidOperationException>(() => factory.CreateClient().Dispose());

        Assert.Contains("Umgebung:Kennung", fehler.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("prod", false)]
    [InlineData("dev", true)]
    [InlineData(null, true)]
    public void Prod_schaltet_Demodaten_immer_ab(string? kennung, bool demo)
    {
        var konfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Umgebung:Kennung"] = kennung,
            ["Datenbank:DemoBeimStart"] = "true",
        }).Build();

        var optionen = DatenbankDienste.LeseOptionen(konfiguration, new HostingEnvironment { EnvironmentName = Environments.Production });

        Assert.Equal(demo, optionen.DemoBeimStart);
    }

    [Fact]
    public void Umgebungsname_ist_konfigurierbar()
    {
        var umgebung = UmgebungOptionen.Lesen(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Umgebung:Kennung"] = " DEV ",
            ["Umgebung:Name"] = "Schulung",
        }).Build());

        Assert.Equal("dev", umgebung.Kennung);
        Assert.Equal("Schulung", umgebung.Name);
        Assert.Equal("twerp-dev.geraet", umgebung.GeraeteCookie);
    }

    [Theory]
    [InlineData(new[] { "--version" }, Befehlsart.Version, false, null, 0)]
    [InlineData(new[] { "migrieren", "--konfig", "c:/x/twerp.json" }, Befehlsart.Migrieren, false, "c:/x/twerp.json", 0)]
    [InlineData(new[] { "migrieren", "--marke-setzen", "--konfig", "a.json", "--urls", "http://127.0.0.1:1" }, Befehlsart.Migrieren, true, "a.json", 2)]
    [InlineData(new[] { "--urls", "http://127.0.0.1:1", "migrieren" }, Befehlsart.Start, false, null, 3)]
    public void Befehlszeile_trennt_Befehl_Schalter_und_Rest(string[] args, Befehlsart art, bool marke, string? konfig, int rest)
    {
        var befehl = Befehlszeile.Lesen(args);

        Assert.Equal(art, befehl.Art);
        Assert.Equal(marke, befehl.MarkeSetzen);
        Assert.Equal(konfig, befehl.Konfig);
        Assert.Equal(rest, befehl.Rest.Length);
    }

    private const string Geheim = "Host=db.beispiel.test;Port=5499;Database=lager_dev;Username=rolle_dev;Password=Sehr;Persist Security Info=true";

    private static InvalidOperationException Verpackt(Exception innen) => new InvalidOperationException("An exception has been raised that is likely due to a transient failure.", new AggregateException(innen));

    private static readonly string[] Verraeterisch = ["Sehr", "rolle_dev", "lager_dev", "beispiel", "5499", "10.1.2.3"];

    public static TheoryData<Exception, string> Migrationsfehler() => new()
    {
        { new PostgresException("relation \"x\" already exists", "ERROR", "ERROR", "42P07"), "Die Datenbank meldet: relation \"x\" already exists (Code 42P07)." },
        { new PostgresException("password authentication failed for user \"rolle_dev\"", "FATAL", "FATAL", "28P01"), "Die Datenbank lehnt die Anmeldung ab. Bitte die Zugangsdaten in der Konfiguration prüfen." },
        { new PostgresException("database \"lager_dev\" does not exist", "FATAL", "FATAL", "3D000"), "Die Datenbank aus der Konfiguration gibt es nicht." },
        { new PostgresException("terminating connection due to administrator command", "FATAL", "FATAL", "57P01"), "Die Verbindung zur Datenbank ist abgebrochen oder kam nicht zustande. Läuft der Datenbankdienst?" },
        { new PostgresException("could not extend file", "ERROR", "ERROR", "53100"), "Auf dem Datenträger der Datenbank ist kein Platz mehr." },
        { new NpgsqlException("Failed to connect to 10.1.2.3:5499", new System.Net.Sockets.SocketException(10061)), "Die Verbindung zur Datenbank ist abgebrochen oder kam nicht zustande. Läuft der Datenbankdienst?" },
        { new PostgresException("role rolle_dev at db.beispiel.test:5499/lager_dev Sehr", "ERROR", "ERROR", "XX000"), "Die Datenbank meldet: role … at …:…/… … (Code XX000)." },
        { new FormatException("Unlesbar: " + Geheim), "FormatException: Unlesbar: …" },
    };

    /// <summary>Die Meldung landet im Update-Fenster, im Log und in update-ergebnis.json: verständlich, aber ohne Zugangsdaten.</summary>
    [Theory]
    [MemberData(nameof(Migrationsfehler), DisableDiscoveryEnumeration = true)]
    public void Migrationsfehler_nennt_die_innerste_Ursache_ohne_Zugangsdaten(Exception innen, string erwartet)
    {
        foreach (var fehler in new[] { innen, Verpackt(innen) })
        {
            var text = Befehlszeile.Migrationsfehler(fehler, Geheim);

            Assert.Equal(erwartet, text);
            Assert.All(Verraeterisch, w => Assert.DoesNotContain(w, text, StringComparison.Ordinal));
        }
    }

    /// <summary>Auch eine Verbindungszeichenfolge, die sich nicht lesen lässt, verrät nichts.</summary>
    [Fact]
    public void Unlesbare_Verbindung_verraet_kein_Kennwort()
    {
        const string kaputt = "Host=db.beispiel.test;Kennwort Sehr;Password=Geheim-4711;Port=abc";

        var text = Befehlszeile.Migrationsfehler(new ArgumentException("Couldn't set port: abc, Geheim-4711 at " + kaputt), kaputt);

        Assert.DoesNotContain("Geheim-4711", text, StringComparison.Ordinal);
        Assert.DoesNotContain("beispiel", text, StringComparison.Ordinal);
        Assert.StartsWith("ArgumentException: Couldn't set port", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Kennwort in der Verbindungszeichenfolge, Text der Ursache, was davon bleibt. In Anführungszeichen darf es Semikolon, Gleichheits- und verdoppelte Anführungszeichen enthalten; ohne sie zerfällt es.
    /// Ein sehr kurzes verschwindet nur als ganzes Wort: Aus „relation“ würde sonst „r…lation“.
    /// </summary>
    [Theory]
    [InlineData("\"ab;cd\"", "falsch: ab;cd!", "falsch: …!")]
    [InlineData("\"ab;cd\"", "xab;cdx", "x…x")]
    [InlineData("\"Tief\"\"See\"", "Wert Tief\"See hier", "Wert … hier")]
    [InlineData("'Tief''See'", "Wert Tief'See hier", "Wert … hier")]
    [InlineData("Tief;See=Blau", "Keyword not supported: 'see'", "Keyword not supported: '…'")]
    [InlineData("Tief=See", "xTief=Seex", "x…x")]
    [InlineData("Tief&See/ü 1", "pw=Tief%26See%2F%C3%BC%201&x", "pw=…&x")]
    [InlineData("Tief&See<", "Tief&amp;See&lt; steht da", "… steht da")]
    [InlineData("Tief\\See", "{\"pw\":\"Tief\\\\See\"}", "{\"pw\":\"…\"}")]
    [InlineData("TiefSee", "keyword tiefsee", "keyword …")]
    [InlineData("e", "relation \"lager\" does not exist, e", "relation \"lager\" does not exist, …")]
    [InlineData("on", "relation on column", "relation … column")]
    public void Kennwort_verschwindet_in_jeder_Schreibweise_und_laesst_den_Text_lesbar(string kennwort, string ursache, string erwartet)
    {
        var text = Befehlszeile.Migrationsfehler(new InvalidOperationException(ursache), "Host=db1.beispiel.test,db2.beispiel.test:5499;Database=lager_dev;Username=rolle_dev;Password=" + kennwort);

        Assert.Equal("InvalidOperationException: " + erwartet, text);
    }

    [Fact]
    public void Jeder_von_mehreren_Rechnern_verschwindet() =>
        Assert.Equal("InvalidOperationException: … und …:…", Befehlszeile.Migrationsfehler(new InvalidOperationException("db1.beispiel.test und db2.beispiel.test:5499"), "Host=db1.beispiel.test,db2.beispiel.test:5499;Password=Sehr"));

    [Fact]
    public async Task Konfiguration_aus_konfig_vor_TWERP_KONFIG_und_Befehlszeile_vorrangig()
    {
        var datei = Path.Combine(Path.GetTempPath(), $"twerp-konfig-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(datei, """{ "Umgebung": { "Kennung": "dev", "Name": "DEV-Laptop" }, "Urls": "http://127.0.0.1:5200" }""");
        try
        {
            var befehl = Befehlszeile.Lesen(["--konfig", datei, "--Urls", "http://127.0.0.1:5999"]);
            var konfiguration = new ConfigurationBuilder();

            var pfad = befehl.KonfigurationLaden(konfiguration, "gibt-es-nicht.json");
            var gelesen = konfiguration.Build();

            Assert.Equal(datei, pfad);
            Assert.Equal("DEV-Laptop", gelesen["Umgebung:Name"]);
            Assert.Equal("http://127.0.0.1:5999", gelesen["Urls"]);
            var ohneDatei = new ConfigurationBuilder();
            Befehlszeile.Lesen([]).KonfigurationLaden(ohneDatei, "gibt-es-nicht.json");
            Assert.Throws<FileNotFoundException>(() => ohneDatei.Build());
            Assert.Null(Befehlszeile.Lesen([]).KonfigurationLaden(new ConfigurationBuilder(), null));
        }
        finally
        {
            File.Delete(datei);
        }
    }
}

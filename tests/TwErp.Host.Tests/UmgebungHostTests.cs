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
using TwErp.Testhilfen;

namespace TwErp.Host.Tests;

/// <summary>Umgebung Prod/Dev ohne Datenbank: /api/system, /health, Cookie- und Data-Protection-Namen, Befehlszeile.</summary>
public sealed class UmgebungHostTests
{
    private static WebApplicationFactory<Program> Host(string? kennung) => new OhneDatenbankFactory().WithWebHostBuilder(b =>
        b.ConfigureAppConfiguration((_, k) => k.AddInMemoryCollection(new Dictionary<string, string?> { ["Umgebung:Kennung"] = kennung })));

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

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using TwErp.Ressourcen;
using TwErp.Kalkulation;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Data.Betrieb;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Strikte Trennung Prod/Dev (docs/konzepte/installation-betrieb.md 2, Abnahme 3): Umgebungsmarke kern.installation,
/// Einrichtung per <c>migrieren --marke-setzen</c>, Start nur mit passender Marke, /health mit Datenbank.
/// </summary>
public sealed class UmgebungsmarkeDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    /// <summary>Dienste wie <c>TwErp.Host migrieren</c> (ohne Webhost) auf einem eigenen Präfix unterhalb des Fixture-Präfixes.</summary>
    private ServiceProvider Dienste(string praefix, string? kennung)
    {
        var konfiguration = db.Konfiguration();
        konfiguration["Datenbank:SchemaPraefix"] = praefix;
        konfiguration["Umgebung:Kennung"] = kennung;
        var k = new ConfigurationBuilder().AddInMemoryCollection(konfiguration).Build();
        var dienste = new ServiceCollection();
        dienste.AddSingleton<IConfiguration>(k);
        dienste.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = Environments.Production });
        dienste.AddLogging();
        var katalog = new ModuleCatalog([new KalkulationModule(), new RessourcenModule()]);
        dienste.AddSingleton(katalog);
        dienste.AddKernDatenbank();
        dienste.AddBenutzerverwaltung();
        foreach (var modul in katalog.Modules)
        {
            modul.RegisterServices(dienste, k);
        }
        return dienste.BuildServiceProvider();
    }

    private static string Meldung(Exception e)
    {
        for (var x = e; x is not null; x = x.InnerException)
        {
            if (x is UmgebungsmarkeException)
            {
                return x.Message;
            }
        }
        return e.ToString();
    }

    private void StartVerweigert(string praefix, string? kennung, string erwartet)
    {
        using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = praefix, ["Umgebung:Kennung"] = kennung });
        var fehler = Assert.ThrowsAny<Exception>(() => host.CreateClient().Dispose());
        Assert.Contains(erwartet, Meldung(fehler), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Einrichtung_setzt_Marke_einmal_und_nur_die_passende_Umgebung_startet()
    {
        var praefix = db.Praefix + "e_";
        await using (var dev = Dienste(praefix, "dev"))
        {
            var erste = await dev.MigrierenAsync(markeSetzen: true);
            var zweite = await dev.MigrierenAsync(markeSetzen: true);

            Assert.True(erste.Angewendet > 0);
            Assert.True(erste.MarkeGesetzt);
            Assert.Equal(new Migrationsergebnis(0, false), zweite);
            Assert.Equal("dev", (await Installation.MarkeLesenAsync(dev.GetRequiredService<DatenbankOptionen>())).Umgebung);
        }
        await using (var prod = Dienste(praefix, "prod"))
        {
            var fehler = await Assert.ThrowsAsync<UmgebungsmarkeException>(() => prod.MigrierenAsync(markeSetzen: true));
            Assert.Contains("'prod'", fehler.Message, StringComparison.Ordinal);
            Assert.Contains("'dev'", fehler.Message, StringComparison.Ordinal);
        }

        // Dev-Host auf der Dev-Datenbank startet; Prod-Host und Entwicklung (ohne Kennung) nicht.
        using (var dev = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = praefix, ["Umgebung:Kennung"] = "dev" }))
        {
            using var client = dev.CreateClient();
            using var antwort = await client.GetAsync(new Uri("/health", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        }
        StartVerweigert(praefix, "prod", "Start verweigert: Der Host ist für die Umgebung 'prod' konfiguriert, die Datenbank gehört zur Umgebung 'dev'");
        StartVerweigert(praefix, null, "keine Umgebung:Kennung");
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{praefix}kern\".installation"));
        // Dev bekommt den Demomandanten 900 samt Demodaten.
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{praefix}kern\".mandant where nummer = '900' and ist_demo"));
    }

    [DatenbankFact]
    public async Task Prod_legt_nie_Demodaten_an_auch_wenn_konfiguriert()
    {
        var praefix = db.Praefix + "p_";
        await using (var prod = Dienste(praefix, "prod"))
        {
            Assert.False(prod.GetRequiredService<DatenbankOptionen>().DemoBeimStart);
            await prod.MigrierenAsync(markeSetzen: true);
        }

        using (var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = praefix, ["Umgebung:Kennung"] = "prod", ["Datenbank:DemoBeimStart"] = "true" }))
        {
            using var client = host.CreateClient();
            using var system = await client.GetAsync(new Uri("/api/system", UriKind.Relative));
            using var json = JsonDocument.Parse(await system.Content.ReadAsStringAsync());
            // Ersteinrichtung: erster eigener Mandant und erster Systemverwalter, kein Demomandant.
            Assert.True(json.RootElement.GetProperty("einrichtungNoetig").GetBoolean());
            Assert.True(json.RootElement.GetProperty("ersterMandantNoetig").GetBoolean());
        }
        Assert.Equal(0, await db.ZaehleAsync($"select count(*) from \"{praefix}kern\".mandant"));
        Assert.Equal(0, await db.ZaehleAsync($"select count(*) from \"{praefix}benutzer\".benutzer"));
    }

    /// <summary>Echt ist ein Beleg nur in der eingerichteten Prod-Installation und dort nicht im Demomandanten.</summary>
    [DatenbankFact]
    public async Task Nur_Prod_ohne_Demomandant_druckt_echte_Belege()
    {
        foreach (var kennung in new[] { "prod", "dev" })
        {
            var praefix = db.Praefix + (kennung == "prod" ? "bp_" : "bd_");
            await using (var dienste = Dienste(praefix, kennung))
            {
                await dienste.MigrierenAsync(markeSetzen: true);
            }
            await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = praefix, ["Umgebung:Kennung"] = kennung });
            host.CreateClient().Dispose();
            await db.AusfuehrenAsync($"insert into \"{praefix}kern\".mandant (nummer, name, ist_demo, gesperrt) values ('100', 'Betrieb', false, false), ('950', 'Vorführung', true, false)");
            foreach (var mandant in new[] { "100", "950" })
            {
                using var client = host.Als(Systemrollen.Administrator, mandant);
                foreach (var art in Enum.GetNames<TwErp.Druck.Contracts.Belegart>())
                {
                    using var antwort = await client.GetAsync(new Uri($"/api/druck/muster?belegart={art}", UriKind.Relative));
                    Assert.True(antwort.IsSuccessStatusCode, $"{kennung} {mandant} {art}: {antwort.StatusCode}");
                    var echt = kennung == "prod" && mandant == "100";
                    Assert.Equal((echt ? "" : "DEMOBELEG_") + $"{art}_MUSTER-1_Muster.pdf", antwort.Content.Headers.ContentDisposition!.FileName!.Trim('"'));
                }
            }
        }
    }

    [DatenbankFact]
    public async Task Benutzte_Datenbank_ohne_Marke_wird_weder_eingerichtet_noch_gestartet()
    {
        await using var dev = Dienste(db.Praefix, "dev");

        var fehler = await Assert.ThrowsAsync<UmgebungsmarkeException>(() => dev.MigrierenAsync(markeSetzen: true));

        Assert.Contains("Einrichtung verweigert", fehler.Message, StringComparison.Ordinal);
        StartVerweigert(db.Praefix, "dev", "keine Umgebungsmarke");
        await Assert.ThrowsAsync<UmgebungsmarkeException>(() => dev.MigrierenAsync(markeSetzen: false));
    }

    [DatenbankFact]
    public async Task Health_prueft_Datenbank_und_Migrationen()
    {
        using var client = db.Anonym();

        using var antwort = await client.GetAsync(new Uri("/health", UriKind.Relative));
        using var json = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        Assert.Equal("ok", json.RootElement.GetProperty("datenbank").GetString());
        Assert.Equal(0, json.RootElement.GetProperty("ausstehendeMigrationen").GetInt32());

        // Fehlt eine Migration in der Historie, meldet /health 503.
        await db.AusfuehrenAsync("""delete from "{p}kern".__ef_migrations_history where "MigrationId" like '%_Installation'""");
        try
        {
            using var offen = await client.GetAsync(new Uri("/health", UriKind.Relative));
            using var offenJson = JsonDocument.Parse(await offen.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.ServiceUnavailable, offen.StatusCode);
            Assert.Equal(1, offenJson.RootElement.GetProperty("ausstehendeMigrationen").GetInt32());
        }
        finally
        {
            await db.AusfuehrenAsync("""insert into "{p}kern".__ef_migrations_history ("MigrationId", "ProductVersion") values ('20261221103319_Installation', '10.0.16')""");
        }
    }
}

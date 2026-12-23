using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace TwErp.Datenbank.Tests;

/// <summary>Migrationen „Fremdleistungen“ und „Baugruppen“ auf eigenen Schemas: Der Weg zurück löscht Daten des Demomandanten.</summary>
public sealed class FremdleistungMigrationDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string K = "/api/kalkulation";
    private const string VorFremdleistungen = "20261223004312_Anfragemappe";

    private static readonly int[] Staffel = [400];

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return JsonNode.Parse(text)!;
    }

    /// <summary>Stand v2026.12.19 mit Fremdarbeitsgang, dann vorwärts: gleicher Preis, der Lieferant bleibt Freitext, die neuen Tabellen sind leer.</summary>
    [DatenbankFact]
    public async Task Migration_vom_Stand_v2026_12_19_aendert_keine_Kalkulation()
    {
        await db.MandantAnlegenAsync("782");
        using var c = db.Client("782");
        var k = await Lies(await c.PostAsJsonAsync(new Uri(K, UriKind.Relative), new
        {
            bezeichnung = "Teil",
            losgroesse = 100,
            materialeinzelkostenJeStueck = 0m,
            fertiggewichtKg = 0.5m,
            arbeitsgaenge = new[] { new { nummer = "0010", bezeichnung = "Verzinken", ruestzeitMin = 0, stueckzeitMin = 0, maschinensatzEuro = 0, fremd = new { basis = "JeKg", preisEuro = 0.95m, mindestpreisEuro = 85, transportEuro = 25, lieferzeitAt = 5, lieferant = "Freitext Zink" } } },
            einmalkosten = Array.Empty<object>(),
            saetze = Array.Empty<object>(),
            teil = new { ohneArtikel = true },
            staffelmengen = Staffel,
        }), HttpStatusCode.Created);
        var typ = typeof(Kalkulation.KalkulationModule).Assembly.GetType("TwErp.Kalkulation.Persistenz.KalkulationDbContext", throwOnError: true)!;
        await using (var scope = db.Factory.Services.CreateAsyncScope())
        {
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync(VorFremdleistungen);
            Assert.Equal(0, await db.ZaehleAsync("select count(*) from information_schema.tables where table_schema = '{p}kalkulation' and table_name like 'fremdleistung%'"));
            await wanderer.MigrateAsync();
        }
        var danach = await Lies(await c.GetAsync(new Uri($"{K}/{k["id"]}", UriKind.Relative)), HttpStatusCode.OK);
        foreach (var teil in new[] { "auftrag", "ergebnis", "schnappschuss" })
        {
            Assert.True(JsonNode.DeepEquals(k[teil], danach[teil]), $"{teil}: {k[teil]} → {danach[teil]}");
        }
        // 50 kg: Mindestpreis 85 + 25 = 110 €; 200 kg × 0,95 + 25 = 215 €.
        Assert.Equal([110m, 215m], danach["schnappschuss"]!["staffel"]!.AsArray().Select(s => s!["fremdkosten"]!.GetValue<decimal>()));
        Assert.Equal("Freitext Zink", danach["auftrag"]!["arbeitsgaenge"]![0]!["fremd"]!["lieferant"]!.ToString());
        Assert.Empty((await Lies(await c.GetAsync(new Uri(K + "/fremdleistungen", UriKind.Relative)), HttpStatusCode.OK)).AsArray());
    }

    /// <summary>Stand v2026.12.20, dann „Baugruppen“: gleiche Eingaben, gleiches Ergebnis, keine Unterteile; danach nimmt eine neue Baugruppe das alte Teil auf.</summary>
    [DatenbankFact]
    public async Task Migration_Baugruppen_vom_Stand_v2026_12_20_aendert_keine_Kalkulation()
    {
        await db.MandantAnlegenAsync("783");
        using var c = db.Client("783");
        object Auftrag(string name, object[]? unterteile = null) => new
        {
            bezeichnung = name,
            losgroesse = 100,
            materialeinzelkostenJeStueck = 1.5m,
            arbeitsgaenge = new[] { new { nummer = "0010", bezeichnung = "Lasern", ruestzeitMin = 12m, stueckzeitMin = 1.5m, maschinensatzEuro = 60m, lohnsatzEuro = 40m } },
            einmalkosten = Array.Empty<object>(),
            saetze = Array.Empty<object>(),
            teil = new { ohneArtikel = true },
            staffelmengen = Staffel,
            unterteile,
        };
        var k = await Lies(await c.PostAsJsonAsync(new Uri(K, UriKind.Relative), Auftrag("Rippe")), HttpStatusCode.Created);
        var typ = typeof(Kalkulation.KalkulationModule).Assembly.GetType("TwErp.Kalkulation.Persistenz.KalkulationDbContext", throwOnError: true)!;
        await using (var scope = db.Factory.Services.CreateAsyncScope())
        {
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync("20261223045411_Partnerzuordnung");
            Assert.Equal(0, await db.ZaehleAsync("select count(*) from information_schema.tables where table_schema = '{p}kalkulation' and table_name = 'unterteil'"));
            await wanderer.MigrateAsync();
        }
        var danach = await Lies(await c.GetAsync(new Uri($"{K}/{k["id"]}", UriKind.Relative)), HttpStatusCode.OK);
        foreach (var teil in new[] { "auftrag", "ergebnis", "schnappschuss" })
        {
            Assert.True(JsonNode.DeepEquals(k[teil], danach[teil]), $"{teil}: {k[teil]} → {danach[teil]}");
        }
        Assert.Empty(danach["auftrag"]!["unterteile"]!.AsArray());
        var bg = await Lies(await c.PostAsJsonAsync(new Uri(K, UriKind.Relative), Auftrag("Halter", [new { nummer = k["nummer"]!.GetValue<int>(), versionsnummer = 1, menge = 4 }])), HttpStatusCode.Created);
        // 100 Halter brauchen 400 Rippen; deren Herstellkosten stehen bei der alten Kalkulation in der Staffel.
        Assert.Equal(k["schnappschuss"]!["staffel"]![1]!["herstellkosten"]!.GetValue<decimal>(), bg["ergebnis"]!["unterteile"]![0]!["herstellkosten"]!.GetValue<decimal>());
    }
}

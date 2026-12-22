using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Paket R1: Arbeitsvorbereitung legt Kalkulationen an und ändert sie samt Detail, sieht Kosten und Preise, ändert aber
/// Zuschläge, Gewinn und Schema nicht (403, nichts gesichert) und löscht nicht. Nur-Leser öffnen das Detail lesend.
/// </summary>
public sealed class ZuschlagsrechtDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string K = "/api/kalkulation";
    private const string Recht = "kalkulation.zuschlaege.aendern";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Json(HttpResponseMessage antwort) =>
        JsonNode.Parse(await antwort.Content.ReadAsStringAsync()) ?? throw new InvalidOperationException("leere Antwort");

    private static Kalkulationsauftrag Auftrag(string bezeichnung, params Satzwert[] saetze) => Beispielkalkulation.Konsole() with
    {
        Bezeichnung = bezeichnung,
        Losgroesse = 200,
        MaterialHinweis = "C45 Ø 40, 1,2 kg × 1,35 €/kg",
        Arbeitsgaenge = [new Arbeitsgang("0010", "Drehen", 40m, 2m, 0m, Arbeitsplatz: "2101")],
        Saetze = saetze,
    };

    private static async Task<JsonNode> AnlegenAsync(HttpClient client, Kalkulationsauftrag auftrag)
    {
        using var antwort = await client.PostAsJsonAsync(U(K), auftrag);
        var json = await Json(antwort);
        Assert.True(antwort.StatusCode == HttpStatusCode.Created, json.ToJsonString());
        return json;
    }

    private static async Task<HttpResponseMessage> AendernAsync(HttpClient client, JsonNode k, Action<JsonNode> aendern)
    {
        var auftrag = k["auftrag"]!.DeepClone();
        aendern(auftrag);
        return await client.PutAsJsonAsync(U($"{K}/{k["id"]!.GetValue<Guid>()}"), new { version = k["version"]!.GetValue<int>(), auftrag });
    }

    private static async Task VerbotenAsync(HttpResponseMessage antwort, string text)
    {
        var problem = await Json(antwort);
        Assert.True(antwort.StatusCode == HttpStatusCode.Forbidden, problem.ToJsonString());
        Assert.Equal(Recht, problem["berechtigung"]!.GetValue<string>());
        Assert.Contains(text, problem["detail"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("Nicht gesichert", problem["detail"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task AV_legt_an_aendert_und_uebernimmt_Detail_mit_Sicht_auf_Kosten()
    {
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var k = await AnlegenAsync(av, Auftrag("AV Drehteil"));
        Assert.Equal((50m, 38m), (k["auftrag"]!["arbeitsgaenge"]![0]!["maschinensatzEuro"]!.GetValue<decimal>(), k["auftrag"]!["arbeitsgaenge"]![0]!["lohnsatzEuro"]!.GetValue<decimal>()));
        Assert.NotNull(k["ergebnis"]!["schema"]);
        Assert.NotNull(k["ergebnis"]!["selbstkosten"]);
        Assert.NotNull(k["auftrag"]!["materialHinweis"]);

        using var zeiten = await AendernAsync(av, k, a => a["arbeitsgaenge"]![0]!["stueckzeitMin"] = 3m);
        Assert.Equal(HttpStatusCode.OK, zeiten.StatusCode);
        var id = k["id"]!.GetValue<Guid>();
        var detail = new JsonObject
        {
            ["kopf"] = new JsonObject { ["werkstoffgruppe"] = "P2", ["schneidstoff"] = "HM", ["ausgangsdurchmesserMm"] = 40m },
            ["aufspannungen"] = new JsonArray(new JsonObject
            {
                ["bezeichnung"] = "Futter",
                ["werkstueckwechselS"] = 20m,
                ["elemente"] = new JsonArray(new JsonObject { ["typ"] = "laengsdrehen", ["werte"] = new JsonObject { ["dBis"] = 30m, ["laenge"] = 60m } }),
            }),
        };
        using var uebernommen = await av.PutAsJsonAsync(U($"{K}/{id}/arbeitsgaenge/0010/detail"), new { version = 2, detail, uebernehmen = true });
        Assert.True(uebernommen.StatusCode == HttpStatusCode.OK, await uebernommen.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Forbidden, (await av.DeleteAsync(U($"{K}/{id}"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await av.GetAsync(U($"{K}/schemata"))).StatusCode);

        // Nur lesen und Vertrieb: Detail lesend, ohne Kosten und ohne Freitext zum Material.
        foreach (var rolle in new[] { Systemrollen.NurLesen, Systemrollen.Vertrieb })
        {
            using var leser = db.Factory.Als(rolle);
            using var gelesen = await leser.GetAsync(U($"{K}/{id}/arbeitsgaenge/0010/detail"));
            Assert.Equal(HttpStatusCode.OK, gelesen.StatusCode);
            Assert.True((await Json(gelesen))["ergebnis"]!["teMin"]!.GetValue<decimal>() > 0m);
            Assert.Null((await Json(await leser.GetAsync(U($"{K}/{id}"))))["auftrag"]!["materialHinweis"]);
            Assert.Equal(HttpStatusCode.Forbidden, (await leser.PutAsJsonAsync(U($"{K}/{id}/arbeitsgaenge/0010/detail"), new { version = 3, detail })).StatusCode);
        }
    }

    [DatenbankFact]
    public async Task Zuschlaege_und_Schema_nur_mit_Recht_nichts_wird_still_verworfen()
    {
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        await VerbotenAsync(await av.PostAsJsonAsync(U(K), Auftrag("AV mit Gewinn", new Satzwert("120", 20m))), "Satz in Zeile 120 geändert");

        // Vom Kalkulator übersteuert: die AV ändert Zeiten, der Satz bleibt; jede Änderung am Satz ergibt 403.
        var k = await AnlegenAsync(kalkulator, Auftrag("Gewinn 9", new Satzwert("120", 9m)));
        using var zeiten = await AendernAsync(av, k, a => a["arbeitsgaenge"]![0]!["ruestzeitMin"] = 55m);
        Assert.Equal(HttpStatusCode.OK, zeiten.StatusCode);
        k = await Json(zeiten);
        Assert.Equal(9m, k["auftrag"]!["saetze"]![0]!["wert"]!.GetValue<decimal>());
        await VerbotenAsync(await AendernAsync(av, k, a => a["saetze"]![0]!["wert"] = 9.5m), "Satz in Zeile 120 geändert");
        await VerbotenAsync(await AendernAsync(av, k, a => a["saetze"] = new JsonArray()), "Satz in Zeile 120 geändert");
        await VerbotenAsync(await AendernAsync(av, k, a => a["schema"] = new JsonObject { ["kennung"] = "FGK-PROVISION", ["version"] = 1 }), "Kalkulationsschema STANDARD 1 durch FGK-PROVISION 1 ersetzt");
        var stand = await Json(await av.GetAsync(U($"{K}/{k["id"]!.GetValue<Guid>()}")));
        Assert.Equal(k["version"]!.GetValue<int>(), stand["version"]!.GetValue<int>());
        Assert.Equal(k["ergebnis"]!["preisJePreiseinheit"]!.GetValue<decimal>(), stand["ergebnis"]!["preisJePreiseinheit"]!.GetValue<decimal>());

        using var darf = await AendernAsync(kalkulator, k, a => a["saetze"]![0]!["wert"] = 9.5m);
        Assert.Equal(HttpStatusCode.OK, darf.StatusCode);
        // Neu mit einem aktiven Schema und dessen Sätzen ist erlaubt.
        await AnlegenAsync(av, Auftrag("AV FGK") with { Schema = new Schemabezug("FGK-PROVISION", 1) });
    }
}

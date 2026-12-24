using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Ohne <c>kalkulation.details.sehen</c> nennt keine Antwort ungerundete Preise, und Preise gibt es nur zu gesicherten Kalkulationen.</summary>
public sealed class RueckschlussDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string K = "/api/kalkulation";

    private static readonly string[] Betragsnamen = ["preis", "kosten", "betrag", "euro", "exakt", "rundung"];

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Json(HttpResponseMessage antwort) => JsonNode.Parse(await antwort.Content.ReadAsStringAsync())!;

    /// <summary>Beträge in € mit mehr als zwei Nachkommastellen, mit ihrem Weg im JSON.</summary>
    private static IEnumerable<string> Ungerundet(JsonNode? knoten, string weg = "") => knoten switch
    {
        JsonObject o => o.SelectMany(p => Ungerundet(p.Value, $"{weg}.{p.Key}")),
        JsonArray a => a.SelectMany((x, i) => Ungerundet(x, $"{weg}[{i}]")),
        JsonValue v when v.TryGetValue<decimal>(out var d) && decimal.Round(d, 2) != d && weg[(weg.LastIndexOf('.') + 1)..] is var name
            && Betragsnamen.Any(t => name.Contains(t, StringComparison.OrdinalIgnoreCase)) => [$"{weg} = {d.ToString(CultureInfo.InvariantCulture)}"],
        _ => [],
    };

    [DatenbankFact]
    public async Task Ohne_Sicht_auf_Kosten_ist_jeder_Betrag_gerundet()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        var ids = (await kalkulator.GetFromJsonAsync<JsonNode>(U(K)))!.Zeilen().Select(z => z!["id"]!.GetValue<Guid>()).ToList();
        var anfragen = (await kalkulator.GetFromJsonAsync<JsonNode>(U($"{K}/anfragen")))!.Zeilen().Select(z => z!["nummer"]!.GetValue<int>()).ToList();
        List<string> pfade = [K, $"{K}/beispiel", $"{K}/beispiel/staffel", $"{K}/unterteile", $"{K}/anfragen", .. ids.Select(i => $"{K}/{i}"), .. ids.Select(i => $"{K}/{i}/aenderungen"),
            .. anfragen.Select(n => $"{K}/anfragen/{n}"), .. anfragen.Select(n => $"{K}/anfragen/{n}/staffel")];
        // Gegenprobe: Mit dem Recht stehen ungerundete Werte da, der Test sucht also nach dem Richtigen.
        Assert.NotEmpty(Ungerundet(await kalkulator.GetFromJsonAsync<JsonNode>(U($"{K}/{ids[0]}"))));
        foreach (var rolle in new[] { Systemrollen.Vertrieb, Systemrollen.NurLesen })
        {
            using var client = db.Factory.Als(rolle);
            foreach (var pfad in pfade)
            {
                using var antwort = await client.GetAsync(U(pfad));
                Assert.True(antwort.StatusCode == HttpStatusCode.OK, $"{rolle} {pfad}: {antwort.StatusCode}");
                var funde = Ungerundet(await Json(antwort)).ToList();
                Assert.True(funde.Count == 0, $"{rolle} {pfad}: {string.Join(", ", funde.Take(5))}");
            }
        }
    }

    [DatenbankFact]
    public async Task Vertrieb_bekommt_andere_Mengen_nur_zur_gesicherten_Kalkulation_und_nur_in_ihrem_Bereich()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        var auftrag = (await kalkulator.GetFromJsonAsync<JsonNode>(U($"{K}/beispiel/auftrag")))!;
        auftrag["staffelmengen"] = new JsonArray(20, 100);
        var id = (await Json(await kalkulator.PostAsJsonAsync(U(K), auftrag)))["id"]!.GetValue<Guid>();
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);

        // Freie Kosten und freies Schema: nicht ohne das Recht.
        foreach (var pfad in new[] { "/berechnen", "/staffel?losgroessen=10" })
        {
            using var frei = await vertrieb.PostAsJsonAsync(U(K + pfad), auftrag);
            Assert.Equal(HttpStatusCode.Forbidden, frei.StatusCode);
        }
        using var lesen = db.Factory.Als(Systemrollen.NurLesen);
        using (var probe = await lesen.PostAsJsonAsync(U($"{K}/schemata/probe"), new { kalkulationId = id, zeilen = Array.Empty<object>() }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, probe.StatusCode);
        }

        // Gesichert sind 20, 50, 100: von einem Zehntel der kleinsten bis zum Zehnfachen der größten Menge, gleicher Preis wie beim Kalkulator.
        var erlaubt = (JsonArray)await Json(await vertrieb.GetAsync(U($"{K}/{id}/staffel?losgroessen=2&losgroessen=75&losgroessen=1000")));
        var voll = (JsonArray)await Json(await kalkulator.GetAsync(U($"{K}/{id}/staffel?losgroessen=2&losgroessen=75&losgroessen=1000")));
        Assert.Equal(voll.Select(s => s!["preisJePreiseinheit"]!.GetValue<decimal>()), erlaubt.Select(s => s!["preisJePreiseinheit"]!.GetValue<decimal>()));
        Assert.All(erlaubt, s => Assert.False(s!.AsObject().ContainsKey("verkaufspreisExakt") || s.AsObject().ContainsKey("herstellkosten")));
        foreach (var menge in new[] { 1, 1001 })
        {
            using var zuWeit = await vertrieb.GetAsync(U($"{K}/{id}/staffel?losgroessen={menge}"));
            Assert.Equal(HttpStatusCode.BadRequest, zuWeit.StatusCode);
            Assert.Contains("zwischen 2 und 1.000 Stück", (await Json(zuWeit))["detail"]!.GetValue<string>(), StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.OK, (await kalkulator.GetAsync(U($"{K}/{id}/staffel?losgroessen={menge}"))).StatusCode);
        }
        using var zuViele = await vertrieb.GetAsync(U($"{K}/{id}/staffel?{string.Join('&', Enumerable.Range(50, 11).Select(n => $"losgroessen={n}"))}"));
        Assert.Equal(HttpStatusCode.BadRequest, zuViele.StatusCode);
    }
}

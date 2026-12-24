using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using TwErp.Kalkulation;
using TwErp.Material;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Verschnittplan (KA31), Zuschnittvorgaben (OMB2) und die Sägegrenzen am Arbeitsplatz (CR02) gegen PostgreSQL.</summary>
public sealed class VerschnittDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Vorgaben = "/api/material/zuschnittvorgaben";
    private const string V = "/api/kalkulation/verschnitt";
    private const string Arbeitsplaetze = "/api/ressourcen/arbeitsplaetze";

    private static readonly string[] NurRechnen = [KalkulationBerechtigungen.VerschnittRechnen];
    private static readonly string[] NurArtikel = [MaterialBerechtigungen.ArtikelSehen];

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Lies(Task<HttpResponseMessage> anfrage, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        using var antwort = await anfrage;
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.StatusCode}: {text}");
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static JsonObject Bedarf(string? werkstoff, decimal dicke, decimal l, decimal b, int menge) => new()
    {
        ["nutzung"] = "Zuschnitt",
        ["werkstoff"] = werkstoff,
        ["dickeMm"] = dicke,
        ["zeilen"] = new JsonArray(new JsonObject { ["laengeMm"] = l, ["breiteMm"] = b, ["menge"] = menge }),
    };

    private static JsonObject Mit(JsonObject o, string feld, JsonNode? wert)
    {
        o[feld] = wert;
        return o;
    }

    [DatenbankFact]
    public async Task Vorgaben_gelten_je_Mandant_mit_Version_und_Protokoll()
    {
        await db.MandantAnlegenAsync("903");
        await db.MandantAnlegenAsync("904");
        using var client = db.Client("903");
        using var anderer = db.Client("904");
        var stand = await Lies(client.GetAsync(U(Vorgaben)));
        Assert.True(stand["auslieferung"]!.GetValue<bool>());
        Assert.Equal((5m, 100m, 7m, 150m, 500m, 2m), (Wert(stand, "fugeMm"), Wert(stand, "fugeGrenzdickeMm"), Wert(stand, "fugeDickMm"), Wert(stand, "restKurzMm"), Wert(stand, "restLangMm"), Wert(stand, "hobelzugabeMm")));

        var neu = stand["vorgaben"]!.DeepClone().AsObject();
        neu["festeFugeMm"] = 7;
        neu["aufmassMm"] = 5;
        neu["version"] = 0;
        var gesichert = await Lies(client.PutAsJsonAsync(U(Vorgaben), neu));
        Assert.Equal((false, 1, 7m), (gesichert["auslieferung"]!.GetValue<bool>(), gesichert["version"]!.GetValue<int>(), Wert(gesichert, "festeFugeMm")));
        Assert.Equal(1, (await Lies(client.PutAsJsonAsync(U(Vorgaben), neu), HttpStatusCode.Conflict))["aktuelleVersion"]!.GetValue<int>());
        Assert.NotEmpty((await Lies(client.GetAsync(U($"{Vorgaben}/aenderungen")))).AsArray());
        Assert.True((await Lies(anderer.GetAsync(U(Vorgaben))))["auslieferung"]!.GetValue<bool>());
        Assert.Empty((await Lies(anderer.GetAsync(U($"{Vorgaben}/aenderungen")))).AsArray());

        var falsch = neu.DeepClone().AsObject();
        falsch["version"] = 1;
        falsch["fugeMm"] = null;
        falsch["restLangMm"] = 100;
        var fehler = (await Lies(client.PutAsJsonAsync(U(Vorgaben), falsch), HttpStatusCode.BadRequest))["errors"]!.AsObject();
        Assert.Equal(["fugeMm", "restLangMm"], fehler.Select(f => f.Key).Order());

        // Der Verschnittplan rechnet sofort mit der festen Fuge: 36 statt 50 Stück.
        var formate = new JsonArray(new JsonObject { ["laengeMm"] = 2050, ["breiteMm"] = 1020 });
        var plan = await Lies(client.PostAsJsonAsync(U($"{V}/berechnen"), Mit(Bedarf(null, 20, 200, 200, 30), "formate", formate.DeepClone())));
        Assert.Equal(("FesteFuge", 36), (plan["fugenherkunft"]!.ToString(), plan["wege"]![0]!["ergebnis"]!["jePlatte"]!["hoechstens"]!.GetValue<int>()));
        plan = await Lies(anderer.PostAsJsonAsync(U($"{V}/berechnen"), Mit(Bedarf(null, 20, 200, 200, 30), "formate", formate)));
        Assert.Equal(("Staffel", 50), (plan["fugenherkunft"]!.ToString(), plan["wege"]![0]!["ergebnis"]!["jePlatte"]!["hoechstens"]!.GetValue<int>()));
    }

    private static decimal? Wert(JsonNode stand, string feld) => stand["vorgaben"]![feld]?.GetValue<decimal>();

    [DatenbankFact]
    public async Task Lagerformate_des_Werkstoffs_werden_verglichen_und_die_Saege_begrenzt()
    {
        using var client = db.Client();
        var stamm = await Lies(client.GetAsync(U($"{V}/stamm")));
        var werkstoffe = stamm["werkstoffe"]!.AsArray().Select(w => w!["nummer"]!.ToString()).ToList();
        Assert.NotEmpty(werkstoffe);
        Assert.DoesNotContain("1.0503", werkstoffe);

        JsonNode? platte = null;
        foreach (var w in werkstoffe)
        {
            platte = (await Lies(client.GetAsync(U($"{V}/platten?werkstoff={Uri.EscapeDataString(w)}")))).AsArray().FirstOrDefault(p => p!["dickeMm"]!.GetValue<decimal>() == 20m && p["laengeMm"]!.GetValue<decimal>() == 3050m);
            if (platte is not null)
            {
                platte["werkstoff"] = w;
                break;
            }
        }
        Assert.NotNull(platte);
        var werkstoff = platte["werkstoff"]!.ToString();
        var plan = await Lies(client.PostAsJsonAsync(U($"{V}/berechnen"), Bedarf(werkstoff, 20, 505, 305, 22)));
        var weg = plan["wege"]!.AsArray().Single(w => w!["laengeMm"]!.GetValue<decimal>() == 3050m && w["breiteMm"]!.GetValue<decimal>() == 1250m)!;
        Assert.Equal((20m, 1, 22), (plan["plattendickeMm"]!.GetValue<decimal>(), weg["ergebnis"]!["platten"]!.GetValue<int>(), weg["ergebnis"]!["jePlatte"]!["hoechstens"]!.GetValue<int>()));
        Assert.True(weg["plattenmasseKg"]!.GetValue<decimal>() > 50m);

        // Säge mit 1.000 mm Schnittlänge: aus dieser Platte geht nichts mehr, mit Grund.
        var vorlage = (await Lies(client.GetAsync(U(Arbeitsplaetze)))).AsArray()[0]!;
        var saege = vorlage.DeepClone().AsObject();
        saege["nummer"] = "VS01";
        saege["bezeichnung"] = "Plattensäge";
        saege["technologien"] = new JsonArray("saegen");
        saege["saegeSchnittlaengeMm"] = 1000;
        saege["saegeSchnitthoeheMm"] = 0;
        var fehler = await Lies(client.PostAsJsonAsync(U(Arbeitsplaetze), saege), HttpStatusCode.BadRequest);
        Assert.Contains("saegeSchnitthoeheMm", fehler["errors"]!.AsObject().Select(f => f.Key));
        saege["saegeSchnitthoeheMm"] = 80;
        var angelegt = await Lies(client.PostAsJsonAsync(U(Arbeitsplaetze), saege), HttpStatusCode.Created);
        Assert.Equal((1000, 80), (angelegt["saegeSchnittlaengeMm"]!.GetValue<int>(), angelegt["saegeSchnitthoeheMm"]!.GetValue<int>()));
        var eigene = (await Lies(client.GetAsync(U($"{V}/stamm"))))["saegen"]!.AsArray().Single(s => s!["nummer"]!.ToString() == "VS01")!;
        Assert.True(eigene["gepflegt"]!.GetValue<bool>());

        plan = await Lies(client.PostAsJsonAsync(U($"{V}/berechnen"), Mit(Bedarf(werkstoff, 20, 505, 305, 22), "saege", "VS01")));
        Assert.All(plan["wege"]!.AsArray(), w => Assert.NotNull(w!["ergebnis"]!["hindernis"]));
        await Lies(client.PostAsJsonAsync(U($"{V}/berechnen"), Mit(Bedarf(werkstoff, 20, 505, 305, 22), "saege", "GIBTSNICHT")), HttpStatusCode.BadRequest);
        await Lies(client.PostAsJsonAsync(U($"{V}/berechnen"), Bedarf("GIBTSNICHT", 20, 505, 305, 22)), HttpStatusCode.BadRequest);
    }

    [DatenbankFact]
    public async Task Rechte_gelten_am_Server()
    {
        using var rechner = db.Factory.MitBerechtigungen(NurRechnen);
        using var fremd = db.Factory.MitBerechtigungen(NurArtikel);

        await Lies(rechner.GetAsync(U($"{V}/stamm")));
        await Lies(rechner.GetAsync(U(Vorgaben)), HttpStatusCode.Forbidden);
        await Lies(fremd.GetAsync(U($"{V}/stamm")), HttpStatusCode.Forbidden);
        await Lies(fremd.GetAsync(U($"{V}/platten?werkstoff=x")), HttpStatusCode.Forbidden);
        await Lies(fremd.PostAsJsonAsync(U($"{V}/berechnen"), Bedarf(null, 20, 1, 1, 1)), HttpStatusCode.Forbidden);
        await Lies(fremd.PutAsJsonAsync(U(Vorgaben), new JsonObject()), HttpStatusCode.Forbidden);
        using var anonym = db.Anonym();
        await Lies(anonym.GetAsync(U($"{V}/stamm")), HttpStatusCode.Unauthorized);
    }
}

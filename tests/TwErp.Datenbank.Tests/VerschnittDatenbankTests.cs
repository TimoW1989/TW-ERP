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

    /// <summary>
    /// Fertigteil 495 × 295 × 18 mm, 12 Stück, 5 mm Aufmaß je Seite: Rohmaß 505 × 305 aus der 20-mm-Platte, 0,505 × 0,305 × 20 × 0,93 = 2,864865 kg, × 12 = 34,37838 kg.
    /// Vorher mit 10 % von Hand: 37,816218 kg × 5,00 € = 189,08109 €. Aus 2050 × 1020 mit 2,65 % Abfall: 35,28940707 kg × 5,00 € = 176,44703535 €. Beides zusammen
    /// (12,65 %) wäre der doppelte Zuschlag.
    /// </summary>
    [DatenbankFact]
    public async Task Rohmass_und_Verschnitt_gehen_ohne_doppelten_Zuschlag_in_die_Kalkulation()
    {
        using var client = db.Client();
        var bedarf = Mit(Mit(Mit(Bedarf("PE1000", 18, 495, 295, 12), "nutzung", "Fertigteil"), "aufmassMm", 5), "hobeln", true);
        bedarf["plattendickeMm"] = 20;
        bedarf["formate"] = new JsonArray(new JsonObject { ["laengeMm"] = 2050, ["breiteMm"] = 1020 });
        var plan = await Lies(client.PostAsJsonAsync(U($"{V}/berechnen"), bedarf));
        var roh = plan["zuschnitte"]![0]!;
        var weg = plan["wege"]!.AsArray().Single(w => w!["laengeMm"]!.GetValue<decimal>() == 2050m)!;
        Assert.Equal((505m, 305m, 12, 2.65m), (roh["laengeMm"]!.GetValue<decimal>(), roh["breiteMm"]!.GetValue<decimal>(), roh["stueck"]!.GetValue<int>(), weg["verschnittProzent"]!.GetValue<decimal>()));

        var auftrag = Teil(new JsonObject
        {
            ["bezeichnung"] = "PE 1000",
            ["werkstoff"] = "PE1000",
            ["form"] = "Platte",
            ["mass1"] = 20,
            ["endstaerke"] = 18,
            ["laenge"] = 505,
            ["breite"] = 305,
            ["verschnittProzent"] = 10,
            ["preisEuro"] = 5,
            ["einheit"] = "KG",
        });
        var vorher = await Lies(client.PostAsJsonAsync(U("/api/kalkulation/berechnen"), auftrag));
        Assert.Equal((37.816218m, 189.08109m), Einsatz(vorher));
        var material = auftrag["materialpositionen"]![0]!.AsObject();
        material["verschnittProzent"] = weg["verschnittProzent"]!.DeepClone();
        material["verschnittnachweis"] = "  Verschnittplan 24.12.2026: 12 Zuschnitte aus einer Platte 2.050 × 1.020 mm ";
        material["verschnittmenge"] = 12;
        Assert.Equal((35.28940707m, 176.44703535m), Einsatz(await Lies(client.PostAsJsonAsync(U("/api/kalkulation/berechnen"), auftrag))));

        // Die Herkunft bleibt nach dem Sichern stehen; ohne Nachweis gibt es auch keine Planmenge.
        var k = await Lies(client.PostAsJsonAsync(U("/api/kalkulation"), auftrag), HttpStatusCode.Created);
        k = await Lies(client.GetAsync(U($"/api/kalkulation/{k["id"]}")));
        var gesichert = k["auftrag"]!["materialpositionen"]![0]!;
        Assert.Equal(("Verschnittplan 24.12.2026: 12 Zuschnitte aus einer Platte 2.050 × 1.020 mm", 12, 2.65m), (gesichert["verschnittnachweis"]!.ToString(), gesichert["verschnittmenge"]!.GetValue<int>(), gesichert["verschnittProzent"]!.GetValue<decimal>()));
        var neu = k["auftrag"]!.DeepClone().AsObject();
        neu["materialpositionen"]![0]!["verschnittnachweis"] = " ";
        k = await Lies(client.PutAsJsonAsync(U($"/api/kalkulation/{k["id"]}"), new JsonObject { ["version"] = k["version"]!.DeepClone(), ["auftrag"] = neu }));
        Assert.Equal((null, null), (k["auftrag"]!["materialpositionen"]![0]!["verschnittnachweis"], k["auftrag"]!["materialpositionen"]![0]!["verschnittmenge"]));
    }

    private static (decimal, decimal) Einsatz(JsonNode ergebnis) => (ergebnis["material"]![0]!["einsatzKg"]!.GetValue<decimal>(), ergebnis["material"]![0]!["kostenJeLos"]!.GetValue<decimal>());

    private static JsonObject Teil(JsonObject material) => new()
    {
        ["bezeichnung"] = "Verschnitt-Test",
        ["losgroesse"] = 12,
        ["materialeinzelkostenJeStueck"] = 0,
        ["arbeitsgaenge"] = new JsonArray(new JsonObject { ["nummer"] = "0010", ["bezeichnung"] = "Sägen", ["ruestzeitMin"] = 10, ["stueckzeitMin"] = 2, ["stundensatzEuro"] = 60 }),
        ["einmalkosten"] = new JsonArray(),
        ["saetze"] = new JsonArray(),
        ["teil"] = new JsonObject { ["ohneArtikel"] = true },
        ["materialpositionen"] = new JsonArray(material),
    };

    /// <summary>Paket „Säge und Hobel“: einmal angelegt, beim zweiten Mal unverändert. Die Säge schneidet bis 3.200 mm: 3050 × 1250 geht, 6100 × 2080 auch (zuerst quer, 2.080 mm), 3500 × 3300 in keiner Richtung; 2 mm Hobelzugabe sind bei 1,0 mm Span ein Durchgang je Seite.</summary>
    [DatenbankFact]
    public async Task Beispielsaege_und_Hobel_als_Zusatzpaket_begrenzen_den_Plan()
    {
        using var client = db.Client();
        const string paket = "/api/system/demo/zusatz/saege-hobel";
        var erst = await Lies(client.PostAsync(U(paket), null));
        var dann = await Lies(client.PostAsync(U(paket), null));
        Assert.Equal((3, 0, 0, 3), (erst["angelegt"]!.GetValue<int>(), erst["vorhanden"]!.GetValue<int>(), dann["angelegt"]!.GetValue<int>(), dann["vorhanden"]!.GetValue<int>()));
        var saege = (await Lies(client.GetAsync(U($"{V}/stamm"))))["saegen"]!.AsArray().Single(s => s!["nummer"]!.ToString() == "6101")!;
        Assert.Equal(("Plattensäge (Beispiel)", true, 120m), (saege["bezeichnung"]!.ToString(), saege["gepflegt"]!.GetValue<bool>(), saege["grenzen"]!["klemmrandMm"]!.GetValue<decimal>()));

        var bedarf = Mit(Mit(Bedarf(null, 18, 505, 305, 22), "saege", "6101"), "hobeln", true);
        bedarf["formate"] = new JsonArray(new JsonObject { ["laengeMm"] = 3050, ["breiteMm"] = 1250 }, new JsonObject { ["laengeMm"] = 6100, ["breiteMm"] = 2080 }, new JsonObject { ["laengeMm"] = 3500, ["breiteMm"] = 3300 });
        var plan = await Lies(client.PostAsJsonAsync(U($"{V}/berechnen"), bedarf));
        Assert.Equal((1, 1.0m, false), (plan["hobeln"]!["durchgaengeJeSeite"]!.GetValue<int>(), plan["hobeln"]!["spanMm"]!.GetValue<decimal>(), plan["hobeln"]!["spanRichtwert"]!.GetValue<bool>()));
        var wege = plan["wege"]!.AsArray().ToDictionary(w => w!["laengeMm"]!.GetValue<decimal>(), w => w!["ergebnis"]!["hindernis"]?.ToString());
        Assert.Null(wege[3050m]);
        Assert.Null(wege[6100m]);
        Assert.NotNull(wege[3500m]);

        // Klemmrand: von der Säge, sonst aus OMB2, sonst von Hand; der Plan sagt immer, woher.
        async Task<(string, decimal, decimal)> Klemmrand(JsonObject b)
        {
            var k = (await Lies(client.PostAsJsonAsync(U($"{V}/berechnen"), b)))["klemmrand"]!;
            return (k["herkunft"]!.ToString(), k["mm"]!.GetValue<decimal>(), k["vorgabeMm"]!.GetValue<decimal>());
        }
        Assert.Equal(("Saege", 120m, 120m), await Klemmrand(Mit(bedarf, "saege", "6101")));
        Assert.Equal(("Saege", 150m, 150m), await Klemmrand(Mit(bedarf, "saege", "6102")));
        Assert.Equal(("VonHand", 80m, 150m), await Klemmrand(Mit(Mit(bedarf, "saege", "6102"), "klemmrandMm", 80)));
        Assert.Equal(("Vorgabe", 150m, 150m), await Klemmrand(Mit(Mit(bedarf, "saege", null), "klemmrandMm", null)));
    }

    /// <summary>Pressplatte 6140 × 2080, 15 mm Rand je Seite: ein Zuschnitt 505 × 305, der Rest wird mit Lagerplatten gefüllt. Der Zuschnitt braucht so oder so eine Pressplatte.</summary>
    [DatenbankFact]
    public async Task Pressplatte_wird_mit_Lagerplatten_aus_dem_Artikelstamm_aufgefuellt()
    {
        using var client = db.Client();
        var platten = (await Lies(client.GetAsync(U($"{V}/platten?werkstoff=PE1000")))).AsArray();
        var vorlage = platten.First(p => p!["dickeMm"]!.GetValue<decimal>() == 20m && p["laengeMm"]!.GetValue<decimal>() <= 3050m)!;
        var bedarf = Mit(Bedarf("PE1000", 20, 505, 305, 1), "hobeln", vorlage["oberflaeche"]?.ToString() != "Pressblank");
        foreach (var feld in new[] { "sorte", "farbe", "einordnung" })
        {
            bedarf[feld] = vorlage[feld]?.DeepClone();
        }
        bedarf["formate"] = new JsonArray(new JsonObject { ["laengeMm"] = 6140, ["breiteMm"] = 2080, ["pressplatte"] = true });
        async Task<JsonNode> Weg(JsonObject b) => (await Lies(client.PostAsJsonAsync(U($"{V}/berechnen"), b)))["wege"]!.AsArray().Single(w => w!["pressplatte"]!.GetValue<bool>())!;

        var ohne = await Weg(Mit(bedarf, "auffuellen", false));
        Assert.Equal((15m, 0), (ohne["besaeumrandMm"]!.GetValue<decimal>(), ohne["lager"]!.AsArray().Count));
        var mit = await Weg(Mit(bedarf, "auffuellen", true));
        var lager = mit["lager"]!.AsArray();
        Assert.NotEmpty(lager);
        Assert.All(lager, l => Assert.True(l!["anzahl"]!.GetValue<int>() > 0 && l["kg"]!.GetValue<decimal>() > 0m));
        Assert.Equal((1, ohne["ergebnis"]!["flaechen"]!["teile"]!.GetValue<decimal>()), (mit["ergebnis"]!["platten"]!.GetValue<int>(), mit["ergebnis"]!["flaechen"]!["teile"]!.GetValue<decimal>()));

        var artikel = lager[0]!["artikel"]!.ToString();
        var begrenzt = await Weg(Mit(Mit(bedarf, "auffuellen", true), "lagergrenzen", new JsonArray(new JsonObject { ["artikel"] = artikel, ["hoechstens"] = 0 })));
        Assert.DoesNotContain(artikel, begrenzt["lager"]!.AsArray().Select(l => l!["artikel"]!.ToString()));
    }

    /// <summary>Der Plan nennt keine Preise und Kosten, auch nicht dem, der sie sehen dürfte.</summary>
    [DatenbankFact]
    public async Task Antwort_des_Plans_enthaelt_kein_Feld_mit_Preis_oder_Kosten()
    {
        using var client = db.Client();
        var text = (await Lies(client.PostAsJsonAsync(U($"{V}/berechnen"), Bedarf("PE1000", 20, 505, 305, 22)))).ToJsonString();
        Assert.Contains("\"wege\"", text, StringComparison.Ordinal);
        Assert.All(["preis", "kosten", "euro", "stundensatz"], wort => Assert.DoesNotContain(wort, text, StringComparison.OrdinalIgnoreCase));
    }

    [DatenbankFact]
    public async Task Unlesbare_Eingabe_ist_ein_Feldfehler_und_kein_Serverfehler()
    {
        using var client = db.Client();
        foreach (var (feld, wert, meldung) in new[] { ("menge", "2.5", "Hier gehört eine ganze Zahl hin, höchstens 2.147.483.647."), ("laengeMm", "\"lang\"", "Hier gehört eine Zahl hin.") })
        {
            using var inhalt = new StringContent($"{{\"nutzung\":\"Zuschnitt\",\"dickeMm\":20,\"zeilen\":[{{\"{feld}\":{wert}}}]}}", System.Text.Encoding.UTF8, "application/json");
            using var antwort = await client.PostAsync(new Uri(V + "/berechnen", UriKind.Relative), inhalt);
            Assert.Equal(HttpStatusCode.BadRequest, antwort.StatusCode);
            Assert.Equal(meldung, JsonNode.Parse(await antwort.Content.ReadAsStringAsync())!["errors"]![$"zeilen[0].{feld}"]![0]!.ToString());
        }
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

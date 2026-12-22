using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Eltern-Chargen nicht überbuchen (Paket R1): Rest in Liste und Charge, Überverbrauch nur mit Begründung (gespeichert,
/// protokolliert), parallele Verwendungen, Altbestand weiter änderbar, Hinweis bei schwererer Folgecharge, Vorschau.
/// </summary>
public sealed class ChargenverwendungDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string C = "/api/material/chargen";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        return dokument.RootElement.Clone();
    }

    private static JsonObject Neu(string nummer, decimal kg, string? eltern = null, decimal menge = 0m, string? grund = null, string einheit = "KG", string stufe = "Mischung") => new()
    {
        ["nummer"] = nummer,
        ["artikel"] = "10000001",
        ["stufe"] = eltern is null ? "Zukauf" : stufe,
        ["menge"] = kg,
        ["einheit"] = "KG",
        ["eltern"] = eltern is null
            ? new JsonArray()
            : new JsonArray(new JsonObject { ["charge"] = eltern, ["art"] = "Einsatz", ["menge"] = menge, ["einheit"] = einheit, ["ueberbuchungsgrund"] = grund }),
    };

    private static async Task<JsonElement> AnlegenAsync(HttpClient client, JsonObject charge)
    {
        using var antwort = await client.PostAsJsonAsync(U(C), charge);
        var json = await Json(antwort);
        Assert.True(antwort.StatusCode == HttpStatusCode.Created, json.ToString());
        return json;
    }

    private static async Task<JsonElement> Kurz(HttpClient client, string nummer) =>
        (await Json(await client.GetAsync(U($"{C}?nummer={nummer}")))).EnumerateArray().Single();

    private static async Task<JsonElement> Charge(HttpClient client, string nummer) =>
        await Json(await client.GetAsync(U($"{C}/{(await Kurz(client, nummer)).GetProperty("id").GetGuid()}")));

    private static decimal Zahl(JsonElement e, string feld) => e.GetProperty(feld).GetDecimal();

    [DatenbankFact]
    public async Task Rest_steht_in_Liste_und_Charge_mit_Werkstoff()
    {
        using var client = db.Client();
        // 36 m Rundstahl, 6,5 m im Fertigungslos 26-000014 verwendet.
        var liste = await Kurz(client, "26-000013");
        var charge = await Charge(client, "26-000013");
        foreach (var e in new[] { liste, charge })
        {
            Assert.Equal(29.5m, Math.Round(Zahl(e, "nichtVerwendeteMenge"), 4));
            Assert.Equal(Zahl(e, "masseKg") - Zahl(e, "verwendetKg"), Zahl(e, "nichtVerwendetKg"));
        }
        Assert.Equal(("1.0503", "C45"), (liste.GetProperty("werkstoff").GetString(), liste.GetProperty("werkstoffBezeichnung").GetString()));
        // Vollständig geteilte Pressung: nichts übrig. Keine Demo-Charge ist überbucht oder schwerer als ihr Einsatz.
        Assert.Equal(0m, Zahl(await Kurz(client, "26-000003"), "nichtVerwendetKg"));
        foreach (var c in (await Json(await client.GetAsync(U(C)))).EnumerateArray().Where(c => c.GetProperty("nummer").GetString()!.StartsWith("26-0000", StringComparison.Ordinal)))
        {
            Assert.True(Zahl(c, "nichtVerwendetKg") >= 0m, c.ToString());
            Assert.Empty((await Charge(client, c.GetProperty("nummer").GetString()!)).GetProperty("hinweise").EnumerateArray());
        }
    }

    [DatenbankFact]
    public async Task Ueberverbrauch_nur_mit_Begruendung_gespeichert_und_protokolliert()
    {
        using var client = db.Client();
        await AnlegenAsync(client, Neu("V-E", 100m));
        await AnlegenAsync(client, Neu("V-K1", 60m, "V-E", 60m));

        using var zuViel = await client.PostAsJsonAsync(U(C), Neu("V-K2", 45m, "V-E", 45m));
        Assert.Equal(HttpStatusCode.BadRequest, zuViel.StatusCode);
        var fehler = (await Json(zuViel)).GetProperty("errors").GetProperty("eltern[0].ueberbuchungsgrund")[0].GetString()!;
        Assert.Contains("Von Charge V-E sind 40 kg von 100 kg noch nicht verwendet; 45 kg sind 5 kg zu viel", fehler, StringComparison.Ordinal);
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from \"{p}material\".charge where nummer = 'V-K2'"));

        var k2 = await AnlegenAsync(client, Neu("V-K2", 45m, "V-E", 45m, "Messdifferenz Waage"));
        Assert.Equal("Messdifferenz Waage", k2.GetProperty("eltern")[0].GetProperty("ueberbuchungsgrund").GetString());
        var eltern = await Charge(client, "V-E");
        Assert.Equal((105m, -5m, -5m), (Zahl(eltern, "verwendetKg"), Zahl(eltern, "nichtVerwendetKg"), Zahl(eltern, "nichtVerwendeteMenge")));
        Assert.Equal([null, "Messdifferenz Waage"], eltern.GetProperty("kinder").EnumerateArray().Select(k => k.GetProperty("ueberbuchungsgrund").GetString()));
        var id = k2.GetProperty("id").GetGuid();
        var protokoll = await Json(await client.GetAsync(U($"{C}/{id}/aenderungen")));
        Assert.Contains(protokoll.EnumerateArray().SelectMany(z => z.GetProperty("felder").EnumerateArray()),
            f => f.GetProperty("feld").GetString()!.EndsWith("Ueberbuchungsgrund", StringComparison.Ordinal) && f.GetProperty("neu").GetString() == "Messdifferenz Waage");

        // Ändern: den Grund weglassen geht nicht, verringern auf den Rest macht ihn überflüssig.
        var ohne = Neu("V-K2", 45m, "V-E", 45m);
        ohne["version"] = 1;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(U($"{C}/{id}"), ohne)).StatusCode);
        var weniger = Neu("V-K2", 40m, "V-E", 40m, "Messdifferenz Waage");
        weniger["version"] = 1;
        using var ok = await client.PutAsJsonAsync(U($"{C}/{id}"), weniger);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Json(ok)).GetProperty("eltern")[0].GetProperty("ueberbuchungsgrund").ValueKind);
        Assert.Equal(0m, Zahl(await Kurz(client, "V-E"), "nichtVerwendetKg"));

        // Einsatz und Teilung derselben Eltern-Charge zählen zusammen.
        await AnlegenAsync(client, Neu("V-E2", 10m));
        var doppelt = Neu("V-K3", 12m, "V-E2", 6m);
        doppelt["eltern"]!.AsArray().Add((JsonNode)new JsonObject { ["charge"] = "V-E2", ["art"] = "Teilung", ["menge"] = 6m, ["einheit"] = "KG" });
        using var zusammen = await client.PostAsJsonAsync(U(C), doppelt);
        Assert.True((await Json(zusammen)).GetProperty("errors").TryGetProperty("eltern[1].ueberbuchungsgrund", out _));
    }

    /// <summary>Zwölf gleichzeitige Verwendungen zu je 30 kg aus 100 kg: genau drei gehen durch, nie mehr als die Entstehung.</summary>
    [DatenbankFact]
    public async Task Parallele_Verwendungen_ueberbuchen_nicht()
    {
        using var client = db.Client();
        for (var runde = 0; runde < 3; runde++)
        {
            var eltern = $"P-E{runde}";
            await AnlegenAsync(client, Neu(eltern, 100m));
            var antworten = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => client.PostAsJsonAsync(U(C), Neu($"P-{runde}-{i}", 30m, eltern, 30m))));
            Assert.Equal(3, antworten.Count(a => a.StatusCode == HttpStatusCode.Created));
            Assert.Equal(9, antworten.Count(a => a.StatusCode == HttpStatusCode.BadRequest));
            Assert.Equal(10m, Zahl(await Kurz(client, eltern), "nichtVerwendetKg"));
        }

        // Gleichzeitig ändern: zwei Chargen wollen je von 30 auf 40 kg, frei sind nur noch 10 kg.
        var kinder = (await Charge(client, "P-E0")).GetProperty("kinder").EnumerateArray().Take(2).Select(k => k.GetProperty("charge")).ToList();
        var aendern = await Task.WhenAll(kinder.Select(k =>
        {
            var neu = Neu(k.GetProperty("nummer").GetString()!, 40m, "P-E0", 40m);
            neu["version"] = 1;
            return client.PutAsJsonAsync(U($"{C}/{k.GetProperty("id").GetGuid()}"), neu);
        }));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.BadRequest], aendern.Select(a => a.StatusCode).Order());
        Assert.Equal(0m, Zahl(await Kurz(client, "P-E0"), "nichtVerwendetKg"));
    }

    [DatenbankFact]
    public async Task Ueberbuchter_Altbestand_bleibt_lesbar_und_aenderbar()
    {
        using var client = db.Client();
        await AnlegenAsync(client, Neu("A-E", 100m));
        var kind = await AnlegenAsync(client, Neu("A-K", 90m, "A-E", 90m));
        // Stand vor dieser Prüfung: doppelt so viel verwendet, ohne Grund.
        await db.AusfuehrenAsync("update \"{p}material\".chargenbezug set masse_kg = 200, menge = 200 where eltern_nummer = 'A-E'");
        var eltern = await Charge(client, "A-E");
        Assert.Equal(-100m, Zahl(eltern, "nichtVerwendetKg"));

        // Folgecharge: Text ändern, gleiche Menge → bleibt möglich, ohne nachträglichen Grund; vergrößern nicht.
        var text = Neu("A-K", 90m, "A-E", 200m);
        (text["version"], text["herkunftsbeleg"]) = (1, "Pressauftrag PA-1");
        using (var antwort = await client.PutAsJsonAsync(U($"{C}/{kind.GetProperty("id").GetGuid()}"), text))
        {
            Assert.True(antwort.StatusCode == HttpStatusCode.OK, await antwort.Content.ReadAsStringAsync());
        }
        var mehr = Neu("A-K", 90m, "A-E", 201m);
        mehr["version"] = 2;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(U($"{C}/{kind.GetProperty("id").GetGuid()}"), mehr)).StatusCode);
        // Eltern-Charge: Status bleibt änderbar.
        var sperren = Neu("A-E", 100m);
        (sperren["version"], sperren["status"], sperren["sperrgrund"]) = (1, "Gesperrt", "Bestand klären");
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(U($"{C}/{eltern.GetProperty("id").GetGuid()}"), sperren)).StatusCode);
    }

    /// <summary>Von Hand eingetragene Bezugsmasse bleibt beim erneuten Sichern stehen, solange die Menge gleich bleibt.</summary>
    [DatenbankFact]
    public async Task Eingetragene_Bezugsmasse_bleibt_beim_Sichern_der_Texte()
    {
        using var client = db.Client();
        await AnlegenAsync(client, Neu("H-E", 100m));
        var neu = Neu("H-K", 40m, "H-E", 50m);
        neu["eltern"]![0]!["masseKg"] = 45m;
        var id = (await AnlegenAsync(client, neu)).GetProperty("id").GetGuid();
        var text = Neu("H-K", 40m, "H-E", 50m);
        (text["version"], text["herkunftsbeleg"]) = (1, "Pressauftrag PA-2");
        Assert.Equal(45m, Zahl((await Json(await client.PutAsJsonAsync(U($"{C}/{id}"), text))).GetProperty("eltern")[0], "masseKg"));
        var menge = Neu("H-K", 40m, "H-E", 60m);
        menge["version"] = 2;
        Assert.Equal(60m, Zahl((await Json(await client.PutAsJsonAsync(U($"{C}/{id}"), menge))).GetProperty("eltern")[0], "masseKg"));
    }

    /// <summary>36 m Rundstahl ergeben ungerundet mehr als sechs Nachkommastellen in kg; Texte bleiben trotz Folgecharge änderbar.</summary>
    [DatenbankFact]
    public async Task Verwendete_Charge_mit_umgerechneter_Masse_bleibt_in_Texten_aenderbar()
    {
        using var client = db.Client();
        var c = await Charge(client, "26-000013");
        var eingabe = new JsonObject
        {
            ["nummer"] = "26-000013",
            ["artikel"] = "20000001",
            ["stufe"] = "Zukauf",
            ["menge"] = 36m,
            ["einheit"] = "M",
            ["schmelze"] = "S-26-04417",
            ["lieferant"] = "Stahlhandel (Demo)",
            ["lieferantenCharge"] = "L-88213",
            ["herkunftsbeleg"] = "Wareneingang WE-26-0190/1",
            ["version"] = c.GetProperty("version").GetInt32(),
        };
        using var antwort = await client.PutAsJsonAsync(U($"{C}/{c.GetProperty("id").GetGuid()}"), eingabe);
        Assert.True(antwort.StatusCode == HttpStatusCode.OK, await antwort.Content.ReadAsStringAsync());
    }

    [DatenbankFact]
    public async Task Vorschau_nennt_Rest_Ueberbuchung_und_schwerere_Folgecharge_ohne_zu_sichern()
    {
        using var client = db.Client();
        await AnlegenAsync(client, Neu("S-E", 100m));
        var vorher = await db.ZaehleAsync("select count(*) from \"{p}material\".charge");
        var v = await Json(await client.PostAsJsonAsync(U($"{C}/vorschau"), Neu("", 120m, "S-E", 110m)));
        Assert.Equal((120m, 110m), (Zahl(v, "masseKg"), Zahl(v, "einsatzKg")));
        var rest = Assert.Single(v.GetProperty("eltern").EnumerateArray());
        Assert.Equal((100m, 100m, true), (Zahl(rest, "nichtVerwendetKg"), Zahl(rest, "nichtVerwendeteMenge"), rest.GetProperty("ueberbucht").GetBoolean()));
        Assert.Contains("120 kg schwerer als die eingesetzte Menge (110 kg, 10 kg mehr)", v.GetProperty("hinweise")[0].GetString(), StringComparison.Ordinal);
        Assert.Equal(vorher, await db.ZaehleAsync("select count(*) from \"{p}material\".charge"));

        // Gesichert steht derselbe Hinweis an der Charge; abgewiesen wird sie dafür nicht.
        var schwer = await AnlegenAsync(client, Neu("S-K", 120m, "S-E", 100m));
        Assert.Contains("schwerer als die eingesetzte Menge", schwer.GetProperty("hinweise")[0].GetString(), StringComparison.Ordinal);
        // Beim Ändern zählen die eigenen Bezüge nicht als „schon verwendet“.
        var selbst = await Json(await client.PostAsJsonAsync(U($"{C}/vorschau?id={schwer.GetProperty("id").GetGuid()}"), Neu("S-K", 100m, "S-E", 100m)));
        Assert.False(selbst.GetProperty("eltern")[0].GetProperty("ueberbucht").GetBoolean());
        Assert.Empty(selbst.GetProperty("hinweise").EnumerateArray());
    }
}

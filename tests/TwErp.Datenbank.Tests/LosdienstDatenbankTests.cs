using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Material.Contracts;

namespace TwErp.Datenbank.Tests;

/// <summary>Chargen, die ein Fertigungsauftrag führt: Los, Bezüge und Reststücke folgen dem Beleg, in MSC2 bleiben Sperre und Texte.</summary>
public sealed class LosdienstDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string C = "/api/material/chargen";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync());
        return dokument.RootElement.Clone();
    }

    private static async Task<JsonElement> Zugang(HttpClient client, string nummer, string artikel, decimal kg, string stufe = "Zukauf")
    {
        using var antwort = await client.PostAsJsonAsync(U(C), new JsonObject { ["nummer"] = nummer, ["artikel"] = artikel, ["stufe"] = stufe, ["menge"] = kg, ["einheit"] = "KG", ["schmelze"] = $"S-{nummer}" });
        var json = await Json(antwort);
        Assert.True(antwort.StatusCode == HttpStatusCode.Created, json.ToString());
        return json;
    }

    private static async Task<JsonElement> Charge(HttpClient client, string nummer)
    {
        var id = (await Json(await client.GetAsync(U($"{C}?nummer={nummer}")))).Zeilen().Single().GetProperty("id").GetGuid();
        return await Json(await client.GetAsync(U($"{C}/{id}")));
    }

    private static decimal Zahl(JsonElement e, string feld) => e.GetProperty(feld).GetDecimal();

    private async Task<T> Mit<T>(Func<IChargen, Task<T>> tun, string mandant = "900")
    {
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, mandant, "Test");
        return await tun(scope.ServiceProvider.GetRequiredService<IChargen>());
    }

    private Task<IReadOnlyList<string>> Abgleichen(string fuehrung, Fertigungslos? los, params Reststueck[] reste) => Mit(c => c.AbgleichenAsync(new(fuehrung, los, reste)));

    private static JsonObject AlsEingabe(JsonElement c)
    {
        var e = new JsonObject();
        foreach (var feld in new[] { "nummer", "artikel", "stufe", "menge", "einheit", "artikelIndex", "laengeMm", "breiteMm", "dickeMm", "entstandenAm", "lieferant", "lieferantenCharge", "schmelze", "status", "sperrgrund", "herkunftsbeleg", "version" })
        {
            e[feld] = JsonNode.Parse(c.GetProperty(feld).GetRawText());
        }
        e["eltern"] = new JsonArray([.. c.GetProperty("eltern").EnumerateArray().Select(b => (JsonNode)new JsonObject
        {
            ["charge"] = b.GetProperty("charge").GetProperty("nummer").GetString(),
            ["art"] = b.GetProperty("art").GetString(),
            ["menge"] = Zahl(b, "menge"),
            ["einheit"] = b.GetProperty("einheit").GetString(),
        })]);
        return e;
    }

    [DatenbankFact]
    public async Task Los_und_Reste_folgen_dem_Beleg_und_ein_zweiter_Abgleich_aendert_nichts()
    {
        using var client = db.Client();
        await Zugang(client, "LD-A", "20000001", 100m);
        await Zugang(client, "LD-B", "20000001", 100m);
        const string beleg = "Fertigungsauftrag 4999001";
        // 10 Achsen zu 1,05 kg = 10,5 kg; Rest 1200 mm Ø 40 = 11,8375 kg.
        var los = new Fertigungslos("LD-L", "50000002", "A", 10m, "STK", null, [new("LD-A", 20m, null)]);
        var rest = new Reststueck("LD-R", "LD-A", 1m, "STK", 1200m, null, null);
        Assert.Empty(await Abgleichen(beleg, los, rest));

        var l = await Charge(client, "LD-L");
        Assert.Equal(("Fertigungslos", 10m, 10.5m, beleg, beleg), (l.GetProperty("stufe").GetString(), Zahl(l, "menge"), Zahl(l, "masseKg"), l.GetProperty("fuehrung").GetString(), l.GetProperty("herkunftsbeleg").GetString()));
        Assert.Equal(("LD-A", 20m), (l.GetProperty("eltern")[0].GetProperty("charge").GetProperty("nummer").GetString(), Zahl(l.GetProperty("eltern")[0], "masseKg")));
        var r = await Charge(client, "LD-R");
        Assert.Equal(("Reststueck", 1200m, 11.8375m, "S-LD-A"), (r.GetProperty("stufe").GetString(), Zahl(r, "laengeMm"), Math.Round(Zahl(r, "masseKg"), 4), r.GetProperty("schmelze").GetString()));
        Assert.Equal(31.8375m, Math.Round(Zahl(await Charge(client, "LD-A"), "verwendetKg"), 4));

        // Dasselbe noch einmal (Verbindung brach nach dem Buchen ab): keine neue Version, nichts doppelt.
        Assert.Empty(await Abgleichen(beleg, los, rest));
        Assert.Equal((Zahl(l, "version"), Zahl(r, "version")), (Zahl(await Charge(client, "LD-L"), "version"), Zahl(await Charge(client, "LD-R"), "version")));

        // Chargenwechsel: Der Scan war falsch, eingesetzt ist B. Der Rest von A bleibt, bis auch er zurückgenommen ist.
        Assert.Empty(await Abgleichen(beleg, los with { Einsatz = [new("LD-B", 20m, null)] }, rest));
        Assert.Equal(11.8375m, Math.Round(Zahl(await Charge(client, "LD-A"), "verwendetKg"), 4));
        Assert.Equal(20m, Zahl(await Charge(client, "LD-B"), "verwendetKg"));
        Assert.Empty(await Abgleichen(beleg, los with { Einsatz = [] }));
        Assert.Equal(0m, Zahl(await Charge(client, "LD-A"), "verwendetKg"));
        Assert.Equal(0m, Zahl(await Charge(client, "LD-B"), "verwendetKg"));
        // Das Los bleibt auch ohne Eltern, das zurückgenommene Reststück ist weg.
        Assert.Empty((await Charge(client, "LD-L")).GetProperty("eltern").EnumerateArray());
        Assert.Empty((await Json(await client.GetAsync(U($"{C}?nummer=LD-R")))).Zeilen());
    }

    [DatenbankFact]
    public async Task Anteil_der_Folgechargen_rechnet_mit_und_weiterverwendeter_Rest_bleibt()
    {
        using var client = db.Client();
        await Zugang(client, "LE-N", "10000001", 100m);
        await Zugang(client, "LE-M", "10000005", 100m, "Mahlgut");
        const string beleg = "Fertigungsauftrag 4999002";
        var los = new Fertigungslos("LE-L", "50000002", "A", 10m, "STK", null, [new("LE-N", 10m, null)]);
        Assert.Empty(await Abgleichen(beleg, los, new Reststueck("LE-R", "LE-N", 5m, "KG", null, null, null)));
        // Eine Folgecharge aus 5 kg Los, 5 kg Rest und 10 kg Neuware: 0 % Regenerat.
        using var kind = await client.PostAsJsonAsync(U(C), new
        {
            nummer = "LE-K",
            artikel = "30000003",
            stufe = "Pressung",
            menge = 1,
            einheit = "STK",
            eltern = new object[] { new { charge = "LE-L", art = "Einsatz", menge = 5, einheit = "KG" }, new { charge = "LE-R", art = "Einsatz", menge = 5, einheit = "KG" }, new { charge = "LE-N", art = "Einsatz", menge = 10, einheit = "KG" } },
        });
        Assert.True(kind.StatusCode == HttpStatusCode.Created, await kind.Content.ReadAsStringAsync());
        Assert.Equal(0m, Zahl(await Charge(client, "LE-K"), "rezyklatAnteilProzent"));

        // Nachträglich stimmt der Einsatz: 6 kg Neuware und 4 kg Mahlgut = 40 %; in der Folgecharge 5 · 40 % ÷ 20 = 10 %.
        var hindernisse = await Abgleichen(beleg, los with { Einsatz = [new("LE-N", 6m, null), new("LE-M", 4m, null)] });
        Assert.Contains("LE-R ist schon weiterverwendet", Assert.Single(hindernisse), StringComparison.Ordinal);
        Assert.Equal(40m, Zahl(await Charge(client, "LE-L"), "rezyklatAnteilProzent"));
        Assert.Equal(10m, Zahl(await Charge(client, "LE-K"), "rezyklatAnteilProzent"));
        Assert.Equal(5m, Zahl(await Charge(client, "LE-R"), "masseKg"));
    }

    [DatenbankFact]
    public async Task Mehr_verbraucht_als_da_war_wird_begruendet_und_nicht_abgewiesen()
    {
        using var client = db.Client();
        await Zugang(client, "LF-A", "20000001", 10m);
        Assert.Empty(await Abgleichen("Fertigungsauftrag 4999003", new("LF-L", "50000002", "A", 9m, "STK", null, [new("LF-A", 12m, "Stange war länger")])));
        Assert.Equal("Stange war länger", (await Charge(client, "LF-L")).GetProperty("eltern")[0].GetProperty("ueberbuchungsgrund").GetString());
        Assert.Equal(-2m, Zahl(await Charge(client, "LF-A"), "nichtVerwendetKg"));
    }

    [DatenbankFact]
    public async Task In_MSC2_lassen_sich_gefuehrte_Chargen_sperren_aber_nicht_umbauen()
    {
        using var client = db.Client();
        await Zugang(client, "LG-A", "20000001", 100m);
        const string beleg = "Fertigungsauftrag 4999004";
        Assert.Empty(await Abgleichen(beleg, new("LG-L", "50000002", "A", 10m, "STK", null, [new("LG-A", 20m, null)])));
        var c = await Charge(client, "LG-L");
        var pfad = U($"{C}/{c.GetProperty("id").GetGuid()}");

        var umbau = AlsEingabe(c);
        umbau["menge"] = 11;
        using var nein = await client.PutAsJsonAsync(pfad, umbau);
        Assert.Equal(HttpStatusCode.Conflict, nein.StatusCode);
        Assert.Contains(beleg, (await Json(nein)).GetProperty("detail").GetString()!, StringComparison.Ordinal);
        using var weg = await client.DeleteAsync(pfad);
        Assert.Equal(HttpStatusCode.Conflict, weg.StatusCode);
        using var ohne = await client.GetAsync(U($"{pfad}/sperrkarte"));
        Assert.Equal(HttpStatusCode.Conflict, ohne.StatusCode);

        var sperre = AlsEingabe(c);
        (sperre["status"], sperre["sperrgrund"]) = ("Gesperrt", "Maß 38 h9 außerhalb");
        using var ja = await client.PutAsJsonAsync(pfad, sperre);
        Assert.True(ja.StatusCode == HttpStatusCode.OK, await ja.Content.ReadAsStringAsync());
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}material\".ausgang where art = 'material.charge.gesperrt' and daten->>'charge' = 'LG-L'"));
        foreach (var druck in new[] { "sperrkarte", "aufkleber" })
        {
            using var pdf = await client.GetAsync(U($"{pfad}/{druck}"));
            Assert.Equal((HttpStatusCode.OK, "application/pdf"), (pdf.StatusCode, pdf.Content.Headers.ContentType?.MediaType));
        }
        // Der Auftrag bucht weiter, die Sperre bleibt stehen.
        Assert.Empty(await Abgleichen(beleg, new("LG-L", "50000002", "A", 8m, "STK", null, [new("LG-A", 20m, null)])));
        var danach = await Charge(client, "LG-L");
        Assert.Equal(("Gesperrt", 8m), (danach.GetProperty("status").GetString(), Zahl(danach, "menge")));

        // Gesperrter Vorfahr: Das Los sagt es, und beide Meldungen gehen genau einmal hinaus.
        var frei = AlsEingabe(danach);
        (frei["status"], frei["sperrgrund"]) = ("Frei", null);
        using var wieder = await client.PutAsJsonAsync(pfad, frei);
        Assert.Equal(HttpStatusCode.OK, wieder.StatusCode);
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from \"{p}material\".ausgang where art = 'material.charge.freigegeben' and daten->>'charge' = 'LG-L'"));
    }

    [DatenbankFact]
    public async Task Lage_nennt_Sperren_Zeugnisse_und_findet_jede_Schreibweise_nur_im_eigenen_Mandanten()
    {
        // Demokette: Zuschnitt 26-000008 stammt aus der gesperrten Platte 26-000005; Los 26-000014 erbt das 3.1-Zeugnis der Stange.
        var zuschnitt = (await Mit(c => c.LageAsync("26-000008")))!;
        Assert.Equal(["26-000005"], zuschnitt.GesperrteVorfahren);
        Assert.Contains("26-000001", zuschnitt.Vorfahren);
        Assert.Equal((1000m, 600m, "Platte"), (zuschnitt.LaengeMm, zuschnitt.BreiteMm, zuschnitt.Form));
        Assert.Contains((await Mit(c => c.LageAsync("26-000014")))!.Zeugnisse, z => z.Art == "A31" && z.Charge == "26-000013");
        using var client = db.Client();
        await Zugang(client, "lh_a1", "10000001", 1m);
        Assert.Equal("lh_a1", (await Mit(c => c.LageAsync("LH_A1")))!.Charge.Nummer);
        Assert.Null(await Mit(c => c.LageAsync("LHXA1")));
        await db.MandantAnlegenAsync("973");
        Assert.Null(await Mit(c => c.LageAsync("26-000008"), "973"));
        Assert.Contains("gibt es nicht", (await Mit(c => c.RestPruefenAsync("26-000008", null, 1m, 1m, 1m), "973")).Fehler["charge"], StringComparison.Ordinal);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Material und eigene Zähleinheiten gegen PostgreSQL: Demodaten, CRUD, Konflikte, Löschen in Verwendung, Neuberechnung
/// nach Dichteänderung, Mandantentrennung, Änderungsprotokoll, Berechtigung. Eigene Fixture, also eigenes Schemapräfix.
/// </summary>
public sealed class MaterialDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static async Task<List<JsonElement>> Liste(HttpClient client, string pfad)
    {
        using var antwort = await client.GetAsync(U(pfad));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        return [.. (await Json(antwort)).Zeilen()];
    }

    private static async Task<JsonElement> Artikel(HttpClient client, string nummer) =>
        (await Liste(client, $"/api/material/artikel?nummer={nummer}")).Single();

    private static decimal Eins(JsonElement artikel, string einheit) =>
        artikel.GetProperty("einheiten").EnumerateArray().Single(e => e.GetProperty("einheit").GetString() == einheit).GetProperty("einsInBasis").GetDecimal();

    private static JsonObject Werkstoff(string nummer, decimal dichte) => new()
    {
        ["nummer"] = nummer,
        ["bezeichnung"] = $"Werkstoff {nummer}",
        ["art"] = "Aluminium",
        ["dichteGcm3"] = dichte,
        ["zerspanungsgruppe"] = "N1",
    };

    private static JsonObject Platte(string nummer, string werkstoff) => new()
    {
        ["nummer"] = nummer,
        ["bezeichnung"] = $"Platte {werkstoff} 20 mm",
        ["art"] = "Halbzeug",
        ["vorlage"] = "platte-zukauf",
        ["werkstoff"] = werkstoff,
        ["form"] = "Platte",
        ["mass1"] = 20m,
        ["laenge"] = 2000m,
        ["breite"] = 1000m,
        ["basiseinheit"] = "KG",
        ["lagereinheit"] = "STK",
        ["verkaufseinheit"] = "M2",
    };

    [DatenbankFact]
    public async Task Schema_material_mit_drei_Tabellen_und_kern_mengeneinheit()
    {
        Assert.Equal(3, await db.ZaehleAsync("select count(*) from information_schema.tables where table_schema = '{p}material' and table_name in ('werkstoff', 'artikel', 'artikel_einheit')"));
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from information_schema.tables where table_schema = '{p}kern' and table_name = 'mengeneinheit'"));
    }

    [DatenbankFact]
    public async Task Demodaten_Werkstoffe_Halbzeuge_und_Umrechnungen_der_Abnahme()
    {
        using var client = db.Importeur();
        var werkstoffe = await Liste(client, "/api/material/werkstoffe");
        Assert.Superset(new HashSet<string?> { "S235JR", "C45", "42CrMo4", "CuZn39Pb3", "PE-UHMW (PE 1000)", "PET (Polyethylenterephthalat)" }, werkstoffe.Select(w => w.GetProperty("bezeichnung").GetString()).ToHashSet());
        Assert.True(werkstoffe.Count >= 14);
        var c45 = werkstoffe.Single(w => w.GetProperty("nummer").GetString() == "1.0503");
        Assert.Equal((7.85m, "P2"), (c45.GetProperty("dichteGcm3").GetDecimal(), c45.GetProperty("zerspanungsgruppe").GetString()));

        var platte = await Artikel(client, "30000001");
        Assert.Equal(70.9125m, Eins(platte, "STK"));
        Assert.Equal(18.6m, Eins(platte, "M2"));
        Assert.True(platte.GetProperty("chargenpflichtig").GetBoolean());
        var rund = await Artikel(client, "20000001");
        Assert.Equal(9.8646m, Math.Round(Eins(rund, "M"), 4));
        Assert.Equal(59.188m, Math.Round(Eins(rund, "STK"), 3));
        Assert.True(rund.GetProperty("chargenpflichtig").GetBoolean()); // Demo: 3.1-Zeugnis gefordert (Schalter am Artikel)
        Assert.Contains("π/4 · 40²", rund.GetProperty("einheiten")[0].GetProperty("rechenweg").GetString(), StringComparison.Ordinal);
        Assert.Equal("Manuell", (await Artikel(client, "10000001")).GetProperty("einheiten").EnumerateArray().Single().GetProperty("herkunft").GetString());

        var eigene = (await Json(await client.GetAsync(U("/api/system/mengeneinheiten")))).GetProperty("eigene").EnumerateArray().ToList();
        Assert.Contains(eigene, e => e.GetProperty("kennung").GetString() == "SACK" && e.GetProperty("verwendung").GetArrayLength() == 2);
    }

    [DatenbankFact]
    public async Task Werkstoff_anlegen_doppelt_konflikt_nummer_fest_loeschen_in_Verwendung()
    {
        using var client = db.Importeur();
        using var angelegt = await client.PostAsJsonAsync(U("/api/material/werkstoffe"), Werkstoff("T-7075", 2.81m));
        Assert.Equal(HttpStatusCode.Created, angelegt.StatusCode);
        var id = (await Json(angelegt)).GetProperty("id").GetGuid();

        using var doppelt = await client.PostAsJsonAsync(U("/api/material/werkstoffe"), Werkstoff("T-7075", 2.81m));
        Assert.Equal("Den Werkstoff T-7075 gibt es schon.", (await Json(doppelt)).GetProperty("errors").GetProperty("nummer")[0].GetString());

        var aenderung = Werkstoff("T-7075", 2.80m);
        aenderung["version"] = 1;
        using var geaendert = await client.PutAsJsonAsync(U($"/api/material/werkstoffe/{id}"), aenderung);
        Assert.Equal(HttpStatusCode.OK, geaendert.StatusCode);
        using var veraltet = await client.PutAsJsonAsync(U($"/api/material/werkstoffe/{id}"), aenderung);
        Assert.Equal(HttpStatusCode.Conflict, veraltet.StatusCode);
        Assert.Equal(2, (await Json(veraltet)).GetProperty("aktuelleVersion").GetInt32());
        var umbenannt = Werkstoff("T-7076", 2.80m);
        umbenannt["version"] = 2;
        using var nummer = await client.PutAsJsonAsync(U($"/api/material/werkstoffe/{id}"), umbenannt);
        Assert.Equal(HttpStatusCode.BadRequest, nummer.StatusCode);

        using var artikel = await client.PostAsJsonAsync(U("/api/material/artikel"), Platte("T-PL-1", "T-7075"));
        Assert.Equal(HttpStatusCode.Created, artikel.StatusCode);
        using var inVerwendung = await client.DeleteAsync(U($"/api/material/werkstoffe/{id}?version=2"));
        Assert.Equal(HttpStatusCode.Conflict, inVerwendung.StatusCode);
        Assert.Contains("T-PL-1", (await Json(inVerwendung)).GetProperty("detail").GetString(), StringComparison.Ordinal);

        var artikelId = (await Json(artikel)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(U($"/api/material/artikel/{artikelId}?version=1"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(U($"/api/material/werkstoffe/{id}?version=2"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(U($"/api/material/werkstoffe/{id}"))).StatusCode);
    }

    [DatenbankFact]
    public async Task Dichte_am_Werkstoff_aendern_rechnet_Artikel_ohne_eigene_Dichte_neu()
    {
        using var client = db.Importeur();
        using var w = await client.PostAsJsonAsync(U("/api/material/werkstoffe"), Werkstoff("T-DICHTE", 2.7m));
        var id = (await Json(w)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(U("/api/material/artikel"), Platte("T-D-1", "T-DICHTE"))).StatusCode);
        var eigene = Platte("T-D-2", "T-DICHTE");
        eigene["dichteGcm3"] = 3m;
        eigene["dublettengrund"] = "eigene Dichte";
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(U("/api/material/artikel"), eigene)).StatusCode);
        Assert.Equal(108m, Eins(await Artikel(client, "T-D-1"), "STK")); // 2000 · 1000 · 20 · 2,7 ÷ 10⁶

        var neu = Werkstoff("T-DICHTE", 2.8m);
        neu["version"] = 1;
        using var put = await client.PutAsJsonAsync(U($"/api/material/werkstoffe/{id}"), neu);
        Assert.True(put.StatusCode == HttpStatusCode.OK, await put.Content.ReadAsStringAsync());

        var d1 = await Artikel(client, "T-D-1");
        Assert.Equal(112m, Eins(d1, "STK"));
        Assert.Equal(56m, Eins(d1, "M2"));
        Assert.Equal(2, d1.GetProperty("version").GetInt32());
        Assert.Equal(120m, Eins(await Artikel(client, "T-D-2"), "STK"));
    }

    [DatenbankFact]
    public async Task Artikel_Regeln_beim_Sichern_und_Vorschau()
    {
        using var client = db.Importeur();
        var ohneDichte = Platte("T-R-1", "");
        using var fehlt = await client.PostAsJsonAsync(U("/api/material/artikel"), ohneDichte);
        Assert.Contains("Dichte fehlt", (await Json(fehlt)).GetProperty("errors").GetProperty("dichteGcm3")[0].GetString(), StringComparison.Ordinal);

        var unerreichbar = Platte("T-R-2", "EN AW-5754");
        unerreichbar["lagereinheit"] = "M";
        using var lager = await client.PostAsJsonAsync(U("/api/material/artikel"), unerreichbar);
        Assert.Contains("fehlt die Umrechnung m ↔ kg", (await Json(lager)).GetProperty("errors").GetProperty("lagereinheit")[0].GetString(), StringComparison.Ordinal);

        var manuell = Platte("T-R-3", "EN AW-5754");
        manuell["einheiten"] = new JsonArray(new JsonObject { ["einheit"] = "TAFEL", ["zaehler"] = 1m, ["nenner"] = 100m });
        manuell["lagereinheit"] = "TAFEL";
        using var vorschau = await client.PostAsJsonAsync(U("/api/material/artikel/vorschau"), manuell);
        var v = await Json(vorschau);
        Assert.Empty(v.GetProperty("fehler").EnumerateObject());
        Assert.Equal(["TAFEL", "M2", "STK"], v.GetProperty("einheiten").EnumerateArray().Select(e => e.GetProperty("einheit").GetString()));
        using var angelegt = await client.PostAsJsonAsync(U("/api/material/artikel"), manuell);
        Assert.Equal(HttpStatusCode.Created, angelegt.StatusCode);
        var id = (await Json(angelegt)).GetProperty("id").GetGuid();
        Assert.True((await Json(await client.PostAsJsonAsync(U("/api/material/artikel/vorschau"), manuell))).GetProperty("fehler").TryGetProperty("nummer", out _));
        Assert.Empty((await Json(await client.PostAsJsonAsync(U($"/api/material/artikel/vorschau?id={id}"), manuell))).GetProperty("fehler").EnumerateObject());

        var unbekannt = Platte("T-R-4", "GIBT-ES-NICHT");
        Assert.Contains("gibt es für diesen Mandanten nicht", (await Json(await client.PostAsJsonAsync(U("/api/material/artikel"), unbekannt))).GetProperty("errors").GetProperty("werkstoff")[0].GetString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Gesperrter_Werkstoff_nur_fuer_bestehende_Artikel()
    {
        using var client = db.Importeur();
        using var w = await client.PostAsJsonAsync(U("/api/material/werkstoffe"), Werkstoff("T-SPERR", 2.7m));
        var id = (await Json(w)).GetProperty("id").GetGuid();
        using var a = await client.PostAsJsonAsync(U("/api/material/artikel"), Platte("T-S-1", "T-SPERR"));
        var artikelId = (await Json(a)).GetProperty("id").GetGuid();
        var sperre = Werkstoff("T-SPERR", 2.7m);
        sperre["gesperrt"] = true;
        sperre["version"] = 1;
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(U($"/api/material/werkstoffe/{id}"), sperre)).StatusCode);

        using var neu = await client.PostAsJsonAsync(U("/api/material/artikel"), Platte("T-S-2", "T-SPERR"));
        Assert.Contains("gesperrt", (await Json(neu)).GetProperty("errors").GetProperty("werkstoff")[0].GetString(), StringComparison.Ordinal);
        var bestehend = Platte("T-S-1", "T-SPERR");
        bestehend["version"] = 1;
        bestehend["bezeichnung"] = "Platte umbenannt";
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(U($"/api/material/artikel/{artikelId}"), bestehend)).StatusCode);
    }

    [DatenbankFact]
    public async Task Mengeneinheit_anlegen_Katalog_geschuetzt_in_Verwendung_nicht_loeschbar()
    {
        using var client = db.Importeur();
        using var katalog = await client.PostAsJsonAsync(U("/api/system/mengeneinheiten"), new { kennung = "kg", bezeichnung = "Kilo" });
        Assert.Contains("feste Einheit", (await Json(katalog)).GetProperty("errors").GetProperty("kennung")[0].GetString(), StringComparison.Ordinal);

        using var angelegt = await client.PostAsJsonAsync(U("/api/system/mengeneinheiten"), new { kennung = "ring", bezeichnung = "Ring" });
        Assert.Equal(HttpStatusCode.Created, angelegt.StatusCode);
        var ring = await Json(angelegt);
        Assert.Equal("RING", ring.GetProperty("kennung").GetString());
        var id = ring.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(U("/api/system/mengeneinheiten"), new { kennung = "RING", bezeichnung = "Ring" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(U($"/api/system/mengeneinheiten/{id}"), new { kennung = "RINGE", bezeichnung = "Ring", version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(U($"/api/system/mengeneinheiten/{id}"), new { kennung = "RING", bezeichnung = "Ring (Coil)", version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(U($"/api/system/mengeneinheiten/{id}"), new { bezeichnung = "Ring", version = 1 })).StatusCode);

        var artikel = Platte("T-M-1", "EN AW-6082");
        artikel["einheiten"] = new JsonArray(new JsonObject { ["einheit"] = "RING", ["zaehler"] = 1m, ["nenner"] = 500m });
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(U("/api/material/artikel"), artikel)).StatusCode);
        using var verwendet = await client.DeleteAsync(U($"/api/system/mengeneinheiten/{id}"));
        Assert.Equal(HttpStatusCode.Conflict, verwendet.StatusCode);
        Assert.Contains("Artikel T-M-1", (await Json(verwendet)).GetProperty("detail").GetString(), StringComparison.Ordinal);

        var aenderungen = await Liste(client, $"/api/system/mengeneinheiten/{id}/aenderungen");
        Assert.Contains(aenderungen, a => a.GetProperty("aktion").GetString() == "Geändert");
    }

    private static Guid IndexId(JsonElement artikel, string index) =>
        artikel.GetProperty("indizes").EnumerateArray().Single(i => i.GetProperty("index").GetString() == index).GetProperty("id").GetGuid();

    [DatenbankFact]
    public async Task Demo_Zeichnungsteil_mit_aktuellem_und_aelterem_freigegebenen_Index()
    {
        using var client = db.Importeur();
        var buchse = await Artikel(client, "50000001");
        Assert.Equal((true, "Z-2041-07", "B", 1), (buchse.GetProperty("zeichnungsteil").GetBoolean(), buchse.GetProperty("zeichnungsnummer").GetString(),
            buchse.GetProperty("zeichnungsindex").GetString(), buchse.GetProperty("weitereFreigegebene").GetInt32()));
        Assert.Equal(["B:Freigegeben:True", "C:InArbeit:False", "A:Freigegeben:False"],
            buchse.GetProperty("indizes").EnumerateArray().Select(i => $"{i.GetProperty("index").GetString()}:{i.GetProperty("status").GetString()}:{i.GetProperty("aktuell").GetBoolean()}"));
        // 1 Stk = 0,0324 kg: für die Basis Stk steht das in „1 Basis in Einheit“.
        Assert.Equal(0.0324m, buchse.GetProperty("einheiten").EnumerateArray().Single(e => e.GetProperty("einheit").GetString() == "KG").GetProperty("basisInEinheit").GetDecimal());
    }

    [DatenbankFact]
    public async Task Zeichnungsindex_anlegen_freigeben_aktuell_sperren_mit_Protokoll()
    {
        using var client = db.Importeur();
        var teil = new JsonObject { ["nummer"] = "T-Z-1", ["bezeichnung"] = "Welle", ["art"] = "Fertigteil", ["vorlage"] = "drehteil", ["werkstoff"] = "C45", ["basiseinheit"] = "STK", ["lagereinheit"] = "STK", ["zeichnungsteil"] = true };
        using var ohne = await client.PostAsJsonAsync(U("/api/material/artikel"), teil);
        var f = (await Json(ohne)).GetProperty("errors");
        Assert.True(f.TryGetProperty("zeichnungsnummer", out _) && f.TryGetProperty("zeichnungsindex", out _));
        teil["zeichnungsnummer"] = "Z-4711";
        teil["zeichnungsindex"] = "A";
        using var angelegt = await client.PostAsJsonAsync(U("/api/material/artikel"), teil);
        Assert.Equal(HttpStatusCode.Created, angelegt.StatusCode);
        var a = await Json(angelegt);
        var id = a.GetProperty("id").GetGuid();
        Assert.Equal(("A", "Freigegeben", "Erstanlage"), (a.GetProperty("zeichnungsindex").GetString(), a.GetProperty("indizes")[0].GetProperty("status").GetString(), a.GetProperty("indizes")[0].GetProperty("aenderungsgrund").GetString()));

        using var doppelt = await client.PostAsJsonAsync(U($"/api/material/artikel/{id}/indizes"), new { index = "a", aenderungsgrund = "x", version = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, doppelt.StatusCode);
        using var b = await client.PostAsJsonAsync(U($"/api/material/artikel/{id}/indizes"), new { index = "B", aenderungsgrund = "Passung geändert", aenderungsnotiz = "Ø 20 h6", version = 1 });
        var mitB = await Json(b);
        Assert.Equal((2, "A"), (mitB.GetProperty("version").GetInt32(), mitB.GetProperty("zeichnungsindex").GetString()));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(U($"/api/material/artikel/{id}/indizes/{IndexId(mitB, "B")}/freigeben"), new { version = 1 })).StatusCode);

        using var frei = await client.PostAsJsonAsync(U($"/api/material/artikel/{id}/indizes/{IndexId(mitB, "B")}/freigeben"), new { version = 2 });
        var nachFreigabe = await Json(frei);
        Assert.Equal(("B", 1), (nachFreigabe.GetProperty("zeichnungsindex").GetString(), nachFreigabe.GetProperty("weitereFreigegebene").GetInt32()));
        Assert.Equal(["B", "A"], (await Liste(client, "/api/material/artikel?suche=Z-4711")).Single().GetProperty("indizes").EnumerateArray()
            .Where(i => i.GetProperty("status").GetString() == "Freigegeben").Select(i => i.GetProperty("index").GetString()));

        var idA = IndexId(nachFreigabe, "A");
        using var aktuellGesperrt = await client.PostAsJsonAsync(U($"/api/material/artikel/{id}/indizes/{IndexId(nachFreigabe, "B")}/sperren"), new { version = 3, grund = "alt" });
        Assert.Contains("aktuell", (await Json(aktuellGesperrt)).GetProperty("errors").GetProperty("index")[0].GetString(), StringComparison.Ordinal);
        using var gesperrt = await client.PostAsJsonAsync(U($"/api/material/artikel/{id}/indizes/{idA}/sperren"), new { version = 3, grund = "Kunde bestellt nur noch B" });
        Assert.Equal(0, (await Json(gesperrt)).GetProperty("weitereFreigegebene").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync(U($"/api/material/artikel/{id}/indizes/{idA}?version=4"))).StatusCode);
        using var wieder = await client.PostAsJsonAsync(U($"/api/material/artikel/{id}/indizes/{idA}/freigeben"), new { version = 4 });
        using var aktuellA = await client.PostAsJsonAsync(U($"/api/material/artikel/{id}/indizes/{idA}/aktuell"), new { version = 5 });
        Assert.Equal("A", (await Json(aktuellA)).GetProperty("zeichnungsindex").GetString());

        var protokoll = await Liste(client, $"/api/material/artikel/{id}/aenderungen");
        var felder = protokoll.SelectMany(p => p.GetProperty("felder").EnumerateArray()).Select(x => $"{x.GetProperty("feld").GetString()}={x.GetProperty("neu").GetString()}").ToList();
        Assert.Contains("Zeichnungsindex=B", felder);
        Assert.Contains(felder, x => x.StartsWith("Index A", StringComparison.Ordinal) && x.EndsWith("=Gesperrt", StringComparison.Ordinal));

        using var lesen = db.Factory.Als(Systemrollen.NurLesen);
        Assert.Equal(HttpStatusCode.Forbidden, (await lesen.PostAsJsonAsync(U($"/api/material/artikel/{id}/indizes/{idA}/sperren"), new { version = 6, grund = "x" })).StatusCode);
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        Assert.Equal(HttpStatusCode.Forbidden, (await kalkulator.PostAsJsonAsync(U($"/api/material/artikel/{id}/indizes/{idA}/aktuell"), new { version = 6 })).StatusCode);
    }

    [DatenbankFact]
    public async Task Mandanten_sind_getrennt()
    {
        await db.MandantAnlegenAsync("902");
        using var fremd = db.Importeur("902");
        Assert.Empty(await Liste(fremd, "/api/material/werkstoffe"));
        Assert.Empty(await Liste(fremd, "/api/material/artikel"));
        Assert.Empty((await Json(await fremd.GetAsync(U("/api/system/mengeneinheiten")))).GetProperty("eigene").EnumerateArray());
        // Dieselbe Nummer ist je Mandant frei; Zähleinheiten des Demomandanten gelten hier nicht.
        Assert.Equal(HttpStatusCode.Created, (await fremd.PostAsJsonAsync(U("/api/material/werkstoffe"), Werkstoff("1.0038", 7.85m))).StatusCode);
        var granulat = new JsonObject
        {
            ["nummer"] = "G1",
            ["bezeichnung"] = "Granulat",
            ["art"] = "Rohstoff",
            ["vorlage"] = "masterbatch",
            ["basiseinheit"] = "KG",
            ["lagereinheit"] = "SACK",
            ["einheiten"] = new JsonArray(new JsonObject { ["einheit"] = "SACK", ["zaehler"] = 1m, ["nenner"] = 25m })
        };
        using var sack = await fremd.PostAsJsonAsync(U("/api/material/artikel"), granulat);
        Assert.Equal(HttpStatusCode.BadRequest, sack.StatusCode);
        using var demo = db.Importeur();
        Assert.Single(await Liste(demo, "/api/material/werkstoffe?nummer=1.0038"));
    }

    [DatenbankFact]
    public async Task Aenderungsprotokoll_am_Werkstoff_und_Artikel()
    {
        using var client = db.Importeur();
        using var w = await client.PostAsJsonAsync(U("/api/material/werkstoffe"), Werkstoff("T-PROT", 2.7m));
        var id = (await Json(w)).GetProperty("id").GetGuid();
        var neu = Werkstoff("T-PROT", 2.75m);
        neu["version"] = 1;
        await client.PutAsJsonAsync(U($"/api/material/werkstoffe/{id}"), neu);

        var eintraege = await Liste(client, $"/api/material/werkstoffe/{id}/aenderungen");
        Assert.Contains(eintraege, e => e.GetProperty("aktion").GetString() == "Angelegt");
        Assert.Contains(eintraege, e => e.GetProperty("felder").EnumerateArray().Any(f => f.GetProperty("feld").GetString() == "DichteGcm3" && f.GetProperty("neu").GetString() == "2.75"));
    }

    [DatenbankFact]
    public async Task Nur_lesen_liest_und_darf_nicht_schreiben()
    {
        using var lesen = db.Factory.Als(Systemrollen.NurLesen);
        Assert.NotEmpty(await Liste(lesen, "/api/material/artikel"));
        Assert.Equal(HttpStatusCode.Forbidden, (await lesen.PostAsJsonAsync(U("/api/material/werkstoffe"), Werkstoff("T-L", 2m))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lesen.PostAsJsonAsync(U("/api/system/mengeneinheiten"), new { kennung = "XX", bezeichnung = "x" })).StatusCode);
        using var werker = db.Factory.Als(Systemrollen.Werker);
        Assert.Equal(HttpStatusCode.Forbidden, (await werker.GetAsync(U("/api/system/mengeneinheiten"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await werker.GetAsync(U("/api/material/artikel/stamm"))).StatusCode);
    }

    [DatenbankFact]
    public async Task Demo_zuruecksetzen_stellt_Material_und_Zaehleinheiten_wieder_her()
    {
        using var client = db.Importeur();
        var platte = await Artikel(client, "30000002");
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(U($"/api/material/artikel/{platte.GetProperty("id").GetGuid()}"))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);

        Assert.Equal(19m, Eins(await Artikel(client, "30000002"), "M2"));
        Assert.Equal(7, (await Json(await client.GetAsync(U("/api/system/mengeneinheiten")))).GetProperty("eigene").GetArrayLength());
    }
}

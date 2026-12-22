using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Domain;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Chargen, Genealogie, Rezyklatanteil und Zeugnisse gegen PostgreSQL (Konzept Kern-Datenmodell, Paket B1): Abnahme der
/// Demokette, Regeln 4.2 (Ring 400, Eltern mit Kindern 409, F10), rekursive Abfrage = reine Funktion, Tiefe 50,
/// Rezyklatsperre, Zeugnisse der Vorfahren, Mandantentrennung, Berechtigung, Protokoll. Eigene Fixture.
/// </summary>
public sealed class ChargenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string C = "/api/material/chargen";

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        await using var strom = await antwort.Content.ReadAsStreamAsync();
        using var dokument = await JsonDocument.ParseAsync(strom);
        return dokument.RootElement.Clone();
    }

    private static async Task<JsonElement> Charge(HttpClient client, string nummer)
    {
        using var liste = await client.GetAsync(U($"{C}?nummer={nummer}"));
        Assert.Equal(HttpStatusCode.OK, liste.StatusCode);
        var id = (await Json(liste)).EnumerateArray().Single().GetProperty("id").GetGuid();
        return await Json(await client.GetAsync(U($"{C}/{id}")));
    }

    private static async Task<JsonElement> Verwendung(HttpClient client, string nummer, string richtung)
    {
        var c = await Charge(client, nummer);
        using var antwort = await client.GetAsync(U($"{C}/{c.GetProperty("id").GetGuid()}/verwendung?richtung={richtung}"));
        Assert.Equal(HttpStatusCode.OK, antwort.StatusCode);
        return await Json(antwort);
    }

    private static HashSet<string> Nummern(JsonElement verwendung) =>
        [.. verwendung.GetProperty("knoten").EnumerateArray().Select(k => k.GetProperty("charge").GetProperty("nummer").GetString()!)];

    private static JsonObject Neu(string nummer, string artikel, string stufe, decimal menge, string einheit, params (string Charge, string Art, decimal Menge, string Einheit)[] eltern) => new()
    {
        ["nummer"] = nummer,
        ["artikel"] = artikel,
        ["stufe"] = stufe,
        ["menge"] = menge,
        ["einheit"] = einheit,
        ["eltern"] = new JsonArray([.. eltern.Select(e => (JsonNode)new JsonObject { ["charge"] = e.Charge, ["art"] = e.Art, ["menge"] = e.Menge, ["einheit"] = e.Einheit })]),
    };

    private static async Task<JsonElement> AnlegenAsync(HttpClient client, JsonObject charge)
    {
        using var antwort = await client.PostAsJsonAsync(U(C), charge);
        var json = await Json(antwort);
        Assert.True(antwort.StatusCode == HttpStatusCode.Created, json.ToString());
        return json;
    }

    private static string Fehler(JsonElement problem) =>
        string.Join(" ", problem.GetProperty("errors").EnumerateObject().SelectMany(e => e.Value.EnumerateArray().Select(x => x.GetString())));

    [DatenbankFact]
    public async Task Schema_material_mit_Chargen_Bezuegen_und_Zeugnissen()
    {
        Assert.Equal(4, await db.ZaehleAsync("select count(*) from information_schema.tables where table_schema = '{p}material' and table_name in ('charge', 'chargenbezug', 'zeugnis', 'zeugnis_charge')"));
    }

    [DatenbankFact]
    public async Task Demokette_rueckwaerts_vorwaerts_und_Anteile_der_Abnahme()
    {
        using var client = db.Client();
        // Rückwärts vom Zuschnitt: Platte, Pressung, Granulat, Mahlgut.
        Assert.Superset(new HashSet<string> { "26-000004", "26-000003", "26-000001", "26-000002" }, Nummern(await Verwendung(client, "26-000006", "rueckwaerts")));
        // Vorwärts vom Granulat: alle Nachfahren, auch die zweite Pressung über Reststück und Mahlgut.
        var vorwaerts = Nummern(await Verwendung(client, "26-000001", "vorwaerts"));
        Assert.Superset(new HashSet<string> { "26-000003", "26-000004", "26-000006", "26-000007", "26-000009", "26-000010", "26-000011", "26-000012" }, vorwaerts);
        Assert.DoesNotContain("26-000014", vorwaerts);

        var anteile = new Dictionary<string, decimal> { ["26-000001"] = 0m, ["26-000002"] = 100m, ["26-000003"] = 20m, ["26-000006"] = 20m, ["26-000009"] = 100m, ["26-000010"] = 30m, ["26-000012"] = 0m };
        foreach (var (nummer, anteil) in anteile)
        {
            Assert.Equal(anteil, (await Charge(client, nummer)).GetProperty("rezyklatAnteilProzent").GetDecimal());
        }
        var zuschnitt = await Charge(client, "26-000006");
        Assert.Equal(27.9m, zuschnitt.GetProperty("masseKg").GetDecimal()); // 10 × 500 × 300 × 20 × 0,93 ÷ 10⁶
        Assert.Equal("Berechnet", zuschnitt.GetProperty("masseHerkunft").GetString());
        Assert.Contains("500 × 300 × 20 mm × 0,93 g/cm³", zuschnitt.GetProperty("masseRechenweg").GetString(), StringComparison.Ordinal);
        Assert.Equal("Gewichtet", zuschnitt.GetProperty("rezyklatweg").GetProperty("art").GetString());
        var pressung = await Charge(client, "26-000003");
        Assert.Contains("= 20 %", pressung.GetProperty("rezyklatweg").GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Equal(141.825m, pressung.GetProperty("masseKg").GetDecimal());
        Assert.Equal(2, pressung.GetProperty("kinder").GetArrayLength());
        Assert.Equal(141.825m, pressung.GetProperty("verwendetKg").GetDecimal());
        // Gesperrte Platte 26-000005 erscheint als gesperrter Vorfahre, die Sperre vererbt sich nicht.
        var ausGesperrter = await Charge(client, "26-000008");
        Assert.Equal(["26-000005"], ausGesperrter.GetProperty("gesperrteVorfahren").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("Frei", ausGesperrter.GetProperty("status").GetString());
        Assert.Equal(["26-000005"], (await Verwendung(client, "26-000008", "rueckwaerts")).GetProperty("gesperrte").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains("26-000002", (await Verwendung(client, "26-000006", "rueckwaerts")).GetProperty("rezyklatQuellen").EnumerateArray().Select(x => x.GetString()));
    }

    [DatenbankFact]
    public async Task Fertigungslos_zeigt_das_31_Zeugnis_der_Zukauf_Charge()
    {
        using var client = db.Client();
        var los = await Charge(client, "26-000014");
        var zeugnis = Assert.Single(los.GetProperty("zeugnisse").EnumerateArray());
        Assert.Equal(("A31", "26-000013", true), (zeugnis.GetProperty("zeugnis").GetProperty("art").GetString(), zeugnis.GetProperty("charge").GetString(), zeugnis.GetProperty("vonVorfahre").GetBoolean()));
        Assert.Equal("3.1 Abnahmeprüfzeugnis", zeugnis.GetProperty("zeugnis").GetProperty("artText").GetString());
        Assert.Equal(64.12m, Math.Round(los.GetProperty("eltern")[0].GetProperty("masseKg").GetDecimal(), 2)); // 6,5 m × 9,8646 kg/m
        Assert.Equal(52.5m, los.GetProperty("masseKg").GetDecimal());
        var zukauf = await Charge(client, "26-000013");
        Assert.Equal(("S-26-04417", "Umrechnung"), (zukauf.GetProperty("schmelze").GetString(), zukauf.GetProperty("masseHerkunft").GetString()));
    }

    [DatenbankFact]
    public async Task Rezyklatsperre_weist_Zuschnitt_ab_nennt_Mahlgut_und_laesst_Neuware_zu()
    {
        using var client = db.Client();
        var gesperrt = await Json(await client.GetAsync(U("/api/material/rezyklat/pruefung?charge=26-000006&vorgabe=KeinRezyklat")));
        Assert.False(gesperrt.GetProperty("zulaessig").GetBoolean());
        Assert.Contains("26-000002", gesperrt.GetProperty("ursachen").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains("20 % Rezyklat", gesperrt.GetProperty("begruendung").GetString(), StringComparison.Ordinal);
        var rein = await Json(await client.GetAsync(U("/api/material/rezyklat/pruefung?charge=26-000012&vorgabe=KeinRezyklat")));
        Assert.True(rein.GetProperty("zulaessig").GetBoolean());
        Assert.True((await Json(await client.GetAsync(U("/api/material/rezyklat/pruefung?artikel=30000001")))).GetProperty("zulaessig").GetBoolean());
        Assert.False((await Json(await client.GetAsync(U("/api/material/rezyklat/pruefung?artikel=30000003")))).GetProperty("zulaessig").GetBoolean());
        Assert.True((await Json(await client.GetAsync(U("/api/material/rezyklat/pruefung?charge=26-000006&vorgabe=Keine")))).GetProperty("zulaessig").GetBoolean());
        Assert.False((await Json(await client.GetAsync(U("/api/material/rezyklat/pruefung?charge=GIBTS-NICHT")))).GetProperty("zulaessig").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(U("/api/material/rezyklat/pruefung"))).StatusCode);
    }

    [DatenbankFact]
    public async Task Pressung_80_kg_Neuware_20_kg_Mahlgut_ergibt_20_Prozent_Mahlgut_aus_Neuware_100()
    {
        using var client = db.Client();
        await AnlegenAsync(client, Neu("T-GR-80", "10000001", "Zukauf", 80m, "KG"));
        await AnlegenAsync(client, Neu("T-MG-20", "10000005", "Mahlgut", 20m, "KG"));
        var pressung = await AnlegenAsync(client, Neu("T-PR-100", "30000003", "Pressung", 100m, "KG", ("T-GR-80", "Einsatz", 80m, "KG"), ("T-MG-20", "Einsatz", 20m, "KG")));
        Assert.Equal(20m, pressung.GetProperty("rezyklatAnteilProzent").GetDecimal());
        var zuschnitt = await AnlegenAsync(client, Neu("T-ZU-20", "30000003", "Zuschnitt", 10m, "KG", ("T-PR-100", "Teilung", 10m, "KG")));
        Assert.Equal(20m, zuschnitt.GetProperty("rezyklatAnteilProzent").GetDecimal());

        // Mahlgut aus reiner Neuware-Platte ⇒ 100 % (direkt zurückgeführter Anguss zählt als Rezyklat).
        var mahlgut = await AnlegenAsync(client, Neu("T-MG-REIN", "10000005", "Mahlgut", 5m, "KG", ("26-000011", "Einsatz", 5m, "KG")));
        Assert.Equal(100m, mahlgut.GetProperty("rezyklatAnteilProzent").GetDecimal());
        Assert.Equal("Mahlgut", mahlgut.GetProperty("rezyklatweg").GetProperty("art").GetString());

        // F10: ein Artikel Neuware (REIN) nimmt keine Charge mit Rezyklat an.
        using var f10 = await client.PostAsJsonAsync(U(C), Neu("T-ZU-REIN", "30000001", "Zuschnitt", 10m, "KG", ("T-PR-100", "Teilung", 10m, "KG")));
        Assert.Equal(HttpStatusCode.BadRequest, f10.StatusCode);
        Assert.Contains("Artikel 30000001 ist Neuware", Fehler(await Json(f10)), StringComparison.Ordinal);
        var zugang = Neu("T-ZU-RC", "30000001", "Zukauf", 10m, "KG");
        zugang["rezyklatAnteilProzent"] = 5m;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(U(C), zugang)).StatusCode);
    }

    [DatenbankFact]
    public async Task Ring_400_Eltern_mit_Kindern_409_Status_bleibt_aenderbar_Konflikt_und_Loeschen()
    {
        using var client = db.Client();
        var a = await AnlegenAsync(client, Neu("T-RING-A", "10000001", "Mischung", 10m, "KG"));
        await AnlegenAsync(client, Neu("T-RING-B", "10000001", "Mischung", 5m, "KG", ("T-RING-A", "Einsatz", 5m, "KG")));
        var id = a.GetProperty("id").GetGuid();

        var ring = Neu("T-RING-A", "10000001", "Mischung", 10m, "KG", ("T-RING-B", "Einsatz", 1m, "KG"));
        ring["version"] = 1;
        using var ringAntwort = await client.PutAsJsonAsync(U($"{C}/{id}"), ring);
        Assert.Equal(HttpStatusCode.BadRequest, ringAntwort.StatusCode);
        Assert.Contains("Ring", Fehler(await Json(ringAntwort)), StringComparison.Ordinal);
        var selbst = Neu("T-RING-A", "10000001", "Mischung", 10m, "KG", ("T-RING-A", "Einsatz", 1m, "KG"));
        selbst["version"] = 1;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(U($"{C}/{id}"), selbst)).StatusCode);

        var menge = Neu("T-RING-A", "10000001", "Mischung", 12m, "KG");
        menge["version"] = 1;
        using var fest = await client.PutAsJsonAsync(U($"{C}/{id}"), menge);
        Assert.Equal(HttpStatusCode.Conflict, fest.StatusCode);
        Assert.Contains("T-RING-B", (await Json(fest)).GetProperty("detail").GetString(), StringComparison.Ordinal);

        var sperren = Neu("T-RING-A", "10000001", "Mischung", 10m, "KG");
        (sperren["version"], sperren["status"], sperren["sperrgrund"]) = (1, "Gesperrt", "Feuchte zu hoch");
        using var gesperrt = await client.PutAsJsonAsync(U($"{C}/{id}"), sperren);
        Assert.Equal(HttpStatusCode.OK, gesperrt.StatusCode);
        var gesperrtJson = await Json(gesperrt);
        Assert.Equal(("Gesperrt", 2), (gesperrtJson.GetProperty("status").GetString(), gesperrtJson.GetProperty("version").GetInt32()));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(U($"{C}/{id}"), sperren)).StatusCode);
        var ohneGrund = Neu("T-RING-A", "10000001", "Mischung", 10m, "KG");
        (ohneGrund["version"], ohneGrund["status"]) = (2, "Gesperrt");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(U($"{C}/{id}"), ohneGrund)).StatusCode);

        var aenderungen = await Json(await client.GetAsync(U($"{C}/{id}/aenderungen")));
        Assert.Contains(aenderungen.EnumerateArray(), z => z.GetProperty("felder").EnumerateArray().Any(f => f.GetProperty("feld").GetString() == "Status" && f.GetProperty("neu").GetString() == "Gesperrt"));

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(U(C), Neu("T-RING-A", "10000001", "Mischung", 1m, "KG"))).StatusCode);
        using var mitKindern = await client.DeleteAsync(U($"{C}/{id}?version=2"));
        Assert.Equal(HttpStatusCode.Conflict, mitKindern.StatusCode);
        var b = await Charge(client, "T-RING-B");
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(U($"{C}/{b.GetProperty("id").GetGuid()}?version=1"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(U($"{C}/{id}?version=2"))).StatusCode);
    }

    [DatenbankFact]
    public async Task Rekursive_Abfrage_gleich_reiner_Funktion_fuer_jede_Demo_Charge()
    {
        using var client = db.Client();
        var liste = (await Json(await client.GetAsync(U(C)))).EnumerateArray().ToList();
        var details = new List<JsonElement>();
        foreach (var c in liste)
        {
            details.Add(await Json(await client.GetAsync(U($"{C}/{c.GetProperty("id").GetGuid()}"))));
        }
        var kanten = details.SelectMany(k => k.GetProperty("eltern").EnumerateArray().Select(e =>
            new Chargenkante(e.GetProperty("charge").GetProperty("id").GetGuid(), k.GetProperty("id").GetGuid(), e.GetProperty("menge").GetDecimal(), e.GetProperty("einheit").GetString()!, e.GetProperty("masseKg").GetDecimal()))).ToList();
        var nummer = details.ToDictionary(d => d.GetProperty("id").GetGuid(), d => d.GetProperty("nummer").GetString()!);
        Assert.True(kanten.Count >= 13);
        foreach (var d in details)
        {
            var id = d.GetProperty("id").GetGuid();
            foreach (var (richtung, rein) in new[] { ("rueckwaerts", Genealogie.Rueckwaerts(id, kanten)), ("vorwaerts", Genealogie.Vorwaerts(id, kanten)) })
            {
                var sql = (await Json(await client.GetAsync(U($"{C}/{id}/verwendung?richtung={richtung}")))).GetProperty("knoten").EnumerateArray()
                    .Select(k => (k.GetProperty("charge").GetProperty("nummer").GetString(), k.GetProperty("ebene").GetInt32(), k.GetProperty("ueber").GetString(), k.GetProperty("masseKg").GetDecimal()))
                    .Order().ToList();
                var erwartet = rein.Knoten.Select(k => ((string?)nummer[k.Charge], k.Ebene, (string?)nummer[k.Ueber], k.MasseKg)).Order().ToList();
                Assert.Equal(erwartet, sql);
            }
        }
    }

    [DatenbankFact]
    public async Task Tiefe_50_wird_als_abgeschnitten_gemeldet()
    {
        using var client = db.Client();
        await AnlegenAsync(client, Neu("T-T-00", "10000001", "Zukauf", 1m, "KG"));
        for (var i = 1; i <= 51; i++)
        {
            await AnlegenAsync(client, Neu($"T-T-{i:00}", "10000001", "Mischung", 1m, "KG", ($"T-T-{i - 1:00}", "Einsatz", 1m, "KG")));
        }
        var tief = await Verwendung(client, "T-T-51", "rueckwaerts");
        Assert.True(tief.GetProperty("abgeschnitten").GetBoolean());
        Assert.Equal(50, tief.GetProperty("knoten").EnumerateArray().Max(k => k.GetProperty("ebene").GetInt32()));
        Assert.False((await Verwendung(client, "T-T-50", "rueckwaerts")).GetProperty("abgeschnitten").GetBoolean());
    }

    [DatenbankFact]
    public async Task Masse_aus_Mass_und_Dichte_Zeichnungsindex_und_Feldfehler()
    {
        using var client = db.Client();
        // Zuschnitt auf dem Plattenartikel: ohne eigene Maße zählte er als ganze Platte (400), mit Maßen L × B × d × ρ (nicht gewogen).
        using var ohneMasse = await client.PostAsJsonAsync(U(C), Neu("T-M-ZU", "30000003", "Zuschnitt", 2m, "STK"));
        Assert.Equal(HttpStatusCode.BadRequest, ohneMasse.StatusCode);
        Assert.Contains("Länge und Breite", (await Json(ohneMasse)).GetProperty("errors").GetProperty("laengeMm")[0].GetString(), StringComparison.Ordinal);
        var mitMass = Neu("T-M-ZU", "30000003", "Mischung", 2m, "STK");
        (mitMass["laengeMm"], mitMass["breiteMm"], mitMass["masseKg"]) = (1000m, 500m, 20m);
        using var gewogen = await client.PostAsJsonAsync(U(C), mitMass);
        Assert.Contains("aus Maß und Dichte berechnet (18,6 kg)", (await Json(gewogen)).GetProperty("errors").GetProperty("masseKg")[0].GetString(), StringComparison.Ordinal);
        mitMass.Remove("masseKg");
        var zuschnitt = await AnlegenAsync(client, mitMass);
        Assert.Equal((18.6m, 20m), (zuschnitt.GetProperty("masseKg").GetDecimal(), zuschnitt.GetProperty("dickeMm").GetDecimal())); // 2 × 1000 × 500 × 20 × 0,93 ÷ 10⁶
        Assert.Equal(100m, zuschnitt.GetProperty("rezyklatAnteilProzent").GetDecimal()); // Kennzeichen Rezyklat ohne Eltern

        // Zeichnungsteil: Index Pflicht (Vorschlag = aktueller), nur freigegebene; andere Artikel haben keinen Index.
        var teil = await AnlegenAsync(client, Neu("T-M-TEIL", "50000001", "Fertigungslos", 100m, "STK"));
        Assert.Equal(("B", 3.24m), (teil.GetProperty("artikelIndex").GetString(), teil.GetProperty("masseKg").GetDecimal()));
        var inArbeit = Neu("T-M-TEIL2", "50000001", "Fertigungslos", 1m, "STK");
        inArbeit["artikelIndex"] = "C";
        Assert.Contains("nicht freigegeben", Fehler(await Json(await client.PostAsJsonAsync(U(C), inArbeit))), StringComparison.Ordinal);
        inArbeit["artikelIndex"] = "A";
        Assert.Equal("A", (await AnlegenAsync(client, inArbeit)).GetProperty("artikelIndex").GetString());
        var ohneZeichnung = Neu("T-M-X", "10000001", "Zukauf", 1m, "KG");
        ohneZeichnung["artikelIndex"] = "A";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(U(C), ohneZeichnung)).StatusCode);
        using var zukaufMitEltern = await client.PostAsJsonAsync(U(C), Neu("T-M-Y", "10000001", "Zukauf", 1m, "KG", ("26-000001", "Einsatz", 1m, "KG")));
        Assert.Contains("Zukauf", Fehler(await Json(zukaufMitEltern)), StringComparison.Ordinal);
        // Chargen nur bei Bedarf: Flachstahl ohne Schalter „Chargenpflichtig“ bekommt keine.
        Assert.Contains("nicht chargenpflichtig", Fehler(await Json(await client.PostAsJsonAsync(U(C), Neu("T-M-FL", "20000002", "Zukauf", 6m, "M")))), StringComparison.Ordinal);
        Assert.Contains("gibt es für diesen Mandanten nicht", Fehler(await Json(await client.PostAsJsonAsync(U(C), Neu("T-M-Z", "999999", "Zukauf", 1m, "KG")))), StringComparison.Ordinal);
        // Ohne Nummer gibt es den Vorschlag JJ-NNNNNN.
        var ohneNummer = Neu("", "10000001", "Zukauf", 1m, "KG");
        Assert.Matches(@"^\d\d-\d{6}$", (await AnlegenAsync(client, ohneNummer)).GetProperty("nummer").GetString()!);
    }

    [DatenbankFact]
    public async Task Zeugnis_anlegen_doppelt_unbekannte_Charge_aendern_loeschen()
    {
        using var client = db.Client();
        await AnlegenAsync(client, Neu("T-Z-1", "20000001", "Zukauf", 6m, "M"));
        var neu = new JsonObject { ["art"] = "A31", ["nummer"] = "T-31-1", ["aussteller"] = "Werk (Test)", ["datum"] = "2026-12-01", ["chargen"] = new JsonArray("T-Z-1") };
        using var angelegt = await client.PostAsJsonAsync(U("/api/material/zeugnisse"), neu);
        Assert.Equal(HttpStatusCode.Created, angelegt.StatusCode);
        var z = await Json(angelegt);
        Assert.Equal(["T-Z-1"], z.GetProperty("chargen").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(U("/api/material/zeugnisse"), neu)).StatusCode);
        var unbekannt = new JsonObject { ["art"] = "A31", ["nummer"] = "T-31-2", ["aussteller"] = "Werk (Test)", ["chargen"] = new JsonArray("GIBTS-NICHT") };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(U("/api/material/zeugnisse"), unbekannt)).StatusCode);
        Assert.Single((await Charge(client, "T-Z-1")).GetProperty("zeugnisse").EnumerateArray());

        var id = z.GetProperty("id").GetGuid();
        var aenderung = new JsonObject { ["art"] = "A32", ["nummer"] = "T-31-1", ["aussteller"] = "Werk (Test)", ["dokument"] = "ablage/t-31-1.pdf", ["chargen"] = new JsonArray("T-Z-1"), ["version"] = 1 };
        using var geaendert = await client.PutAsJsonAsync(U($"/api/material/zeugnisse/{id}"), aenderung);
        Assert.Equal(HttpStatusCode.OK, geaendert.StatusCode);
        Assert.Equal("A32", (await Json(geaendert)).GetProperty("art").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(U($"/api/material/zeugnisse/{id}"), aenderung)).StatusCode);
        Assert.NotEmpty((await Json(await client.GetAsync(U($"/api/material/zeugnisse/{id}/aenderungen")))).EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(U($"/api/material/zeugnisse/{id}?version=2"))).StatusCode);
        Assert.Empty((await Charge(client, "T-Z-1")).GetProperty("zeugnisse").EnumerateArray());
    }

    [DatenbankFact]
    public async Task Artikel_mit_Chargen_nicht_loeschbar_Basiseinheit_fest()
    {
        using var client = db.Client();
        var artikel = (await Json(await client.GetAsync(U("/api/material/artikel?nummer=10000005")))).EnumerateArray().Single();
        using var loeschen = await client.DeleteAsync(U($"/api/material/artikel/{artikel.GetProperty("id").GetGuid()}"));
        Assert.Equal(HttpStatusCode.Conflict, loeschen.StatusCode);
        Assert.Contains("26-000002", (await Json(loeschen)).GetProperty("detail").GetString(), StringComparison.Ordinal);

        var aenderung = JsonNode.Parse(artikel.GetRawText())!.AsObject();
        aenderung["basiseinheit"] = "G";
        aenderung["lagereinheit"] = "G";
        aenderung["einheiten"] = new JsonArray();
        using var basis = await client.PutAsJsonAsync(U($"/api/material/artikel/{artikel.GetProperty("id").GetGuid()}"), aenderung);
        Assert.Equal(HttpStatusCode.BadRequest, basis.StatusCode);
        Assert.Contains("Basiseinheit", Fehler(await Json(basis)), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Mandanten_getrennt_und_Nur_lesen_darf_nicht_schreiben()
    {
        await db.MandantAnlegenAsync("903");
        using var fremd = db.Client("903");
        Assert.Empty((await Json(await fremd.GetAsync(U(C)))).EnumerateArray());
        Assert.False((await Json(await fremd.GetAsync(U("/api/material/rezyklat/pruefung?charge=26-000001")))).GetProperty("zulaessig").GetBoolean());

        using var lesen = db.Factory.Als(Systemrollen.NurLesen);
        Assert.NotEmpty((await Json(await lesen.GetAsync(U(C)))).EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, (await lesen.GetAsync(U("/api/material/rezyklat/pruefung?charge=26-000006"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lesen.PostAsJsonAsync(U(C), Neu("T-L-1", "10000001", "Zukauf", 1m, "KG"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lesen.GetAsync(U($"{C}/vorschlag"))).StatusCode);
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        var c = (await Json(await kalkulator.GetAsync(U($"{C}?nummer=26-000001")))).EnumerateArray().Single();
        Assert.Equal(HttpStatusCode.Forbidden, (await kalkulator.DeleteAsync(U($"{C}/{c.GetProperty("id").GetGuid()}")))
            .StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await kalkulator.PostAsJsonAsync(U("/api/material/zeugnisse"), new { art = "A31" })).StatusCode);
        var vorschlag = await Json(await db.Client().GetAsync(U($"{C}/vorschlag")));
        Assert.Matches(@"^\d\d-\d{6}$", vorschlag.GetProperty("nummer").GetString()!);
    }
}

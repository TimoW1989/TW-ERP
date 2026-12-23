using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Contracts;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Vorgang;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Vertrieb ändert Mengen, Kalkulator rechnet nach, gegen PostgreSQL: Weg über beide Rollen, Rücknahme, gleichzeitiges Arbeiten, neue Fassung mit neuen Angaben,
/// ungeprüfter Werkstoff, Verträge. Preise von Hand: (Fertigung 30 + m € + Material m × 1 € × 1,08) × 1,15 × 1,12 / 0,98 / m, also
/// 10 Stk 6,68 €; 50 Stk 3,52 €; 80 Stk 3,23 €; 200 Stk 2,93 €.
/// </summary>
public sealed class NachkalkulationDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string K = "/api/kalkulation";
    private const string N = K + "/anfragen";

    private static readonly int[] Mengen = [10, 50, 200];
    private static readonly int[] Neu = [80, 200];

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(antwort.StatusCode == erwartet, $"{antwort.RequestMessage!.Method} {antwort.RequestMessage.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Get(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.GetAsync(U(pfad)), erwartet);

    private static async Task<JsonNode> Post(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PostAsJsonAsync(U(pfad), inhalt), erwartet);

    private static async Task<JsonNode> Put(HttpClient c, string pfad, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => await Lies(await c.PutAsJsonAsync(U(pfad), inhalt), erwartet);

    private static string? T(JsonNode? n, string feld) => n?[feld]?.ToString();

    private static int I(JsonNode? n, string feld) => n![feld]!.GetValue<int>();

    private static bool B(JsonNode? n, string feld) => n![feld]!.GetValue<bool>();

    private static List<JsonNode> L(JsonNode? n, string feld) => [.. n![feld]!.AsArray().Select(x => x!)];

    private static JsonNode Pos(JsonNode mappe, int nummer = 1) => L(mappe, "positionen").Single(p => I(p, "position") == nummer);

    private static string Aenderungen(JsonNode? n) => string.Join("; ", L(n, "aenderungen").Select(a => $"{T(a, "was")} {T(a, "alt")} → {T(a, "neu")}"));

    private async Task<HttpClient> Angemeldet(string name, string passwort)
    {
        var client = db.Anonym();
        using var antwort = await client.PostAsJsonAsync(U("/api/system/anmeldung"), new { anmeldename = name, passwort });
        Assert.True(antwort.IsSuccessStatusCode, $"{name}: {antwort.StatusCode}");
        return client;
    }

    private Task<HttpClient> Vertrieb() => Angemeldet("demo.vertrieb", "Demo-Vertrieb-900!");

    private Task<HttpClient> Kalkulator() => Angemeldet("demo.kalkulator", "Demo-Kalkulator-900!");

    private static async Task<JsonNode> Anfrage(HttpClient c, string kennung, int positionen = 1, string? werkstoff = "C45") => (await Post(c, N, new
    {
        kopf = new { kunde = $"{kennung} GmbH", staffelmengen = Mengen, hauptmenge = 50 },
        zeilen = Enumerable.Range(1, positionen).Select(i => new { zeichnungsnummer = $"{kennung}-{i}", index = "A", bezeichnung = "Distanzbuchse", werkstoff, verfahren = "drehteil" }),
    }, HttpStatusCode.Created))["anfrage"]!;

    private static Task<JsonNode> Mappe(HttpClient c, JsonNode mappe) => Get(c, $"{N}/{I(mappe, "nummer")}");

    private static object Zuschnitt(string werkstoff = "1.0503", decimal preis = 1.35m, bool beigestellt = false) =>
        new { bezeichnung = "Rundstahl", art = "Zuschnitt", werkstoff, form = "StangeRund", mass1 = 60, laenge = 183, dichteGcm3 = 7.85m, einheit = "KG", preisEuro = preis, preisherkunft = "Richtpreis", beigestellt };

    /// <summary>Drehteil mit den Vorgaben der Position; ohne <paramref name="material"/> 1 € pauschal je Stück.</summary>
    private static async Task<JsonNode> Kalkulieren(HttpClient c, JsonNode mappe, int position = 1, object? material = null)
    {
        var p = Pos(mappe, position);
        return await Post(c, $"{K}?anfrageposition={T(p, "id")}", new
        {
            bezeichnung = T(p, "bezeichnung"),
            losgroesse = I(p["vorgabe"], "hauptmenge"),
            materialeinzelkostenJeStueck = material is null ? 1m : 0m,
            arbeitsgaenge = new[] { new { nummer = "0010", bezeichnung = "Drehen", ruestzeitMin = 30m, stueckzeitMin = 1m, maschinensatzEuro = 30m, lohnsatzEuro = 30m } },
            einmalkosten = Array.Empty<object>(),
            saetze = Array.Empty<object>(),
            materialpositionen = material is null ? [] : new[] { material },
            teil = new { artikel = T(p, "artikel"), index = T(p, "index") },
            staffelmengen = p["vorgabe"]!["staffelmengen"],
        }, HttpStatusCode.Created);
    }

    private static Task<JsonNode> Freigeben(HttpClient c, JsonNode k, string? grund = null, HttpStatusCode erwartet = HttpStatusCode.OK, bool bestaetigt = false) =>
        Post(c, $"{K}/{T(k, "id")}/freigeben", new { version = I(k, "version"), grund, bestaetigt }, erwartet);

    /// <summary>Position sichern wie der Dialog „Angaben und Mengen“.</summary>
    private static Task<JsonNode> Sichern(HttpClient c, JsonNode mappe, int[]? mengen, int? haupt = null, int position = 1, string? bemerkung = null, string? werkstoff = null, bool? beigestellt = null, string? index = null,
        HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        var p = Pos(mappe, position);
        return Put(c, $"{N}/{T(mappe, "id")}/positionen/{T(p, "id")}", new
        {
            version = I(p, "version"),
            bezeichnung = T(p, "bezeichnung"),
            werkstoff = werkstoff ?? T(p, "werkstoff"),
            oberflaeche = T(p, "oberflaeche"),
            bemerkung,
            eigen = mengen is null ? null : new { staffelmengen = mengen, hauptmenge = haupt ?? mengen[0] },
            beigestellt,
            index,
        }, erwartet);
    }

    private static object Auf(JsonNode mappe, params int[] positionen) =>
        new { positionen = (positionen.Length == 0 ? [1] : positionen).Select(n => new { id = T(Pos(mappe, n), "id"), version = I(Pos(mappe, n), "version") }) };

    private static Task<JsonNode> Anfragen(HttpClient c, JsonNode mappe, HttpStatusCode erwartet = HttpStatusCode.OK, params int[] positionen) =>
        Post(c, $"{N}/{T(mappe, "id")}/nachkalkulation", Auf(mappe, positionen), erwartet);

    private static Task<JsonNode> Ruecknahme(HttpClient c, JsonNode mappe, HttpStatusCode erwartet = HttpStatusCode.OK) => Post(c, $"{N}/{T(mappe, "id")}/nachkalkulation/ruecknahme", Auf(mappe), erwartet);

    private static string Pfad(JsonNode mappe) => $"{N}/{T(mappe, "id")}/positionen/{T(Pos(mappe), "id")}/nachkalkulation";

    private static object Uebernahme(JsonNode vergleich) =>
        new { version = I(vergleich, "version"), kalkulation = T(vergleich["grundlage"], "id"), kalkulationsversion = I(vergleich["grundlage"], "zeilenversion") };

    private async Task<List<JsonNode>> Aufgaben(HttpClient c, JsonNode mappe, string typ)
    {
        await db.Factory.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);
        var alle = L(await Get(c, "/api/vorgang/aufgaben?sicht=Gruppe&seitengroesse=200"), "zeilen").Concat(L(await Get(c, "/api/vorgang/aufgaben?sicht=Meine&seitengroesse=200"), "zeilen"));
        return [.. alle.Where(a => T(a, "typ") == typ && a.ToJsonString().Contains(T(mappe, "nummer")!, StringComparison.Ordinal)).DistinctBy(a => T(a, "id"))];
    }

    private async Task<(HttpClient Vertrieb, HttpClient Kalkulator, JsonNode Mappe, JsonNode Kalkulation)> Freigegeben(string kennung, object? material = null)
    {
        var (vertrieb, kalkulator) = (await Vertrieb(), await Kalkulator());
        var m = await Anfrage(vertrieb, kennung);
        var k = await Freigeben(kalkulator, await Kalkulieren(kalkulator, m, material: material));
        return (vertrieb, kalkulator, await Mappe(vertrieb, m), k);
    }

    [DatenbankFact]
    public async Task Vom_Vertrieb_zum_Kalkulator_und_zurueck()
    {
        var (vertrieb, kalkulator, m, k) = await Freigegeben("NW");
        using var _ = vertrieb;
        using var __ = kalkulator;
        Assert.Null(Pos(m)["nachkalkulation"]);

        m = await Sichern(vertrieb, m, Neu);
        var n = Pos(m)["nachkalkulation"]!;
        Assert.Equal("Mengen 10 / 50 / 200 Stk → 80 / 200 Stk", Aenderungen(n));
        Assert.Equal(("Freigegeben", null, true), (T(Pos(m), "status"), T(n, "stand"), B(n, "anfragbar")));
        Assert.Equal(T(Pos(m), "bearbeiter"), T(n["vorschlag"], "bearbeiter"));

        m = await Anfragen(vertrieb, m);
        n = Pos(m)["nachkalkulation"]!;
        Assert.Equal(("Offen", "Angefragt", true), (T(Pos(m), "status"), T(n, "stand"), B(n, "ruecknehmbar")));
        // Der freigegebene Preis gilt bis zur neuen Fassung weiter, steht aber nicht mehr als Preis der angefragten Menge da.
        Assert.Equal((null, 50, 3.52m), (Pos(m)["preis"], I(n["bisher"], "menge"), n["bisher"]!["preisJePreiseinheit"]!.GetValue<decimal>()));
        // Kosten sind für den Vertrieb nirgends in der Antwort.
        Assert.DoesNotContain("kosten", m.ToJsonString(), StringComparison.OrdinalIgnoreCase);

        var aufgabe = Assert.Single(await Aufgaben(kalkulator, m, "kalkulation.anfrage.nachkalkulation"));
        Assert.Contains("Pos. 1: Mengen 10 / 50 / 200 Stk → 80 / 200 Stk", T(aufgabe, "text"), StringComparison.Ordinal);
        Assert.Contains($"KA22 {I(m, "nummer")}/1", aufgabe.ToJsonString(), StringComparison.Ordinal);

        // Der Vergleich ist Sache der Kalkulation.
        await Get(vertrieb, Pfad(m), HttpStatusCode.Forbidden);
        var v = await Get(kalkulator, Pfad(m));
        Assert.True(B(v, "offen") && B(v, "nurMengen"));
        Assert.Empty(L(v, "pruefen"));
        Assert.Equal(["10 6.68 ", "50 3.52 ", "80  3.23", "200 2.93 2.93"], L(v, "preise").Select(p => $"{T(p, "menge")} {T(p, "alt")} {T(p, "neu")}"));

        var neu = await Post(kalkulator, Pfad(m) + "/uebernehmen", Uebernahme(v), HttpStatusCode.Created);
        Assert.Equal((I(k, "nummer"), 2, 80, "[200]"), (I(neu, "nummer"), I(neu["fassung"], "versionsnummer"), I(neu["auftrag"], "losgroesse"), neu["auftrag"]!["staffelmengen"]!.ToJsonString()));
        Assert.Equal(k["auftrag"]!["arbeitsgaenge"]!.ToJsonString(), neu["auftrag"]!["arbeitsgaenge"]!.ToJsonString());
        m = await Mappe(vertrieb, m);
        Assert.Equal(("InArbeit", "Begonnen", false), (T(Pos(m), "status"), T(Pos(m)["nachkalkulation"], "stand"), B(Pos(m)["nachkalkulation"], "ruecknehmbar")));
        // Alt gegen neu bleibt nebeneinander stehen, bis frei ist.
        Assert.Equal((false, 1, 4), (B(v = await Get(kalkulator, Pfad(m)), "offen"), I(v, "altVersion"), L(v, "preise").Count));

        await Freigeben(kalkulator, neu);
        m = await Mappe(vertrieb, m);
        n = Pos(m)["nachkalkulation"]!;
        Assert.Equal(("Freigegeben", "Freigegeben", 2, 3.23m), (T(Pos(m), "status"), T(n, "stand"), I(n, "version"), Pos(m)["preis"]!["preisJePreiseinheit"]!.GetValue<decimal>()));
        Assert.Empty(await Aufgaben(kalkulator, m, "kalkulation.anfrage.nachkalkulation"));
        Assert.Contains($"Pos. 1 (Kalkulation {I(k, "nummer")}/2)", T(Assert.Single(await Aufgaben(vertrieb, m, "kalkulation.anfrage.fassung")), "text"), StringComparison.Ordinal);
        // Die alte Fassung steht unverändert da.
        var alt = await Get(kalkulator, $"{K}/{T(k, "id")}");
        Assert.Equal(("Abgeloest", k["ergebnis"]!.ToJsonString()), (T(alt["fassung"], "status"), alt["ergebnis"]!.ToJsonString()));
    }

    [DatenbankFact]
    public async Task Texte_und_vorhandene_Mengen_loesen_nichts_aus_die_Anfrage_als_Ganzes_schon()
    {
        var (vertrieb, kalkulator, m, _) = await Freigegeben("NT");
        using var _1 = vertrieb;
        using var _2 = kalkulator;
        m = await Sichern(vertrieb, m, null, bemerkung: "Bitte mit Werkszeugnis");
        Assert.Null(Pos(m)["nachkalkulation"]);
        m = await Sichern(vertrieb, m, [10, 200], 200);
        Assert.Null(Pos(m)["nachkalkulation"]);
        await Anfragen(vertrieb, m, HttpStatusCode.Conflict);

        m = await Sichern(vertrieb, m, null);
        m = await Put(vertrieb, $"{N}/{T(m, "id")}", new { version = I(m, "version"), kopf = new { kunde = T(m, "kunde"), staffelmengen = Neu, hauptmenge = 80 } });
        Assert.Equal("Mengen 10 / 50 / 200 Stk → 80 / 200 Stk", Aenderungen(Pos(m)["nachkalkulation"]));
        m = await Anfragen(vertrieb, m);
        // Der Vertrieb stellt die Anfrage selbst zurück: Es ist nichts mehr zu tun.
        m = await Put(vertrieb, $"{N}/{T(m, "id")}", new { version = I(m, "version"), kopf = new { kunde = T(m, "kunde"), staffelmengen = Mengen, hauptmenge = 50 } });
        Assert.Equal(("Freigegeben", null), (T(Pos(m), "status"), Pos(m)["nachkalkulation"]));
        Assert.Empty(await Aufgaben(kalkulator, m, "kalkulation.anfrage.nachkalkulation"));
    }

    [DatenbankFact]
    public async Task Ruecknahme_nur_solange_der_Kalkulator_nicht_begonnen_hat()
    {
        var (vertrieb, kalkulator, m, _) = await Freigegeben("NR");
        using var _1 = vertrieb;
        using var _2 = kalkulator;
        m = await Anfragen(vertrieb, await Sichern(vertrieb, m, Neu, werkstoff: "42CrMo4"));
        Assert.Contains("Werkstoff C45 → 42CrMo4", Aenderungen(Pos(m)["nachkalkulation"]), StringComparison.Ordinal);
        m = await Ruecknahme(vertrieb, m);
        Assert.Equal(("Freigegeben", null, "C45", "[10,50,200]", null), (T(Pos(m), "status"), Pos(m)["nachkalkulation"], T(Pos(m), "werkstoff"), Pos(m)["vorgabe"]!["staffelmengen"]!.ToJsonString(), Pos(m)["eigen"]));

        m = await Anfragen(vertrieb, await Sichern(vertrieb, m, Neu));
        var v = await Get(kalkulator, Pfad(m));
        var neu = await Post(kalkulator, Pfad(m) + "/uebernehmen", Uebernahme(v), HttpStatusCode.Created);
        // Der Vertrieb hat noch den alten Stand vor sich, danach den neuen: beide Male eine klare Antwort.
        Assert.Contains("neu laden", T(await Ruecknahme(vertrieb, m, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        Assert.Contains("schon nach", T(await Ruecknahme(vertrieb, await Mappe(vertrieb, m), HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        // Verwirft der Kalkulator die angefangene Fassung, ist die Nachkalkulation wieder offen und zurücknehmbar.
        await Post(kalkulator, $"{K}/{T(neu, "id")}/verwerfen", new { version = I(neu, "version"), grund = "Neu ansetzen" });
        m = await Mappe(vertrieb, m);
        Assert.Equal(("Offen", "Angefragt"), (T(Pos(m), "status"), T(Pos(m)["nachkalkulation"], "stand")));
        Assert.True(B(await Get(kalkulator, Pfad(m)), "offen"));
        Assert.Equal("Freigegeben", T(Pos(await Ruecknahme(vertrieb, m)), "status"));
    }

    [DatenbankFact]
    public async Task Gleichzeitig_zuruecknehmen_und_uebernehmen_gewinnt_genau_einer()
    {
        var (vertrieb, kalkulator, m, _) = await Freigegeben("NG");
        using var _1 = vertrieb;
        using var _2 = kalkulator;
        for (var i = 0; i < 4; i++)
        {
            m = await Anfragen(vertrieb, await Sichern(vertrieb, m, [80 + i, 200]));
            var v = await Get(kalkulator, Pfad(m));
            var beide = await Task.WhenAll(vertrieb.PostAsJsonAsync(U($"{N}/{T(m, "id")}/nachkalkulation/ruecknahme"), Auf(m)), kalkulator.PostAsJsonAsync(U(Pfad(m) + "/uebernehmen"), Uebernahme(v)));
            Assert.Single(beide, a => a.StatusCode == HttpStatusCode.Conflict);
            m = await Mappe(vertrieb, m);
            if (beide[1].IsSuccessStatusCode)
            {
                Assert.Equal("Begonnen", T(Pos(m)["nachkalkulation"], "stand"));
                await Freigeben(kalkulator, JsonNode.Parse(await beide[1].Content.ReadAsStringAsync())!);
                m = await Mappe(vertrieb, m);
            }
            Assert.Equal("Freigegeben", T(Pos(m), "status"));
            Array.ForEach(beide, a => a.Dispose());
        }
    }

    [DatenbankFact]
    public async Task Aendert_der_Vertrieb_waehrend_der_Kalkulator_rechnet_geht_die_Freigabe_nur_bewusst()
    {
        var (vertrieb, kalkulator, m, _) = await Freigegeben("NA");
        using var _1 = vertrieb;
        using var _2 = kalkulator;
        m = await Anfragen(vertrieb, await Sichern(vertrieb, m, Neu));
        var v = await Get(kalkulator, Pfad(m));
        var neu = await Post(kalkulator, Pfad(m) + "/uebernehmen", Uebernahme(v), HttpStatusCode.Created);
        m = await Sichern(vertrieb, await Mappe(vertrieb, m), [90, 200]);
        // Mit dem alten Stand übernehmen geht nicht mehr.
        await Post(kalkulator, Pfad(m) + "/uebernehmen", Uebernahme(v), HttpStatusCode.Conflict);

        var abgelehnt = await Freigeben(kalkulator, neu, erwartet: HttpStatusCode.BadRequest);
        Assert.Contains("nach dieser Kalkulation geändert: Mengen 80 / 200 Stk → 90 / 200 Stk", abgelehnt["errors"]!["grund"]![0]!.ToString(), StringComparison.Ordinal);

        // Noch einmal übernehmen ändert die Version in Arbeit, statt eine dritte anzulegen.
        v = await Get(kalkulator, Pfad(m));
        Assert.Equal((true, 1), (B(v, "offen"), I(v, "altVersion")));
        neu = await Post(kalkulator, Pfad(m) + "/uebernehmen", Uebernahme(v));
        Assert.Equal((2, 90), (I(neu["fassung"], "versionsnummer"), I(neu["auftrag"], "losgroesse")));
        Assert.Empty(L(neu["fassung"], "freigabewarnungen"));
        await Freigeben(kalkulator, neu);
    }

    [DatenbankFact]
    public async Task Neue_Version_aus_KA02_nimmt_die_neuen_Mengen()
    {
        var (vertrieb, kalkulator, m, k) = await Freigegeben("NV");
        using var _1 = vertrieb;
        using var _2 = kalkulator;
        await Sichern(vertrieb, m, Neu);
        var neu = await Post(kalkulator, $"{K}/{T(k, "id")}/neue-version", new { version = I(k, "version") + 1, grund = "Neue Mengen" }, HttpStatusCode.Created);
        Assert.Equal((80, 3.23m), (I(neu["auftrag"], "losgroesse"), neu["ergebnis"]!["preisJePreiseinheit"]!.GetValue<decimal>()));
        Assert.Equal("Begonnen", T(Pos(await Mappe(vertrieb, m))["nachkalkulation"], "stand"));
        await Freigeben(kalkulator, neu);
        // Auch ohne Auftrag erfährt der Vertrieb das Ergebnis.
        Assert.Single(await Aufgaben(vertrieb, m, "kalkulation.anfrage.fassung"));
        // Ohne geänderte Anfrage bleibt die Staffel, wie sie war.
        var dritte = await Post(kalkulator, $"{K}/{T(neu, "id")}/neue-version", new { version = 1, grund = "Prüfen" }, HttpStatusCode.Created);
        Assert.Equal(80, I(dritte["auftrag"], "losgroesse"));
    }

    [DatenbankFact]
    public async Task Kalkulierte_Position_ohne_Freigabe_wird_selbst_geaendert()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var m = await Anfrage(vertrieb, "NK");
        await Kalkulieren(kalkulator, m);
        m = await Mappe(kalkulator, m);
        m = await Post(kalkulator, $"{N}/{T(m, "id")}/positionen/aktion", new { aktion = "Kalkuliert", positionen = new[] { new { id = T(Pos(m), "id"), version = I(Pos(m), "version") } } });
        m = await Anfragen(vertrieb, await Sichern(vertrieb, m, Neu));
        Assert.Equal(("InArbeit", "Angefragt"), (T(Pos(m), "status"), T(Pos(m)["nachkalkulation"], "stand")));
        Assert.Equal("Kalkuliert", T(Pos(m = await Ruecknahme(vertrieb, m)), "status"));

        m = await Anfragen(vertrieb, await Sichern(vertrieb, m, Neu));
        var neu = await Post(kalkulator, Pfad(m) + "/uebernehmen", Uebernahme(await Get(kalkulator, Pfad(m))));
        Assert.Equal((1, 80), (I(neu["fassung"], "versionsnummer"), I(neu["auftrag"], "losgroesse")));
        await Freigeben(kalkulator, neu);
        Assert.Equal(("Freigegeben", 1), (T(Pos(m = await Mappe(vertrieb, m)), "status"), I(Pos(m)["nachkalkulation"], "version")));
    }

    /// <summary>π/4 × 6² cm² × 18,3 cm × 7,85 g/cm³ = 4,06175 kg je Stück.</summary>
    [DatenbankFact]
    public async Task Werkstoff_Index_und_Beistellung_gehen_in_die_neue_Fassung_ueber()
    {
        var (vertrieb, kalkulator, m, _) = await Freigegeben("NM", Zuschnitt());
        using var _1 = vertrieb;
        using var _2 = kalkulator;
        await Put(kalkulator, K + "/richtpreise/1.7225", new { preisEuro = 1.90m, stand = (string?)null, version = 0 });
        await Sichern(vertrieb, m, null, index: "offen", erwartet: HttpStatusCode.BadRequest);
        m = await Sichern(vertrieb, m, null, werkstoff: "42CrMo4", index: "B");
        Assert.Equal("Index A → B; Werkstoff C45 → 42CrMo4", Aenderungen(Pos(m)["nachkalkulation"]));
        m = await Anfragen(vertrieb, m);
        var v = await Get(kalkulator, Pfad(m));
        Assert.False(B(v, "nurMengen"));
        Assert.Equal(2, L(v, "pruefen").Count);
        var neu = await Post(kalkulator, Pfad(m) + "/uebernehmen", Uebernahme(v), HttpStatusCode.Created);
        var material = Assert.Single(L(neu["auftrag"], "materialpositionen"));
        Assert.Equal(("1.7225", 1.90m, "B"), (T(material, "werkstoff"), material["preisEuro"]!.GetValue<decimal>(), T(neu["auftrag"]!["teil"], "index")));
        // 50 × 4,06175 kg × 1,90 €/kg = 385,866 €
        Assert.Equal(385.87m, decimal.Round(L(neu["ergebnis"], "material")[0]["kostenJeLos"]!.GetValue<decimal>(), 2));
        Assert.Empty(L(neu["fassung"], "freigabewarnungen"));
        await Freigeben(kalkulator, neu);

        m = await Sichern(vertrieb, await Mappe(vertrieb, m), null, beigestellt: true);
        Assert.Equal("Beistellung von uns beschafft → vom Kunden beigestellt", Aenderungen(Pos(m)["nachkalkulation"]));
        neu = await Post(kalkulator, Pfad(m) + "/uebernehmen", Uebernahme(await Get(kalkulator, Pfad(m))), HttpStatusCode.Created);
        // Ohne Material: 80 € × 1,3142857 / 50 = 2,10 €
        Assert.Equal((true, 2.10m), (B(L(neu["auftrag"], "materialpositionen")[0], "beigestellt"), neu["ergebnis"]!["preisJePreiseinheit"]!.GetValue<decimal>()));
    }

    [DatenbankFact]
    public async Task Unbekannter_Werkstoff_verlangt_eine_Bestaetigung_bis_er_zugeordnet_ist()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var m = await Anfrage(vertrieb, "NU", 2, "Sonderguss XQ 17");
        var k = await Kalkulieren(kalkulator, m, 1, Zuschnitt());
        var hinweis = Assert.Single(L(k["fassung"], "freigabehinweise"));
        Assert.StartsWith("Werkstoff der Anfrage konnte nicht geprüft werden: „Sonderguss XQ 17“", T(hinweis, "text"), StringComparison.Ordinal);
        Assert.Equal(T(Pos(m), "artikel"), T(hinweis, "artikel"));
        Assert.Empty(L(k["fassung"], "freigabewarnungen"));
        Assert.Single(L(await Get(kalkulator, $"{K}/{T(k, "id")}/freigabevorschau"), "hinweise"));
        Assert.NotNull((await Freigeben(kalkulator, k, erwartet: HttpStatusCode.BadRequest))["errors"]!["bestaetigt"]);
        await Freigeben(kalkulator, k, bestaetigt: true);
        Assert.Contains("freigegeben, Material best", (await Get(kalkulator, $"{K}/{T(k, "id")}/aenderungen")).ToJsonString(), StringComparison.Ordinal);

        // Am Artikel zugeordnet, prüft die Freigabe wieder: passt der Werkstoff, ohne Rückfrage, sonst mit Warnung.
        k = await Kalkulieren(kalkulator, m, 2, Zuschnitt());
        var artikel = L(await Get(kalkulator, $"/api/material/artikel?nummer={T(Pos(m, 2), "artikel")}"), "zeilen").Single();
        artikel["werkstoff"] = "1.0503";
        await Put(kalkulator, $"/api/material/artikel/{T(artikel, "id")}", artikel);
        k = await Get(kalkulator, $"{K}/{T(k, "id")}");
        Assert.Equal((0, 0), (L(k["fassung"], "freigabehinweise").Count, L(k["fassung"], "freigabewarnungen").Count));
        await Freigeben(kalkulator, k);

        // Ohne Materialpositionen gibt es nichts zu vergleichen.
        var ohne = await Anfrage(vertrieb, "NUO", 1, "Sonderguss XQ 17");
        Assert.Empty(L((await Kalkulieren(kalkulator, ohne))["fassung"], "freigabehinweise"));
    }

    [DatenbankFact]
    public async Task Vertraege_melden_neuere_Mengen_und_neue_Fassung()
    {
        var (vertrieb, kalkulator, m, k) = await Freigegeben("NC");
        using var _1 = vertrieb;
        using var _2 = kalkulator;
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        var (mappen, preise) = (scope.ServiceProvider.GetRequiredService<IAnfragemappe>(), scope.ServiceProvider.GetRequiredService<IKalkulationAuskunft>());
        async Task<Mappenposition> Position() => (await mappen.LesenAsync(I(m, "nummer")))!.Positionen[0];

        Assert.Equal((Mappennachkalkulation.Keine, 0), ((await Position()).Nachkalkulation, (await preise.FreigegebeneAsync(I(k, "nummer")))!.NeuereMengen.Count));
        m = await Sichern(vertrieb, m, Neu);
        Assert.Equal((Mappennachkalkulation.Noetig, Mappenpositionsstatus.Freigegeben), ((await Position()).Nachkalkulation, (await Position()).Status));
        m = await Anfragen(vertrieb, m);
        var p = await Position();
        Assert.Equal((Mappennachkalkulation.Angefragt, Mappenpositionsstatus.Offen, 1), (p.Nachkalkulation, p.Status, p.FreigegebeneVersion));
        Assert.Equal(["Mengen 10 / 50 / 200 Stk → 80 / 200 Stk"], p.GeaenderteAngaben);
        Assert.NotNull(p.NachkalkulationBis);
        Assert.Equal([80], (await preise.FreigegebeneAsync(I(k, "nummer")))!.NeuereMengen);

        await Freigeben(kalkulator, await Post(kalkulator, Pfad(m) + "/uebernehmen", Uebernahme(await Get(kalkulator, Pfad(m))), HttpStatusCode.Created));
        p = await Position();
        Assert.Equal((Mappennachkalkulation.Freigegeben, Mappenpositionsstatus.Freigegeben, 2, 0), (p.Nachkalkulation, p.Status, p.FreigegebeneVersion, p.GeaenderteAngaben.Count));
        var alt = (await preise.LesenAsync(I(k, "nummer"), 1))!;
        Assert.Equal((true, 2, 3.52m), (alt.Abgeloest, alt.NeueFassung, alt.Staffel.Single(s => s.Menge == 50).PreisJePreiseinheit));
        Assert.Equal((null, 0), ((await preise.FreigegebeneAsync(I(k, "nummer")))!.NeueFassung, (await preise.FreigegebeneAsync(I(k, "nummer")))!.NeuereMengen.Count));
    }

    [DatenbankFact]
    public async Task Mehrere_Positionen_eine_Aufgabe_zur_Anfrage()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var m = await Anfrage(vertrieb, "NP", 2);
        await Freigeben(kalkulator, await Kalkulieren(kalkulator, m, 1));
        await Freigeben(kalkulator, await Kalkulieren(kalkulator, m, 2));
        m = await Sichern(vertrieb, await Mappe(vertrieb, m), Neu, position: 1);
        m = await Anfragen(vertrieb, m, HttpStatusCode.OK, 1);
        Assert.Contains("/1", T(Assert.Single(await Aufgaben(kalkulator, m, "kalkulation.anfrage.nachkalkulation")), "tcode") ?? "/1", StringComparison.Ordinal);
        m = await Sichern(vertrieb, m, Neu, position: 2);
        m = await Anfragen(vertrieb, m, HttpStatusCode.OK, 2);
        Assert.Contains("Pos. 2", T(Assert.Single(await Aufgaben(kalkulator, m, "kalkulation.anfrage.nachkalkulation")), "text"), StringComparison.Ordinal);
    }
}

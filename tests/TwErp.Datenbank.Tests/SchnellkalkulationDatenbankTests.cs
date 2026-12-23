using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Preise für Fremdleistungen (KA12) und Schnellkalkulation (A3) gegen PostgreSQL: Pflege mit Konflikt und Feldrecht, Vorschlag und „Stand von damals“,
/// Arbeitsgangfolgen, Ähnlichteile, Sammeländerung mit zwei Bearbeitern.
/// </summary>
public sealed class SchnellkalkulationDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string K = "/api/kalkulation";
    private const string F = K + "/fremdleistungen";
    private const string G = K + "/arbeitsgangfolgen";
    private const string N = K + "/anfragen";

    private static readonly int[] Mengen = [10, 50, 200];
    private static readonly int[] NeueMengen = [25, 100, 400];
    private static readonly int[] Vierhundert = [400];
    private static readonly int[] HundertTausend = [100, 1000];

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

    private static async Task<JsonNode> Weg(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.NoContent) => await Lies(await c.DeleteAsync(U(pfad)), erwartet);

    private static string T(JsonNode? n, string feld) => n![feld]!.ToString();

    private static int I(JsonNode? n, string feld) => n![feld]!.GetValue<int>();

    private static decimal D(JsonNode? n, string feld) => n![feld]!.GetValue<decimal>();

    private static List<JsonNode> Liste(JsonNode? n) => [.. n!.AsArray().Select(x => x!)];

    private async Task<HttpClient> Angemeldet(string name, string passwort)
    {
        var client = db.Anonym();
        await Post(client, "/api/system/anmeldung", new { anmeldename = name, passwort });
        return client;
    }

    private Task<HttpClient> Kalkulator() => Angemeldet("demo.kalkulator", "Demo-Kalkulator-900!");

    private Task<HttpClient> Av() => Angemeldet("demo.av", "Demo-AV-900-Plan!");

    private static object Stufe(decimal ab, decimal preis) => new { abMenge = ab, preisEuro = preis };

    /// <summary>Eigene Fremdleistung mit einem Preis je kg: ab 0 0,95 €, ab 100 kg 0,80 €; mindestens 85 €, Transport 25 €.</summary>
    private static async Task<JsonNode> Art(HttpClient c, string bezeichnung, params string[] suchbegriffe)
    {
        var art = await Post(c, F, new { bezeichnung, suchbegriffe }, HttpStatusCode.Created);
        return await Post(c, $"{F}/{T(art, "kennung")}/preise", new { lieferant = "Zink A", basis = "JeKg", staffel = new[] { Stufe(100, 0.80m), Stufe(0, 0.95m) }, mindestpreisEuro = 85, transportEuro = 25, lieferzeitAt = 5 }, HttpStatusCode.Created);
    }

    private static Task<JsonNode> Vorschlag(HttpClient c, string art, int menge, object? staffel = null) =>
        Post(c, F + "/vorschlag", new { art, losgroesse = menge, fertiggewichtKg = 0.5m, staffelmengen = staffel });

    private static object Auftrag(JsonNode? fremd, int menge = 100, object? teil = null, string bezeichnung = "Teil", object? staffelmengen = null, object[]? eigene = null, object[]? material = null) => new
    {
        bezeichnung,
        losgroesse = menge,
        materialeinzelkostenJeStueck = 0m,
        fertiggewichtKg = 0.5m,
        arbeitsgaenge = (eigene ?? []).Concat(fremd is null ? [] : [new { nummer = "0090", bezeichnung = "Verzinken", ruestzeitMin = 0, stueckzeitMin = 0, maschinensatzEuro = 0, fremd }]).ToArray(),
        einmalkosten = Array.Empty<object>(),
        saetze = Array.Empty<object>(),
        materialpositionen = material ?? [],
        teil = teil ?? new { ohneArtikel = true },
        staffelmengen,
    };

    private static JsonNode Fremd(JsonNode kalkulation) => Liste(kalkulation["auftrag"]!["arbeitsgaenge"]).Single(a => a["fremd"] is not null)["fremd"]!;

    // ---------- KA12 ----------

    [DatenbankFact]
    public async Task Preise_pflegen_mit_Pruefung_Konflikt_und_Protokoll()
    {
        using var c = await Kalkulator();
        var art = await Art(c, "Prüfgalvanik Süd", "prüfgalv");
        Assert.Equal("PRUEFGALVANIK-SUED", T(art, "kennung"));
        var preis = Assert.Single(Liste(art["preise"]));
        // Stufen kommen geordnet zurück; der Stand ist ohne Angabe heute.
        Assert.Equal([0m, 100m], Liste(preis["staffel"]).Select(s => D(s, "abMenge")));
        Assert.Equal(DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), T(preis, "stand"));
        Assert.True(preis["gueltig"]!.GetValue<bool>());

        await Post(c, F, new { bezeichnung = "Prüfgalvanik  Süd" }, HttpStatusCode.BadRequest);
        var falsch = await Post(c, $"{F}/PRUEFGALVANIK-SUED/preise", new { basis = "JeKg", staffel = new[] { Stufe(5, 1) }, mindestpreisEuro = -1, lieferzeitAt = 1000, gueltigAb = "2026-12-31", gueltigBis = "2026-12-01", stand = "2099-01-01", lieferantennummer = "999999" }, HttpStatusCode.BadRequest);
        Assert.Equal(["gueltigBis", "lieferant", "lieferzeitAt", "mindestpreisEuro", "staffel", "stand"], falsch["errors"]!.AsObject().Select(e => e.Key).Order(StringComparer.Ordinal));

        var id = T(preis, "id");
        object Neu(int version, decimal zweite) => new { version, lieferantennummer = "100005", basis = "JeKg", staffel = new[] { Stufe(0, 0.95m), Stufe(100, zweite) }, mindestpreisEuro = 85, transportEuro = 25 };
        var geaendert = Assert.Single(Liste((await Put(c, $"{F}/preise/{id}", Neu(1, 0.75m)))["preise"]));
        // Name kommt aus dem Partnerstamm.
        Assert.Equal(("Demo Verzinkerei", "100005", 2), (T(geaendert, "lieferant"), T(geaendert, "lieferantennummer"), I(geaendert, "version")));
        Assert.Equal(2, I(await Put(c, $"{F}/preise/{id}", Neu(1, 0.70m), HttpStatusCode.Conflict), "aktuelleVersion"));

        var verlauf = Liste(await Get(c, $"{F}/preise/{id}/aenderungen"));
        Assert.Equal(["Geändert", "Angelegt"], verlauf.Select(v => T(v, "aktion")));
        Assert.Contains(Liste(verlauf[0]["felder"]), f => T(f, "feld").StartsWith("Staffel ab 100", StringComparison.Ordinal) && T(f, "alt") == "0.8" && T(f, "neu") == "0.75");
        Assert.Contains(Liste(await Get(c, $"{F}/PRUEFGALVANIK-SUED/aenderungen")), v => T(v, "aktion") == "Angelegt");
        await Weg(c, $"{F}/preise/{id}?version=2");
        await Weg(c, $"{F}/PRUEFGALVANIK-SUED?version=1");
        await Get(c, F + "/GIBT-ES-NICHT/aenderungen");
        await Put(c, F + "/GIBT-ES-NICHT", new { version = 1, bezeichnung = "x" }, HttpStatusCode.NotFound);
    }

    [DatenbankFact]
    public async Task Rechte_AV_liest_Vertrieb_sieht_nichts_und_Kosten_haengen_am_Feldrecht()
    {
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        Assert.NotEmpty(Liste(await Get(av, F)));
        await Post(av, F, new { bezeichnung = "Verboten" }, HttpStatusCode.Forbidden);
        await Get(vertrieb, F, HttpStatusCode.Forbidden);
        await Post(vertrieb, F + "/vorschlag", new { art = "VERZINKEN", losgroesse = 1 }, HttpStatusCode.Forbidden);
        await Post(vertrieb, K + "/aehnlich", new { bezeichnung = "Welle" }, HttpStatusCode.Forbidden);
        // Folgen nennen keine Sätze: lesen darf sie jeder, der Kalkulationen sieht; ändern nur Kalkulator und AV.
        Assert.NotEmpty(Liste((await Get(vertrieb, G))["folgen"]));
        await Post(vertrieb, G, new { bezeichnung = "x" }, HttpStatusCode.Forbidden);

        // Eigene Rolle ohne Feldrecht Kosten: Lieferant, Lieferzeit und Gültigkeit ja, Beträge nein.
        using var ohne = db.Factory.MitBerechtigungen("kalkulation.fremdleistung.sehen");
        var text = (await Get(ohne, F)).ToJsonString();
        Assert.Contains("lieferzeitAt", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Euro", text, StringComparison.Ordinal);
        var vorschlag = (await Vorschlag(ohne, "VERZINKEN", 100)).ToJsonString();
        Assert.DoesNotContain("Euro", vorschlag, StringComparison.Ordinal);
        Assert.DoesNotContain("€", vorschlag, StringComparison.Ordinal);
        Assert.DoesNotContain("kostenJeLos", vorschlag, StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Vorschlag_nimmt_den_guenstigsten_und_nennt_andere_Mengen()
    {
        using var c = await Kalkulator();
        // Demopreise, 0,5 kg je Stück: 100 Stk → je kg 110,00 €, je Stück 95,00 €; 10.000 Stk → 5.000 kg × 0,65 + 25 = 3.275 €, 10.000 × 0,28 + 35 = 2.835 €.
        var v = await Vorschlag(c, "VERZINKEN", 100);
        Assert.Equal([("Demo Galvanik Nord", 95m), ("Demo Verzinkerei", 110m)], Liste(v["angebote"]).Select(a => (T(a, "lieferant"), D(a, "kostenJeLos"))));
        Assert.StartsWith("Günstigster von 2 gültigen Preisen: Demo Galvanik Nord, 95,00", T(v, "kostenweg"), StringComparison.Ordinal);
        Assert.Empty(Liste(v["andereMengen"]));

        // Mit 0,05 kg: 100 Stk → 110 € zu 95 €; 1.000 Stk → 50 kg: 110 € zu 315 €.
        var leicht = await Post(c, F + "/vorschlag", new { art = "VERZINKEN", losgroesse = 100, fertiggewichtKg = 0.05m, staffelmengen = HundertTausend });
        Assert.Equal(["Bei 1.000 Stk ist Demo Verzinkerei günstiger."], Liste(leicht["andereMengen"]).Select(x => x.ToString()));

        // Gesperrter Lieferant scheidet aus.
        using var admin = db.Client();
        var partner = await Get(admin, "/api/partner/nummer/100005");
        var gesperrt = await Post(admin, $"/api/partner/{T(partner, "id")}/sperren", new { art = "Bestellsperre", sperrgrund = "Sonstiges", sperrtext = "Test" }, HttpStatusCode.OK);
        try
        {
            var ohne = await Vorschlag(c, "VERZINKEN", 100);
            Assert.Contains("1 beim gesperrten Lieferanten", T(ohne, "kostenweg"), StringComparison.Ordinal);
            Assert.Null(Liste(ohne["angebote"]).Single(a => T(a, "lieferant") == "Demo Verzinkerei")["fremd"]);
        }
        finally
        {
            var sperre = Liste(gesperrt["sperren"]).Single(s => T(s, "art") == "Bestellsperre");
            await Post(admin, $"/api/partner/{T(partner, "id")}/sperren/{T(sperre, "id")}/aufheben", new { version = I(sperre, "version"), grund = "Test vorbei" });
        }
    }

    [DatenbankFact]
    public async Task Uebernommener_Preis_bleibt_Stand_von_damals_und_meldet_die_Abweichung()
    {
        using var c = await Kalkulator();
        var art = T(await Art(c, "Damalsgalvanik"), "kennung");
        var fremd = Liste((await Vorschlag(c, art, 100))["angebote"])[0]["fremd"]!;
        // 100 Stk: 50 kg × 0,95 = 47,50 → 85 + 25 = 110; 400 Stk: 200 kg × 0,80 = 160 + 25 = 185 (zweite Stufe).
        var k = await Post(c, K, Auftrag(fremd, staffelmengen: Vierhundert), HttpStatusCode.Created);
        var stufen = Liste(k["schnappschuss"]!["staffel"]);
        Assert.Equal([(100, 110m), (400, 185m)], stufen.Select(s => (I(s, "losgroesse"), D(s, "fremdkosten"))));
        Assert.Empty(Liste(k["fremdabgleich"]));

        var preis = Liste((await Get(c, F)).AsArray().Single(a => T(a, "kennung") == art)!["preise"])[0];
        await Put(c, $"{F}/preise/{T(preis, "id")}", new { version = 1, lieferant = "Zink A", basis = "JeKg", staffel = new[] { Stufe(0, 2m) }, mindestpreisEuro = 50, transportEuro = 25, lieferzeitAt = 9 });
        var danach = await Get(c, $"{K}/{T(k, "id")}");
        Assert.Equal((0.95m, 85m), (D(Fremd(danach), "preisEuro"), D(Fremd(danach), "mindestpreisEuro")));
        Assert.Equal(T(k["ergebnis"], "preisJePreiseinheit"), T(danach["ergebnis"], "preisJePreiseinheit"));
        var abgleich = Assert.Single(Liste(danach["fremdabgleich"]));
        Assert.Equal(("Geaendert", "Damalsgalvanik", 2m), (T(abgleich, "abweichung"), T(abgleich, "artbezeichnung"), D(abgleich["heute"], "preisEuro")));

        // Unverändert gesichert bleibt der alte Stand samt Herkunft; „übernehmen“ setzt den heutigen: 50 kg × 2 + 25 = 125.
        var gesichert = await Put(c, $"{K}/{T(k, "id")}", new { version = I(danach, "version"), auftrag = Auftrag(Fremd(danach)) });
        Assert.Single(Liste(gesichert["fremdabgleich"]));
        var heute = await Put(c, $"{K}/{T(k, "id")}", new { version = I(gesichert, "version"), auftrag = Auftrag(abgleich["heute"]!.DeepClone()) });
        Assert.Empty(Liste(heute["fremdabgleich"]));
        Assert.Equal(125m, D(Liste(heute["ergebnis"]!["arbeitsgaenge"])[0], "fremdkosten"));

        // Von Hand geändert: Die Herkunft fällt weg, der eingegebene Preis bleibt.
        var vonHand = Fremd(heute).DeepClone();
        vonHand["mindestpreisEuro"] = 60m;
        var eigen = await Put(c, $"{K}/{T(k, "id")}", new { version = I(heute, "version"), auftrag = Auftrag(vonHand) });
        Assert.Equal((60m, art), (D(Fremd(eigen), "mindestpreisEuro"), T(Fremd(eigen), "art")));
        Assert.Null(Fremd(eigen)["preisquelle"]);
        Assert.Null(Fremd(eigen)["staffel"]);

        // Verwendet: sperren statt löschen. Unbekanntes wird nicht gesichert.
        await Weg(c, $"{F}/{art}", HttpStatusCode.Conflict);
        await Post(c, K, Auftrag(JsonNode.Parse("""{"basis":"Pauschal","preisEuro":10,"art":"GIBT-ES-NICHT"}""")), HttpStatusCode.BadRequest);
        await Post(c, K, Auftrag(JsonNode.Parse("""{"basis":"Pauschal","preisEuro":10,"lieferantennummer":"999999"}""")), HttpStatusCode.BadRequest);
    }

    [DatenbankFact]
    public async Task Oberflaeche_der_Zeichnung_schlaegt_die_Art_vor_und_ist_abschaltbar()
    {
        using var c = await Kalkulator();
        using var admin = db.Client();
        async Task<string?> Erkenne(string text) => (await Lies(await c.GetAsync(U($"{F}/oberflaeche?text={Uri.EscapeDataString(text)}")), HttpStatusCode.OK))["art"]?.ToString();
        // Die Oberflächen der sieben Testzeichnungen.
        Assert.Equal("BRUENIEREN", await Erkenne("brüniert"));
        Assert.Equal("PHOSPHATIEREN", await Erkenne("phosphatiert"));
        Assert.Equal("ELOXIEREN", await Erkenne("eloxiert E6/EV1"));
        Assert.Equal("PULVERBESCHICHTEN", await Erkenne("powder coated RAL 7016"));
        await Get(c, F + "/oberflaeche?text=blank", HttpStatusCode.NoContent);

        const string Automatik = "/api/system/automatiken";
        async Task<JsonNode> Stand() => Liste(await Get(admin, Automatik)).Single(a => T(a, "kennung") == "kalkulation.fremdleistung.vorschlagen");
        await Lies(await c.PostAsJsonAsync(U(F + "/oberflaeche"), new { artikel = "50000001", index = "A", oberflaeche = "brüniert", art = "BRUENIEREN", angenommen = true }), HttpStatusCode.NoContent);
        await Lies(await c.PostAsJsonAsync(U(F + "/oberflaeche"), new { artikel = "50000001", index = "B", oberflaeche = "brüniert", angenommen = false }), HttpStatusCode.NoContent);
        var zahlen = (await Stand())["vorschlaege"]!;
        Assert.Equal((0, 1, 1), (I(zahlen, "offen"), I(zahlen, "angenommen"), I(zahlen, "abgelehnt")));

        await Put(admin, Automatik + "/kalkulation.fremdleistung.vorschlagen", new { aktiv = false, version = I(await Stand(), "version") });
        await Get(c, F + "/oberflaeche?text=verzinkt", HttpStatusCode.NoContent);
        await Put(admin, Automatik + "/kalkulation.fremdleistung.vorschlagen", new { aktiv = true, version = I(await Stand(), "version") });
        Assert.Equal("VERZINKEN", await Erkenne("verzinkt"));
    }

    [DatenbankFact]
    public async Task Ohne_Pflege_bleibt_der_Fremdarbeitsgang_wie_bisher()
    {
        await db.MandantAnlegenAsync("781");
        using var c = db.Client("781");
        Assert.Empty(Liste(await Get(c, F)));
        await Get(c, F + "/oberflaeche?text=verzinkt", HttpStatusCode.NoContent);
        var k = await Post(c, K, Auftrag(JsonNode.Parse("""{"basis":"JeKg","preisEuro":0.95,"mindestpreisEuro":85,"transportEuro":25,"lieferant":"Freitext"}""")), HttpStatusCode.Created);
        Assert.Equal(110m, D(Liste(k["ergebnis"]!["arbeitsgaenge"])[0], "fremdkosten"));
        Assert.Empty(Liste(k["fremdabgleich"]));
        // Übliche Arten auf Knopfdruck, ohne Preise; zweimal ändert nichts.
        Assert.Equal(6, Liste(await Post(c, F + "/uebliche", new { })).Count);
        Assert.All(Liste(await Post(c, F + "/uebliche", new { })), a => Assert.Empty(Liste(a["preise"])));
        // Mandanten sehen ihre Preise nicht gegenseitig.
        Assert.NotEmpty(Liste(Liste(await Get(db.Client(), F))[0]["preise"]));
    }

    // ---------- Arbeitsgangfolgen ----------

    [DatenbankFact]
    public async Task Folge_rechnet_wie_die_Handeingabe_und_schuetzt_den_Arbeitsplatz()
    {
        using var av = await Av();
        var folge = await Post(av, G, new
        {
            bezeichnung = "Testfolge",
            verfahren = "drehteil",
            zeilen = new object[] { new { nummer = "0010", bezeichnung = "Drehen", arbeitsplatz = "2101", ruestzeitMin = 40, stueckzeitMin = 3 }, new { nummer = "0020", bezeichnung = "Verzinken", fremdArt = "VERZINKEN", arbeitsplatz = "2101", ruestzeitMin = 7 } },
        }, HttpStatusCode.Created);
        // Ein Fremdarbeitsgang trägt weder Arbeitsplatz noch Zeit.
        Assert.Null(Liste(folge["zeilen"])[1]["arbeitsplatz"]);

        await Post(av, G, new { bezeichnung = "Testfolge", zeilen = new[] { new { nummer = "0010", bezeichnung = "x" } } }, HttpStatusCode.BadRequest);
        var falsch = await Post(av, G, new { bezeichnung = "Falsch", zeilen = new[] { new { nummer = "0010", bezeichnung = "x", arbeitsplatz = "9999", fremdArt = (string?)null }, new { nummer = "0020", bezeichnung = "x", arbeitsplatz = "", fremdArt = (string?)"NIX" } } }, HttpStatusCode.BadRequest);
        Assert.Equal(["zeilen[0].arbeitsplatz", "zeilen[1].fremdArt"], falsch["errors"]!.AsObject().Select(e => e.Key).Order(StringComparer.Ordinal));
        await Put(av, $"{G}/{T(folge, "id")}", new { version = 7, folge = new { bezeichnung = "y" } }, HttpStatusCode.Conflict);

        // Die Sätze der Zeile kommen beim Sichern aus dem Stamm (2101: 50 + 38 €/h), gleich ob aus der Folge oder von Hand:
        // 100 Stk: (40 + 300) min × 88 €/h / 60 = 498,6667 €.
        var z = Liste(folge["zeilen"])[0];
        object Ag(string nr, string name) => new { nummer = nr, bezeichnung = name, arbeitsplatz = T(z, "arbeitsplatz"), ruestzeitMin = D(z, "ruestzeitMin"), stueckzeitMin = D(z, "stueckzeitMin"), bedienanteil = D(z, "bedienanteil"), maschinensatzEuro = 0 };
        var k = await Post(av, K, Auftrag(null, eigene: [Ag("0010", "Drehen")]), HttpStatusCode.Created);
        Assert.Equal(498.6667m, Math.Round(D(k["ergebnis"], "fertigungskosten"), 4));

        using var admin = db.Client();
        var platz = Liste(await Get(admin, "/api/ressourcen/arbeitsplaetze?nummer=2101"))[0];
        var schutz = await Weg(admin, $"/api/ressourcen/arbeitsplaetze/{T(platz, "id")}", HttpStatusCode.Conflict);
        Assert.Contains("Arbeitsgangfolge Testfolge", schutz.ToJsonString(System.Text.Json.JsonSerializerOptions.Web), StringComparison.Ordinal);
        await Weg(av, $"{G}/{T(folge, "id")}?version=1");
        Assert.Equal(["Gelöscht", "Angelegt"], Liste(await Get(av, $"{G}/{T(folge, "id")}/aenderungen")).Select(v => T(v, "aktion")));
    }

    // ---------- Ähnlichteile ----------

    private static readonly string[] DreiGruende = ["gleiches Verfahren", "Werkstoff 1.0503", "gleicher Kunde"];

    private static async Task<JsonNode> Mappe(HttpClient c, string kunde, params object[] zeilen) =>
        (await Post(c, N, new { kopf = new { kunde, staffelmengen = Mengen, hauptmenge = 50 }, zeilen }, HttpStatusCode.Created))["anfrage"]!;

    private static JsonNode Pos(JsonNode mappe, int nr) => Liste(mappe["positionen"]).Single(p => I(p, "position") == nr);

    private static object Drehen(decimal te = 1m) => new { nummer = "0010", bezeichnung = "Drehen", arbeitsplatz = "2101", ruestzeitMin = 30, stueckzeitMin = te, maschinensatzEuro = 0 };

    /// <summary>Ohne Arbeitsplatz: die Liste seiner Verwendungen prüft ein anderer Test.</summary>
    private static object Fraesen() => new { nummer = "0010", bezeichnung = "Fräsen", ruestzeitMin = 30, stueckzeitMin = 2m, maschinensatzEuro = 60 };

    private static Task<JsonNode> Kalkuliere(HttpClient c, JsonNode mappe, int nr, decimal te = 1m, object[]? material = null)
    {
        var p = Pos(mappe, nr);
        return Post(c, $"{K}?anfrageposition={T(p, "id")}", Auftrag(null, 50, new { artikel = T(p, "artikel"), index = T(p, "index") }, T(p, "bezeichnung"), Mengen, [material is null ? Drehen(te) : Fraesen()], material), HttpStatusCode.Created);
    }

    [DatenbankFact]
    public async Task Aehnlichteile_sind_begruendet_geordnet_und_lassen_sich_kopieren()
    {
        using var c = await Kalkulator();
        var m = await Mappe(c, "Ähnlich GmbH",
            new { zeichnungsnummer = "AE-1", index = "A", bezeichnung = "Lagerbuchse Ø40 × 25", werkstoff = "C45", verfahren = "drehteil" },
            new { zeichnungsnummer = "AE-2", index = "A", bezeichnung = "Lagerbuchse Ø44 × 25", werkstoff = "C45", verfahren = "drehteil" },
            new { zeichnungsnummer = "AE-3", index = "A", bezeichnung = "Haltewinkel", werkstoff = "1.4301", verfahren = "blechteil" });
        var erste = await Kalkuliere(c, m, 1, 2m);
        await Kalkuliere(c, m, 3);
        var ziel = Pos(m, 2);
        var treffer = Liste(await Post(c, K + "/aehnlich", new { artikel = T(ziel, "artikel"), anfrageposition = T(ziel, "id") }));
        var bester = treffer[0];
        // Verfahren 30 + Werkstoff (C45 ist beim Übernehmen als 1.0503 zugeordnet) 30 + Maße 40/44 = 0,909 → 15 × 0,818 = 12,3 → 13 + Kunde 10 = 83.
        Assert.Equal((I(erste, "nummer"), 83, 1), (I(bester, "nummer"), I(bester, "punkte"), I(bester, "position")));
        Assert.Equal(DreiGruende.Append("ähnliche Maße (40 × 25)").Order(), Liste(bester["gruende"]).Select(g => g.ToString()).Order());
        Assert.Equal(treffer.Select(t => I(t, "punkte")).OrderDescending(), treffer.Select(t => I(t, "punkte")));
        // Blechteil aus 1.4301 desselben Kunden: 10 Punkte, kein Vorschlag. Das Teil selbst ist ein Wiederholteil.
        Assert.DoesNotContain(treffer, t => T(t, "bezeichnung") == "Haltewinkel");
        Assert.DoesNotContain(Liste(await Post(c, K + "/aehnlich", new { artikel = T(Pos(m, 1), "artikel") })), t => I(t, "nummer") == I(erste, "nummer"));

        var kopie = await Get(c, $"{K}/{T(bester, "id")}/kopie");
        Assert.Equal(2m, D(Liste(kopie["auftrag"]!["arbeitsgaenge"])[0], "stueckzeitMin"));
        Assert.Empty(Liste(await Post(c, K + "/aehnlich", new { artikel = (string?)null })));
    }

    /// <summary>
    /// Welle 42CrMo4 Ø50 × 140 aus der Kalkulation einer Welle C45 Ø60 × 183: Werkstoff, Maße und Richtpreis gehören danach zur Position. Von Hand:
    /// π/4 × 5² cm² × 14 cm = 274,889 cm³ × 7,85 g/cm³ = 2,157 88 kg × 1,90 €/kg = 4,099 97 € je Stück, für 50 Stück 204,998 70 €
    /// (die fremden Angaben hätten 4,061 75 kg × 1,35 €/kg = 5,483 36 € ergeben).
    /// </summary>
    [DatenbankFact]
    public async Task Kopie_in_eine_Position_mit_eigenen_Angaben_nimmt_deren_Werkstoff_und_Masse()
    {
        using var c = await Kalkulator();
        await Put(c, K + "/richtpreise/1.7225", new { preisEuro = 1.90m, stand = (string?)null, version = 0 });
        var m = await Mappe(c, "Kopie GmbH",
            new { zeichnungsnummer = "KO-1", index = "A", bezeichnung = "Welle abgesetzt Ø58 × 180", werkstoff = "C45", verfahren = "drehteil" },
            new { zeichnungsnummer = "KO-2", index = "A", bezeichnung = "Welle Ø50 × 140", werkstoff = "42CrMo4+QT", verfahren = "drehteil" });
        object[] fremd = [new { bezeichnung = "Vergütungsstahl", art = "Zuschnitt", werkstoff = "1.0503", form = "StangeRund", mass1 = 60, laenge = 183, dichteGcm3 = 7.85m, einheit = "KG", preisEuro = 1.35m, preisherkunft = "Richtpreis" }];
        var vorlage = await Kalkuliere(c, m, 1, 2m, fremd);
        var ziel = Pos(m, 2);

        var kopie = await Get(c, $"{K}/{T(vorlage, "id")}/kopie?anfrageposition={T(ziel, "id")}");
        var material = Assert.Single(Liste(kopie["auftrag"]!["materialpositionen"]));
        Assert.Equal(("1.7225", "StangeRund", 50m, 140m, 1.90m), (T(material, "werkstoff"), T(material, "form"), D(material, "mass1"), D(material, "laenge"), D(material, "preisEuro")));
        var pruefen = string.Join(" ", Liste(kopie["pruefen"]).Select(h => h.ToString()));
        Assert.Contains("42CrMo4", pruefen, StringComparison.Ordinal);
        Assert.Contains("Aufmaß", pruefen, StringComparison.Ordinal);

        var k = await Post(c, $"{K}?anfrageposition={T(ziel, "id")}", Auftrag(null, 50, new { artikel = T(ziel, "artikel"), index = "A" }, "Welle", null, [Fraesen()], [material]), HttpStatusCode.Created);
        var bedarf = Assert.Single(Liste(k["ergebnis"]!["material"]));
        Assert.Equal(204.999m, decimal.Round(D(bedarf, "kostenJeLos"), 3));
        Assert.Empty(Liste(k["fassung"]!["freigabewarnungen"]));
        await Post(c, $"{K}/{T(k, "id")}/freigeben", new { version = I(k, "version") });

        // Ohne Ziel bleibt die Kopie, wie sie war.
        Assert.Equal("1.0503", T(Liste((await Get(c, $"{K}/{T(vorlage, "id")}/kopie"))["auftrag"]!["materialpositionen"])[0], "werkstoff"));
    }

    [DatenbankFact]
    public async Task Freigabe_mit_anderem_Werkstoff_als_die_Position_verlangt_einen_Grund()
    {
        using var c = await Kalkulator();
        var m = await Mappe(c, "Freigabe GmbH", new { zeichnungsnummer = "FW-1", index = "A", bezeichnung = "Welle Ø50 × 140", werkstoff = "42CrMo4", verfahren = "drehteil" });
        object[] fremd = [new { bezeichnung = "Vergütungsstahl", art = "Zuschnitt", werkstoff = "1.0503", form = "StangeRund", mass1 = 60, laenge = 183, dichteGcm3 = 7.85m, einheit = "KG", preisEuro = 1.35m }];
        var k = await Kalkuliere(c, m, 1, 1m, fremd);
        var warnung = Assert.Single(Liste(k["fassung"]!["freigabewarnungen"])).ToString();
        Assert.Contains("1.0503", warnung, StringComparison.Ordinal);
        Assert.Contains("42CrMo4", warnung, StringComparison.Ordinal);
        var pfad = $"{K}/{T(k, "id")}/freigeben";
        Assert.NotNull((await Post(c, pfad, new { version = I(k, "version") }, HttpStatusCode.BadRequest))["errors"]!["grund"]);
        await Post(c, pfad, new { version = I(k, "version"), grund = "Kunde hat C45 freigegeben" });
        Assert.Contains("Kunde hat C45 freigegeben", (await Get(c, $"{K}/{T(k, "id")}/aenderungen")).ToJsonString(System.Text.Json.JsonSerializerOptions.Web), StringComparison.Ordinal);
    }

    // ---------- Anfragemappe: Zeiten und Sammeländerung ----------

    private static object S(JsonNode p, JsonNode? k = null) => new { id = T(p, "id"), version = I(p, "version"), kalkulationsversion = k is null ? (int?)null : I(k, "version") };

    [DatenbankFact]
    public async Task Sammelaenderung_zeigt_erst_und_aendert_dann_genau_das()
    {
        using var c = await Kalkulator();
        var m = await Mappe(c, "Sammel GmbH", new { zeichnungsnummer = "SA-1", index = "A", bezeichnung = "Buchse" }, new { zeichnungsnummer = "SA-2", index = "A", bezeichnung = "Bolzen" });
        var k = await Kalkuliere(c, m, 1);
        m = await Get(c, $"{N}/{I(m, "nummer")}");
        Assert.Equal((1, 1), (I(Pos(m, 1)["zeiten"], "eigene"), I(Pos(m, 1)["zeiten"], "geschaetzt")));
        Assert.Null(Pos(m, 2)["zeiten"]);
        var pfad = $"{N}/{T(m, "id")}/positionen/sammelaenderung";
        object Auf(params object[] positionen) => new { positionen, staffelmengen = NeueMengen, hauptmenge = 100 };

        var vorschau = await Post(c, pfad + "/vorschau", Auf(S(Pos(m, 1)), S(Pos(m, 2))));
        Assert.Equal(2, I(vorschau, "aenderbar"));
        var z = Liste(vorschau["zeilen"])[0];
        // Drehen 2101 (88 €/h): 50 Stk: 80 min = 117,3333 €; 100 Stk: 130 min = 190,6667 €. VK = HK × 1,15 × 1,12 / 0,98:
        // 154,2095 / 50 = 3,0842 → 3,08 €; 250,5905 / 100 = 2,5059 → 2,51 €.
        Assert.Equal((50, 3.08m, 100, 2.51m), (I(z["vorher"], "menge"), D(z["vorher"], "preisJePreiseinheit"), I(z["nachher"], "menge"), D(z["nachher"], "preisJePreiseinheit")));
        Assert.Equal(["Mengen 10 / 50 / 200 (Hauptmenge 50) → 25 / 100 / 400 (Hauptmenge 100)"], Liste(z["aenderungen"]).Select(x => x.ToString()));
        // Die Vorschau ändert nichts.
        Assert.Equal(I(k, "version"), I(await Get(c, $"{K}/{T(k, "id")}"), "version"));

        // Ohne die gezeigte Zeilenversion der Kalkulation und mit einer veralteten: nichts.
        await Post(c, pfad, Auf(S(Pos(m, 1)), S(Pos(m, 2))), HttpStatusCode.Conflict);
        var nachher = await Post(c, pfad, Auf(S(Pos(m, 1), k), S(Pos(m, 2))));
        Assert.All(Liste(nachher["positionen"]), p => Assert.Equal(100, I(p["vorgabe"], "hauptmenge")));
        var neu = await Get(c, $"{K}/{T(k, "id")}");
        Assert.Equal((100, 2.51m), (I(neu["auftrag"], "losgroesse"), D(neu["ergebnis"], "preisJePreiseinheit")));
        Assert.Equal(NeueMengen, Liste(neu["schnappschuss"]!["staffel"]).Select(s => I(s, "losgroesse")));
        await Post(c, pfad, Auf(S(Pos(m, 1), k)), HttpStatusCode.Conflict);

        // Zurück auf die Mengen der Anfrage ist keine Abweichung mehr.
        var zurueck = await Post(c, pfad, new { positionen = new[] { S(Pos(nachher, 2)) }, staffelmengen = Mengen, hauptmenge = 50 });
        Assert.Null(Pos(zurueck, 2)["eigen"]);
    }

    [DatenbankFact]
    public async Task Sammelaenderung_bringt_Preise_auf_heute_und_achtet_Bearbeiter_und_Rechte()
    {
        using var c = await Kalkulator();
        using var av = await Av();
        var m = await Mappe(c, "Preisstand GmbH", new { zeichnungsnummer = "PS-1", index = "A", bezeichnung = "Buchse" }, new { zeichnungsnummer = "PS-2", index = "A", bezeichnung = "Bolzen" });
        var pfad = $"{N}/{T(m, "id")}/positionen/sammelaenderung";
        await Put(c, K + "/richtpreise/PE500", new { preisEuro = 4m, version = I(Liste(await Get(c, K + "/richtpreise")).Single(r => T(r, "werkstoff") == "PE500"), "version") });
        var material = new object[] { new { bezeichnung = "PE 500", art = "Menge", werkstoff = "PE500", mengeJeTeil = 1m, einheit = "KG", preisherkunft = "Richtpreis" } };
        var k = await Kalkuliere(c, m, 1, material: material);
        Assert.Equal(4m, D(Liste(k["auftrag"]!["materialpositionen"])[0], "preisEuro"));
        await Put(c, K + "/richtpreise/PE500", new { preisEuro = 5m, version = I(Liste(await Get(c, K + "/richtpreise")).Single(r => T(r, "werkstoff") == "PE500"), "version") });
        m = await Get(c, $"{N}/{I(m, "nummer")}");

        var vorschau = Liste((await Post(c, pfad + "/vorschau", new { positionen = new[] { S(Pos(m, 1)), S(Pos(m, 2)) }, richtpreise = true }))["zeilen"]);
        Assert.Contains("4,00\u00a0€ → 5,00\u00a0€", Assert.Single(Liste(vorschau[0]["aenderungen"])).ToString(), StringComparison.Ordinal);
        Assert.Equal("Sie hat noch keine Kalkulation.", T(vorschau[1], "hindernis"));

        // Die AV bearbeitet Position 1 nicht: kein stilles Überschreiben. Nach dem Übernehmen fehlt ihr für das Schema das Recht.
        var fremd = Liste((await Post(av, pfad + "/vorschau", new { positionen = new[] { S(Pos(m, 1)) }, richtpreise = true }))["zeilen"])[0];
        Assert.Contains("bearbeitet sie", T(fremd, "hindernis"), StringComparison.Ordinal);
        await Post(av, pfad, new { positionen = new[] { S(Pos(m, 1), k) }, richtpreise = true }, HttpStatusCode.Conflict);
        m = await Post(av, $"{N}/{T(m, "id")}/positionen/aktion", new { aktion = "Uebernehmen", positionen = new[] { S(Pos(m, 1)) } });
        var schema = Liste((await Post(av, pfad + "/vorschau", new { positionen = new[] { S(Pos(m, 1)) }, kalkulationsschema = new { kennung = "FGK-PROVISION", version = 1 } }))["zeilen"])[0];
        Assert.Contains("fehlt das Recht", T(schema, "hindernis"), StringComparison.Ordinal);
        await Post(av, pfad, new { positionen = new[] { S(Pos(m, 1), k) }, richtpreise = true });
        Assert.Equal(5m, D(Liste((await Get(c, $"{K}/{T(k, "id")}"))["auftrag"]!["materialpositionen"])[0], "preisEuro"));

        // Der Kalkulator hat den alten Stand noch offen: Sichern wird abgewiesen, nichts ist überschrieben.
        await Put(c, $"{K}/{T(k, "id")}", new { version = I(k, "version"), auftrag = k["auftrag"] }, HttpStatusCode.Conflict);
        await Post(c, pfad + "/vorschau", new { positionen = new[] { S(Pos(m, 1)) } }, HttpStatusCode.BadRequest);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        await Post(vertrieb, pfad + "/vorschau", new { positionen = Array.Empty<object>() }, HttpStatusCode.Forbidden);
    }
}

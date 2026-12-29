using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;
using TwErp.Vorgang;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Anfragemappe (Paket A2) gegen PostgreSQL: Teileliste ganz oder gar nicht, doppelt und gleichzeitig übernommen, Index nachreichen, zwei Bearbeiter,
/// Rechte je Rolle, Staffelübersicht und Export, Aufgaben je Anlass, Abschluss, „neue Version“.
/// </summary>
public sealed class AnfrageDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string K = "/api/kalkulation";
    private const string N = K + "/anfragen";
    private const string A = "/api/material/artikel";

    private static readonly int[] Mengen = [10, 50, 200];
    private static readonly int[] Fuenf = [5, 25];
    private static readonly int[] Drei = [3, 30];
    private static readonly int[] Eine = [25];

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

    private static int I(JsonNode n, string feld) => n[feld]!.GetValue<int>();

    private static List<JsonNode> Positionen(JsonNode mappe) => [.. mappe["positionen"]!.AsArray().Select(p => p!)];

    private static JsonNode Pos(JsonNode mappe, int nummer) => Positionen(mappe).Single(p => I(p, "position") == nummer);

    private static object Zeile(string zeichnung, string? index = "A", string bezeichnung = "Distanzbuchse", string? werkstoff = "C45", string? menge = null, string? gewicht = null) =>
        new { zeichnungsnummer = zeichnung, index, bezeichnung, werkstoff, menge, gewicht };

    private static async Task<JsonNode> Neu(HttpClient c, string kunde, params object[] zeilen) =>
        (await Post(c, N, new { kopf = new { kunde, staffelmengen = Mengen, hauptmenge = 50 }, zeilen }, HttpStatusCode.Created))["anfrage"]!;

    private static Task<JsonNode> Mappe(HttpClient c, JsonNode mappe) => Get(c, $"{N}/{I(mappe, "nummer")}");

    private static Task<JsonNode> Aktion(HttpClient c, JsonNode mappe, string aktion, int position, object? mehr = null, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        var p = Pos(mappe, position);
        var e = mehr is null ? [] : JsonSerializer.SerializeToNode(mehr)!.AsObject();
        e["aktion"] = aktion;
        e["positionen"] = new JsonArray(new JsonObject { ["id"] = T(p, "id"), ["version"] = I(p, "version") });
        return Post(c, $"{N}/{T(mappe, "id")}/positionen/aktion", e, erwartet);
    }

    private async Task<HttpClient> Angemeldet(string name, string passwort)
    {
        var client = db.Anonym();
        using var antwort = await client.PostAsJsonAsync(U("/api/system/anmeldung"), new { anmeldename = name, passwort });
        Assert.True(antwort.IsSuccessStatusCode, $"{name}: {antwort.StatusCode} {await antwort.Content.ReadAsStringAsync()}");
        return client;
    }

    private Task<HttpClient> Vertrieb() => Angemeldet("demo.vertrieb", "Demo-Vertrieb-900!");

    private Task<HttpClient> Kalkulator() => Angemeldet("demo.kalkulator", "Demo-Kalkulator-900!");

    private Task<HttpClient> Av() => Angemeldet("demo.av", "Demo-AV-900-Plan!");

    /// <summary>Kalkulation zur Position mit den Vorgaben der Anfrage: 1 min je Stück zu 60 €/h, dazu ein Werkzeug als separate Einmalkosten.</summary>
    private static async Task<JsonNode> Kalkulieren(HttpClient c, JsonNode mappe, int position, decimal minuten = 1m, HttpStatusCode erwartet = HttpStatusCode.Created)
    {
        var p = Pos(mappe, position);
        var v = p["vorgabe"]!;
        return await Post(c, $"{K}?anfrageposition={T(p, "id")}", new
        {
            bezeichnung = T(p, "bezeichnung"),
            losgroesse = I(v, "hauptmenge"),
            materialeinzelkostenJeStueck = 1m,
            arbeitsgaenge = new[] { new { nummer = "0010", bezeichnung = "Drehen", ruestzeitMin = 30m, stueckzeitMin = minuten, maschinensatzEuro = 30m, lohnsatzEuro = 30m } },
            einmalkosten = new[] { new { art = "Werkzeug", bezeichnung = "=Formdrehmeißel", betragEuro = 120m, verrechnung = "Separat" } },
            saetze = Array.Empty<object>(),
            preiseinheit = I(v, "preiseinheit"),
            teil = new { artikel = T(p, "artikel"), index = T(p, "index") },
            staffelmengen = v["staffelmengen"],
        }, erwartet);
    }

    private static Task<JsonNode> Freigeben(HttpClient c, JsonNode k, HttpStatusCode erwartet = HttpStatusCode.OK) => Post(c, $"{K}/{T(k, "id")}/freigeben", new { version = I(k, "version") }, erwartet);

    private async Task WaechterAsync() => await db.Factory.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);

    private static async Task<List<string>> Aufgaben(HttpClient c, JsonNode mappe) =>
        [.. (await Get(c, $"/api/vorgang/aufgaben?sicht=Gruppe&nummern={I(mappe, "nummer")}"))["zeilen"]!.AsArray().Select(a => T(a, "typ")!)];

    /// <summary>Welle 12: Die stehen gelassene Nummer eines gesperrten Kunden wird kein freier Text; der Grund steht am Feld.</summary>
    [DatenbankFact]
    public async Task Nummer_eines_gesperrten_Kunden_wird_kein_freier_Text()
    {
        using var admin = db.Client();
        using var vertrieb = await Vertrieb();
        var kunde = await Post(admin, "/api/partner", new { name = $"Beispiel Sperre {Guid.NewGuid():N}", trotzdem = true }, HttpStatusCode.Created);
        var nummer = T(kunde, "nummer")!;
        await Post(admin, $"/api/partner/{T(kunde, "id")}/sperren", new { art = "Stammsatzsperre", sperrgrund = "Sonstiges", sperrtext = "Insolvenz vertraulich" });
        var fehler = (await Post(vertrieb, N, new { kopf = new { kunde = nummer } }, HttpStatusCode.BadRequest)).ToJsonString();
        Assert.Contains($"Kunde {nummer} Beispiel Sperre", fehler, StringComparison.Ordinal);
        Assert.Contains("gesperrt", fehler, StringComparison.Ordinal);
        Assert.DoesNotContain("vertraulich", fehler, StringComparison.Ordinal);
        Assert.Contains("durch 100001", (await Post(vertrieb, N, new { kopf = new { kunde = "100008" } }, HttpStatusCode.BadRequest)).ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(0, await db.ZaehleAsync($"select count(*) from {{p}}kalkulation.anfrage where kunde in ('{nummer}', '100008')"));
        // Eine Zahl, die kein Partner ist, bleibt ein Name.
        await Post(vertrieb, N, new { kopf = new { kunde = "4711" } }, HttpStatusCode.Created);
    }

    [DatenbankFact]
    public async Task Liste_uebernehmen_legt_Vorartikel_an_und_beim_zweiten_Mal_nichts()
    {
        using var vertrieb = await Vertrieb();
        var zeilen = new[] { Zeile("LU-1", "B", gewicht: "0,150 kg"), Zeile("LU-2", null, "Flansch", "1.4301"), Zeile("LU-3", "A", "Halteplatte", "EN AW-6082 T6", menge: "20/100") };
        var pruefung = await Post(vertrieb, $"{N}/pruefen", new { kunde = "Liste GmbH", zeilen });
        Assert.Equal((3, 0, 0), (I(pruefung, "neu"), I(pruefung, "uebersprungen"), I(pruefung, "fehler")));

        var a = await Neu(vertrieb, "Liste GmbH", zeilen);
        Assert.True(I(a, "nummer") >= 1_000_001);
        Assert.Equal(["Offen", "Rueckfrage", "Offen"], Positionen(a).Select(p => T(p, "status")));
        Assert.Equal(("offen", true, "IndexOffen"), (T(Pos(a, 2), "index"), Pos(a, 2)["indexOffen"]!.GetValue<bool>(), T(Pos(a, 2)["rueckfrage"], "grund")));
        Assert.Equal("drehteil fraesteil", $"{T(Pos(a, 1), "verfahren")} {T(Pos(a, 3), "verfahren")}");
        // Staffel der Anfrage gilt, wo die Zeile keine eigene bringt.
        Assert.Equal("[10,50,200] [20,100]", $"{Pos(a, 1)["vorgabe"]!["staffelmengen"]!.ToJsonString()} {Pos(a, 3)["vorgabe"]!["staffelmengen"]!.ToJsonString()}");
        Assert.Null(Pos(a, 1)["eigen"]);

        // Angaben der Zeichnung stehen am Vorartikel, das Stückgewicht bleibt offen.
        var artikel = (await Get(vertrieb, $"{A}?nummern={T(Pos(a, 1), "artikel")}&auswahl=Alle"))["zeilen"]!.AsArray().Single()!;
        Assert.Equal((0.15m, null, "Vorartikel"), (artikel["gewichtZeichnungKg"]!.GetValue<decimal>(), T(artikel, "stueckgewichtKg"), T(artikel, "status")));

        var nochmal = await Post(vertrieb, $"{N}/{T(a, "id")}/positionen", new { zeilen = new[] { Zeile("lu 1", "b"), Zeile("LU-2", "?"), Zeile("LU.3") } });
        Assert.Equal((0, 3), (I(nochmal, "angelegt"), I(nochmal, "uebersprungen")));
        Assert.Equal(3, Positionen(nochmal["anfrage"]!).Count);
    }

    [DatenbankFact]
    public async Task Eine_fehlerhafte_Zeile_und_nichts_ist_uebernommen()
    {
        using var vertrieb = await Vertrieb();
        var vorher = await db.ZaehleAsync("select count(*) from {p}material.artikel");
        var fehler = await Post(vertrieb, N, new { kopf = new { kunde = "Halb GmbH" }, zeilen = new[] { Zeile("HB-1"), Zeile("HB-2", bezeichnung: ""), Zeile("1,2E+07", gewicht: "schwer") } }, HttpStatusCode.BadRequest);

        Assert.Equal(["zeilen[1].bezeichnung", "zeilen[2].gewicht", "zeilen[2].zeichnungsnummer"], fehler["errors"]!.AsObject().Select(e => e.Key).Order());
        Assert.Equal(vorher, await db.ZaehleAsync("select count(*) from {p}material.artikel"));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from {p}kalkulation.anfrage where kunde = 'Halb GmbH'"));
        // Abgelehntes erst im Modul Material (zu langer Kunde fällt schon am Kopf auf).
        Assert.Contains("kunde", (await Post(vertrieb, N, new { kopf = new { kunde = new string('x', 81) } }, HttpStatusCode.BadRequest))["errors"]!.AsObject().Select(e => e.Key));
    }

    [DatenbankFact]
    public async Task Gleichzeitig_doppelt_uebernommen_ergibt_jede_Position_einmal()
    {
        using var vertrieb = await Vertrieb();
        var a = await Neu(vertrieb, "Parallel GmbH");
        var zeilen = Enumerable.Range(1, 12).Select(i => Zeile($"PAR-{i}")).ToArray();
        var antworten = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Post(vertrieb, $"{N}/{T(a, "id")}/positionen", new { zeilen })));

        Assert.Equal(12, antworten.Sum(x => I(x, "angelegt")));
        var positionen = Positionen(await Mappe(vertrieb, a));
        Assert.Equal(Enumerable.Range(1, 12), positionen.Select(p => I(p, "position")));
        Assert.Equal(12, positionen.Select(p => T(p, "artikel")).Distinct().Count());
        Assert.Equal(12, await db.ZaehleAsync("select count(*) from {p}material.artikel where kunde = 'Parallel GmbH'"));
    }

    [DatenbankFact]
    public async Task Zweihundert_Zeilen_gehen_in_einem_Zug()
    {
        using var vertrieb = await Vertrieb();
        // Jeder Lauf mit eigenen Nummern: Schon angelegte Teile gingen schneller durch.
        object[] Zeilen(string lauf, int anzahl) => [.. Enumerable.Range(1, anzahl).Select(i => Zeile($"VIEL-{lauf}-{i:000}", "A", $"Welle {i}"))];

        await NichtLaengerAlsInTeilen("Prüfen", (lauf, anzahl) => Post(vertrieb, $"{N}/pruefen", new { kunde = "Viel GmbH", zeilen = Zeilen(lauf, anzahl) }));
        await NichtLaengerAlsInTeilen("Übernehmen", async (lauf, anzahl) => Assert.Equal(anzahl, Positionen(await Neu(vertrieb, "Viel GmbH", Zeilen(lauf, anzahl))).Count));

        // 200 Zeilen am Stück gegen zehnmal 20, unmittelbar nacheinander: gesund etwa gleich lang, jede Zeile mit jeder verglichen das Zehnfache.
        static async Task NichtLaengerAlsInTeilen(string was, Func<string, int, Task> arbeit)
        {
            await arbeit($"{was[0]}W", 20);
            List<double> verhaeltnisse = [];
            while (verhaeltnisse.Count < 3 && !verhaeltnisse.Exists(v => v <= 4))
            {
                var versuch = verhaeltnisse.Count;
                var uhr = Stopwatch.StartNew();
                for (var i = 0; i < 10; i++)
                {
                    await arbeit($"{was[0]}{versuch}T{i}", 20);
                }
                var geteilt = uhr.Elapsed;
                uhr.Restart();
                await arbeit($"{was[0]}{versuch}G", 200);
                verhaeltnisse.Add(uhr.Elapsed / geteilt);
            }
            Assert.True(verhaeltnisse[^1] <= 4, $"{was}: 200 Zeilen dauern am Stück so viel Mal länger als in zehn Teilen: {string.Join("; ", verhaeltnisse.Select(v => $"{v:N1}"))}");
        }
    }

    [DatenbankFact]
    public async Task Index_offen_laesst_sich_kalkulieren_aber_erst_mit_Index_freigeben()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var a = await Neu(vertrieb, "Offen GmbH", Zeile("IO-1", null));
        var k = await Kalkulieren(kalkulator, a, 1);
        Assert.Contains("offen", T(k["fassung"]!["freigabehindernisse"], "index"), StringComparison.Ordinal);
        await Freigeben(kalkulator, k, HttpStatusCode.BadRequest);
        a = await Aktion(kalkulator, await Mappe(kalkulator, a), "Kalkuliert", 1);
        Assert.Equal("Rueckfrage", T(Pos(a, 1), "status"));

        // Freitext beantwortet diese Rückfrage nicht: Es fehlt der Index selbst.
        await Aktion(vertrieb, a, "Antwort", 1, new { text = "Index B" }, HttpStatusCode.Conflict);
        var p = Pos(a, 1);
        Assert.Contains("index", (await Post(vertrieb, $"{N}/{T(a, "id")}/positionen/{T(p, "id")}/index", new { index = "?offen?langer" }, HttpStatusCode.BadRequest))["errors"]!.AsObject().Select(e => e.Key));
        a = await Post(vertrieb, $"{N}/{T(a, "id")}/positionen/{T(p, "id")}/index", new { index = "b" });
        Assert.Equal(("b", "Kalkuliert", "Index b", true), (T(Pos(a, 1), "index"), T(Pos(a, 1), "status"), T(Pos(a, 1)["rueckfrage"], "antwort"), Pos(a, 1)["rueckfrage"]!["antwortNeu"]!.GetValue<bool>()));

        // Eine Indexzeile am Artikel, nicht zwei; die Kalkulation trägt den Index und ist freigebbar.
        var artikel = (await Get(vertrieb, $"{A}?nummern={T(p, "artikel")}&auswahl=Alle"))["zeilen"]!.AsArray().Single()!;
        Assert.Equal(["b"], artikel["indizes"]!.AsArray().Select(i => T(i, "index")));
        k = await Get(kalkulator, $"{K}/{T(k, "id")}");
        Assert.Equal("b", T(k["auftrag"]!["teil"], "index"));
        await Freigeben(kalkulator, k);
        Assert.Equal("Freigegeben", T(Pos(await Mappe(vertrieb, a), 1), "status"));
    }

    [DatenbankFact]
    public async Task Index_aus_MM05_zieht_ueber_das_Ereignis_nach_und_wirkt_nur_einmal()
    {
        using var vertrieb = await Vertrieb();
        var a = await Neu(vertrieb, "Ereignis GmbH", Zeile("EV-1", null));
        var nummer = T(Pos(a, 1), "artikel");
        var artikel = (await Get(vertrieb, $"{A}?nummern={nummer}&auswahl=Alle"))["zeilen"]!.AsArray().Single()!;
        // „Index offen“ gibt niemand frei.
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        await Post(av, $"{A}/{T(artikel, "id")}/indizes/{T(artikel["indizes"]![0], "id")}/freigeben", new { version = I(artikel, "version") }, HttpStatusCode.BadRequest);

        await Post(vertrieb, $"/api/material/vorartikel/{T(artikel, "id")}/index", new { index = "C" });
        await Post(vertrieb, $"/api/material/vorartikel/{T(artikel, "id")}/index", new { index = "C" });
        Assert.Equal("offen", T(Pos(await Mappe(vertrieb, a), 1), "index"));
        await db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();
        await db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();
        var p = Pos(await Mappe(vertrieb, a), 1);
        Assert.Equal(("C", "Offen", 2), (T(p, "index"), T(p, "status"), I(p, "version")));

        // Dieselbe Liste ohne Index danach noch einmal: nichts Neues.
        Assert.Equal(1, I(await Post(vertrieb, $"{N}/{T(a, "id")}/positionen", new { zeilen = new[] { Zeile("EV-1", null) } }), "uebersprungen"));
    }

    [DatenbankFact]
    public async Task Liste_mit_Index_reicht_den_offenen_Index_nach()
    {
        using var vertrieb = await Vertrieb();
        var a = await Neu(vertrieb, "Nachtrag GmbH", Zeile("NT-1", null), Zeile("NT-2"));
        var r = await Post(vertrieb, $"{N}/{T(a, "id")}/positionen", new { zeilen = new[] { Zeile("NT-1", "D"), Zeile("NT-2") } });
        Assert.Equal((0, 1, 1), (I(r, "angelegt"), I(r, "nachgereicht"), I(r, "uebersprungen")));
        Assert.Equal(["D", "A"], Positionen(r["anfrage"]!).Select(p => T(p, "index")));
        Assert.Equal("Offen", T(Pos(r["anfrage"]!, 1), "status"));
    }

    [DatenbankFact]
    public async Task Zwei_Bearbeiter_ueberschreiben_sich_nicht()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        using var av = await Av();
        var a = await Neu(vertrieb, "Zwei GmbH", Zeile("ZW-1"), Zeile("ZW-2"));
        var k = await Kalkulieren(av, a, 1);
        a = await Mappe(kalkulator, a);
        Assert.Equal(("Demo Ar", "InArbeit"), (T(Pos(a, 1), "bearbeiter")?[..7], T(Pos(a, 1), "status")));

        // Fremd: weder Kalkulation noch Stand lassen sich ändern, bis die Position übernommen ist.
        var aenderung = new { version = I(k, "version"), auftrag = k["auftrag"] };
        Assert.Contains("übernehmen", T(await Put(kalkulator, $"{K}/{T(k, "id")}", aenderung, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Aktion(kalkulator, a, "Kalkuliert", 1, null, HttpStatusCode.Conflict);
        var uebernommen = await Aktion(kalkulator, a, "Uebernehmen", 1);
        await Put(kalkulator, $"{K}/{T(k, "id")}", aenderung);
        // Jetzt ist es für die AV fremd; ihr veralteter Stand der Position führt zur Meldung statt zum Überschreiben.
        await Put(av, $"{K}/{T(k, "id")}", new { version = 2, auftrag = k["auftrag"] }, HttpStatusCode.Conflict);
        await Aktion(av, a, "Uebernehmen", 1, null, HttpStatusCode.Conflict);

        // Position 2 stört das nicht, auch der Kopf hat seine eigene Version.
        await Aktion(av, uebernommen, "Uebernehmen", 2);
        await Put(vertrieb, $"{N}/{T(a, "id")}", new { version = I(a, "version"), kopf = new { kunde = "Zwei GmbH", kundenreferenz = "RFQ-1", staffelmengen = Eine, hauptmenge = 25 } });
        await Put(vertrieb, $"{N}/{T(a, "id")}", new { version = I(a, "version"), kopf = new { kunde = "Zwei GmbH" } }, HttpStatusCode.Conflict);
        Assert.Contains("Zwei GmbH", (await Put(vertrieb, $"{N}/{T(a, "id")}", new { version = 2, kopf = new { kunde = "Andere GmbH" } }, HttpStatusCode.BadRequest))["errors"]!["kunde"]!.ToJsonString(), StringComparison.Ordinal);

        // Zwei legen gleichzeitig die Kalkulation derselben Position an: eine gewinnt, die andere bekommt 409.
        a = await Mappe(av, a);
        var beide = await Task.WhenAll(Kalkulationsversuch(av, a, 2), Kalkulationsversuch(av, a, 2));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], beide.Order());
    }

    private static async Task<HttpStatusCode> Kalkulationsversuch(HttpClient c, JsonNode mappe, int position)
    {
        var p = Pos(mappe, position);
        using var antwort = await c.PostAsJsonAsync(U($"{K}?anfrageposition={T(p, "id")}"), new
        {
            bezeichnung = "Teil",
            losgroesse = 10,
            materialeinzelkostenJeStueck = 1m,
            arbeitsgaenge = Array.Empty<object>(),
            einmalkosten = Array.Empty<object>(),
            saetze = Array.Empty<object>(),
            teil = new { artikel = T(p, "artikel"), index = T(p, "index") },
        });
        return antwort.StatusCode;
    }

    [DatenbankFact]
    public async Task Staffeluebersicht_und_Export_zeigen_Preise_aber_nie_Kosten()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var a = await Neu(vertrieb, "Export GmbH", Zeile("EX-1", bezeichnung: "=HYPERLINK(\"x\")"), Zeile("EX-2"), Zeile("EX-3", menge: "500"));
        var k = await Kalkulieren(kalkulator, a, 1);
        await Freigeben(kalkulator, k);
        a = await Aktion(kalkulator, await Mappe(kalkulator, a), "NichtMachbar", 2, new { grund = "Verfahren", text = "Verzahnen" });

        var u = await Get(vertrieb, $"{N}/{I(a, "nummer")}/staffel");
        Assert.Equal("[10,50,200,500]", u["mengen"]!.ToJsonString());
        var zeilen = u["zeilen"]!.AsArray();
        // Dieselben Preise wie in der freigegebenen Kalkulation.
        var staffel = (await Get(kalkulator, $"{K}/{T(k, "id")}"))["schnappschuss"]!["staffel"]!.AsArray();
        Assert.Equal(staffel.Select(s => (I(s!, "losgroesse"), T(s, "preisJePreiseinheit"))), zeilen[0]!["preise"]!.AsArray().Select(s => (I(s!, "menge"), T(s, "preisJePreiseinheit"))));
        Assert.Equal(("Verfahren nicht im Haus: Verzahnen", "noch nicht kalkuliert"), (T(zeilen[1], "hinweis"), T(zeilen[2], "hinweis")));
        Assert.Single(zeilen[0]!["einmalkosten"]!.AsArray());

        foreach (var client in new[] { vertrieb, kalkulator })
        {
            using var antwort = await client.GetAsync(U($"{N}/{I(a, "nummer")}/staffel.csv"));
            Assert.Equal("text/csv", antwort.Content.Headers.ContentType!.MediaType);
            var csv = Encoding.UTF8.GetString(await antwort.Content.ReadAsByteArrayAsync());
            Assert.Contains("\"'=HYPERLINK(\"\"x\"\")\"", csv, StringComparison.Ordinal);
            Assert.Contains("'=Formdrehmeißel", csv, StringComparison.Ordinal);
            Assert.DoesNotContain("erstell", csv, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("selbstkosten", csv, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(4, csv.TrimEnd().Split("\r\n").Length);
        }
        foreach (var pfad in new[] { $"{N}/{I(a, "nummer")}", $"{N}/{I(a, "nummer")}/staffel", $"{K}/bekannt?artikel={T(Pos(a, 1), "artikel")}" })
        {
            var text = (await Get(vertrieb, pfad)).ToJsonString();
            Assert.Contains("preisJePreiseinheit", text, StringComparison.Ordinal);
            Assert.DoesNotMatch("herstellkosten|selbstkosten|satzEuro|preisgrenze|betragEuro", text);
        }
    }

    /// <summary>KA22: Der Verlauf der Anfrage zeigt, was an den Positionen geschah, ohne Kosten und nur der eigenen Mappe.</summary>
    [DatenbankFact]
    public async Task Aenderungen_der_Anfrage_zeigen_auch_die_Positionen()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var a = await Neu(vertrieb, "Verlauf GmbH", Zeile("VL-1"), Zeile("VL-2", null));
        var andere = await Neu(vertrieb, "Verlauf GmbH", Zeile("VL-9"));
        a = await Aktion(vertrieb, a, "Zuweisen", 1, new { person = (await Get(vertrieb, $"{N}/zustaendige")).AsArray().First(p => T(p, "name")!.Contains("Kalkul", StringComparison.Ordinal))!["id"]!.ToString() });
        a = await Aktion(kalkulator, a, "Rueckfrage", 1, new { grund = "Mass", text = "Welche Passung?" });
        a = await Aktion(vertrieb, a, "Antwort", 1, new { text = "H7" });
        a = await Post(vertrieb, $"{N}/{T(a, "id")}/positionen/{T(Pos(a, 2), "id")}/index", new { index = "C" });
        await Freigeben(kalkulator, await Kalkulieren(kalkulator, a, 1));

        var verlauf = (await Get(vertrieb, $"{N}/{T(a, "id")}/aenderungen")).AsArray();
        var felder = verlauf.SelectMany(z => z!["felder"]!.AsArray().Select(f => (Satz: T(z, "objektschluessel")!, Feld: T(f, "feld")!, Neu: T(f, "neu")))).ToList();
        var (eins, zwei) = ($"{I(a, "nummer")}/1", $"{I(a, "nummer")}/2");
        Assert.Contains((eins, "Rueckfrage", "Welche Passung?"), felder);
        Assert.Contains((eins, "Antwort", "H7"), felder);
        Assert.Contains(felder, f => f.Satz == eins && f.Feld == "Bearbeiter" && f.Neu is not null);
        Assert.Contains(felder, f => f.Satz == eins && f.Feld == "Kalkulation" && f.Neu is not null);
        Assert.Contains((eins, "Stand", "Freigegeben"), felder);
        Assert.Contains((zwei, "Zeichnungsindex", "C"), felder);
        Assert.Equal(["Anfrage", "Anfrageposition"], verlauf.Select(z => T(z, "objektart")!).Distinct().Order(StringComparer.Ordinal));
        Assert.DoesNotContain(verlauf, z => T(z, "objektschluessel")!.StartsWith($"{I(andere, "nummer")}", StringComparison.Ordinal));
        Assert.DoesNotMatch("Kosten|Satz|Euro|Schnappschuss", string.Join(" ", felder.Select(f => f.Feld)));
        // Neueste zuerst, über Kopf und Positionen hinweg.
        var zeiten = verlauf.Select(z => z!["zeit"]!.GetValue<DateTimeOffset>()).ToList();
        Assert.Equal(zeiten.OrderDescending(), zeiten);
        using var werker = db.Factory.Als(Systemrollen.Werker);
        await Get(werker, $"{N}/{T(a, "id")}/aenderungen", HttpStatusCode.Forbidden);
    }

    [DatenbankFact]
    public async Task Rechte_je_Rolle()
    {
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var lesen = db.Factory.Als(Systemrollen.NurLesen);
        using var werker = db.Factory.Als(Systemrollen.Werker);
        using var ohneVorartikel = db.Factory.MitBerechtigungen("kalkulation.anfrage.sehen", "kalkulation.anfrage.aendern", "kalkulation.kalkulation.sehen");
        var a = await Neu(vertrieb, "Rechte GmbH", Zeile("RE-1"));

        // Der Vertrieb pflegt die Anfrage, der Stand gehört der Kalkulation.
        foreach (var aktion in new[] { "Uebernehmen", "Kalkuliert", "NichtMachbar", "Rueckfrage", "KalkulationVerwenden", "Oeffnen" })
        {
            Assert.Equal("kalkulation.kalkulation.aendern", T(await Aktion(vertrieb, a, aktion, 1, null, HttpStatusCode.Forbidden), "berechtigung"));
        }
        await Aktion(vertrieb, a, "Zuweisen", 1);
        await Get(lesen, $"{N}/{I(a, "nummer")}");
        await Aktion(lesen, await Mappe(lesen, a), "Zuweisen", 1, null, HttpStatusCode.Forbidden);
        await Post(lesen, N, new { kopf = new { kunde = "x" } }, HttpStatusCode.Forbidden);
        await Get(werker, N, HttpStatusCode.Forbidden);
        Assert.Equal("material.vorartikel.anlegen", T(await Post(ohneVorartikel, $"{N}/{T(a, "id")}/positionen", new { zeilen = new[] { Zeile("RE-2") } }, HttpStatusCode.Forbidden), "berechtigung"));
        // Ein anderer Mandant sieht nichts davon.
        await db.MandantAnlegenAsync("801");
        using var fremd = db.Client("801");
        await Get(fremd, $"{N}/{I(a, "nummer")}", HttpStatusCode.NotFound);
    }

    [DatenbankFact]
    public async Task Aufgaben_eine_je_Anfrage_und_Anlass_statt_einer_je_Position()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var a = await Neu(vertrieb, "Aufgaben GmbH", Zeile("AU-1", null), Zeile("AU-2"), Zeile("AU-3"));
        a = await Aktion(kalkulator, a, "Rueckfrage", 2, new { grund = "Mass", text = "Maß 40 ohne Toleranz" });
        await WaechterAsync();
        Assert.Equal(["kalkulation.anfrage.rueckfrage"], await Aufgaben(vertrieb, a));
        var aufgabe = (await Get(vertrieb, $"/api/vorgang/aufgaben?sicht=Gruppe&nummern={I(a, "nummer")}"))["zeilen"]![0]!;
        Assert.Contains("Maß 40 ohne Toleranz", T(aufgabe, "text"), StringComparison.Ordinal);
        Assert.Equal($"KA22 {I(a, "nummer")}", T(aufgabe, "transaktion"));

        // Antwort steht am Vorgang; danach ist die Kalkulation dran, ebenfalls mit einer Aufgabe.
        a = await Aktion(vertrieb, a, "Antwort", 2, new { text = "±0,1" });
        Assert.Contains("±0,1", (await Get(vertrieb, $"/api/vorgang/aufgaben/{T(aufgabe, "id")}"))["verlauf"]!.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), StringComparison.Ordinal);
        a = await Post(vertrieb, $"{N}/{T(a, "id")}/positionen/{T(Pos(a, 1), "id")}/index", new { index = "A" });
        await WaechterAsync();
        Assert.Empty(await Aufgaben(vertrieb, a));
        Assert.Equal(["kalkulation.anfrage.antwort"], await Aufgaben(kalkulator, a));

        // Drei Freigaben: keine einzelne Aufgabe „Preis weitergeben“, sondern eine, wenn alles entschieden ist.
        foreach (var nr in new[] { 1, 2, 3 })
        {
            await Freigeben(kalkulator, await Kalkulieren(kalkulator, a, nr));
            await WaechterAsync();
            Assert.Equal(nr < 3 ? [] : ["kalkulation.anfrage.fertig"], await Aufgaben(vertrieb, a));
        }
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from {p}vorgang.aufgabe a join {p}kalkulation.anfrageposition p on a.objektschluessel = p.kalkulation::text where a.typ = 'kalkulation.kalkulation.freigegeben'"));

        // Abgeschlossen: Aufgabe weg, die einzelnen Freigaben kommen auch dann nicht nach.
        a = await Mappe(vertrieb, a);
        await Post(vertrieb, $"{N}/{T(a, "id")}/abschluss", new { version = I(a, "version"), status = "Angeboten" });
        await WaechterAsync();
        Assert.Empty(await Aufgaben(vertrieb, a));
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from {p}vorgang.aufgabe where typ = 'kalkulation.kalkulation.freigegeben' and text like '%Aufgaben GmbH%'"));
    }

    [DatenbankFact]
    public async Task Nahende_Frist_meldet_nur_was_noch_offen_ist_und_laesst_sich_abschalten()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        using var admin = db.Client();
        var heute = DateOnly.FromDateTime(DateTime.Today);
        var a = (await Post(vertrieb, N, new { kopf = new { kunde = "Frist GmbH", angebotsfrist = heute, eingang = heute }, zeilen = new[] { Zeile("FR-1") } }, HttpStatusCode.Created))["anfrage"]!;
        var weit = (await Post(vertrieb, N, new { kopf = new { kunde = "Frist GmbH", angebotsfrist = heute.AddDays(60) }, zeilen = new[] { Zeile("FR-2") } }, HttpStatusCode.Created))["anfrage"]!;
        await WaechterAsync();
        Assert.Equal(["kalkulation.anfrage.frist"], await Aufgaben(kalkulator, a));
        Assert.Empty(await Aufgaben(kalkulator, weit));

        var automatik = (await Get(admin, "/api/system/automatiken")).AsArray().Single(x => T(x, "kennung") == "kalkulation.anfrage.frist")!;
        await Put(admin, "/api/system/automatiken/kalkulation.anfrage.frist", new { aktiv = false, version = I(automatik, "version") });
        await WaechterAsync();
        Assert.Empty(await Aufgaben(kalkulator, a));
    }

    [DatenbankFact]
    public async Task Bekannte_Zeichnung_nennt_die_letzte_Kalkulation_und_bekommt_eine_neue_Version()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var erste = await Neu(vertrieb, "Wieder GmbH", Zeile("WI-1"));
        var k = await Kalkulieren(kalkulator, erste, 1);
        await Freigeben(kalkulator, k);
        var preis = T(k["ergebnis"], "preisJePreiseinheit");

        // Gleicher Index: verwenden, ohne neu zu rechnen.
        var pruefung = (await Post(vertrieb, $"{N}/pruefen", new { kunde = "wieder gmbh", zeilen = new[] { new { zeichnungsnummer = "wi 1", index = "A" } } }))["zeilen"]![0]!;
        Assert.Equal(("Neu", "Distanzbuchse", I(k, "nummer"), "A", preis), (T(pruefung, "befund"), T(pruefung, "bezeichnung"), I(pruefung["bekannt"]!, "nummer"), T(pruefung["bekannt"], "index"), T(pruefung["bekannt"], "preisJePreiseinheit")));
        var zweite = await Neu(vertrieb, "Wieder GmbH", Zeile("WI-1"));
        zweite = await Aktion(kalkulator, zweite, "KalkulationVerwenden", 1, new { kalkulation = I(k, "nummer") });
        Assert.Equal(("Freigegeben", preis), (T(Pos(zweite, 1), "status"), T(Pos(zweite, 1)["preis"], "preisJePreiseinheit")));

        // Vor dem Sichern steht da, dem wievielten Index der neue folgt; derselbe und ein offener folgen keinem.
        var folgen = (await Post(vertrieb, $"{N}/pruefen", new { kunde = "Wieder GmbH", zeilen = new[] { Zeile("WI-1", "B"), Zeile("WI-1", "a"), Zeile("WI-1", null) } }))["zeilen"]!.AsArray();
        Assert.Equal(["A", null, null], folgen.Select(z => T(z, "bisherigerIndex")));

        // Neuer Index: die alte passt nicht, eine neue Version derselben Nummer mit den Mengen der Anfrage schon.
        var dritte = (await Post(vertrieb, N, new { kopf = new { kunde = "Wieder GmbH", staffelmengen = Fuenf, hauptmenge = 25 }, zeilen = new[] { Zeile("WI-1", "B") } }, HttpStatusCode.Created))["anfrage"]!;
        await Aktion(kalkulator, dritte, "KalkulationVerwenden", 1, new { kalkulation = I(k, "nummer") }, HttpStatusCode.Conflict);
        var neu = await Post(kalkulator, $"{K}/{T(k, "id")}/neue-version", new { version = I(k, "version") + 1, grund = "Anfrage, Index B", index = "B", heute = true, anfrageposition = T(Pos(dritte, 1), "id") }, HttpStatusCode.Created);
        Assert.Equal((I(k, "nummer"), 2, "B", 25, "[5,25]"), (I(neu, "nummer"), I(neu["fassung"]!, "versionsnummer"), T(neu["auftrag"]!["teil"], "index"), I(neu["auftrag"]!, "losgroesse"), neu["schnappschuss"]!["staffel"]!.AsArray().Select(s => I(s!, "losgroesse")).ToArray() is [5, 25] ? "[5,25]" : "?"));
        dritte = await Mappe(kalkulator, dritte);
        Assert.Equal(("InArbeit", I(k, "nummer")), (T(Pos(dritte, 1), "status"), I(Pos(dritte, 1), "kalkulation")));

        // Verworfen: die Position ist wieder offen, die der zweiten Anfrage bleibt bei der freigegebenen Version.
        await Post(kalkulator, $"{K}/{T(neu, "id")}/verwerfen", new { version = I(neu, "version"), grund = "Test" });
        Assert.Equal("Freigegeben", T(Pos(await Mappe(kalkulator, zweite), 1), "status"));
    }

    private static Task<JsonNode> Folge(HttpClient c, JsonNode mappe, int position) =>
        Post(c, $"{N}/{T(mappe, "id")}/positionen/entfernen/vorschau", new { aktion = "Entfernen", positionen = new[] { new { id = T(Pos(mappe, position), "id"), version = 0 } } });

    private static Task<JsonNode> Aendere(HttpClient c, JsonNode mappe, int position, object mehr, HttpStatusCode erwartet = HttpStatusCode.OK)
    {
        var p = Pos(mappe, position);
        var e = JsonSerializer.SerializeToNode(mehr)!.AsObject();
        e["version"] = I(p, "version");
        e["bezeichnung"] ??= T(p, "bezeichnung");
        return Put(c, $"{N}/{T(mappe, "id")}/positionen/{T(p, "id")}", e, erwartet);
    }

    private async Task<long> Artikelzahl(string nummer) => await db.ZaehleAsync($"select count(*) from {{p}}material.artikel where nummer = '{nummer}'");

    /// <summary>Konzept 11.3: Mit der Position geht der Vorartikel, der durch sie entstand und an dem nichts hängt; seine Zeichnung liegt danach an der Anfrage.</summary>
    [DatenbankFact]
    public async Task Entfernen_nimmt_den_unbenutzten_Vorartikel_mit()
    {
        const string D = "/api/dms/dokumente";
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var a = await Neu(vertrieb, "Weg GmbH", Zeile("WG-1"), Zeile("WG-2"), Zeile("WG-3"), Zeile("WG-4"));
        var b = await Neu(vertrieb, "Weg GmbH", Zeile("WG-2"), Zeile("WG-3", "B"));
        var (eins, zwei, drei) = (T(Pos(a, 1), "artikel")!, T(Pos(a, 2), "artikel")!, T(Pos(a, 3), "artikel")!);
        await Post(vertrieb, D, new { modul = "material", objektart = "Artikelindex", schluessel = $"{eins}/A", dateiname = "WG-1.txt", bloecke = new[] { Convert.ToBase64String("Zeichnung"u8.ToArray()) } }, HttpStatusCode.Created);

        // Vorher steht da, was geschieht; geändert ist dabei nichts.
        var folge = (await Folge(vertrieb, a, 1)).AsArray().Single()!;
        Assert.Equal((true, $"Der Vorartikel {eins} wird mit entfernt."), (folge["entfaellt"]!.GetValue<bool>(), T(folge, "text")));
        Assert.Equal(1, await Artikelzahl(eins));
        a = await Aktion(vertrieb, a, "Entfernen", 1);
        Assert.Equal([2, 3, 4], Positionen(a).Select(p => I(p, "position")));
        Assert.Equal(0, await Artikelzahl(eins));
        Assert.Equal(["WG-1.txt"], (await Get(vertrieb, $"{D}?modul=kalkulation&objektart=Anfrage&schluessel={I(a, "nummer")}"))["dokumente"]!.AsArray().Select(d => T(d, "dateiname")!));
        Assert.True(await db.ZaehleAsync($"select count(*) from {{p}}material.aenderung where objektart = 'Artikel' and objektschluessel = '{eins}' and aktion ilike 'gel%'") > 0);

        // Steht er in einer zweiten Anfrage, bleibt er; deren Position hat ihn nicht angelegt und nimmt ihn auch nicht mit.
        Assert.Equal($"Der Vorartikel {zwei} bleibt: Er steht in Anfrage {I(b, "nummer")}/1.", T((await Folge(vertrieb, a, 2))[0], "text"));
        a = await Aktion(vertrieb, a, "Entfernen", 2);
        Assert.Contains("schon vor dieser Position", T((await Folge(vertrieb, b, 1))[0], "text"), StringComparison.Ordinal);
        b = await Aktion(vertrieb, b, "Entfernen", 1);
        Assert.Equal(1, await Artikelzahl(zwei));

        // Der Artikel ist älter als die Position: Nur ihre Indexzeile entfällt.
        Assert.Equal($"Index B am Artikel {drei} wird mit entfernt, der Artikel bleibt.", T((await Folge(vertrieb, b, 2))[0], "text"));
        b = await Aktion(vertrieb, b, "Entfernen", 2);
        Assert.Empty(Positionen(b));
        Assert.Equal((1, 1), (await Artikelzahl(drei), await db.ZaehleAsync($"select count(*) from {{p}}material.artikel_index i join {{p}}material.artikel a on a.id = i.artikel_id where a.nummer = '{drei}'")));

        // Eine Kalkulation hält beides, auch eine verworfene.
        var k = await Kalkulieren(kalkulator, a, 4);
        await Aktion(vertrieb, await Mappe(vertrieb, a), "Entfernen", 4, erwartet: HttpStatusCode.Conflict);
        await Post(kalkulator, $"{K}/{T(k, "id")}/verwerfen", new { version = I(k, "version"), grund = "Test" });
        Assert.Equal(1, await Artikelzahl(T(Pos(a, 4), "artikel")!));
    }

    [DatenbankFact]
    public async Task Freigegebener_oder_gesperrter_Vorartikel_ueberlebt_seine_Position()
    {
        using var vertrieb = await Vertrieb();
        using var av = await Av();
        var a = await Neu(vertrieb, "Bleibt GmbH", Zeile("BL-1"), Zeile("BL-2"));
        var artikel = T(Pos(a, 1), "artikel")!;
        var stamm = (await Get(av, $"{A}?nummern={artikel}&auswahl=Alle"))["zeilen"]!.AsArray().Single()!;
        await Post(av, $"{A}/{T(stamm, "id")}/indizes/{T(stamm["indizes"]![0], "id")}/freigeben", new { version = I(stamm, "version") });

        Assert.Equal($"Der Vorartikel {artikel} bleibt: Index A ist freigegeben.", T((await Folge(vertrieb, a, 1))[0], "text"));
        await Aktion(vertrieb, a, "Entfernen", 1);
        Assert.Equal(1, await Artikelzahl(artikel));
    }

    /// <summary>Gleichzeitig entfernt und in einer zweiten Anfrage wieder aufgenommen: Keine Position steht ohne ihren Artikel da.</summary>
    [DatenbankFact]
    public async Task Entfernen_und_gleichzeitig_anfragen_laesst_keine_Position_ohne_Artikel()
    {
        using var vertrieb = await Vertrieb();
        for (var i = 0; i < 6; i++)
        {
            var a = await Neu(vertrieb, "Wettlauf GmbH", Zeile($"WL-{i}"));
            await Task.WhenAll(Aktion(vertrieb, a, "Entfernen", 1), Neu(vertrieb, "Wettlauf GmbH", Zeile($"WL-{i}")));
        }
        Assert.Equal(0, await db.ZaehleAsync("select count(*) from {p}kalkulation.anfrageposition p join {p}kalkulation.anfrage a on a.id = p.anfrage_id where a.kunde = 'Wettlauf GmbH' and not exists (select 1 from {p}material.artikel x where x.nummer = p.artikel)"));
        Assert.Equal(6, await db.ZaehleAsync("select count(*) from {p}kalkulation.anfrageposition p join {p}kalkulation.anfrage a on a.id = p.anfrage_id where a.kunde = 'Wettlauf GmbH'"));
    }

    [DatenbankFact]
    public async Task Zeichnungsnummer_berichtigt_der_Erfasser_in_der_Zeile_bis_zur_Kalkulation()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var a = await Neu(vertrieb, "Tippfehler GmbH", Zeile("TF-10"), Zeile("TF-20"));
        var artikel = T(Pos(a, 1), "artikel")!;
        // Die Nummer gehört schon zu einem anderen Teil des Kunden: Nichts ändert sich.
        var doppelt = await Aendere(vertrieb, a, 1, new { zeichnungsnummer = "tf 20" }, HttpStatusCode.BadRequest);
        Assert.Contains(T(Pos(a, 2), "artikel")!, doppelt["errors"]!["zeichnungsnummer"]![0]!.ToString(), StringComparison.Ordinal);

        a = await Aendere(vertrieb, a, 1, new { zeichnungsnummer = "TF-11" });
        Assert.Equal(("TF-11", artikel), (T(Pos(a, 1), "zeichnungsnummer"), T(Pos(a, 1), "artikel")));
        Assert.Equal("TF-11", T((await Get(vertrieb, $"{A}?nummern={artikel}&auswahl=Alle"))["zeilen"]![0], "zeichnungsnummer"));
        // Der neue Index danach findet denselben Artikel.
        a = await Aendere(vertrieb, a, 1, new { index = "B" });
        Assert.Equal(("B", artikel), (T(Pos(a, 1), "index"), T(Pos(a, 1), "artikel")));

        await Kalkulieren(kalkulator, a, 1);
        Assert.Contains("schon kalkuliert", (await Aendere(vertrieb, await Mappe(vertrieb, a), 1, new { zeichnungsnummer = "TF-12" }, HttpStatusCode.BadRequest)).ToJsonString(), StringComparison.Ordinal);
    }

    /// <summary>Konzept 11.3: Ein Teil vom Telefon hat keine Zeichnung. Es fehlt nichts, es ist kalkulierbar und freigebbar.</summary>
    [DatenbankFact]
    public async Task Teil_ohne_Zeichnung_bekommt_eine_Ersatzkennung_und_keine_Rueckfrage()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        object[] zeilen = [Zeile("OZ-A"), Zeile("", null, "Griffstange"), Zeile("", null, "Griffstange"), Zeile("", null, "Deckel")];
        var a = await Neu(vertrieb, "Telefon GmbH", zeilen);
        var nr = I(a, "nummer");
        Assert.Equal([$"OZ-{nr}-2", $"OZ-{nr}-3", $"OZ-{nr}-4"], Positionen(a).Skip(1).Select(p => T(p, "zeichnungsnummer")!));
        Assert.Equal(4, Positionen(a).Select(p => T(p, "artikel")).Distinct().Count());
        Assert.All(Positionen(a).Skip(1), p => Assert.Equal(("ohne", "Offen", null), (T(p, "index"), T(p, "status"), T(p, "rueckfrage"))));

        // Dieselbe Liste noch einmal legt nichts an, ein weiteres Teil bekommt die nächste Kennung.
        var noch = await Post(vertrieb, $"{N}/{T(a, "id")}/positionen", new { zeilen = zeilen.Append(Zeile("", null, "Knauf")) });
        Assert.Equal((1, 4), (I(noch, "angelegt"), I(noch, "uebersprungen")));
        Assert.Equal($"OZ-{nr}-5", T(Pos(noch["anfrage"]!, 5), "zeichnungsnummer"));
        // Ähnlich klingt die Ersatzkennung keiner anderen: Die Vorschau warnt nur wegen der Bezeichnung.
        var vorschau = await Post(vertrieb, $"{N}/pruefen", new { kunde = "Telefon GmbH", zeilen = new[] { Zeile("", null, "Schwenkarm") } });
        Assert.Empty(vorschau["zeilen"]![0]!["aehnliche"]!.AsArray());

        var k = await Kalkulieren(kalkulator, a, 2);
        await Freigeben(kalkulator, k);
        Assert.Equal("Freigegeben", T(Pos(await Mappe(vertrieb, a), 2), "status"));

        // Ein Index ohne Nummer und eine Datei ohne Nummer nennen eine Zeichnung: Dann fehlt ihre Nummer.
        Assert.Contains("zeilen[0].zeichnungsnummer", (await Post(vertrieb, $"{N}/{T(a, "id")}/positionen", new { zeilen = new[] { Zeile("", "B", "Hebel") } }, HttpStatusCode.BadRequest))["errors"]!.AsObject().Select(e => e.Key));
        Assert.Contains("zeilen[0].zeichnungsnummer", (await Post(vertrieb, $"{N}/{T(a, "id")}/positionen",
            new { zeilen = new[] { Zeile("", null, "Hebel") }, dateien = new[] { new { eingang = Guid.NewGuid(), zeile = 0 } } }, HttpStatusCode.BadRequest))["errors"]!.AsObject().Select(e => e.Key));
    }

    [DatenbankFact]
    public async Task Gleichzeitig_verschiedene_Teile_ohne_Zeichnung_bekommen_je_einen_Artikel()
    {
        using var vertrieb = await Vertrieb();
        var a = await Neu(vertrieb, "Zuruf GmbH", Zeile("ZR-1"));
        string[] namen = ["Griff", "Deckel", "Knauf", "Hebel"];
        await Task.WhenAll(namen.Select(n => Post(vertrieb, $"{N}/{T(a, "id")}/positionen", new { zeilen = new[] { Zeile("", null, n) } })));
        var danach = Positionen(await Mappe(vertrieb, a)).Skip(1).ToList();
        Assert.Equal(namen.Order(), danach.Select(p => T(p, "bezeichnung")!).Order());
        Assert.Equal(4, danach.Select(p => T(p, "artikel")).Distinct().Count());
        foreach (var p in danach)
        {
            Assert.Equal(T(p, "bezeichnung"), T((await Get(vertrieb, $"{A}?nummern={T(p, "artikel")}&auswahl=Alle"))["zeilen"]![0], "bezeichnung"));
        }
    }

    [DatenbankFact]
    public async Task Nachgereichte_Zeichnung_ersetzt_die_Ersatzkennung_am_selben_Artikel()
    {
        const string D = "/api/dms/dokumente";
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var a = await Neu(vertrieb, "Nachreichen GmbH", Zeile("NR-1"), Zeile("", null, "Hebel"), Zeile("", null, "Knauf"));
        var artikel = T(Pos(a, 2), "artikel")!;
        await Post(vertrieb, D, new { modul = "material", objektart = "Artikelindex", schluessel = $"{artikel}/ohne", dateiname = "Skizze.txt", bloecke = new[] { Convert.ToBase64String("Skizze"u8.ToArray()) } }, HttpStatusCode.Created);
        var k = await Kalkulieren(kalkulator, a, 2);
        a = await Mappe(vertrieb, a);
        Task<JsonNode> Reiche(int position, object inhalt, HttpStatusCode erwartet = HttpStatusCode.OK) => Post(vertrieb, $"{N}/{T(a, "id")}/positionen/{T(Pos(a, position), "id")}/zeichnung", inhalt, erwartet);

        // Die Zeichnung gehört schon zu einem anderen Teil dieses Kunden: Nichts ändert sich.
        Assert.Contains(T(Pos(a, 1), "artikel")!, (await Reiche(2, new { zeichnungsnummer = "nr 1", index = "A" }, HttpStatusCode.BadRequest))["errors"]!["zeichnungsnummer"]![0]!.ToString(), StringComparison.Ordinal);
        await Reiche(2, new { zeichnungsnummer = " " }, HttpStatusCode.BadRequest);

        a = await Reiche(2, new { zeichnungsnummer = "NR-77", index = "B" });
        var p = Pos(a, 2);
        Assert.Equal(("NR-77", "B", artikel), (T(p, "zeichnungsnummer"), T(p, "index"), T(p, "artikel")));
        // Wer schon rechnet, erfährt es.
        Assert.Equal(("Zeichnung NR-77, Index B", "true"), (T(p["rueckfrage"], "antwort"), T(p["rueckfrage"], "antwortNeu")));
        var stamm = (await Get(vertrieb, $"{A}?nummern={artikel}&auswahl=Alle"))["zeilen"]!.AsArray().Single()!;
        Assert.Equal(("NR-77", "B"), (T(stamm, "zeichnungsnummer"), Assert.Single(stamm["indizes"]!.AsArray().Select(i => T(i, "index")))));
        Assert.Equal(["Skizze.txt"], (await Get(vertrieb, $"{D}?modul=material&objektart=Artikelindex&schluessel={artikel}/B"))["dokumente"]!.AsArray().Select(d => T(d, "dateiname")!));
        var teil = (await Get(kalkulator, $"{K}/{T(k, "id")}"))["auftrag"]!["teil"];
        Assert.Equal(("NR-77", "B"), (T(teil, "zeichnungsnummer"), T(teil, "index")));
        await Reiche(2, new { zeichnungsnummer = "NR-78" }, HttpStatusCode.Conflict);

        // Ohne Index auf der Zeichnung entsteht die Rückfrage; in der Zeile geht es genauso.
        a = await Aendere(vertrieb, a, 3, new { zeichnungsnummer = "NR-88" });
        Assert.Equal(("NR-88", "offen", "Rueckfrage"), (T(Pos(a, 3), "zeichnungsnummer"), T(Pos(a, 3), "index"), T(Pos(a, 3), "status")));

        // Danach greift die Dublettenprüfung: dieselbe Zeichnung in einer anderen Anfrage ist derselbe Artikel.
        var b = await Neu(vertrieb, "Nachreichen GmbH", Zeile("nr77", "B", "Hebel"));
        Assert.Equal(artikel, T(Pos(b, 1), "artikel"));
    }

    [DatenbankFact]
    public async Task Ersatzkennung_in_MM05_berichtigt_heisst_Zeichnung_da_Index_offen()
    {
        using var vertrieb = await Vertrieb();
        var a = await Neu(vertrieb, "Berichtigt GmbH", Zeile("", null, "Hebel"));
        var artikel = (await Get(vertrieb, $"{A}?nummern={T(Pos(a, 1), "artikel")}&auswahl=Alle"))["zeilen"]!.AsArray().Single()!;
        await Put(vertrieb, $"/api/material/vorartikel/{T(artikel, "id")}", new { version = I(artikel, "version"), zeichnungsnummer = "BE-5" });
        await db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();
        var p = Pos(await Mappe(vertrieb, a), 1);
        Assert.Equal(("BE-5", "offen", "Rueckfrage"), (T(p, "zeichnungsnummer"), T(p, "index"), T(p, "status")));
    }

    /// <summary>Konzept 11.4: Eine Zahl in der Zeile gilt allein; ohne Zahl folgen die Zeilen den Mengen für alle.</summary>
    [DatenbankFact]
    public async Task Eine_Menge_in_der_Zeile_heisst_nur_diese_Menge()
    {
        using var vertrieb = await Vertrieb();
        var a = await Neu(vertrieb, "Menge GmbH", Zeile("MG-1", menge: "5"), Zeile("MG-2"));
        Assert.Equal(("[5]", 5), (Pos(a, 1)["vorgabe"]!["staffelmengen"]!.ToJsonString(), I(Pos(a, 1)["vorgabe"]!, "hauptmenge")));
        a = await Put(vertrieb, $"{N}/{T(a, "id")}", new { version = I(a, "version"), kopf = new { kunde = "Menge GmbH", eingang = T(a, "eingang"), staffelmengen = Fuenf, hauptmenge = 25 } });
        Assert.Equal("[5] [5,25]", $"{Pos(a, 1)["vorgabe"]!["staffelmengen"]!.ToJsonString()} {Pos(a, 2)["vorgabe"]!["staffelmengen"]!.ToJsonString()}");
    }

    [DatenbankFact]
    public async Task Abschluss_mit_Grund_schuetzt_die_Anfrage_und_laesst_die_Vorartikel_stehen()
    {
        using var vertrieb = await Vertrieb();
        var a = await Neu(vertrieb, "Ende GmbH", Zeile("EN-1"));
        var pfad = $"{N}/{T(a, "id")}/abschluss";
        Assert.Contains("status", (await Post(vertrieb, pfad, new { version = 1, status = "Angeboten" }, HttpStatusCode.BadRequest))["errors"]!.AsObject().Select(e => e.Key));
        Assert.Contains("grund", (await Post(vertrieb, pfad, new { version = 1, status = "Abgelehnt" }, HttpStatusCode.BadRequest))["errors"]!.AsObject().Select(e => e.Key));
        var zu = await Post(vertrieb, pfad, new { version = 1, status = "Abgelehnt", grund = "Kapazitaet", text = "Halle voll" });
        Assert.Equal(("Abgelehnt", "Kapazitaet", "Halle voll"), (T(zu, "status"), T(zu, "abschlussgrund"), T(zu, "abschlusstext")));
        await Post(vertrieb, $"{N}/{T(a, "id")}/positionen", new { zeilen = new[] { Zeile("EN-2") } }, HttpStatusCode.Conflict);
        await Aktion(vertrieb, a, "Zuweisen", 1, null, HttpStatusCode.Conflict);
        using var loeschen = await vertrieb.DeleteAsync(U($"{N}/{T(a, "id")}"));
        Assert.Equal(HttpStatusCode.Conflict, loeschen.StatusCode);
        Assert.Equal(1, await db.ZaehleAsync("select count(*) from {p}material.artikel where kunde = 'Ende GmbH' and status = 'Vorartikel'"));
        Assert.Equal("Offen", T(await Post(vertrieb, pfad, new { version = 2, status = "Offen" }), "status"));

        // Der Erfasser berichtigt seinen Vorartikel weiter, solange niemand kalkuliert; löschen lässt er sich nicht mehr.
        var nummer = T(Pos(a, 1), "artikel");
        var artikel = (await Get(vertrieb, $"{A}?nummern={nummer}&auswahl=Alle"))["zeilen"]!.AsArray().Single()!;
        await Put(vertrieb, $"/api/material/vorartikel/{T(artikel, "id")}", new { version = I(artikel, "version"), zeichnungsnummer = "EN-1a" });
        Assert.Equal("EN-1a", T(Pos(await Mappe(vertrieb, a), 1), "zeichnungsnummer"));
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        using var artikelLoeschen = await av.DeleteAsync(U($"{A}/{T(artikel, "id")}"));
        Assert.Contains($"Anfrage {I(a, "nummer")}/1", await artikelLoeschen.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Gleiche_Kundenreferenz_beim_selben_Kunden_wird_gefunden_nicht_gesperrt()
    {
        using var c = db.Client();
        async Task<JsonNode> Mit(string kunde, string? partner, string? referenz) =>
            (await Post(c, N, new { kopf = new { kunde, partner, kundenreferenz = referenz, preiseinheit = 1 }, zeilen = Array.Empty<object>() }, HttpStatusCode.Created))["anfrage"]!;
        async Task<List<int>> Gleiche(string kunde, string? partner, string referenz, JsonNode? ausser = null) =>
            [.. (await Get(c, $"{N}/gleiche-referenz?kunde={Uri.EscapeDataString(kunde)}&partner={partner}&referenz={Uri.EscapeDataString(referenz)}{(ausser is null ? "" : $"&ausser={ausser["id"]}")}")).AsArray().Select(a => I(a!, "nummer"))];

        var erste = await Mit("Referenz Beispiel GmbH", null, "REF 2026-0815");
        var stamm = await Mit("Beispielkunde", "100002", "REF 2026-0815");
        await Mit("Referenz Beispiel GmbH", null, null);

        Assert.Equal([I(erste, "nummer")], await Gleiche("referenz beispiel gmbh ", null, " ref2026-0815"));
        Assert.Equal([I(stamm, "nummer")], await Gleiche("anders geschrieben", "100002", "Ref 2026 - 0815"));
        Assert.Empty(await Gleiche("Referenz Beispiel GmbH", null, "REF 2026-0815", erste));
        Assert.Empty(await Gleiche("Referenz Beispiel GmbH", null, "REF 2026-081"));
        Assert.Empty(await Gleiche("Referenz Beispiel GmbH", null, "  "));
        // Hinweis, keine Sperre: Dieselbe Referenz lässt sich noch einmal anlegen; die neueste steht vorn.
        var zweite = await Mit("Referenz Beispiel GmbH", null, "ref 2026-0815");
        Assert.Equal([I(zweite, "nummer"), I(erste, "nummer")], await Gleiche("Referenz Beispiel GmbH", null, "REF 2026-0815"));
    }

    [DatenbankFact]
    public async Task Kunde_aus_dem_Partnerstamm_mit_Vorgaben_der_letzten_Anfrage()
    {
        using var vertrieb = await Vertrieb();
        var partner = (await Get(vertrieb, "/api/partner?rolle=Kunde&groesse=1"))["zeilen"]![0]!;
        var (nummer, kurz) = (T(partner, "nummer")!, T(partner, "kurzname")!);
        var a = (await Post(vertrieb, N, new { kopf = new { kunde = "egal", partner = nummer, staffelmengen = Drei, hauptmenge = 30, preiseinheit = 10 } }, HttpStatusCode.Created))["anfrage"]!;
        Assert.Equal((nummer, kurz), (T(a, "partner"), T(a, "kunde")));
        var v = await Get(vertrieb, $"{N}/vorgaben?kunde={Uri.EscapeDataString(kurz)}");
        Assert.Equal(("[3,30]", 30, 10, I(a, "nummer")), (v["vorgabe"]!["staffelmengen"]!.ToJsonString(), I(v["vorgabe"]!, "hauptmenge"), I(v["vorgabe"]!, "preiseinheit"), I(v, "aus")));
        Assert.Contains("kunde", (await Post(vertrieb, N, new { kopf = new { kunde = "x", partner = "999999" } }, HttpStatusCode.BadRequest))["errors"]!.AsObject().Select(e => e.Key));
        Assert.Contains((await Get(vertrieb, $"{N}/zustaendige")).AsArray(), p => T(p, "name") == "Demo Kalkulator" && p!["kalkulation"]!.GetValue<bool>());
        using var weg = await vertrieb.DeleteAsync(U($"{N}/{T(a, "id")}?version=1"));
        Assert.Equal(HttpStatusCode.NoContent, weg.StatusCode);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Werkzeuge.Contracts;
using UglyToad.PdfPig;

namespace TwErp.Datenbank.Tests;

/// <summary>Werkzeuge gegen PostgreSQL: Stamm, Buchungen, Nachbestellen, Einlesen, Komplettwerkzeug, Werkzeugliste, Rechte und Verträge.</summary>
public sealed class WerkzeugeDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Api = "/api/werkzeuge";
    private const string K = Api + "/komponenten";
    private const string T = Api + "/komplettwerkzeuge";
    private const string L = Api + "/listen";
    private const string B = Api + "/bestellvorschlaege";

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

    private static async Task Delete(HttpClient c, string pfad, HttpStatusCode erwartet = HttpStatusCode.NoContent) => await Lies(await c.DeleteAsync(U(pfad)), erwartet);

    private static string? S(JsonNode? n, string feld) => n?[feld]?.ToString();

    private static int I(JsonNode? n, string feld) => n![feld]!.GetValue<int>();

    private static int V(JsonNode n) => I(n, "version");

    private static List<JsonNode> Liste(JsonNode n, string feld) => [.. n[feld]!.AsArray().Select(x => x!)];

    private static string Fehler(JsonNode n, string feld) => n["errors"]?[feld]?[0]?.ToString() ?? $"kein Fehler an {feld}: {n.ToJsonString()}";

    /// <summary>Bestand als „Ort Zustand Menge“.</summary>
    private static List<string> Bestand(JsonNode k) => [.. Liste(k, "bestand").Select(b => $"{S(b, "lagerort")} {S(b, "zustand")} {S(b, "menge")}")];

    private HttpClient Verwalter() => db.Factory.Als(Systemrollen.Werkzeugverwalter);

    private HttpClient Meister() => db.Factory.Als(Systemrollen.Meister);

    private HttpClient Werker() => db.Factory.Als(Systemrollen.Werker);

    private static JsonObject Neu(string? bestellnummer = null) => new()
    {
        ["version"] = 0,
        ["bezeichnung"] = "Schaftfräser Test",
        ["klasse"] = "SCHAFTFRAESER",
        ["merkmale"] = new JsonArray(new JsonObject { ["kuerzel"] = "DC", ["zahl"] = 12m }, new JsonObject { ["kuerzel"] = "APMX", ["zahl"] = 26m }),
        ["hersteller"] = "Testhersteller",
        ["bestellnummer"] = bestellnummer ?? Guid.NewGuid().ToString("N"),
        ["preisEuro"] = 48.50m,
        ["packung"] = 10,
        ["gesperrt"] = false,
    };

    /// <summary>Zwei Plätze mit eigenem Namen je Test.</summary>
    private static async Task<(Guid A, Guid B, string PfadA, string PfadB)> Orte(HttpClient c)
    {
        var name = "Test " + Guid.NewGuid().ToString("N")[..8];
        var alle = (await Post(c, $"{Api}/lagerorte", new { version = 0, art = "Fach", bezeichnung = name, anzahl = 2 })).AsArray();
        Guid Id(string pfad) => Guid.Parse(S(alle.Single(l => S(l, "pfad") == pfad), "id")!);
        return (Id($"{name} 1"), Id($"{name} 2"), $"{name} 1", $"{name} 2");
    }

    private static async Task<JsonNode> Komponente(HttpClient c, Guid? ort = null, int bestand = 0, Action<JsonObject>? aendern = null)
    {
        var e = Neu();
        (e["bestand"], e["lagerortId"]) = (bestand, ort);
        aendern?.Invoke(e);
        return await Post(c, K, e, HttpStatusCode.Created);
    }

    private static object Buchung(string art, int menge, Guid? von = null, Guid? nach = null, string? vonZustand = null, string? nachZustand = null, Guid? schluessel = null) =>
        new { schluessel = schluessel ?? Guid.NewGuid(), art, menge, vonLagerortId = von, vonZustand, nachLagerortId = nach, nachZustand };

    // ---- Stamm ----

    [DatenbankFact]
    public async Task Komponente_anlegen_aendern_und_Konflikt()
    {
        using var c = Verwalter();
        var (a, _, pfad, _) = await Orte(c);
        var k = await Komponente(c, a, 7);
        Assert.Matches("^WK-[0-9]{6}$", S(k, "nummer"));
        Assert.Equal(("Ø 12 mm, APMX 26 mm", 7, 60m, true), (S(k, "kurztext"), I(k, "bestandNeu"), k["standgroesseKlasse"]!.GetValue<decimal>(), k["klasseAbWerk"]!.GetValue<bool>()));
        Assert.Equal([$"{pfad} Neu 7"], Bestand(k));
        var url = $"{K}/{S(k, "nummer")}";

        var e = Neu(S(k, "bestellnummer"));
        e["version"] = V(k);
        e["merkmale"] = new JsonArray(new JsonObject { ["kuerzel"] = "DC", ["zahl"] = 12.5m }, new JsonObject { ["kuerzel"] = "RE", ["zahl"] = 0.5m });
        // Eine Buchung dazwischen ist kein Konflikt: Sie ändert den Stamm nicht.
        await Post(c, $"{url}/buchungen", Buchung("Entnahme", 2, a));
        var neu = await Put(c, url, e);
        Assert.Equal(("Ø 12,5 mm, RE 0,5 mm", 2, 5), (S(neu, "kurztext"), V(neu), I(neu, "bestandNeu")));
        await Put(c, url, e, HttpStatusCode.Conflict);

        // Dieselbe Bestellnummer desselben Herstellers gibt es schon.
        Assert.Contains(S(k, "nummer")!, Fehler(await Post(c, K, Neu(S(k, "bestellnummer")), HttpStatusCode.BadRequest), "bestellnummer"), StringComparison.Ordinal);
        Assert.Contains((await Get(c, $"{url}/aenderungen")).AsArray(), z => z!.ToJsonString().Contains("RE", StringComparison.Ordinal));
        // Gebucht: nur sperren. Gesperrt: kein Zugang mehr, der Rest lässt sich entnehmen.
        await Delete(c, $"{url}?version=2", HttpStatusCode.Conflict);
        (e["version"], e["gesperrt"]) = (2, true);
        await Put(c, url, e);
        await Post(c, $"{url}/buchungen", Buchung("Zugang", 1, nach: a), HttpStatusCode.Conflict);
        await Post(c, $"{url}/buchungen", Buchung("Entnahme", 1, a));
        // Frisch und unbenutzt: lässt sich löschen.
        var leer = await Komponente(c);
        await Delete(c, $"{K}/{S(leer, "nummer")}?version=1");
        await Get(c, $"{K}/{S(leer, "nummer")}", HttpStatusCode.NotFound);
    }

    [DatenbankFact]
    public async Task Eingaben_nennen_ihr_Feld()
    {
        using var c = Verwalter();
        async Task Pruefe(string feld, Action<JsonObject> falsch)
        {
            var e = Neu();
            falsch(e);
            Assert.NotEmpty(Fehler(await Post(c, K, e, HttpStatusCode.BadRequest), feld));
        }
        await Pruefe("bezeichnung", e => e["bezeichnung"] = " ");
        await Pruefe("klasse", e => e["klasse"] = "GIBTESNICHT");
        await Pruefe("merkmale.SIG", e => e["merkmale"] = new JsonArray(new JsonObject { ["kuerzel"] = "SIG", ["zahl"] = 140 }));
        await Pruefe("merkmale.DC", e => e["merkmale"] = new JsonArray(new JsonObject { ["kuerzel"] = "DC", ["text"] = "zwölf" }));
        await Pruefe("hoechstbestand", e => (e["meldebestand"], e["hoechstbestand"]) = (5, 5));
        await Pruefe("lagerort", e => e["bestand"] = 3);
        await Pruefe("lagerort", e => (e["bestand"], e["lagerortId"]) = (3, Guid.NewGuid()));
        await Pruefe("preisEuro", e => e["preisEuro"] = 1.234m);
        await Pruefe("packung", e => e["packung"] = 0);
    }

    // ---- Buchen ----

    [DatenbankFact]
    public async Task Ein_Fraeser_vom_Zugang_bis_zum_Schleifer_und_zurueck()
    {
        using var c = Verwalter();
        var (a, b, pfadA, pfadB) = await Orte(c);
        var k = await Komponente(c, a, 10);
        var url = $"{K}/{S(k, "nummer")}/buchungen";
        async Task Erwarte(object buchung, params string[] bestand) => Assert.Equal(bestand, Bestand(await Post(c, url, buchung)));

        await Erwarte(Buchung("Umlagerung", 4, a, b), $"{pfadA} Neu 6", $"{pfadB} Neu 4");
        await Erwarte(Buchung("Entnahme", 4, b), $"{pfadA} Neu 6");
        await Erwarte(Buchung("Rueckgabe", 3, nach: b, nachZustand: "ZumSchleifen"), $"{pfadA} Neu 6", $"{pfadB} ZumSchleifen 3");
        await Erwarte(Buchung("Schliff", 3, b, vonZustand: "ZumSchleifen"), $"{pfadA} Neu 6", $"{pfadB} BeimSchleifer 3");
        await Erwarte(Buchung("Schliff", 2, b, b, "BeimSchleifer", "Gebraucht"), $"{pfadA} Neu 6", $"{pfadB} Gebraucht 2", $"{pfadB} BeimSchleifer 1");
        await Erwarte(Buchung("Bruch", 1, a), $"{pfadA} Neu 5", $"{pfadB} Gebraucht 2", $"{pfadB} BeimSchleifer 1", $"{pfadA} Schrott 1");
        // Schon entnommen und an der Maschine gebrochen: Der Bestand bleibt, die Meldung steht im Verlauf.
        await Erwarte(Buchung("Bruch", 1), $"{pfadA} Neu 5", $"{pfadB} Gebraucht 2", $"{pfadB} BeimSchleifer 1", $"{pfadA} Schrott 1");
        await Erwarte(Buchung("Korrektur", 7, nach: a), $"{pfadA} Neu 7", $"{pfadB} Gebraucht 2", $"{pfadB} BeimSchleifer 1", $"{pfadA} Schrott 1");

        Assert.Contains("nur 7", Fehler(await Post(c, url, Buchung("Entnahme", 8, a), HttpStatusCode.BadRequest), "menge"), StringComparison.Ordinal);
        Assert.Contains("keines", Fehler(await Post(c, url, Buchung("Entnahme", 1, b), HttpStatusCode.BadRequest), "menge"), StringComparison.Ordinal);
        var verlauf = await Get(c, $"{url}?groesse=100");
        Assert.Equal(9, I(verlauf, "treffer"));
        Assert.Equal(["Korrektur", "Bruch", "Bruch", "Schliff", "Schliff", "Rueckgabe", "Entnahme", "Umlagerung", "Zugang"], Liste(verlauf, "zeilen").Select(z => S(z, "art")));
    }

    [DatenbankFact]
    public async Task Doppelt_gesendet_bucht_einmal_und_gleichzeitig_geht_nichts_verloren()
    {
        using var c = Verwalter();
        var (a, _, _, _) = await Orte(c);
        var k = await Komponente(c, a, 10);
        var url = $"{K}/{S(k, "nummer")}/buchungen";
        var schluessel = Guid.NewGuid();
        var doppelt = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => c.PostAsJsonAsync(U(url), Buchung("Entnahme", 1, a, schluessel: schluessel))));
        Assert.All(doppelt, x => Assert.Equal(HttpStatusCode.OK, x.StatusCode));
        Assert.Equal(9, I(await Get(c, $"{K}/{S(k, "nummer")}"), "bestandNeu"));
        await Post(c, url, Buchung("Zugang", 1, nach: a, schluessel: schluessel), HttpStatusCode.Conflict);
        // Zwölf wollen je eines, neun sind da.
        var alle = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => c.PostAsJsonAsync(U(url), Buchung("Entnahme", 1, a))));
        Assert.Equal((9, 3), (alle.Count(x => x.StatusCode == HttpStatusCode.OK), alle.Count(x => x.StatusCode == HttpStatusCode.BadRequest)));
        Assert.Empty(Bestand(await Get(c, $"{K}/{S(k, "nummer")}")));
    }

    [DatenbankFact]
    public async Task Zuruecknehmen_einmal_und_nur_die_eigene_von_heute()
    {
        using var c = Verwalter();
        using var werker = Werker();
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        av.DefaultRequestHeaders.Add(TestAnmeldung.NameKopf, "zweite.person");
        var (a, b, pfadA, _) = await Orte(c);
        var k = await Komponente(c, a, 5);
        var url = $"{K}/{S(k, "nummer")}/buchungen";
        async Task<JsonNode> Letzte(HttpClient x) => Liste(await Get(x, url), "zeilen")[0];

        await Post(werker, url, Buchung("Entnahme", 2, a));
        var eigene = await Letzte(werker);
        Assert.True(eigene["zuruecknehmbar"]!.GetValue<bool>());
        Assert.NotNull(S(eigene, "person"));
        // Ein anderer Bucher sieht weder wer es war noch darf er zurücknehmen.
        var fremd = await Letzte(av);
        Assert.Equal((null, false), (S(fremd, "person"), fremd["zuruecknehmbar"]!.GetValue<bool>()));
        await Post(av, $"{url}/{S(eigene, "id")}/zuruecknehmen", new { schluessel = Guid.NewGuid() }, HttpStatusCode.Forbidden);

        var schluessel = Guid.NewGuid();
        var zurueck = await Post(werker, $"{url}/{S(eigene, "id")}/zuruecknehmen", new { schluessel });
        Assert.Equal([$"{pfadA} Neu 5"], Bestand(zurueck));
        await Post(werker, $"{url}/{S(eigene, "id")}/zuruecknehmen", new { schluessel });
        await Post(werker, $"{url}/{S(eigene, "id")}/zuruecknehmen", new { schluessel = Guid.NewGuid() }, HttpStatusCode.Conflict);
        var storno = await Letzte(werker);
        Assert.True(storno["istRuecknahme"]!.GetValue<bool>());
        await Post(c, $"{url}/{S(storno, "id")}/zuruecknehmen", new { schluessel = Guid.NewGuid() }, HttpStatusCode.Conflict);

        // Was weitergewandert ist, lässt sich nicht zurücknehmen.
        await Post(c, url, Buchung("Umlagerung", 5, a, b));
        var umlagerung = await Letzte(c);
        await Post(c, url, Buchung("Entnahme", 1, b));
        await Post(c, $"{url}/{S(umlagerung, "id")}/zuruecknehmen", new { schluessel = Guid.NewGuid() }, HttpStatusCode.Conflict);

        // Zählen ist Sache dessen, der korrigieren darf.
        await Post(werker, url, Buchung("Korrektur", 1, nach: a), HttpStatusCode.Forbidden);
    }

    [DatenbankFact]
    public async Task Verbrauch_schlaegt_den_Meldebestand_vor()
    {
        var uhr = new Uhr(new(2028, 9, 4, 8, 0, 0, DateTimeKind.Local));
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(uhr)));
        using var c = host.Als(Systemrollen.Werkzeugverwalter);
        var (a, _, _, _) = await Orte(c);
        var k = await Komponente(c, a, 100);
        var url = $"{K}/{S(k, "nummer")}";
        uhr.Jetzt = new(2028, 9, 8, 8, 0, 0, DateTimeKind.Local);
        await Post(c, $"{url}/buchungen", Buchung("Entnahme", 30, a));
        // Fünf Arbeitstage sagen noch nichts.
        Assert.Null((await Get(c, url))["meldebestandVorschlag"]);
        // Montag, 04.09. bis Freitag, 29.09.2028: vier volle Wochen, 20 Arbeitstage. 30 / 20 × (3 + 4) = 10,5.
        uhr.Jetzt = new(2028, 9, 29, 20, 0, 0, DateTimeKind.Local);
        var v = (await Get(c, url))["meldebestandVorschlag"]!;
        Assert.Equal((11, 30, 20, 3, 4), (I(v, "meldebestand"), I(v, "verbrauch"), I(v, "arbeitstage"), I(v, "lieferzeitTage"), I(v, "sicherheitTage")));
    }

    private sealed class Uhr(DateTime beginn) : TimeProvider
    {
        public DateTime Jetzt { get; set; } = beginn;

        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(Jetzt).ToUniversalTime();
    }

    // ---- Nachbestellen ----

    [DatenbankFact]
    public async Task Nachbestellen_auf_volle_Packung_und_nie_doppelt()
    {
        using var c = Verwalter();
        var (a, _, _, _) = await Orte(c);
        var k = await Komponente(c, a, 12, e => (e["meldebestand"], e["hoechstbestand"]) = (11, 30));
        var nummer = S(k, "nummer")!;
        var url = $"{K}/{nummer}";
        async Task<JsonNode?> Zeile(string pfad) => Liste(await Get(c, $"{pfad}suche={nummer}"), "zeilen").SingleOrDefault();
        Assert.Null(await Zeile($"{B}?"));

        // Konzept, Rechnung 3: Bestand 11, Höchstbestand 30, Packung 10 → 20 Stück.
        await Post(c, $"{url}/buchungen", Buchung("Entnahme", 1, a));
        var z = (await Zeile($"{B}?"))!;
        Assert.Equal((20, 970m), (I(z, "vorschlag"), z["wertEuro"]!.GetValue<decimal>()));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}werkzeuge\".ausgang where art = 'werkzeuge.meldebestand.unterschritten' and daten::text like '%{nummer}%'"));
        await Post(c, $"{url}/buchungen", Buchung("Entnahme", 1, a));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}werkzeuge\".ausgang where art = 'werkzeuge.meldebestand.unterschritten' and daten::text like '%{nummer}%'"));

        object Bestellt(int menge, int bisher) => new { positionen = new[] { new { nummer, menge, bisher } } };
        await Post(c, $"{B}/bestellt", Bestellt(20, 0), HttpStatusCode.NoContent);
        await Post(c, $"{B}/bestellt", Bestellt(20, 0), HttpStatusCode.NoContent);
        await Post(c, $"{B}/bestellt", Bestellt(30, 0), HttpStatusCode.Conflict);
        Assert.Null(await Zeile($"{B}?"));
        Assert.Equal(20, I(await Zeile($"{B}?bestellt=true&"), "bestellt"));

        // 15 von 20 kommen; zurückgenommen sind wieder 20 unterwegs.
        await Post(c, $"{url}/buchungen", Buchung("Zugang", 15, nach: a));
        Assert.Equal((25, 5), (I(await Get(c, url), "bestandNeu"), I(await Get(c, url), "bestellt")));
        var zugang = Liste(await Get(c, $"{url}/buchungen"), "zeilen")[0];
        var danach = await Post(c, $"{url}/buchungen/{S(zugang, "id")}/zuruecknehmen", new { schluessel = Guid.NewGuid() });
        Assert.Equal((10, 20), (I(danach, "bestandNeu"), I(danach, "bestellt")));
        // Mehr geliefert als bestellt: nichts mehr offen.
        Assert.Equal((35, 0), await Stand(Buchung("Zugang", 25, nach: a)));
        // Doch nicht bestellt.
        await Post(c, $"{B}/bestellt", Bestellt(10, 0), HttpStatusCode.NoContent);
        await Post(c, $"{B}/bestellt", Bestellt(0, 10), HttpStatusCode.NoContent);
        Assert.Contains("Doch nicht bestellt", (await Get(c, $"{url}/aenderungen")).ToString(), StringComparison.Ordinal);

        async Task<(int, int)> Stand(object buchung)
        {
            var n = await Post(c, $"{url}/buchungen", buchung);
            return (I(n, "bestandNeu"), I(n, "bestellt"));
        }
    }

    // ---- Einlesen ----

    [DatenbankFact]
    public async Task Tabelle_einlesen_zweimal_legt_nichts_doppelt_an()
    {
        using var c = Verwalter();
        var (_, _, pfad, _) = await Orte(c);
        var x = Guid.NewGuid().ToString("N")[..6];
        var text = $"Klasse;Bezeichnung;Bestellnummer;DC;Preis;Bestand;Lagerort\nBohrer;Bohrer A {x};{x}-1;8,5;12,40;6;{pfad}\nSchaftfräser;Fräser B {x};{x}-2;12;1.032,00;;\nBohrer;Falsch {x};{x}-3;1.250;;;\nBohrer;Noch einmal {x};{x}-1;8;;;";
        var v = await Post(c, $"{K}/einlesen", new { text, fehlerAuslassen = false });
        Assert.Equal(["klasse", "bezeichnung", "bestellnummer", "m:DC", "preisEuro", "bestand", "lagerort"], Liste(v, "spalten").Select(s => S(s, "feld")));
        var zeilen = Liste(v, "zeilen");
        Assert.Equal([0, 0, 1, 1], zeilen.Select(z => z["fehler"]!.AsArray().Count));
        Assert.Equal(("Ø 8,5 mm", 1032m), (S(zeilen[0], "kurztext"), zeilen[1]["preisEuro"]!.GetValue<decimal>()));
        await Post(c, $"{K}/uebernehmen", new { text, fehlerAuslassen = false }, HttpStatusCode.BadRequest);

        // Zwei drücken zugleich: jede Zeile einmal.
        var beide = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ => await Post(c, $"{K}/uebernehmen", new { text, fehlerAuslassen = true })));
        Assert.Equal(2, beide.Sum(e => Liste(e, "nummern").Count));
        var noch = await Post(c, $"{K}/uebernehmen", new { text, fehlerAuslassen = true });
        Assert.Empty(Liste(noch, "nummern"));
        var bohrer = Liste(await Get(c, $"{K}?suche={x}-1"), "zeilen").Single();
        Assert.Equal((6, $"{pfad} Neu 6"), (I(bohrer, "bestandNeu"), Bestand(bohrer).Single()));
    }

    /// <summary>„Wendeplatte“ geht von selbst, „Fräser“ wird einmal für alle Zeilen gefragt; eine Meldung nennt Feld und getippten Wert.</summary>
    [DatenbankFact]
    public async Task Tabelle_einlesen_uebliche_Worte_Rueckfrage_und_Meldungen_mit_Feld()
    {
        using var c = Verwalter();
        var x = Guid.NewGuid().ToString("N")[..6];
        var text = $"Klasse;Bezeichnung;Bestellnummer;DC;Preis;Bestand;VE\nWendeplatte;Platte {x};{x}-1;;;;\nFräser;Fräser A {x};{x}-2;12;;;\nfräser;Fräser B {x};{x}-3;16;;;\nDingsbums;Etwas {x};{x}-4;;;;\nBohrer;;{x}-5;-8,5;-3;-5;0";
        async Task<(JsonNode V, string[] Fehler)> Lesen(object? klassen)
        {
            var v = await Post(c, $"{K}/einlesen", new { text, fehlerAuslassen = false, klassen });
            return (v, [.. Liste(v, "zeilen").Select(z => string.Join('|', z["fehler"]!.AsArray().Select(f => f!.GetValue<string>())))]);
        }

        var (v, fehler) = await Lesen(null);
        Assert.Equal(["Fräser: SCHAFTFRAESER, PLANFRAESER", "Dingsbums: "], Liste(v, "klassenfragen").Select(f => $"{S(f, "text")}: {string.Join(", ", f["vorschlaege"]!.AsArray().Select(s => s!.GetValue<string>()))}"));
        Assert.Equal(("Wendeschneidplatte", ""), (S(Liste(v, "zeilen")[0], "klasse"), fehler[0]));
        Assert.Equal("Klasse: „Fräser“ kann Schaftfräser oder Planfräser sein. Bitte oben wählen.", fehler[1]);
        Assert.Equal("Klasse: „Dingsbums“ ist nicht bekannt. Bitte oben wählen.", fehler[3]);
        Assert.Equal(
            [
                "Bestand (neu): „-5“ geht nicht. Eine ganze Zahl von 0 bis 100.000.",
                "Bezeichnung: Bitte bezeichnen, höchstens 200 Zeichen.",
                "Preis je Stück: „-3“ geht nicht. Ein Betrag von 0 bis 999.999,99 € mit höchstens zwei Nachkommastellen.",
                "Schneidendurchmesser: „-8,5“ geht nicht. Eine Zahl von 0 bis 99.999 mit höchstens vier Nachkommastellen.",
                "Stück je Packung: „0“ geht nicht. Eine ganze Zahl von 1 bis 10.000.",
            ], fehler[4].Split('|').Order(StringComparer.Ordinal));
        Assert.Null(Liste(v, "zeilen")[4]["bestand"]);

        // Eine Antwort gilt für beide Schreibweisen; die Frage bleibt stehen, damit sie sich ändern lässt. Eine erfundene Klasse zählt nicht.
        (v, fehler) = await Lesen(new Dictionary<string, string> { ["Fräser"] = "PLANFRAESER", ["Dingsbums"] = "GIBTESNICHT" });
        Assert.Equal(["", "", ""], fehler[..3]);
        Assert.Equal(["Planfräser", "Planfräser"], Liste(v, "zeilen").Skip(1).Take(2).Select(z => S(z, "klasse")));
        Assert.Equal(2, Liste(v, "klassenfragen").Count);
        Assert.Equal("Klasse: „Dingsbums“ ist nicht bekannt. Bitte oben wählen.", fehler[3]);

        var e = await Post(c, $"{K}/uebernehmen", new { text, fehlerAuslassen = true, klassen = new Dictionary<string, string> { ["Fräser"] = "PLANFRAESER" } });
        Assert.Equal((3, 2), (Liste(e, "nummern").Count, I(e, "ausgelassen")));
        Assert.Equal("Planfräser", S(Liste(await Get(c, $"{K}?suche={x}-3"), "zeilen").Single(), "klasse"));
    }

    // ---- Komplettwerkzeug ----

    [DatenbankFact]
    public async Task Komplettwerkzeug_mit_Stueckliste_Nummer_nach_Art_und_Loeschschutz()
    {
        using var c = Verwalter();
        var (a, _, pfad, _) = await Orte(c);
        var fraeser = S(await Komponente(c, a, 3), "nummer")!;
        JsonObject Typ(string klasse) => new()
        {
            ["version"] = 0,
            ["bezeichnung"] = "Fräser im Futter",
            ["klasse"] = klasse,
            ["laengeMm"] = 125m,
            ["laengeToleranzMm"] = 0.5m,
            ["durchmesserMm"] = 12m,
            ["aufnahme"] = "SK40",
            ["gesperrt"] = false,
            ["stueckliste"] = new JsonArray(new JsonObject { ["komponente"] = "WK-000007", ["menge"] = 1 }, new JsonObject { ["komponente"] = fraeser.ToLowerInvariant(), ["menge"] = 1 }),
            ["maschinen"] = new JsonArray("2201"),
            ["schnittwerte"] = new JsonArray(new JsonObject { ["gruppe"] = "P1", ["vc"] = 180m, ["vorschub"] = 0.06m }),
        };
        var t = await Post(c, T, Typ("SCHAFTFRAESER"), HttpStatusCode.Created);
        var nummer = S(t, "nummer")!;
        Assert.Matches("^T-1[0-9]{4}$", nummer);
        Assert.Matches("^T-2[0-9]{4}$", S(await Post(c, T, Typ("BOHRER"), HttpStatusCode.Created), "nummer"));
        Assert.Equal(["WK-000007", fraeser], Liste(t, "stueckliste").Select(z => S(z, "komponente")));
        Assert.Equal(pfad, S(Liste(t, "stueckliste")[1]["orte"]![0], "lagerort"));
        Assert.Contains(nummer, (await Get(c, $"{K}/{fraeser}")).ToJsonString(), StringComparison.Ordinal);

        // Reihenfolge und Menge ändern, eine Zeile weg, eine Gruppe dazu.
        var e = Typ("SCHAFTFRAESER");
        e["version"] = 1;
        e["stueckliste"] = new JsonArray(new JsonObject { ["komponente"] = fraeser, ["menge"] = 2 });
        e["schnittwerte"] = new JsonArray(new JsonObject { ["gruppe"] = "P1", ["vc"] = 200m }, new JsonObject { ["gruppe"] = "N1", ["vc"] = 400m });
        t = await Put(c, $"{T}/{nummer}", e);
        Assert.Equal((2, 1, 2, 2), (V(t), Liste(t, "stueckliste").Count, I(Liste(t, "stueckliste")[0], "menge"), Liste(t, "schnittwerte").Count));
        await Put(c, $"{T}/{nummer}", e, HttpStatusCode.Conflict);
        e["version"] = 2;
        e["maschinen"] = new JsonArray("9999");
        e["stueckliste"] = new JsonArray(new JsonObject { ["komponente"] = "WK-999999", ["menge"] = 1 });
        var fehler = await Put(c, $"{T}/{nummer}", e, HttpStatusCode.BadRequest);
        Assert.Contains("9999", Fehler(fehler, "maschinen"), StringComparison.Ordinal);
        Assert.Contains("WK-999999", Fehler(fehler, "stueckliste[0].komponente"), StringComparison.Ordinal);

        await Delete(c, $"{K}/{fraeser}?version=1", HttpStatusCode.Conflict);
        await Delete(c, $"{T}/{nummer}?version=2");
        await Get(c, $"{T}/{nummer}", HttpStatusCode.NotFound);
    }

    // ---- Werkzeugliste ----

    private static JsonObject Werkzeugliste(string programm, params (string? Platz, string? Werkzeug, decimal? Eingriff)[] zeilen) => new()
    {
        ["version"] = 0,
        ["arbeitsplatz"] = "2201",
        ["programm"] = programm,
        ["zeilen"] = new JsonArray([.. zeilen.Select(z => (JsonNode)new JsonObject { ["platz"] = z.Platz, ["komplettwerkzeug"] = z.Werkzeug, ["eingriffJeTeil"] = z.Eingriff })]),
    };

    [DatenbankFact]
    public async Task Werkzeugliste_von_der_Anlage_ueber_Freigabe_zur_naechsten_Version()
    {
        using var c = Verwalter();
        var programm = "O" + Guid.NewGuid().ToString("N")[..8];
        var e = Werkzeugliste(programm, ("1", "T-10001", 2.4m), ("2", "T-20001", 0.088m));
        var l = await Post(c, L, e, HttpStatusCode.Created);
        var url = $"{L}/{S(l, "nummer")}";
        Assert.Contains(S(l, "nummer")!, Fehler(await Post(c, L, Werkzeugliste(programm.ToLowerInvariant(), ("1", "T-10001", 1m)), HttpStatusCode.BadRequest), "programm"), StringComparison.Ordinal);

        // Konzept, Rechnungen 1 und 2: 80 × 2,4 min bei 60 min → 4; 80 × 0,088 m bei 20 m → 1.
        var bedarf = Liste(await Get(c, $"{url}?stueck=80"), "zeilen");
        Assert.Equal([(192m, 4), (7.04m, 1)], bedarf.Select(z => (z["bedarf"]!.GetValue<decimal>(), I(z, "anzahl"))));

        await Post(c, $"{url}/1/freigeben", new { version = 7 }, HttpStatusCode.Conflict);
        await Post(c, $"{url}/1/freigeben", new { version = 1 });
        e["version"] = 2;
        await Put(c, $"{url}/1", e, HttpStatusCode.Conflict);
        await Delete(c, $"{url}/1?stand=2", HttpStatusCode.Conflict);

        // Doppelt gedrückt entsteht eine Version.
        var beide = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => c.PostAsync(U($"{url}/versionen"), null)));
        Assert.All(beide, a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));
        var neu = await Get(c, $"{url}?neueste=true");
        Assert.Equal((2, "InArbeit", 2), (I(neu, "versionsnummer"), S(neu, "status"), Liste(neu, "zeilen").Count));
        Assert.Equal(1, I(await Get(c, url), "versionsnummer"));
        e = Werkzeugliste(programm, ("1", "T-10001", 3m));
        e["version"] = 1;
        await Put(c, $"{url}/2", e);
        e["version"] = 2;
        e["programm"] = "ANDERS";
        Assert.Contains("stehen fest", Fehler(await Put(c, $"{url}/2", e, HttpStatusCode.BadRequest), "programm"), StringComparison.Ordinal);

        await using (var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test"))
        {
            var auskunft = scope.ServiceProvider.GetRequiredService<IWerkzeugAuskunft>();
            Assert.Equal(1, (await auskunft.WerkzeuglisteAsync("2201", programm.ToLowerInvariant()))!.Versionsnummer);
            Assert.Null(await auskunft.WerkzeuglisteAsync("2101", programm));
            Assert.Equal([(192m, 4), (7.04m, 1)], (await auskunft.RuestbedarfAsync(S(l, "nummer")!, 1, 80)).Select(r => (r.Bedarf!.Value, r.Anzahl)));
        }
        // Verworfen: Version 1 gilt weiter.
        await Delete(c, $"{url}/2?stand=2");
        Assert.Equal(1, I(await Get(c, $"{url}?neueste=true"), "versionsnummer"));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}werkzeuge\".ausgang where art = 'werkzeuge.werkzeugliste.freigegeben' and daten::text like '%{S(l, "nummer")}%'"));
    }

    [DatenbankFact]
    public async Task Werkzeugliste_im_laufenden_Auftrag_laesst_sich_nicht_sperren()
    {
        using var c = Verwalter();
        var l = await Post(c, L, Werkzeugliste("O" + Guid.NewGuid().ToString("N")[..8], ("1", "T-10001", 1m)), HttpStatusCode.Created);
        var nummer = S(l, "nummer")!;
        Assert.Equal(1, await db.ZaehleAsync($$"""
            with g as (update "{p}fertigung".arbeitsgang set werkzeugliste = '{{nummer}}' where id = (select g.id from "{p}fertigung".arbeitsgang g join "{p}fertigung".fertigungsauftrag a on a.id = g.fertigungsauftrag_id
              where a.mandant_nummer = '900' and a.status not in ('Abgeschlossen', 'Abgebrochen') and g.status not in ('Fertig', 'Entfallen') limit 1) returning 1) select count(*) from g
            """));
        Assert.Contains("Fertigungsauftrag", S(await Put(c, $"{L}/{nummer}/gesperrt", new { version = 1, gesperrt = true }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Delete(c, $"{L}/{nummer}/1?stand=1", HttpStatusCode.Conflict);
        await db.AusfuehrenAsync($"update \"{db.Praefix}fertigung\".arbeitsgang set werkzeugliste = null where werkzeugliste = '{nummer}'");
        Assert.True((await Put(c, $"{L}/{nummer}/gesperrt", new { version = 1, gesperrt = true }))["gesperrt"]!.GetValue<bool>());
        await Put(c, $"{L}/{nummer}/gesperrt", new { version = 1, gesperrt = false }, HttpStatusCode.Conflict);
        Assert.False((await Put(c, $"{L}/{nummer}/gesperrt", new { version = 2, gesperrt = false }))["gesperrt"]!.GetValue<bool>());
        await Delete(c, $"{L}/{nummer}/1?stand=1");
        await Get(c, $"{L}/{nummer}", HttpStatusCode.NotFound);
    }

    // ---- Liste, Suche, Rechte, Mandant ----

    [DatenbankFact]
    public async Task Demodaten_Suche_und_Scan()
    {
        using var c = Verwalter();
        async Task<List<string?>> Nummern(string frage) => [.. Liste(await Get(c, $"{K}?{frage}"), "zeilen").Select(z => S(z, "nummer"))];
        Assert.Contains("WK-000001", await Nummern("zustand=Nachbestellen&nummern=WK-000001&nummern=WK-000003"));
        Assert.Equal(["WK-000003"], await Nummern("zustand=ZumSchleifen&nummern=WK-000002&nummern=WK-000003"));
        Assert.Contains("WK-000003", await Nummern("durchmesser=8.5"));
        Assert.DoesNotContain("WK-000001", await Nummern("durchmesser=8.5"));
        Assert.Equal(["WK-000001"], await Nummern("suche=lang schaftfräser mt-1200"));
        // Der Schrank zeigt auch, was in seinen Fächern liegt.
        var schrank = (await Get(c, $"{Api}/lagerorte")).AsArray().Single(l => S(l, "pfad") == "Schrank 1")!;
        Assert.Equal(["WK-000001", "WK-000002", "WK-000003", "WK-000004", "WK-000005", "WK-000006"], await Nummern($"lagerort={S(schrank, "id")}&sortierung=nummer"));

        Assert.Contains("WZ02 WK-000001", (await Get(c, "/api/system/nummern?nummer=wkwk-000001")).ToJsonString(), StringComparison.Ordinal);
        using var werker = Werker();
        Assert.Contains("WZ03 WK-000001", (await Get(werker, "/api/system/nummern?nummer=WKWK-000001")).ToJsonString(), StringComparison.Ordinal);
        Assert.Contains("WZ13 T-10001", (await Get(werker, "/api/system/nummern?nummer=t-10001")).ToJsonString(), StringComparison.Ordinal);
        using var pdf = PdfDocument.Open(await werker.GetByteArrayAsync(U($"{K}/etiketten.pdf?nummern=WK-000001&nummern=WK-000003")));
        Assert.Equal(2, pdf.NumberOfPages);
        Assert.Contains("Fach 1", string.Join(' ', pdf.GetPage(1).GetWords().Select(w => w.Text)), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Werker_sieht_keine_Preise_und_andere_Mandanten_sehen_nichts()
    {
        using var c = Verwalter();
        using var werker = Werker();
        var (a, _, _, _) = await Orte(c);
        var k = await Komponente(c, a, 2);
        var url = $"{K}/{S(k, "nummer")}";
        Assert.Contains("preisEuro", (await Get(c, url)).ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Euro", (await Get(werker, url)).ToJsonString() + (await Get(werker, K)).ToJsonString() + (await Get(werker, $"{url}/aenderungen")).ToJsonString(), StringComparison.OrdinalIgnoreCase);

        await db.MandantAnlegenAsync("140");
        using var fremd = db.Client("140");
        foreach (var pfad in new[] { K, T, L })
        {
            Assert.Empty(Liste(await Get(fremd, pfad), "zeilen"));
        }
        Assert.Empty((await Get(fremd, $"{Api}/lagerorte")).AsArray());
        await Get(fremd, url, HttpStatusCode.NotFound);
        await Get(fremd, $"{url}/buchungen", HttpStatusCode.NotFound);
        await Get(fremd, $"{T}/T-10001", HttpStatusCode.NotFound);
        await Get(fremd, $"{L}/WL-00001", HttpStatusCode.NotFound);
        await Post(fremd, $"{url}/buchungen", Buchung("Entnahme", 1, a), HttpStatusCode.NotFound);
        await Post(fremd, $"{B}/bestellt", new { positionen = new[] { new { nummer = S(k, "nummer"), menge = 5, bisher = 0 } } }, HttpStatusCode.NotFound);
        // Der eigene Lagerort eines anderen Mandanten ist keiner.
        var eigen = await Post(fremd, K, Neu(), HttpStatusCode.Created);
        Assert.Equal("WK-000001", S(eigen, "nummer"));
        await Post(fremd, $"{K}/WK-000001/buchungen", Buchung("Zugang", 1, nach: a), HttpStatusCode.BadRequest);
        Assert.Equal(2, I(await Get(c, url), "bestandNeu"));
    }

    // ---- Abnahme: Umwege ----

    private HttpClient Zweiter(string rolle)
    {
        var c = db.Factory.Als(rolle);
        c.DefaultRequestHeaders.Add(TestAnmeldung.NameKopf, "zweite.person");
        return c;
    }

    private static async Task<HttpResponseMessage> Zurueck(HttpClient c, string url, JsonNode buchung) => await c.PostAsJsonAsync(U($"{url}/{S(buchung, "id")}/zuruecknehmen"), new { schluessel = Guid.NewGuid() });

    [DatenbankFact]
    public async Task Nach_dem_Zaehlen_gilt_die_Zaehlung()
    {
        using var c = Verwalter();
        var (a, b, pfadA, _) = await Orte(c);
        var k = await Komponente(c, a, 10);
        var url = $"{K}/{S(k, "nummer")}/buchungen";
        async Task<List<JsonNode>> Verlauf() => Liste(await Get(c, url), "zeilen");
        await Post(c, url, Buchung("Entnahme", 3, a));
        var entnahme = (await Verlauf())[0];
        // Gezählt sind 5: Die Zählung enthält die Entnahme schon, ihre Rücknahme machte daraus 8.
        await Post(c, url, Buchung("Korrektur", 5, nach: a));
        var zaehlung = (await Verlauf())[0];
        Assert.Contains("gezählt", S(await Lies(await Zurueck(c, url, entnahme), HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        Assert.Equal([$"{pfadA} Neu 5"], Bestand(await Get(c, $"{K}/{S(k, "nummer")}")));
        Assert.False((await Verlauf()).Single(z => S(z, "id") == S(entnahme, "id"))["zuruecknehmbar"]!.GetValue<bool>());
        // Danach Gebuchtes und Buchungen an anderen Plätzen gehen weiter zurück, die mittlere vor der letzten.
        await Post(c, url, Buchung("Entnahme", 1, a));
        var mitte = (await Verlauf())[0];
        await Post(c, url, Buchung("Zugang", 4, nach: b));
        Assert.Equal(9, I(await Lies(await Zurueck(c, url, mitte), HttpStatusCode.OK), "bestandNeu"));
        // Ohne die Zählung stehen wieder 7 da, und die Entnahme davor ist wieder frei: 7 + 3 + 4.
        await Lies(await Zurueck(c, url, zaehlung), HttpStatusCode.OK);
        Assert.Equal(14, I(await Lies(await Zurueck(c, url, entnahme), HttpStatusCode.OK), "bestandNeu"));
    }

    [DatenbankFact]
    public async Task Zuruecknehmen_legt_nichts_auf_einen_gesperrten_Platz()
    {
        using var c = Verwalter();
        var (a, _, pfadA, _) = await Orte(c);
        var k = await Komponente(c, a, 2);
        var url = $"{K}/{S(k, "nummer")}/buchungen";
        await Post(c, url, Buchung("Entnahme", 2, a));
        await Put(c, $"{Api}/lagerorte/{a}", new { version = 1, art = "Fach", bezeichnung = pfadA, gesperrt = true });
        var entnahme = Liste(await Get(c, url), "zeilen")[0];
        Assert.Contains("gesperrt", (await Lies(await Zurueck(c, url, entnahme), HttpStatusCode.Conflict)).ToString(), StringComparison.Ordinal);
        Assert.Empty(Bestand(await Get(c, $"{K}/{S(k, "nummer")}")));
    }

    [DatenbankFact]
    public async Task Eine_spaete_Ruecknahme_senkt_den_Verbrauch_nicht()
    {
        var uhr = new Uhr(new(2028, 9, 4, 8, 0, 0, DateTimeKind.Local));
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(uhr)));
        using var c = host.Als(Systemrollen.Werkzeugverwalter);
        var (a, _, _, _) = await Orte(c);
        var k = await Komponente(c, a, 100);
        var url = $"{K}/{S(k, "nummer")}";
        await Post(c, $"{url}/buchungen", Buchung("Entnahme", 30, a));
        var alt = Liste(await Get(c, $"{url}/buchungen"), "zeilen")[0];
        // Montag, 04.12.2028: Die Entnahme vom 04.09. liegt vor den 60 Arbeitstagen, ihre Rücknahme darin.
        uhr.Jetzt = new(2028, 12, 4, 8, 0, 0, DateTimeKind.Local);
        await Post(c, $"{url}/buchungen", Buchung("Entnahme", 60, a));
        await Lies(await Zurueck(c, $"{url}/buchungen", alt), HttpStatusCode.OK);
        // 60 Stück in 60 Tagen × (3 + 4) = 7.
        var v = (await Get(c, url))["meldebestandVorschlag"]!;
        Assert.Equal((7, 60, 60), (I(v, "meldebestand"), I(v, "verbrauch"), I(v, "arbeitstage")));
    }

    [DatenbankFact]
    public async Task Zwei_merken_dieselbe_Bestellung_nur_einer_mit_Erfolg()
    {
        using var c = Verwalter();
        using var zweiter = Zweiter(Systemrollen.Werkzeugverwalter);
        var (a, _, _, _) = await Orte(c);
        var nummer = S(await Komponente(c, a, 5, e => (e["meldebestand"], e["hoechstbestand"]) = (11, 30)), "nummer")!;
        object Bestellt(int menge, int bisher) => new { positionen = new[] { new { nummer, menge, bisher } } };
        await Post(c, $"{B}/bestellt", Bestellt(30, 0), HttpStatusCode.NoContent);
        // Dieselbe Anfrage noch einmal ist in Ordnung, die zweite Person hätte ein zweites Mal bestellt.
        await Post(c, $"{B}/bestellt", Bestellt(30, 0), HttpStatusCode.NoContent);
        Assert.Contains("30 Stück bestellt", S(await Post(zweiter, $"{B}/bestellt", Bestellt(30, 0), HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Zugleich_angelegt_gibt_es_dieselbe_Bestellnummer_nur_einmal()
    {
        using var c = Verwalter();
        for (var runde = 0; runde < 5; runde++)
        {
            var x = "Gl" + Guid.NewGuid().ToString("N")[..8];
            var antworten = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => c.PostAsJsonAsync(U(K), Neu(i % 2 == 0 ? x : x.ToUpperInvariant()))));
            Assert.Single(antworten, a => a.StatusCode == HttpStatusCode.Created);
            foreach (var a in antworten.Where(a => a.StatusCode != HttpStatusCode.Created))
            {
                Assert.Contains("gibt es schon", Fehler(await Lies(a, HttpStatusCode.BadRequest), "bestellnummer"), StringComparison.Ordinal);
            }
        }
        // Ein anderer Hersteller darf dieselbe Nummer haben, ohne Bestellnummer gilt nichts als doppelt.
        var y = "Gl" + Guid.NewGuid().ToString("N")[..8];
        await Komponente(c, aendern: e => e["bestellnummer"] = y);
        await Komponente(c, aendern: e => (e["bestellnummer"], e["hersteller"]) = (y, "Anderer"));
        await Komponente(c, aendern: e => e["bestellnummer"] = null);
        await Komponente(c, aendern: e => e["bestellnummer"] = null);
    }

    [DatenbankFact]
    public async Task Zugleich_geaendert_oder_eingelesen_gibt_es_dieselbe_Bestellnummer_nur_einmal()
    {
        using var c = Verwalter();
        async Task<int> Anzahl(string nummer) => Liste(await Get(c, $"{K}?gesperrte=true&suche={nummer}"), "zeilen").Count(z => string.Equals(S(z, "bestellnummer"), nummer, StringComparison.OrdinalIgnoreCase));
        for (var runde = 0; runde < 5; runde++)
        {
            // Vier verschiedene Werkzeuge bekommen zugleich dieselbe Bestellnummer.
            var x = "Ga" + Guid.NewGuid().ToString("N")[..8];
            var vier = new List<JsonNode>();
            for (var i = 0; i < 4; i++)
            {
                vier.Add(await Komponente(c));
            }
            var geaendert = await Task.WhenAll(vier.Select((k, i) =>
            {
                var e = Neu(i % 2 == 0 ? x : x.ToUpperInvariant());
                e["version"] = V(k);
                return c.PutAsJsonAsync(U($"{K}/{S(k, "nummer")}"), e);
            }));
            Assert.Single(geaendert, a => a.StatusCode == HttpStatusCode.OK);
            foreach (var a in geaendert.Where(a => a.StatusCode != HttpStatusCode.OK))
            {
                Assert.Contains("gibt es schon", Fehler(await Lies(a, HttpStatusCode.BadRequest), "bestellnummer"), StringComparison.Ordinal);
            }
            Assert.Equal(1, await Anzahl(x));

            // Einlesen, Anlegen und Ändern zugleich: Es bleibt bei einem, und nichts ist halb übernommen.
            var y = "Ge" + Guid.NewGuid().ToString("N")[..8];
            var text = $"Klasse;Bezeichnung;Hersteller;Bestellnummer\nBohrer;Erste Zeile;Testhersteller;{y}-1\nBohrer;Zweite Zeile;Testhersteller;{y}";
            var aendern = Neu(y);
            var anderes = await Komponente(c);
            aendern["version"] = V(anderes);
            var alle = await Task.WhenAll(c.PostAsJsonAsync(U($"{K}/uebernehmen"), new { text }), c.PostAsJsonAsync(U(K), Neu(y)), c.PutAsJsonAsync(U($"{K}/{S(anderes, "nummer")}"), aendern));
            Assert.All(alle, a => Assert.True(a.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.BadRequest, a.StatusCode.ToString()));
            Assert.Equal(1, await Anzahl(y));
            Assert.Equal(alle[0].StatusCode == HttpStatusCode.OK ? 1 : 0, await Anzahl(y + "-1"));
        }
    }

    [DatenbankFact]
    public async Task Bestellnummer_bei_Leeren_Sperren_Loeschen_und_nach_dem_Zuruecksetzen()
    {
        using var c = Verwalter();
        var x = "Le" + Guid.NewGuid().ToString("N")[..8];
        var k = await Komponente(c, aendern: e => e["bestellnummer"] = x);
        var url = $"{K}/{S(k, "nummer")}";
        // Gesperrt gibt es das Teil weiterhin: entsperren statt noch einmal anlegen.
        var gesperrt = Neu(x);
        (gesperrt["version"], gesperrt["gesperrt"]) = (V(k), true);
        k = await Put(c, url, gesperrt);
        Assert.Contains(S(k, "nummer")!, Fehler(await Post(c, K, Neu(x), HttpStatusCode.BadRequest), "bestellnummer"), StringComparison.Ordinal);
        // Leerzeichen sind keine Bestellnummer: Danach ist die alte frei.
        var leer = Neu("   ");
        leer["version"] = V(k);
        k = await Put(c, url, leer);
        Assert.Null(S(k, "bestellnummer"));
        var zweite = await Komponente(c, aendern: e => e["bestellnummer"] = $" {x} ");
        Assert.Equal(x, S(zweite, "bestellnummer"));
        // Gelöscht gibt sie ebenfalls frei; ohne Hersteller ist sie eine andere als mit.
        await Delete(c, $"{K}/{S(zweite, "nummer")}?version={V(zweite)}");
        await Komponente(c, aendern: e => e["bestellnummer"] = x);
        await Komponente(c, aendern: e => (e["bestellnummer"], e["hersteller"]) = (x, null));
        Assert.Contains("gibt es schon", Fehler(await Lies(await c.PostAsJsonAsync(U(K), Ohne(x)), HttpStatusCode.BadRequest), "bestellnummer"), StringComparison.Ordinal);

        // Zweimal zurücksetzen, auch wenn ein eigenes Teil inzwischen die Bestellnummer aus den Demodaten trägt.
        var demo = await Get(c, $"{K}/WK-000010");
        var frei = JsonNode.Parse(demo.ToJsonString())!.AsObject();
        (frei["bestellnummer"], frei["bestand"]) = ("Eigene-1", null);
        await Put(c, $"{K}/WK-000010", frei);
        await Komponente(c, aendern: e => (e["bestellnummer"], e["hersteller"]) = ("ML-D15", "Muster Lasertechnik"));
        using var admin = db.Client();
        for (var i = 0; i < 2; i++)
        {
            using var antwort = await admin.PostAsync(U("/api/system/demo/zuruecksetzen"), null);
            Assert.True(antwort.IsSuccessStatusCode, await antwort.Content.ReadAsStringAsync());
        }
        Assert.Equal("ML-D15", S(await Get(c, $"{K}/WK-000010"), "bestellnummer"));

        static JsonObject Ohne(string nummer)
        {
            var e = Neu(nummer.ToUpperInvariant());
            e["hersteller"] = " ";
            return e;
        }
    }

    [DatenbankFact]
    public async Task Bestellnummer_in_anderer_Schreibweise_ist_dieselbe()
    {
        using var c = Verwalter();
        var x = "Ab" + Guid.NewGuid().ToString("N")[..8];
        var k = await Komponente(c, aendern: e => e["bestellnummer"] = x);
        Assert.Contains(S(k, "nummer")!, Fehler(await Post(c, K, Neu(x.ToUpperInvariant()), HttpStatusCode.BadRequest), "bestellnummer"), StringComparison.Ordinal);
        var text = $"Klasse;Bezeichnung;Hersteller;Bestellnummer\nBohrer;Bohrer;TESTHERSTELLER;{x.ToUpperInvariant()}";
        Assert.Equal(S(k, "nummer"), S(Liste(await Post(c, $"{K}/einlesen", new { text }), "zeilen").Single(), "vorhanden"));
    }

    [DatenbankFact]
    public async Task Gesperrte_Werkzeugliste_laesst_sich_nur_noch_entsperren()
    {
        using var c = Verwalter();
        var e = Werkzeugliste("O" + Guid.NewGuid().ToString("N")[..8], ("1", "T-10001", 2.4m));
        var url = $"{L}/{S(await Post(c, L, e, HttpStatusCode.Created), "nummer")}";
        await Put(c, $"{url}/gesperrt", new { version = 1, gesperrt = true });
        e["version"] = 1;
        Assert.Contains("Sperre aufheben", (await Put(c, $"{url}/1", e, HttpStatusCode.Conflict)).ToString(), StringComparison.Ordinal);
        await Post(c, $"{url}/1/freigeben", new { version = 1 }, HttpStatusCode.Conflict);
        await Put(c, $"{url}/gesperrt", new { version = 2, gesperrt = false });
        await Post(c, $"{url}/1/freigeben", new { version = 1 });
    }

    [DatenbankFact]
    public async Task Sperre_am_Schrank_gilt_fuer_die_Faecher()
    {
        await db.MandantAnlegenAsync("142");
        using var c = db.Client("142");
        async Task<List<JsonNode>> Orte() => [.. (await Get(c, $"{Api}/lagerorte")).AsArray().Select(l => l!)];
        async Task<JsonNode> Ort(string pfad) => (await Orte()).Single(l => S(l, "pfad") == pfad);
        async Task Sperren(string pfad, bool gesperrt, HttpStatusCode code = HttpStatusCode.OK)
        {
            var l = await Ort(pfad);
            await Put(c, $"{Api}/lagerorte/{S(l, "id")}", new { version = V(l), art = S(l, "art"), bezeichnung = S(l, "bezeichnung"), gesperrt }, code);
        }
        await Post(c, $"{Api}/lagerorte", new { version = 0, art = "Schrank", bezeichnung = "Schrank" });
        var schrank = S(await Ort("Schrank"), "id");
        await Post(c, $"{Api}/lagerorte", new { version = 0, art = "Fach", bezeichnung = "Fach", anzahl = 2, elternId = schrank });
        var fach = Guid.Parse(S(await Ort("Schrank / Fach 1"), "id")!);
        var url = $"{K}/{S(await Komponente(c, fach, 1), "nummer")}/buchungen";
        await Sperren("Schrank", true, HttpStatusCode.Conflict);
        await Post(c, url, Buchung("Entnahme", 1, fach));
        await Sperren("Schrank", true);
        Assert.All(await Orte(), l => Assert.True(l["gesperrt"]!.GetValue<bool>()));
        Assert.Contains("gesperrt", Fehler(await Post(c, url, Buchung("Zugang", 1, nach: fach), HttpStatusCode.BadRequest), "nachLagerort"), StringComparison.Ordinal);
        await Sperren("Schrank / Fach 1", false, HttpStatusCode.Conflict);
        await Post(c, $"{Api}/lagerorte", new { version = 0, art = "Fach", bezeichnung = "Neu", elternId = schrank }, HttpStatusCode.BadRequest);
        await Sperren("Schrank", false);
        Assert.All(await Orte(), l => Assert.False(l["gesperrt"]!.GetValue<bool>()));
    }

    [DatenbankFact]
    public async Task Lieferant_und_Preis_nur_fuer_Berechtigte_auch_in_der_Suche()
    {
        using var c = Verwalter();
        using var werker = Werker();
        var haendler = "Handel" + Guid.NewGuid().ToString("N")[..8];
        var (a, _, _, _) = await Orte(c);
        var url = $"{K}/{S(await Komponente(c, a, 2, e => e["lieferant"] = haendler), "nummer")}";
        Assert.Equal(haendler, S(await Get(c, url), "lieferant"));
        Assert.Single(Liste(await Get(c, $"{K}?suche={haendler}"), "zeilen"));
        Assert.Empty(Liste(await Get(werker, $"{K}?suche={haendler}"), "zeilen"));
        foreach (var pfad in new[] { url, K + "?groesse=100", url + "/aenderungen", url + "/buchungen" })
        {
            var text = (await Get(werker, pfad)).ToJsonString();
            Assert.DoesNotContain(haendler, text, StringComparison.Ordinal);
            Assert.DoesNotContain("\"lieferant\"", text, StringComparison.Ordinal);
        }
    }

    // ---- Einstellen ----

    [DatenbankFact]
    public async Task Lagerorte_umbenennen_sperren_und_loeschen()
    {
        await db.MandantAnlegenAsync("141");
        using var c = db.Client("141");
        async Task<List<JsonNode>> Anlegen(object ort, HttpStatusCode code = HttpStatusCode.OK) => [.. (await Post(c, $"{Api}/lagerorte", ort, code) as JsonArray ?? []).Select(x => x!)];
        var schrank = (await Anlegen(new { version = 0, art = "Schrank", bezeichnung = "Schrank" })).Single();
        var alle = await Anlegen(new { version = 0, art = "Schublade", bezeichnung = "Schublade", anzahl = 11, elternId = S(schrank, "id") });
        // Natürlich sortiert: 2 vor 10.
        Assert.Equal(["Schrank", "Schrank / Schublade 1", "Schrank / Schublade 2"], alle.Take(3).Select(l => S(l, "pfad")));
        Assert.Equal("Schrank / Schublade 11", S(alle[^1], "pfad"));
        await Anlegen(new { version = 0, art = "Schublade", bezeichnung = "Schublade", anzahl = 3, elternId = S(schrank, "id") }, HttpStatusCode.BadRequest);
        alle = await Anlegen(new { version = 0, art = "Fach", bezeichnung = "Fach", elternId = S(alle[1], "id") });
        var fach = alle.Single(l => S(l, "art") == "Fach");
        await Anlegen(new { version = 0, art = "Fach", bezeichnung = "zu tief", elternId = S(fach, "id") }, HttpStatusCode.BadRequest);

        await Put(c, $"{Api}/lagerorte/{S(schrank, "id")}", new { version = 1, art = "Schrank", bezeichnung = "Halle 2", gesperrt = false });
        var neu = (await Get(c, $"{Api}/lagerorte")).AsArray().Select(l => l!).ToList();
        fach = neu.Single(l => S(l, "id") == S(fach, "id"));
        Assert.Equal("Halle 2 / Schublade 1 / Fach", S(fach, "pfad"));
        Assert.All(neu, l => Assert.StartsWith("Halle 2", S(l, "pfad"), StringComparison.Ordinal));

        var e = Neu();
        (e["bestand"], e["lagerortId"]) = (1, S(fach, "id"));
        var k = await Post(c, K, e, HttpStatusCode.Created);
        object Ort(bool gesperrt, int version) => new { version, art = "Fach", bezeichnung = "Fach", gesperrt };
        await Put(c, $"{Api}/lagerorte/{S(fach, "id")}", Ort(true, V(fach)), HttpStatusCode.Conflict);
        await Post(c, $"{K}/{S(k, "nummer")}/buchungen", Buchung("Entnahme", 1, Guid.Parse(S(fach, "id")!)));
        await Put(c, $"{Api}/lagerorte/{S(fach, "id")}", Ort(true, V(fach)));
        Assert.Contains("gesperrt", Fehler(await Post(c, $"{K}/{S(k, "nummer")}/buchungen", Buchung("Zugang", 1, nach: Guid.Parse(S(fach, "id")!)), HttpStatusCode.BadRequest), "nachLagerort"), StringComparison.Ordinal);
        await Delete(c, $"{Api}/lagerorte/{S(fach, "id")}?version={V(fach) + 1}", HttpStatusCode.Conflict);
        await Delete(c, $"{Api}/lagerorte/{S(neu.Last(), "id")}?version={V(neu.Last())}");
    }

    [DatenbankFact]
    public async Task Klassen_und_Vorgaben_einstellen()
    {
        await db.MandantAnlegenAsync("142");
        using var c = db.Client("142");
        async Task<JsonNode> Klasse(string s) => (await Get(c, $"{Api}/klassen")).AsArray().Single(k => S(k, "schluessel") == s)!;
        var bohrer = await Klasse("BOHRER");
        Assert.Equal((0, true, true), (V(bohrer), bohrer["abWerk"]!.GetValue<bool>(), bohrer["standgroesseAbWerk"]!.GetValue<bool>()));
        bohrer["standgroesse"] = 35m;
        await Put(c, $"{Api}/klassen/BOHRER", bohrer);
        bohrer = await Klasse("BOHRER");
        Assert.Equal((1, 35m, false), (V(bohrer), bohrer["standgroesse"]!.GetValue<decimal>(), bohrer["standgroesseAbWerk"]!.GetValue<bool>()));
        bohrer["version"] = 0;
        await Put(c, $"{Api}/klassen/BOHRER", bohrer, HttpStatusCode.Conflict);

        // Mit eigenen Standgrößen in Metern lässt sich die Klasse nicht auf Minuten stellen.
        var e = Neu();
        (e["klasse"], e["merkmale"], e["standgroesse"]) = ("BOHRER", new JsonArray(), 25m);
        await Post(c, K, e, HttpStatusCode.Created);
        (bohrer["version"], bohrer["standgroessenart"]) = (1, "Zeit");
        Assert.NotEmpty(Fehler(await Put(c, $"{Api}/klassen/BOHRER", bohrer, HttpStatusCode.BadRequest), "standgroessenart"));

        await Put(c, $"{Api}/klassen/SENKER", new { version = 0, bezeichnung = "Senker", art = "Bohrer", merkmale = new[] { new { kuerzel = "DC", bezeichnung = "Durchmesser", einheit = "mm" } }, gesperrt = false });
        await Put(c, $"{Api}/klassen/klein", new { version = 0, bezeichnung = "x", art = "Bohrer", gesperrt = false }, HttpStatusCode.BadRequest);
        await Put(c, $"{Api}/einstellung", new { version = 0, verbrauchTage = 5, lieferzeitTage = 3, sicherheitTage = 4 }, HttpStatusCode.BadRequest);
        Assert.Equal(10, I(await Put(c, $"{Api}/einstellung", new { version = 0, verbrauchTage = 60, lieferzeitTage = 10, sicherheitTage = 4 }), "lieferzeitTage"));
        await Put(c, $"{Api}/einstellung", new { version = 0, verbrauchTage = 60, lieferzeitTage = 10, sicherheitTage = 4 }, HttpStatusCode.Conflict);
    }

    // ---- Nummern, Demo, Menge ----

    /// <summary>Der Kreis liegt hinter dem Bestand, etwa nach einer Sicherung: Er zählt an vorhandenen Nummern vorbei.</summary>
    [DatenbankFact]
    public async Task Vergebene_Nummern_werden_uebersprungen()
    {
        await db.MandantAnlegenAsync("143");
        using var c = db.Client("143");
        Assert.Equal("WK-000001", S(await Post(c, K, Neu(), HttpStatusCode.Created), "nummer"));
        await db.AusfuehrenAsync($"update \"{db.Praefix}werkzeuge\".komponente set nummer = 'WK-000002' where nummer = 'WK-000001' and mandant_nummer = '143'");
        Assert.Equal("WK-000003", S(await Post(c, K, Neu(), HttpStatusCode.Created), "nummer"));
    }

    [DatenbankFact]
    public async Task Demomandant_laesst_sich_zuruecksetzen()
    {
        await db.MandantAnlegenAsync("144", demo: true);
        using var c = db.Client("144");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);
        var orte = (await Get(c, $"{Api}/lagerorte")).AsArray();
        var ort = Guid.Parse(S(orte.Single(l => S(l, "pfad") == "Werkzeugwagen 1"), "id")!);
        await Post(c, $"{K}/WK-000001/buchungen", Buchung("Zugang", 3, nach: ort));
        var id = S(Liste(await Get(c, $"{K}/WK-000001/buchungen"), "zeilen")[0], "id");
        await Post(c, $"{K}/WK-000001/buchungen/{id}/zuruecknehmen", new { schluessel = Guid.NewGuid() });
        await Post(c, K, Neu(), HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync(U("/api/system/demo/zuruecksetzen"), null)).StatusCode);
        var liste = await Get(c, $"{K}?groesse=100");
        Assert.Equal(10, I(liste, "treffer"));
        Assert.Equal(11, I(await Get(c, $"{K}/WK-000001"), "bestandNeu"));
        Assert.Equal(20, I(await Get(c, $"{K}/WK-000001"), "bestellvorschlag"));
    }

    [DatenbankFact]
    public async Task Zwanzigtausend_Komponenten_bremsen_nicht()
    {
        using var c = Verwalter();
        await db.AusfuehrenAsync($$"""
            do $$
            declare spalten text; quelle uuid;
            begin
              select id into quelle from "{p}werkzeuge".komponente where nummer = 'WK-000002' and mandant_nummer = '900';
              select string_agg(quote_ident(column_name), ',') into spalten from information_schema.columns where table_schema = '{p}werkzeuge' and table_name = 'komponente' and is_generated = 'NEVER' and column_name not in ('id', 'nummer', 'bezeichnung', 'bestellnummer', 'bestand_neu');
              execute 'insert into "{p}werkzeuge".komponente (id, nummer, bezeichnung, bestellnummer, bestand_neu, ' || spalten || ') select md5(''wk'' || g)::uuid, ''WK-7'' || lpad(g::text, 6, ''0''), ''Massenbohrer '' || g, ''MB'' || g, case when g % 100 = 0 then 1 else 50 end, ' || spalten || ' from "{p}werkzeuge".komponente, generate_series(1, 20000) g where id = $1' using quelle;
              insert into "{p}werkzeuge".merkmal (id, mandant_nummer, komponente_id, kuerzel, zahl) select md5('wkm' || g)::uuid, '900', md5('wk' || g)::uuid, 'DC', 1000 + g % 5000 from generate_series(1, 20000) g;
            end $$;
            """);
        await db.AusfuehrenAsync("""vacuum analyze "{p}werkzeuge".komponente; """);
        await db.AusfuehrenAsync("""vacuum analyze "{p}werkzeuge".merkmal; """);
        try
        {
            foreach (var pfad in new[] { $"{K}?suche=Massenbohrer 4131", $"{K}?suche=MB4131", $"{K}?durchmesser=1031", $"{K}/WK-000002", $"{B}?groesse=50" })
            {
                var aufwand = await Abfragemesser.MessenAsync(db, c, x => Get(x, pfad));
                Assert.All(aufwand.Plaene.Where(x => !x.Sql.Contains("count(*)", StringComparison.OrdinalIgnoreCase)), x => Assert.True(x.Angefasst < 5_000, $"{pfad}: {x.Angefasst} Zeilen angefasst\n{x.Sql}\n{x.Plan}"));
            }
            // Die Vorprüfung auf doppelte Bestellnummern läuft bei jedem Anlegen (hier abgelehnt, weil der Name fehlt).
            var ohneNamen = Neu("MB4131");
            ohneNamen["bezeichnung"] = "";
            var doppelt = await Abfragemesser.MessenAsync(db, c, async x => (await x.PostAsJsonAsync(U(K), ohneNamen)).Dispose());
            Assert.Contains(doppelt.Plaene, x => x.Sql.Contains("bestellkennung", StringComparison.Ordinal));
            Assert.All(doppelt.Plaene.Where(x => x.Sql.Contains("bestellkennung", StringComparison.Ordinal)), x => Assert.True(x.Angefasst < 50, $"{x.Angefasst} Zeilen angefasst\n{x.Plan}"));
        }
        finally
        {
            await db.AusfuehrenAsync("""delete from "{p}werkzeuge".komponente where nummer like 'WK-7______'; analyze "{p}werkzeuge".komponente;""");
        }
    }
}

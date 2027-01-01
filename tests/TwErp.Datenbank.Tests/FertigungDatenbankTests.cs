using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;
using TwErp.Vorgang;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Fertigungsauftrag und Rückmeldung gegen PostgreSQL: Freigabe mit Karten, doppelte und gleichzeitige Meldungen, Gegenbuchung, Klärung, Halt, Rechte und Demodaten.
/// Der Weg vom Kundenauftrag steht in <see cref="AuftragDatenbankTests"/>.
/// </summary>
public sealed partial class FertigungDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string F = "/api/fertigung";
    private const string A = F + "/auftraege";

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

    private static decimal D(JsonNode n, string feld) => n[feld]!.GetValue<decimal>();

    private static readonly System.Text.Json.JsonSerializerOptions Klartext = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static int I(JsonNode n, string feld) => n[feld]!.GetValue<int>();

    private static List<JsonNode> Liste(JsonNode n, string feld) => [.. n[feld]!.AsArray().Select(x => x!)];

    private static JsonNode Gang(JsonNode a, string nummer = "0010") => Liste(a, "arbeitsgaenge").Single(g => T(g, "nummer") == nummer);

    private static (int Gut, int Ausschuss, int Nacharbeit, int Klaerung) Mengen(JsonNode g) => (I(g["mengen"]!, "gut"), I(g["mengen"]!, "ausschuss"), I(g["mengen"]!, "nacharbeit"), I(g["mengen"]!, "klaerung"));

    private HttpClient Av() => db.Factory.Als(Systemrollen.Arbeitsvorbereitung);

    private HttpClient Meister() => db.Factory.Als(Systemrollen.Meister);

    private HttpClient Werker() => db.Factory.Als(Systemrollen.Werker);

    private static object Drehen(string bezeichnung = "Drehen", decimal ruesten = 10m) => new { bezeichnung, arbeitsplatz = "2101", ruestzeitMin = ruesten, stueckzeitMin = 2m, teileJeEinheit = 1, bedienanteil = 1m };

    /// <summary>Lagerauftrag über ein freies Teil mit zwei Arbeitsgängen, noch nicht freigegeben.</summary>
    private static async Task<JsonNode> Anlegen(HttpClient av, int menge = 10)
    {
        var a = await Post(av, A, new { art = "Lager", bezeichnung = "Prüfbolzen", menge }, HttpStatusCode.Created);
        return await Put(av, $"{A}/{T(a, "nummer")}", new { version = I(a, "version"), menge, einstellteile = 0, ausschussProzent = 0m, arbeitsgaenge = new[] { Drehen(), Drehen("Entgraten", 0m) } });
    }

    private static async Task<JsonNode> Freigegeben(HttpClient av, int menge = 10)
    {
        var a = await Anlegen(av, menge);
        var antwort = await Post(av, $"{A}/freigeben", new { auftraege = new[] { new { nummer = T(a, "nummer"), version = I(a, "version") } } });
        Assert.Empty(Liste(antwort, "abgelehnt"));
        return await Get(av, $"{A}/{T(a, "nummer")}");
    }

    private static object Meldung(JsonNode g, string art, object[]? zeilen = null, Guid? schluessel = null, int? stand = null, int? karte = null, string? grund = null) =>
        new { schluessel = schluessel ?? Guid.NewGuid(), arbeitsgang = T(g, "id"), stand = stand ?? I(g, "version"), art, zeilen, grund, karte };

    private static object Gut(int menge) => new { topf = "Gut", menge };

    private static async Task<JsonNode> Melden(HttpClient c, JsonNode a, string gang, string art, params object[] zeilen)
    {
        await Post(c, $"{F}/rueckmeldungen", Meldung(Gang(a, gang), art, zeilen));
        return await Get(c, $"{A}/{T(a, "nummer")}");
    }

    // ---- Freigabe und Karten ----

    [DatenbankFact]
    public async Task Freigabe_nennt_was_fehlt_legt_Karten_an_und_druckt_sie()
    {
        using var av = Av();
        var leer = await Post(av, A, new { art = "Lager", bezeichnung = "Ohne Plan", menge = 5 }, HttpStatusCode.Created);
        var gut = await Anlegen(av);
        Assert.Equal(("Angelegt", 0), (T(gut, "status"), Liste(gut, "karten").Count));
        var antwort = await Post(av, $"{A}/freigeben", new
        {
            auftraege = new[] { new { nummer = T(leer, "nummer"), version = I(leer, "version") }, new { nummer = T(gut, "nummer"), version = I(gut, "version") }, new { nummer = (string?)"9999999", version = 1 } },
        });
        Assert.Equal([T(gut, "nummer")], Liste(antwort, "freigegeben").Select(n => n.ToString()));
        Assert.Equal(["Es gibt noch keinen Arbeitsgang.", "Diesen Auftrag gibt es nicht."], Liste(antwort, "abgelehnt").Select(z => T(z, "text")));

        gut = await Get(av, $"{A}/{T(gut, "nummer")}");
        Assert.Equal(("Freigegeben", 1), (T(gut, "status"), Liste(gut, "karten").Count));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}fertigung\".ausgang where art = 'fertigung.fertigungsauftrag.freigegeben' and daten::text like '%{T(gut, "nummer")}%'"));
        using (var pdf = PdfDocument.Open(await av.GetByteArrayAsync(U($"{A}/karten.pdf?nummern={T(gut, "nummer")}"))))
        {
            var text = string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
            Assert.Contains(T(gut, "nummer")!, text, StringComparison.Ordinal);
            Assert.Contains("Prüfbolzen", text, StringComparison.Ordinal);
        }
        await Get(av, $"{A}/karten.pdf?nummern={T(leer, "nummer")}", HttpStatusCode.NotFound);
    }

    /// <summary>Neue Karten für drei Behälter machen die erste ungültig; ein Scan sagt es, und melden lässt sich mit ihr nicht.</summary>
    [DatenbankFact]
    public async Task Ersetzte_Karte_nimmt_keine_Meldung_an()
    {
        using var av = Av();
        using var werker = Werker();
        var a = await Freigegeben(av);
        var nummer = T(a, "nummer")!;
        a = await Post(av, $"{A}/{nummer}/karten", new { version = I(a, "version"), behaelter = 3 });
        Assert.Equal([false, true, true, true], Liste(a, "karten").Select(k => k["gueltig"]!.GetValue<bool>()));

        var alt = await Get(werker, $"{F}/scan/FA{nummer}-01");
        Assert.Contains("ersetzt", T(alt, "kartenfehler"), StringComparison.Ordinal);
        var neu = await Get(werker, $"{F}/scan/FA{nummer}-03?arbeitsplatz=2101");
        Assert.Equal((null, T(Gang(a), "id")), (T(neu, "kartenfehler"), T(neu, "naechster")));
        await Post(werker, $"{F}/rueckmeldungen", Meldung(Gang(a), "Start", karte: 1), HttpStatusCode.Conflict);
        await Post(werker, $"{F}/rueckmeldungen", Meldung(Gang(a), "Start", karte: 3));

        // Andere Menge, andere Karte.
        a = await Get(av, $"{A}/{nummer}");
        var gaenge = Liste(a, "arbeitsgaenge").Select(g => g.DeepClone()).ToArray();
        await Put(av, $"{A}/{nummer}", new { version = I(a, "version"), menge = 12, einstellteile = 0, ausschussProzent = 0m, arbeitsgaenge = gaenge }, HttpStatusCode.BadRequest);
        a = await Put(av, $"{A}/{nummer}", new { version = I(a, "version"), menge = 12, einstellteile = 0, ausschussProzent = 0m, arbeitsgaenge = gaenge, grund = "Kunde braucht mehr" });
        Assert.DoesNotContain(Liste(a, "karten"), k => k["gueltig"]!.GetValue<bool>());
        Assert.Contains(Liste(new JsonObject { ["z"] = (await Get(av, $"{A}/{nummer}/aenderungen")).DeepClone() }, "z"), z => z.ToJsonString().Contains("Kunde braucht mehr", StringComparison.Ordinal) || z.ToJsonString().Contains("Menge", StringComparison.Ordinal));
        await Get(werker, $"{F}/scan/CH12345", HttpStatusCode.BadRequest);
    }

    /// <summary>Die Werkzeugausgabe zeigt „4000001/0020“; eingetippt gilt das auch beim Rückmelden.</summary>
    [DatenbankFact]
    public async Task Nummer_mit_Arbeitsgang_fuehrt_zu_diesem_Arbeitsgang()
    {
        using var av = Av();
        using var werker = Werker();
        var a = await Freigegeben(av);
        var nummer = T(a, "nummer")!;
        var zweiter = Liste(a, "arbeitsgaenge")[1];
        var gang = T(zweiter, "nummer")!;
        var s = await Get(werker, $"{F}/scan/{Uri.EscapeDataString($"{nummer}/{gang}")}");
        Assert.Equal((nummer, T(zweiter, "id")), (T(s["fertigungsauftrag"]!, "nummer"), T(s, "naechster")));
        Assert.Contains("noch nicht fertig", T(s, "hinweis"), StringComparison.Ordinal);

        var fehlt = await Get(werker, $"{F}/scan/{Uri.EscapeDataString($"{nummer}/9990")}", HttpStatusCode.NotFound);
        Assert.Contains("9990", T(fehlt, "detail"), StringComparison.Ordinal);
        var unbekannt = await Get(werker, $"{F}/scan/{Uri.EscapeDataString("4999999/0010")}", HttpStatusCode.NotFound);
        Assert.DoesNotContain("%2F", unbekannt.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    // ---- Rückmelden ----

    /// <summary>10 Stück: 8 gut, 1 Ausschuss, 1 in Klärung; der zweite Arbeitsgang bekommt 8, nach der Klärung 9.</summary>
    [DatenbankFact]
    public async Task Vom_Start_bis_zum_Abschluss_mit_Klaerung()
    {
        using var av = Av();
        using var meister = Meister();
        using var werker = Werker();
        var a = await Freigegeben(av);
        var nummer = T(a, "nummer")!;
        await Post(werker, $"{F}/rueckmeldungen", Meldung(Gang(a), "Fertig", [Gut(10)]), HttpStatusCode.BadRequest);
        a = await Melden(werker, a, "0010", "Start");
        Assert.Equal(("InArbeit", "Laeuft", "Ruesten"), (T(a, "status"), T(Gang(a), "status"), T(Gang(a), "phase")));
        a = await Melden(werker, a, "0010", "RuestenFertig");
        // Mehr als da ist, geht nur mit Begründung; Ausschuss nur mit Grund.
        await Post(werker, $"{F}/rueckmeldungen", Meldung(Gang(a), "Fertig", [Gut(11)]), HttpStatusCode.BadRequest);
        await Post(werker, $"{F}/rueckmeldungen", Meldung(Gang(a), "Fertig", [Gut(9), new { topf = "Ausschuss", menge = 1 }]), HttpStatusCode.BadRequest);
        a = await Melden(werker, a, "0010", "Fertig", Gut(8), new { topf = "Ausschuss", menge = 1, grund = "MASS" }, new { topf = "Klaerung", menge = 1, grund = "K_PRUEFEN" });
        Assert.Equal((8, 1, 0, 1), Mengen(Gang(a)));
        Assert.Equal(8, I(Gang(a, "0020"), "offen"));

        await Post(av, $"{A}/{nummer}/abschliessen", new { version = I(a, "version") }, HttpStatusCode.Conflict);
        await Post(werker, $"{F}/arbeitsgaenge/{T(Gang(a), "id")}/klaerung", new { schluessel = Guid.NewGuid(), topf = "Gut", menge = 1 }, HttpStatusCode.Forbidden);
        await Post(meister, $"{F}/arbeitsgaenge/{T(Gang(a), "id")}/klaerung", new { schluessel = Guid.NewGuid(), topf = "Gut", menge = 1, stand = I(Gang(a), "version") });
        a = await Get(werker, $"{A}/{nummer}");
        Assert.Equal((9, 1, 0, 0), Mengen(Gang(a)));

        a = await Melden(werker, a, "0020", "Start");
        a = await Melden(werker, a, "0020", "Fertig", Gut(9));
        Assert.Equal("Fertig", T(a, "status"));
        a = await Post(av, $"{A}/{nummer}/abschliessen", new { version = I(await Get(av, $"{A}/{nummer}"), "version") });
        Assert.Equal("Abgeschlossen", T(a, "status"));
        await Post(werker, $"{F}/rueckmeldungen", Meldung(Gang(a, "0020"), "Start"), HttpStatusCode.Conflict);
    }

    /// <summary>Netzabbruch: Das Gerät sendet dieselbe Meldung noch einmal, auch gleichzeitig. Gebucht wird sie einmal.</summary>
    [DatenbankFact]
    public async Task Dieselbe_Meldung_acht_Mal_gleichzeitig_bucht_einmal()
    {
        using var av = Av();
        using var werker = Werker();
        var a = await Melden(werker, await Freigegeben(av), "0010", "Start");
        var meldung = Meldung(Gang(a), "Fertig", [Gut(10)]);
        var antworten = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => werker.PostAsJsonAsync(U($"{F}/rueckmeldungen"), meldung)));
        Assert.All(antworten, x => Assert.Equal(HttpStatusCode.OK, x.StatusCode));
        var texte = await Task.WhenAll(antworten.Select(x => x.Content.ReadFromJsonAsync<JsonObject>()));
        Assert.Single(texte, x => !x!["schongebucht"]!.GetValue<bool>());
        Assert.Single(texte.Select(x => T(x, "meldung")).Distinct());
        a = await Get(werker, $"{A}/{T(a, "nummer")}");
        Assert.Equal((10, 0, 0, 0), Mengen(Gang(a)));
    }

    /// <summary>Zwei Terminals melden dasselbe mit eigenem Schlüssel: Eines gewinnt, das andere erfährt es.</summary>
    [DatenbankFact]
    public async Task Zwei_Terminals_gleichzeitig_buchen_nicht_doppelt()
    {
        using var av = Av();
        using var werker = Werker();
        var a = await Melden(werker, await Freigegeben(av), "0010", "Start");
        var antworten = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => werker.PostAsJsonAsync(U($"{F}/rueckmeldungen"), Meldung(Gang(a), "Teilmenge", [Gut(4)]))));
        Assert.Equal((1, 5), (antworten.Count(x => x.StatusCode == HttpStatusCode.OK), antworten.Count(x => x.StatusCode == HttpStatusCode.Conflict)));
        a = await Get(werker, $"{A}/{T(a, "nummer")}");
        Assert.Equal((4, 0, 0, 0), Mengen(Gang(a)));
        Assert.Equal(6, I(Gang(a), "offen"));
    }

    /// <summary>Berichtigen ist Gegenbuchung und neue Buchung; die alte Zeile bleibt stehen, und die Summe aller Zeilen ist der Stand.</summary>
    [DatenbankFact]
    public async Task Berichtigen_und_Zuruecknehmen_nur_mit_Gegenbuchung()
    {
        using var av = Av();
        using var meister = Meister();
        using var werker = Werker();
        var a = await Melden(werker, await Freigegeben(av), "0010", "Start");
        a = await Melden(werker, a, "0010", "Fertig", Gut(10));
        var nummer = T(a, "nummer")!;
        async Task<List<JsonNode>> Meldungen(HttpClient c) => [.. (await Get(c, $"{A}/{nummer}/meldungen")).AsArray().Select(x => x!)];
        var letzte = (await Meldungen(meister)).Single(m => m["letzte"]!.GetValue<bool>());
        var storno = $"{F}/rueckmeldungen/{T(letzte, "id")}/storno";
        await Post(werker, storno, new { schluessel = Guid.NewGuid(), grund = "Vertippt" }, HttpStatusCode.Forbidden);
        await Post(meister, storno, new { schluessel = Guid.NewGuid(), grund = "" }, HttpStatusCode.BadRequest);
        await Post(meister, storno, new { schluessel = Guid.NewGuid(), grund = "Vertippt", zeilen = new[] { Gut(9), new { topf = "Ausschuss", menge = 1, grund = "MASS" } } });
        a = await Get(meister, $"{A}/{nummer}");
        Assert.Equal(((9, 1, 0, 0), "Fertig"), (Mengen(Gang(a)), T(Gang(a), "status")));

        // Der nächste Arbeitsgang hat davon schon 9 Stück bearbeitet: Davor lässt sich nichts mehr wegnehmen.
        a = await Melden(werker, a, "0020", "Start");
        a = await Melden(werker, a, "0020", "Fertig", Gut(9));
        letzte = (await Meldungen(meister)).Single(m => m["letzte"]!.GetValue<bool>() && T(m, "gangnummer") == "0010");
        await Post(meister, $"{F}/rueckmeldungen/{T(letzte, "id")}/storno", new { schluessel = Guid.NewGuid(), grund = "Doch falsch" }, HttpStatusCode.Conflict);

        var alle = await Meldungen(meister);
        Assert.Equal(6, alle.Count);
        Assert.Equal(9, alle.Where(m => T(m, "gangnummer") == "0010").SelectMany(m => Liste(m, "zeilen")).Where(z => T(z, "topf") == "Gut").Sum(z => I(z, "menge")));
        // Wer gemeldet hat, sieht der Meister, der Werker nicht; auch nicht im Protokoll.
        Assert.All(alle, m => Assert.NotNull(T(m, "melder")));
        Assert.All(await Meldungen(werker), m => Assert.False(m.AsObject().ContainsKey("melder")));
    }

    [DatenbankFact]
    public async Task Halt_sperrt_an_jedem_Geraet_und_laesst_nur_das_Unterbrechen_zu()
    {
        using var av = Av();
        using var meister = Meister();
        using var werker = Werker();
        var a = await Melden(werker, await Freigegeben(av), "0010", "Start");
        var nummer = T(a, "nummer")!;
        await Post(meister, $"{A}/{nummer}/halt", new { version = I(a, "version"), grund = "" }, HttpStatusCode.BadRequest);
        a = await Post(meister, $"{A}/{nummer}/halt", new { version = I(a, "version"), grund = "Zeichnung unklar" });
        var antwort = await Post(werker, $"{F}/rueckmeldungen", Meldung(Gang(a), "Fertig", [Gut(10)]), HttpStatusCode.Conflict);
        Assert.Contains("Zeichnung unklar", T(antwort, "detail"), StringComparison.Ordinal);
        await Post(werker, $"{F}/rueckmeldungen", Meldung(Gang(a), "Stoerung", grund: "S_ZEICHNUNG"));
        a = await Get(meister, $"{A}/{nummer}");
        a = await Post(meister, $"{A}/{nummer}/halt/aufheben", new { version = I(a, "version") });
        Assert.Empty(Liste(a, "halte"));
        await Melden(werker, a, "0010", "Start");
    }

    /// <summary>Die Maschine steht jetzt: Ein ferner Endtermin darf die Störung nicht ans Ende der Aufgabenliste schieben.</summary>
    [DatenbankFact]
    public async Task Stoerung_ordnet_sich_nach_ihrer_Frist_statt_nach_dem_Endtermin()
    {
        using var av = Av();
        using var meister = Meister();
        using var werker = Werker();
        var a = await Freigegeben(av);
        var endtermin = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(200);
        a = await Put(av, $"{A}/{T(a, "nummer")}", new { version = I(a, "version"), menge = 10, einstellteile = 0, ausschussProzent = 0m, endtermin, grund = "Kunde braucht es später" });
        a = await Melden(werker, a, "0010", "Start");
        await Post(werker, $"{F}/rueckmeldungen", Meldung(Gang(a), "Stoerung", grund: "S_ZEICHNUNG"));
        await db.Factory.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);
        var aufgabe = Assert.Single(Liste(await Get(meister, $"/api/vorgang/aufgaben?sicht=Gruppe&nummern={T(a, "nummer")}"), "zeilen"), z => T(z, "typ") == "fertigung.stoerung.offen");
        Assert.Null(T(aufgabe, "bedarf"));
    }

    // ---- Ändern ----

    /// <summary>Ein eingefügter Arbeitsgang bekommt eine Nummer dazwischen; begonnene behalten Zeiten, freigegebene verschwinden nicht.</summary>
    [DatenbankFact]
    public async Task Arbeitsgang_einfuegen_behaelt_die_Nummern()
    {
        using var av = Av();
        using var werker = Werker();
        var a = await Melden(werker, await Freigegeben(av), "0010", "Start");
        var pfad = $"{A}/{T(a, "nummer")}";
        a = await Get(av, pfad);
        JsonNode Kopie(string nummer) => Gang(a, nummer).DeepClone();
        object Eingabe(params object[] gaenge) => new { version = I(a, "version"), menge = 10, einstellteile = 0, ausschussProzent = 0m, grund = "Bohrung vergessen", arbeitsgaenge = gaenge };
        await Put(av, pfad, Eingabe(Kopie("0020"), Kopie("0010")), HttpStatusCode.BadRequest);
        await Put(av, pfad, Eingabe(Kopie("0010")), HttpStatusCode.BadRequest);
        var anders = Kopie("0010");
        anders["ruestzeitMin"] = 99m;
        await Put(av, pfad, Eingabe(anders, Kopie("0020")), HttpStatusCode.BadRequest);
        a = await Put(av, pfad, Eingabe(Kopie("0010"), Drehen("Bohren"), Kopie("0020")));
        Assert.Equal(["0010 Drehen", "0015 Bohren", "0020 Entgraten"], Liste(a, "arbeitsgaenge").Select(g => $"{T(g, "nummer")} {T(g, "bezeichnung")}"));
        // Veralteter Stand.
        await Put(av, pfad, new { version = 1, menge = 10, einstellteile = 0, ausschussProzent = 0m, grund = "x" }, HttpStatusCode.Conflict);
    }

    /// <summary>Wer Vorgabezeiten nicht sieht, schickt sie nicht mit. Beim Sichern bleiben sie dann stehen.</summary>
    [DatenbankFact]
    public async Task Fehlende_Vorgabezeit_bleibt_unveraendert()
    {
        using var av = Av();
        var a = await Anlegen(av);
        object Ohne(JsonNode g) => new { id = T(g, "id"), bezeichnung = T(g, "bezeichnung"), arbeitsplatz = T(g, "arbeitsplatz"), teileJeEinheit = 1, bedienanteil = 1m };
        a = await Put(av, $"{A}/{T(a, "nummer")}", new { version = I(a, "version"), menge = 12, einstellteile = 0, ausschussProzent = 0m, arbeitsgaenge = new[] { Ohne(Gang(a)), Ohne(Gang(a, "0020")) } });
        Assert.Equal((12, 10m, 2m), (I(a, "menge"), Gang(a)["ruestzeitMin"]!.GetValue<decimal>(), Gang(a)["stueckzeitMin"]!.GetValue<decimal>()));
    }

    /// <summary>Zwanzigtausend erledigte und 400 offene Aufträge: Liste, Vorrat, Suche und Scan lesen nur, was sie zeigen.</summary>
    [DatenbankFact]
    public async Task Viele_erledigte_Auftraege_bremsen_nicht()
    {
        using var av = Av();
        var a = await Freigegeben(av);
        const int Stapel = 2_550;
        for (var von = 1; von <= 20_400; von += Stapel)
        {
            await db.AusfuehrenAsync($$"""
                do $$
                declare kopf text; gang text; quelle uuid;
                begin
                  select id into quelle from "{p}fertigung".fertigungsauftrag where nummer = '{{T(a, "nummer")}}';
                  select string_agg(quote_ident(column_name), ',') into kopf from information_schema.columns where table_schema = '{p}fertigung' and table_name = 'fertigungsauftrag' and is_generated = 'NEVER' and column_name not in ('id', 'nummer', 'status', 'auftrag', 'bezeichnung', 'endtermin');
                  select string_agg(quote_ident(column_name), ',') into gang from information_schema.columns where table_schema = '{p}fertigung' and table_name = 'arbeitsgang' and is_generated = 'NEVER' and column_name not in ('id', 'fertigungsauftrag_id', 'status');
                  execute 'insert into "{p}fertigung".fertigungsauftrag (id, nummer, status, auftrag, bezeichnung, endtermin, ' || kopf || ') select md5(''fk'' || g)::uuid, (7000000 + g)::text, case when g % 51 = 0 then ''Freigegeben'' else ''Abgeschlossen'' end, (3900000 + g / 2)::text, ''Massenteil '' || g, current_date + g % 300, ' || kopf || ' from "{p}fertigung".fertigungsauftrag, generate_series({{von}}, {{von + Stapel - 1}}) g where id = $1' using quelle;
                  execute 'insert into "{p}fertigung".arbeitsgang (id, fertigungsauftrag_id, status, ' || gang || ') select md5(''fg'' || nummer || g)::uuid, md5(''fk'' || g)::uuid, case when g % 51 = 0 then ''Offen'' else ''Fertig'' end, ' || gang || ' from "{p}fertigung".arbeitsgang, generate_series({{von}}, {{von + Stapel - 1}}) g where fertigungsauftrag_id = $1' using quelle;
                end $$;
                """);
        }
        foreach (var tabelle in new[] { "fertigungsauftrag", "arbeitsgang" })
        {
            await db.AusfuehrenAsync($$"""vacuum analyze "{p}fertigung".{{tabelle}}""");
        }
        try
        {
            Assert.True(I(await Get(av, A), "treffer") >= 400);
            foreach (var (pfad, hoechstens) in new[] { (A, 3_000), ($"{A}?suche=Massenteil 4711", 3_000), ($"{A}?suche=3902355", 3_000), ($"{F}/vorrat?arbeitsplatz=2101", 3_000), ($"{F}/scan/{T(a, "nummer")}?arbeitsplatz=2101", 1_000), ($"{A}/{T(a, "nummer")}/meldungen", 1_000) })
            {
                var aufwand = await Abfragemesser.MessenAsync(db, av, c => Get(c, pfad));
                Assert.All(aufwand.Plaene, p => Assert.True(p.Angefasst < hoechstens, $"{pfad}: {p.Angefasst} Zeilen angefasst\n{p.Sql}\n{p.Plan}"));
            }
        }
        finally
        {
            await db.AusfuehrenAsync("""delete from "{p}fertigung".fertigungsauftrag where nummer > '7000000' and length(nummer) = 7; analyze "{p}fertigung".fertigungsauftrag; analyze "{p}fertigung".arbeitsgang;""");
        }
    }

    [DatenbankFact]
    public async Task Betriebsart_nur_Fertig_gilt_je_Gruppe()
    {
        using var av = Av();
        using var werker = Werker();
        var a = await Freigegeben(av);
        var e = await Get(av, $"{F}/einstellung");
        var gruppe = T(Liste(e, "gruppen").Single(g => Liste(g, "arbeitsplaetze").Any(p => p.ToString().StartsWith("2101", StringComparison.Ordinal))), "gruppe");
        e = await Put(av, $"{F}/einstellung", new { version = I(e, "version"), nurFertig = new[] { gruppe }, mitPerson = Array.Empty<string>() });
        try
        {
            await Post(werker, $"{F}/rueckmeldungen", Meldung(Gang(a), "Start"), HttpStatusCode.BadRequest);
            a = await Melden(werker, a, "0010", "Fertig", Gut(10));
            Assert.Equal((10, 0, 0, 0), Mengen(Gang(a)));
        }
        finally
        {
            await Put(av, $"{F}/einstellung", new { version = I(e, "version"), nurFertig = Array.Empty<string>(), mitPerson = Array.Empty<string>() });
        }
    }

    /// <summary>Die Gründe gehören dem gemeinsamen Katalog (QualitaetDatenbankTests); die Fertigung liest sie dort und nimmt selbst keine Änderung mehr an.</summary>
    [DatenbankFact]
    public async Task Gruende_kommen_aus_dem_Fehlerkatalog_und_werden_hier_nicht_gepflegt()
    {
        using var av = Av();
        using var qualitaet = db.Factory.Als(Systemrollen.Qualitaet);
        var abgelehnt = await Put(av, $"{F}/gruende/VERZUG", new { version = 0, art = "Ausschuss", bezeichnung = "Verzogen", gesperrt = false }, HttpStatusCode.Conflict);
        Assert.Contains("Fehlerkatalog", T(abgelehnt, "detail"), StringComparison.Ordinal);
        await Put(qualitaet, "/api/qualitaet/fehlerarten/VERZUG", new { version = 0, art = "Ausschuss", bezeichnung = "Verzogen", gesperrt = false, mitBefund = true });
        Assert.Contains((await Get(av, $"{F}/gruende")).AsArray(), g => (T(g, "schluessel"), T(g, "art"), T(g, "bezeichnung")) == ("VERZUG", "Ausschuss", "Verzogen"));
    }

    // ---- Mandanten ----

    /// <summary>
    /// Jeder Endpunkt des Moduls bleibt im eigenen Mandanten: lesen, ändern, freigeben, Karte, Scan, melden, berichtigen. Beide Mandanten haben einen Auftrag mit derselben Nummer 4000001;
    /// eine Karte aus dem einen Betrieb darf im anderen höchstens dessen eigenen Auftrag finden.
    /// </summary>
    [DatenbankFact]
    public async Task Andere_Mandanten_sehen_nichts_und_aendern_nichts()
    {
        using var admin = db.Client();
        var a = await Freigegeben(admin);
        a = await Melden(admin, a, "0010", "Start");
        a = await Melden(admin, a, "0010", "Fertig", Gut(9), new { topf = "Klaerung", menge = 1, grund = "K_PRUEFEN" });
        var nummer = T(a, "nummer")!;
        var pfad = $"{A}/{nummer}";
        var meldung = T((await Get(admin, pfad + "/meldungen"))[0]!, "id");
        var einstellung = (await Get(admin, $"{F}/einstellung")).ToJsonString();
        var gruende = (await Get(admin, $"{F}/gruende")).ToJsonString();
        var protokoll = (await Get(admin, pfad + "/aenderungen")).ToJsonString();

        await db.MandantAnlegenAsync("972");
        using var fremd = db.Client("972");
        const HttpStatusCode Fehlt = HttpStatusCode.NotFound;
        var stand = I(a, "version");
        await Get(fremd, pfad, Fehlt);
        await Get(fremd, pfad + "/meldungen", Fehlt);
        await Get(fremd, pfad + "/aenderungen", Fehlt);
        await Get(fremd, $"{A}/karten.pdf?nummern={nummer}", Fehlt);
        await Get(fremd, $"{F}/scan/FA{nummer}-01", Fehlt);
        await Get(fremd, $"{F}/scan/{nummer}", Fehlt);
        await Get(fremd, $"{F}/kundenauftraege/3000003", Fehlt);
        await Put(fremd, pfad, new { version = stand, menge = 99, einstellteile = 0, ausschussProzent = 0m, grund = "x" }, Fehlt);
        foreach (var (aktion, inhalt) in new (string, object)[]
        {
            ("abbrechen", new { version = stand, grund = "x" }), ("abschliessen", new { version = stand }), ("kundenaenderung", new { version = stand, uebernehmen = true }),
            ("karten", new { version = stand, behaelter = 1 }), ("halt", new { version = stand, grund = "x" }), ("halt/aufheben", new { version = stand }),
        })
        {
            await Post(fremd, $"{pfad}/{aktion}", inhalt, Fehlt);
        }
        await Post(fremd, $"{F}/rueckmeldungen", Meldung(Gang(a, "0020"), "Start"), Fehlt);
        await Post(fremd, $"{F}/rueckmeldungen/{meldung}/storno", new { schluessel = Guid.NewGuid(), grund = "x" }, Fehlt);
        await Post(fremd, $"{F}/arbeitsgaenge/{T(Gang(a), "id")}/klaerung", new { schluessel = Guid.NewGuid(), stand = I(Gang(a), "version"), topf = "Gut", menge = 1 }, Fehlt);
        await Post(fremd, $"{A}/aus-auftrag", new { auftrag = "3000003" }, HttpStatusCode.BadRequest);
        await Post(fremd, A, new { art = "Kunde", auftrag = "3000003", position = 10, menge = 1 }, HttpStatusCode.BadRequest);
        var wahl = new { positionen = new[] { new { auftrag = "3000003", auftragsposition = 10 } } };
        Assert.Equal((0, "Einen bestätigten Auftrag 3000003 gibt es nicht."), (I(await Get(fremd, $"{F}/ohne-auftrag"), "gesamt"), T(Assert.Single(Liste(await Post(fremd, $"{F}/ohne-auftrag/anlegen", wahl), "positionen")), "grund")));
        await Post(fremd, $"{F}/ohne-auftrag/ausblenden", wahl, HttpStatusCode.BadRequest);
        var frei = await Post(fremd, $"{A}/freigeben", new { auftraege = new[] { new { nummer, version = stand } } });
        Assert.Equal((0, "Diesen Auftrag gibt es nicht."), (Liste(frei, "freigegeben").Count, T(Assert.Single(Liste(frei, "abgelehnt")), "text")));
        Assert.Equal(0, I(await Get(fremd, A), "treffer"));
        Assert.Empty(Liste(await Get(fremd, $"{F}/vorrat"), "plaetze"));
        Assert.Empty(Liste(await Get(fremd, $"{F}/vorrat?arbeitsplatz=2101"), "zeilen"));

        // Derselbe Nummernkreis beginnt in jedem Mandanten von vorn: gleiche Nummer, gleiche Karte, zwei Aufträge.
        const string Gleich = "4000001";
        var vorher = (await Get(admin, $"{A}/{Gleich}")).ToJsonString();
        var eigen = await Post(fremd, A, new { art = "Lager", bezeichnung = "Fremdbolzen", menge = 7 }, HttpStatusCode.Created);
        Assert.Equal(Gleich, T(eigen, "nummer"));
        eigen = await Put(fremd, $"{A}/{Gleich}", new { version = I(eigen, "version"), menge = 7, einstellteile = 0, ausschussProzent = 0m, arbeitsgaenge = new[] { new { bezeichnung = "Bohren", ruestzeitMin = 0m, stueckzeitMin = 1m, teileJeEinheit = 1, bedienanteil = 1m } } });
        Assert.Single(Liste(await Post(fremd, $"{A}/freigeben", new { auftraege = new[] { new { nummer = Gleich, version = I(eigen, "version") } } }), "freigegeben"));
        Assert.Equal(("Fremdbolzen", 7), (T((await Get(fremd, $"{F}/scan/FA{Gleich}-01"))["fertigungsauftrag"], "bezeichnung"), I((await Get(fremd, $"{F}/scan/FA{Gleich}-01"))["fertigungsauftrag"]!, "menge")));
        Assert.Equal("Distanzbuchse", T((await Get(admin, $"{F}/scan/FA{Gleich}-01"))["fertigungsauftrag"], "bezeichnung"));
        using (var pdf = PdfDocument.Open(await fremd.GetByteArrayAsync(U($"{A}/karten.pdf?nummern={Gleich}&nummern={nummer}"))))
        {
            Assert.DoesNotContain("Prüfbolzen", string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text)), StringComparison.Ordinal);
        }
        await Post(fremd, $"{F}/rueckmeldungen", Meldung(Liste(eigen, "arbeitsgaenge").Single(), "Start"));
        await Put(fremd, "/api/qualitaet/fehlerarten/NURHIER", new { version = 0, art = "Ausschuss", bezeichnung = "Nur hier", gesperrt = false, mitBefund = false });
        await Put(fremd, $"{F}/einstellung", new { version = I(await Get(fremd, $"{F}/einstellung"), "version"), nurFertig = Array.Empty<string>(), mitPerson = Array.Empty<string>() });

        // Am ersten Mandanten hat sich nichts geändert.
        Assert.Equal(vorher, (await Get(admin, $"{A}/{Gleich}")).ToJsonString());
        Assert.Equal(a.ToJsonString(), (await Get(admin, pfad)).ToJsonString());
        Assert.Equal(protokoll, (await Get(admin, pfad + "/aenderungen")).ToJsonString());
        Assert.Equal(gruende, (await Get(admin, $"{F}/gruende")).ToJsonString());
        Assert.Equal(einstellung, (await Get(admin, $"{F}/einstellung")).ToJsonString());
    }

    // ---- Liste, Rechte, Demodaten ----

    [DatenbankFact]
    public async Task Demoauftraege_stehen_in_Liste_und_Vorrat()
    {
        using var av = Av();
        using var werker = Werker();
        var liste = await Get(av, $"{A}?suche=Distanzbuchse");
        var z = Liste(liste, "zeilen").Single(x => T(x, "nummer") == "4000001");
        Assert.Equal(("InArbeit", "3000003", "0020 Entgraten"), (T(z, "status"), T(z, "auftrag"), T(z, "arbeitsgang")));
        var achse = Liste(await Get(av, $"{A}?wartetAuf=Freigabe&groesse=200"), "zeilen").Single(x => T(x, "nummer") == "4000002");
        Assert.Equal(["Arbeitsplan", "Arbeitsplatz", "Index", "Material"], Liste(achse, "pruefung").Select(p => T(p, "merkmal")));
        var a = await Get(av, $"{A}/4000001");
        // 45 + 52 × 3,2 = 211,4 Minuten Vorgabe, 195 gemessen: 16,4 weniger, 7,8 %.
        Assert.Equal((211.4m, 195m, -16.4m), (Gang(a)["sollGemeldetMin"]!.GetValue<decimal>(), Gang(a)["istMin"]!.GetValue<decimal>(), Gang(a)["abweichungMin"]!.GetValue<decimal>()));
        Assert.Contains(Liste(await Get(werker, $"{F}/vorrat?arbeitsplatz=2101"), "zeilen"), v => T(v, "nummer") == "4000003");
        // Der Anfang der Nummer genügt dem Befehlsfeld nicht, die ganze oder die Karte schon.
        using var c = db.Client();
        await Post(c, $"{F}/rueckmeldungen", Meldung(Gang(a, "0020"), "Start", karte: 9), HttpStatusCode.Conflict);
    }

    private sealed class FesteUhr(string jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.Parse(jetzt, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 10.03.2031 um 23:30 UTC ist im Betrieb schon der 11.03.: Was am 10. fertig sein sollte, ist überfällig, was heute fertig wird, nicht. Fertige, abgeschlossene und abgebrochene zählen nie, gleich wie alt ihr Termin ist.
    /// </summary>
    [DatenbankFact]
    public async Task Ueberfaellig_ist_was_gestern_fertig_sein_sollte_und_noch_zu_fertigen_ist()
    {
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(new FesteUhr("2031-03-10T23:30:00Z"))));
        using var av = host.Als(Systemrollen.Arbeitsvorbereitung);
        using var meister = host.Als(Systemrollen.Meister);
        const string Wort = "Terminbolzen";
        async Task<JsonNode> Neu(string? endtermin)
        {
            var a = await Post(av, A, new { art = "Lager", bezeichnung = Wort, menge = 10 }, HttpStatusCode.Created);
            return await Put(av, $"{A}/{T(a, "nummer")}", new { version = I(a, "version"), menge = 10, einstellteile = 0, ausschussProzent = 0m, endtermin, arbeitsgaenge = new[] { Drehen() } });
        }
        async Task<JsonNode> Frei(string? endtermin)
        {
            var a = await Neu(endtermin);
            Assert.Empty(Liste(await Post(av, $"{A}/freigeben", new { auftraege = new[] { new { nummer = T(a, "nummer"), version = I(a, "version") } } }), "abgelehnt"));
            return await Get(av, $"{A}/{T(a, "nummer")}");
        }
        // Andere Tests teilen die Datenbank; gezählt wird der Zuwachs.
        var vorher = I((await Get(av, $"{A}?groesse=1"))["zahlen"]!, "Ueberfaellig");
        const string Gestern = "2031-03-10";
        var angelegt = await Neu(Gestern);
        var freigegeben = await Frei(Gestern);
        var laeuft = await Melden(meister, await Frei(Gestern), "0010", "Start");
        var heute = await Frei("2031-03-11");
        await Neu(null);
        var fertig = await Melden(meister, await Melden(meister, await Frei(Gestern), "0010", "Start"), "0010", "Fertig", Gut(10));
        var zu = await Melden(meister, await Melden(meister, await Frei(Gestern), "0010", "Start"), "0010", "Fertig", Gut(10));
        await Post(av, $"{A}/{T(zu, "nummer")}/abschliessen", new { version = I(zu, "version") });
        var weg = await Frei(Gestern);
        await Post(av, $"{A}/{T(weg, "nummer")}/abbrechen", new { version = I(weg, "version"), grund = "Test" });
        Assert.Equal(("InArbeit", "Fertig"), (T(laeuft, "status"), T(fertig, "status")));

        string?[] erwartet = [T(angelegt, "nummer"), T(freigegeben, "nummer"), T(laeuft, "nummer")];
        var liste = await Get(av, $"{A}?wartetAuf=Ueberfaellig&suche={Wort}&groesse=200");
        Assert.Equal(erwartet.Order(), Liste(liste, "zeilen").Select(z => T(z, "nummer")).Order());
        Assert.Equal(vorher + 3, I(liste["zahlen"]!, "Ueberfaellig"));
        // Ohne den Filter trägt jede Zeile dieselbe Auskunft, auch die erledigten.
        foreach (var (abfrage, dabei) in new[] { ("", erwartet), ("&status=Fertig", []), ("&status=Abgeschlossen", []), ("&status=Abgebrochen", []) })
        {
            var zeilen = Liste(await Get(av, $"{A}?suche={Wort}&groesse=200{abfrage}"), "zeilen");
            Assert.NotEmpty(zeilen);
            Assert.Equal(dabei.Order(), zeilen.Where(z => z["ueberfaellig"]!.GetValue<bool>()).Select(z => T(z, "nummer")).Order());
        }
        var vorrat = Liste(await Get(meister, $"{F}/vorrat?arbeitsplatz=2101"), "zeilen").Where(z => T(z, "bezeichnung") == Wort).ToList();
        Assert.Equal(new[] { (T(freigegeben, "nummer"), true), (T(laeuft, "nummer"), true), (T(heute, "nummer"), false) }.Order(), vorrat.Select(z => (T(z, "nummer"), z["ueberfaellig"]!.GetValue<bool>())).Order());
    }

    /// <summary>
    /// 100 bestellt. Drehen: 97 gut, 2 Ausschuss, 1 Nacharbeit → 3 fehlen, auch wenn danach noch ein Arbeitsgang kommt. Entgraten bekommt 97, gut 95 → 5 fehlen.
    /// Mit 5 Einstellteilen werden es 105: Drehen hat 100 gemeldet, 5 offen → 97 + 5 = 102 gut; Entgraten hat 97 gemeldet, 102 − 97 = 5 offen → 95 + 5 = 100 gut, nichts fehlt.
    /// </summary>
    [DatenbankFact]
    public async Task Fehlmenge_wird_Aufgabe_der_Arbeitsvorbereitung_bis_nachgefertigt_ist()
    {
        using var av = Av();
        using var meister = Meister();
        static object Topf(string topf, int menge, string grund) => new { topf, menge, grund };
        async Task<List<string?>> Aufgaben(JsonNode a)
        {
            await db.Factory.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);
            return [.. Liste(await Get(av, $"/api/vorgang/aufgaben?sicht=Gruppe&nummern={T(a, "nummer")}"), "zeilen").Where(z => T(z, "typ") == "fertigung.fehlmenge.offen").Select(z => T(z, "text"))];
        }
        async Task<JsonNode> Fertig(JsonNode a, string gang, params object[] zeilen) => await Melden(meister, await Melden(meister, a, gang, "Start"), gang, "Fertig", zeilen);

        var a = await Fertig(await Freigegeben(av, 100), "0010", Gut(97), Topf("Ausschuss", 2, "MASS"), Topf("Nacharbeit", 1, "N_ENTGRATEN"));
        Assert.Equal(("InArbeit", 3), (T(a, "status"), I(a, "fehlmenge")));
        Assert.StartsWith("3 von 100 Stück fehlen, noch in Nacharbeit oder Klärung: 1. Nachfertigen oder den Kunden fragen.", Assert.Single(await Aufgaben(a)), StringComparison.Ordinal);
        a = await Fertig(a, "0020", Gut(95), Topf("Ausschuss", 2, "MASS"));
        Assert.Equal(("Fertig", 5), (T(a, "status"), I(a, "fehlmenge")));
        Assert.StartsWith("5 von 100 Stück fehlen", Assert.Single(await Aufgaben(a)), StringComparison.Ordinal);

        a = await Put(av, $"{A}/{T(a, "nummer")}", new { version = I(a, "version"), menge = 100, einstellteile = 5, ausschussProzent = 0m, grund = "Fehlmenge nachfertigen" });
        Assert.Equal(("InArbeit", 0, 5), (T(a, "status"), I(a, "fehlmenge"), I(Gang(a), "offen")));
        Assert.Empty(await Aufgaben(a));
        a = await Fertig(a, "0010", Gut(5));
        Assert.Equal(5, I(Gang(a, "0020"), "offen"));
        a = await Fertig(a, "0020", Gut(5));
        Assert.Equal(("Fertig", 0, (100, 2, 0, 0)), (T(a, "status"), I(a, "fehlmenge"), Mengen(Gang(a, "0020"))));
        Assert.Empty(await Aufgaben(a));
    }

    /// <summary>10 bestellt, 8 gut, 2 in Klärung. Gibt der Meister beide frei, fehlt nichts mehr. Nimmt der Kunde 20 % weniger, reichen 10 × 0,8 = 8. Abgeschlossen ist entschieden.</summary>
    [DatenbankFact]
    public async Task Fehlmenge_ist_erledigt_mit_der_Klaerung_dem_Abschluss_und_in_der_Unterlieferung()
    {
        using var av = Av();
        using var meister = Meister();
        async Task<int> Aufgaben(JsonNode a)
        {
            await db.Factory.Services.GetRequiredService<Fristenwaechter>().LaufAsync(abgleichen: true);
            return Liste(await Get(av, $"/api/vorgang/aufgaben?sicht=Gruppe&nummern={T(a, "nummer")}"), "zeilen").Count(z => T(z, "typ") == "fertigung.fehlmenge.offen");
        }
        async Task<JsonNode> Gedreht(params object[] zeilen) => await Melden(meister, await Melden(meister, await Freigegeben(av), "0010", "Start"), "0010", "Fertig", zeilen);

        var klaerung = await Gedreht(Gut(8), new { topf = "Klaerung", menge = 2, grund = "K_PRUEFEN" });
        Assert.Equal(1, await Aufgaben(klaerung));
        await Post(meister, $"{F}/arbeitsgaenge/{T(Gang(klaerung), "id")}/klaerung", new { schluessel = Guid.NewGuid(), topf = "Gut", menge = 2, stand = I(Gang(klaerung), "version") });
        Assert.Equal(0, await Aufgaben(klaerung));

        var genug = await Gedreht(Gut(8));
        Assert.Equal(1, await Aufgaben(genug));
        await db.AusfuehrenAsync($$"""update "{p}fertigung".fertigungsauftrag set forderungen = '[{"art":"Unterlieferung","wert":"20","text":"20 %"}]' where nummer = '{{T(genug, "nummer")}}'""");
        Assert.Equal((0, 0), (await Aufgaben(genug), I(await Get(av, $"{A}/{T(genug, "nummer")}"), "fehlmenge")));

        var zu = await Gedreht(Gut(8));
        zu = await Melden(meister, await Melden(meister, zu, "0020", "Start"), "0020", "Fertig", Gut(8));
        Assert.Equal(1, await Aufgaben(zu));
        await Post(av, $"{A}/{T(zu, "nummer")}/abschliessen", new { version = I(zu, "version") });
        Assert.Equal(0, await Aufgaben(zu));
    }

    /// <summary>
    /// Arbeitsplan eines früheren Auftrags desselben Teils: gleicher Index steht vorn, auch wenn der andere jünger ist. Übernommen werden nur die Arbeitsgänge; 7 Stück, Einstellteile und Material bleiben.
    /// </summary>
    [DatenbankFact]
    public async Task Arbeitsplan_aus_einem_frueheren_Auftrag_desselben_Teils()
    {
        using var av = Av();
        using var meister = Meister();
        var teil = $"AP{Guid.NewGuid():N}"[..12];
        async Task<JsonNode> Mit(JsonNode a, string index, string artikel)
        {
            await db.AusfuehrenAsync($$"""update "{p}fertigung".fertigungsauftrag set artikel = '{{artikel}}', artikel_index = '{{index}}' where nummer = '{{T(a, "nummer")}}'""");
            return await Get(av, $"{A}/{T(a, "nummer")}");
        }
        Task<JsonNode> Uebernehmen(JsonNode a, string? von, bool ersetzen, HttpStatusCode erwartet = HttpStatusCode.OK) => Post(av, $"{A}/{T(a, "nummer")}/arbeitsplan", new { version = I(a, "version"), von, ersetzen }, erwartet);
        async Task<JsonNode> Leer(int menge) => await Mit(await Post(av, A, new { art = "Lager", bezeichnung = "Prüfbolzen", menge }, HttpStatusCode.Created), "B", teil);

        // Vorlage: zwei Arbeitsgänge, der erste ist gemeldet; der dritte entfällt.
        var vorlage = await Anlegen(av, 20);
        vorlage = await Put(av, $"{A}/{T(vorlage, "nummer")}", new
        {
            version = I(vorlage, "version"),
            menge = 20,
            einstellteile = 3,
            ausschussProzent = 5m,
            bemerkung = "alt",
            endtermin = "2031-03-10",
            arbeitsgaenge = new object[]
            {
                new { bezeichnung = "Drehen Seite 1", arbeitsplatz = "2101", ruestzeitMin = 25m, stueckzeitMin = 1.75m, teileJeEinheit = 2, bedienanteil = 0m, programm = "O4711", pruefmitteltyp = "PM1" },
                new { bezeichnung = "Härten", fremd = true, lieferzeitAt = 8 },
                new { bezeichnung = "Waschen", arbeitsplatz = "3301", stueckzeitMin = 0.5m, entfaellt = true },
                new { bezeichnung = "Entgraten", arbeitsplatz = "3301", stueckzeitMin = 0.5m, personErfassen = true },
            },
        });
        Assert.Empty(Liste(await Post(av, $"{A}/freigeben", new { auftraege = new[] { new { nummer = T(vorlage, "nummer"), version = I(vorlage, "version") } } }), "abgelehnt"));
        vorlage = await Melden(meister, await Get(av, $"{A}/{T(vorlage, "nummer")}"), "0010", "Start");
        vorlage = await Mit(vorlage, "B", teil);
        // Jünger, aber anderer Index; ein anderes Teil, ein abgebrochener und ein nicht freigegebener zählen nicht.
        var andererIndex = await Mit(await Freigegeben(av), "A", teil);
        await Mit(await Freigegeben(av), "B", teil + "X");
        var weg = await Mit(await Freigegeben(av), "B", teil);
        await Post(av, $"{A}/{T(weg, "nummer")}/abbrechen", new { version = I(weg, "version"), grund = "Test" });
        var offen = await Mit(await Anlegen(av), "B", teil);

        var a = await Leer(7);
        Assert.Equal([(T(vorlage, "nummer"), "B", 3), (T(andererIndex, "nummer"), "A", 2)], Liste(a, "planquellen").Select(q => (T(q, "nummer"), T(q, "index"), I(q, "arbeitsgaenge"))));
        foreach (var falsch in new[] { null, "9999999", T(weg, "nummer"), T(offen, "nummer"), T(a, "nummer") })
        {
            Assert.Contains("gibt es nicht, oder er ist für ein anderes Teil", (await Uebernehmen(a, falsch, false, HttpStatusCode.BadRequest)).ToJsonString(Klartext), StringComparison.Ordinal);
        }
        a = await Uebernehmen(a, T(vorlage, "nummer"), false);
        Assert.Equal(("Angelegt", 7, 0, 7, null, null), (T(a, "status"), I(a, "menge"), I(a, "einstellteile"), I(a, "fertigungsmenge"), T(a, "endtermin"), T(a, "bemerkung")));
        Assert.Empty(Liste(a, "material"));
        Assert.Equal([("0010", "Drehen Seite 1", "2101", 25m, 1.75m, 2, 0m, "O4711", "PM1"), ("0020", "Härten", null, 0m, 0m, 1, 1m, null, null), ("0030", "Entgraten", "3301", 0m, 0.5m, 1, 1m, null, null)],
            Liste(a, "arbeitsgaenge").Select(g => (T(g, "nummer")!, T(g, "bezeichnung")!, T(g, "arbeitsplatz"), D(g, "ruestzeitMin"), D(g, "stueckzeitMin"), I(g, "teileJeEinheit"), D(g, "bedienanteil"), T(g, "programm"), T(g, "pruefmitteltyp"))));
        Assert.All(Liste(a, "arbeitsgaenge"), g => Assert.Equal(("Offen", (0, 0, 0, 0)), (T(g, "status"), Mengen(g))));
        Assert.Equal((true, true, 8), (Gang(a, "0030")["personErfassen"]!.GetValue<bool>(), Gang(a, "0020")["fremd"]!.GetValue<bool>(), I(Gang(a, "0020"), "lieferzeitAt")));
        Assert.Contains($"Arbeitsplan übernommen aus {T(vorlage, "nummer")}", (await Get(av, $"{A}/{T(a, "nummer")}/aenderungen")).ToJsonString(Klartext), StringComparison.Ordinal);

        // Was da ist, fällt nur mit Ansage weg; der gesperrte und der gelöschte Arbeitsplatz stehen beide in der Prüfung.
        await Uebernehmen(a, T(andererIndex, "nummer"), false, HttpStatusCode.Conflict);
        await db.AusfuehrenAsync($$"""update "{p}fertigung".arbeitsgang g set arbeitsplatz = '9999' from "{p}fertigung".fertigungsauftrag a where a.id = g.fertigungsauftrag_id and g.nummer = '0020' and a.nummer = '{{T(andererIndex, "nummer")}}'""");
        await db.AusfuehrenAsync("""update "{p}ressourcen".arbeitsplatz set gesperrt = true where nummer = '2101'""");
        try
        {
            a = await Uebernehmen(a, T(andererIndex, "nummer"), true);
        }
        finally
        {
            await db.AusfuehrenAsync("""update "{p}ressourcen".arbeitsplatz set gesperrt = false where nummer = '2101'""");
        }
        Assert.Equal(["Drehen", "Entgraten"], Liste(a, "arbeitsgaenge").Select(g => T(g, "bezeichnung")));
        Assert.Equal("Arbeitsplatz 2101 ist gesperrt. Arbeitsplatz 9999 gibt es nicht.", T(Liste(a, "pruefung").Single(p => T(p, "merkmal") == "Arbeitsplatz"), "text"));
        Assert.Contains($"{T(andererIndex, "nummer")}, dort Index A", (await Get(av, $"{A}/{T(a, "nummer")}/aenderungen")).ToJsonString(Klartext), StringComparison.Ordinal);

        // Nach der Freigabe nie.
        Assert.Empty(Liste(vorlage, "planquellen"));
        Assert.Contains("nur vor der Freigabe", T(await Uebernehmen(vorlage, T(andererIndex, "nummer"), true, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Post(meister, $"{A}/{T(a, "nummer")}/arbeitsplan", new { version = I(a, "version"), von = T(vorlage, "nummer"), ersetzen = true }, HttpStatusCode.Forbidden);
    }

    /// <summary>Keine Rolle bekommt je einen Preis oder Kosten aus diesem Modul; den Kunden sieht der Werker nicht, auch nicht über Suche und Protokoll.</summary>
    [DatenbankFact]
    public async Task Niemand_sieht_Kosten_und_der_Werker_keinen_Kunden()
    {
        using var admin = db.Client();
        using var werker = Werker();
        foreach (var pfad in new[] { A, $"{A}/4000001", $"{A}/4000001/meldungen", $"{A}/4000001/aenderungen", $"{F}/scan/4000001", $"{F}/vorrat?arbeitsplatz=2101" })
        {
            var text = (await Get(admin, pfad)).ToJsonString();
            Assert.DoesNotMatch(Kosten(), text);
            text = (await Get(werker, pfad)).ToJsonString();
            Assert.DoesNotContain("Demokunde", text, StringComparison.Ordinal);
            Assert.DoesNotContain("3000003", text, StringComparison.Ordinal);
            Assert.DoesNotContain("\"melder\"", text, StringComparison.Ordinal);
        }
        Assert.Contains(Liste(await Get(admin, $"{A}?suche=Demokunde"), "zeilen"), z => T(z, "nummer") == "4000001");
        Assert.DoesNotContain(Liste(await Get(werker, $"{A}?suche=Demokunde"), "zeilen"), z => T(z, "nummer") == "4000001");
    }

    [GeneratedRegex("(?i)\"[^\"]*(preis|kosten|satz|euro|betrag|wert)[^\"]*\":")]
    private static partial Regex Kosten();
}

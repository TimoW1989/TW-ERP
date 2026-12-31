using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigung.Persistenz;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Vorgang.Contracts;
using UglyToad.PdfPig;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Material am Fertigungsauftrag gegen PostgreSQL: Charge scannen, Rest zurück, Fertigungslos, Sperren, neuer Index und die Verfolgung in beide Richtungen, auch auf Umwegen.
/// Rechengrundlage: 27 Achsen, je ein Zuschnitt zu 2,85 kg = 76,95 kg (Konzept Fertigung 13 Nr. 9); eine Achse wiegt laut Stamm 1,05 kg, 1200 mm Rundstahl Ø 40 wiegen 11,8375 kg.
/// </summary>
public sealed partial class FertigungMaterialDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string F = "/api/fertigung";
    private const string A = F + "/auftraege";
    private const string C = "/api/material/chargen";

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

    private static decimal? D(JsonNode n, string feld) => n[feld]?.GetValue<decimal>();

    private static List<JsonNode> Liste(JsonNode n, string feld) => [.. n[feld]!.AsArray().Select(x => x!)];

    private static JsonNode Gang(JsonNode a, string nummer = "0010") => Liste(a, "arbeitsgaenge").Single(g => T(g, "nummer") == nummer);

    private static JsonNode Material(JsonNode a) => Liste(a, "material")[0];

    private HttpClient Av() => db.Factory.Als(Systemrollen.Arbeitsvorbereitung);

    private HttpClient Meister() => db.Factory.Als(Systemrollen.Meister);

    private HttpClient Werker() => db.Factory.Als(Systemrollen.Werker);

    private static async Task<JsonNode> Zugang(HttpClient admin, string nummer, decimal kg, string artikel = "20000001") =>
        await Post(admin, C, new { nummer, artikel, stufe = "Zukauf", menge = kg, einheit = "KG", schmelze = $"S-{nummer}" }, HttpStatusCode.Created);

    private static async Task<JsonNode> Charge(HttpClient c, string nummer) => await Get(c, $"{C}/{T(Liste(await Get(c, $"{C}?nummer={nummer}"), "zeilen").Single(), "id")}");

    private static async Task<bool> GibtEs(HttpClient c, string nummer) => Liste(await Get(c, $"{C}?nummer={nummer}"), "zeilen").Count == 1;

    private static object Stahl(string? artikel = "20000001", string werkstoff = "1.0503") => new { bezeichnung = "Rundstahl Ø 40 C45", artikel, werkstoff, masse = "Ø 40 × 123", teileJeZuschnitt = 1, kgJeZuschnitt = 2.85m, mengeJeTeil = 0m, einheit = "STK", verschnittProzent = 0m };

    /// <summary>Freigegebener Lagerauftrag über Achsen: Drehen, Entgraten und ein Material.</summary>
    private static async Task<JsonNode> Achsen(HttpClient av, int menge = 27, object? material = null, string artikel = "50000002")
    {
        var a = await Post(av, A, new { art = "Lager", artikel, index = "A", menge }, HttpStatusCode.Created);
        object Plan(string bezeichnung) => new { bezeichnung, arbeitsplatz = "2101", ruestzeitMin = 0m, stueckzeitMin = 2m, teileJeEinheit = 1, bedienanteil = 1m };
        a = await Put(av, $"{A}/{T(a, "nummer")}", new { version = I(a, "version"), menge, einstellteile = 0, ausschussProzent = 0m, arbeitsgaenge = new[] { Plan("Drehen"), Plan("Entgraten") }, material = new[] { material ?? Stahl() } });
        var antwort = await Post(av, $"{A}/freigeben", new { auftraege = new[] { new { nummer = T(a, "nummer"), version = I(a, "version") } } });
        Assert.Empty(Liste(antwort, "abgelehnt"));
        return await Get(av, $"{A}/{T(a, "nummer")}");
    }

    private static object Gut(int menge) => new { topf = "Gut", menge };

    private static async Task<JsonNode> Melden(HttpClient c, JsonNode a, string gang, string art, HttpStatusCode erwartet, params object[] zeilen)
    {
        a = await Get(c, $"{A}/{T(a, "nummer")}");
        var antwort = await Post(c, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a, gang), "id"), stand = I(Gang(a, gang), "version"), art, zeilen }, erwartet);
        return erwartet == HttpStatusCode.OK ? await Get(c, $"{A}/{T(a, "nummer")}") : antwort;
    }

    private static Task<JsonNode> Melden(HttpClient c, JsonNode a, string gang, string art, params object[] zeilen) => Melden(c, a, gang, art, HttpStatusCode.OK, zeilen);

    private static async Task<JsonNode> Scan(HttpClient c, JsonNode a, string? charge, decimal? menge = null, string? grund = null, Guid? schluessel = null, int? karte = null, HttpStatusCode erwartet = HttpStatusCode.OK, string? material = null) =>
        await Post(c, $"{A}/{T(a, "nummer")}/material", new { schluessel = schluessel ?? Guid.NewGuid(), charge, menge, grund, karte, material }, erwartet);

    private static async Task<JsonNode> Rest(HttpClient c, JsonNode a, string charge, decimal laengeMm, HttpStatusCode erwartet = HttpStatusCode.OK) =>
        await Post(c, $"{A}/{T(a, "nummer")}/rest", new { schluessel = Guid.NewGuid(), charge, laengeMm }, erwartet);

    private static async Task<JsonNode> Zurueck(HttpClient c, string? buchung, string? grund = null, HttpStatusCode erwartet = HttpStatusCode.OK, int? verbraucht = null) =>
        await Post(c, $"{F}/materialbuchungen/{buchung}/storno", new { schluessel = Guid.NewGuid(), grund, verbraucht }, erwartet);

    private static async Task<List<string>> Wohin(HttpClient c, string charge) => [.. Liste(await Get(c, $"{F}/chargen/{charge}/verfolgung"), "auftraege").Select(z => $"{T(z, "nummer")} {T(z, "charge")} {D(z, "masseKg"):0.####}")];

    private static async Task<List<string>> Woraus(HttpClient c, string charge) => [.. Liste(await Charge(c, charge), "eltern").Select(e => $"{T(e["charge"], "nummer")} {D(e, "masseKg"):0.####}").Order(StringComparer.Ordinal)];

    private async Task Zustellen()
    {
        await db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();
        await db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();
    }

    private static async Task Status(HttpClient admin, string nummer, string status, string? grund = null)
    {
        var c = await Charge(admin, nummer);
        var e = new JsonObject();
        foreach (var feld in new[] { "nummer", "artikel", "stufe", "menge", "einheit", "artikelIndex", "laengeMm", "breiteMm", "dickeMm", "entstandenAm", "lieferant", "lieferantenCharge", "schmelze", "herkunftsbeleg", "version" })
        {
            e[feld] = c[feld]?.DeepClone();
        }
        (e["status"], e["sperrgrund"]) = (status, grund);
        e["eltern"] = new JsonArray([.. Liste(c, "eltern").Select(b => (JsonNode)new JsonObject { ["charge"] = T(b["charge"], "nummer"), ["art"] = T(b, "art"), ["menge"] = D(b, "menge"), ["einheit"] = T(b, "einheit"), ["ueberbuchungsgrund"] = T(b, "ueberbuchungsgrund") })]);
        await Put(admin, $"{C}/{T(c, "id")}", e);
    }

    // ---- der gerade Weg ----

    /// <summary>Scan ohne Klick ordnet den Bedarf zu; das Los entsteht mit der ersten Meldung und hat am Ende die guten Stück. 28 statt 27 Zuschnitte: +2,85 kg = +3,70 %.</summary>
    [DatenbankFact]
    public async Task Vom_Scan_bis_zum_Fertigungslos()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FM1-A", 200m);
        var a = await Achsen(av);
        Assert.Contains("Noch keine Charge", T(a, "materialhinweis"), StringComparison.Ordinal);
        a = await Melden(werker, a, "0010", "Start");
        var los = T(a, "fertigungslos")!;
        Assert.Equal((0m, 0), (D(await Charge(admin, los), "menge"), Liste(await Charge(admin, los), "eltern").Count));
        // Woraus die Stück sind, muss vor den Stück feststehen.
        Assert.Contains("Welche Charge ist im Einsatz?", T(await Melden(werker, a, "0010", "Teilmenge", HttpStatusCode.Conflict, Gut(5)), "detail"), StringComparison.Ordinal);

        var schluessel = Guid.NewGuid();
        var antwort = await Scan(werker, a, "chfm1-a", schluessel: schluessel, karte: 1);
        Assert.Equal(("Charge FM1-A zugeordnet: 27 Zuschnitte, 76,95 kg.", "false"), (T(antwort, "text"), T(antwort, "schongebucht")));
        // Verbindung brach ab, das Gerät sendet noch einmal; und jemand scannt aus Versehen doppelt.
        Assert.Equal(T(antwort, "buchung"), T(await Scan(werker, a, "CHFM1-A", schluessel: schluessel), "buchung"));
        Assert.Equal("true", T(await Scan(werker, a, "FM1-A"), "schongebucht"));
        a = await Get(werker, $"{A}/{T(a, "nummer")}");
        Assert.Equal((76.95m, 0m, 0m, null), (D(Material(a), "zugeordnetKg"), D(Material(a), "offen"), D(Material(a), "mehrKg"), T(a, "materialhinweis")));
        Assert.Equal(("S-FM1-A", 1), (T(Liste(Material(a), "einsaetze").Single(), "schmelze"), Liste(Material(a), "einsaetze").Count));

        // Wer wann gescannt hat, steht nur in den Buchungen unter Feldrecht, nicht im Änderungsprotokoll.
        var protokoll = (await Get(av, $"{A}/{T(a, "nummer")}/aenderungen")).ToJsonString();
        Assert.DoesNotContain("FM1-A", protokoll, StringComparison.Ordinal);
        await Scan(werker, a, "FM1-A", menge: 1m);
        Assert.Equal(protokoll, (await Get(av, $"{A}/{T(a, "nummer")}/aenderungen")).ToJsonString());
        a = await Get(av, $"{A}/{T(a, "nummer")}");
        Assert.Equal((79.8m, 2.85m, 3.70m), (D(Material(a), "zugeordnetKg"), D(Material(a), "mehrKg"), D(Material(a), "mehrProzent")));
        a = await Melden(werker, a, "0010", "Fertig", Gut(27));
        a = await Melden(werker, a, "0020", "Start");
        a = await Melden(werker, a, "0020", "Teilmenge", Gut(10));
        Assert.Equal(10m, D(await Charge(admin, los), "menge"));
        a = await Melden(werker, a, "0020", "Fertig", Gut(16), new { topf = "Ausschuss", menge = 1, grund = "MASS" });

        var c = await Charge(admin, los);
        Assert.Equal(("Fertigungslos", 26m, 27.3m, "A", $"Fertigungsauftrag {T(a, "nummer")}"), (T(c, "stufe"), D(c, "menge"), D(c, "masseKg"), T(c, "artikelIndex"), T(c, "herkunftsbeleg")));
        Assert.Equal(["FM1-A 79.8"], (await Woraus(admin, los)).Select(x => x.Replace(',', '.')));
        var wohin = await Get(admin, $"{F}/chargen/FM1-A/verfolgung");
        var z = Assert.Single(Liste(wohin, "auftraege"));
        Assert.Equal((T(a, "nummer"), 26, los, 79.8m), (T(z, "nummer"), I(z, "gut"), T(z, "fertigungslos"), D(z, "masseKg")));
        Assert.Equal(T(a, "nummer"), T(await Get(admin, $"{F}/chargen/{los}/verfolgung"), "entstanden"));

        // Was in Teilen steckt, lässt sich nicht mehr löschen, auch wenn der Auftrag abgeschlossen ist.
        await Post(av, $"{A}/{T(a, "nummer")}/abschliessen", new { version = I(await Get(av, $"{A}/{T(a, "nummer")}"), "version") });
        await Lies(await admin.DeleteAsync(U($"{C}/{T(await Charge(admin, "FM1-A"), "id")}?version={I(await Charge(admin, "FM1-A"), "version")}")), HttpStatusCode.Conflict);
        await Scan(werker, a, "FM1-A", menge: 1m, erwartet: HttpStatusCode.Conflict);
        await Rest(werker, a, "FM1-A", 500m, HttpStatusCode.Conflict);
        // Los und Buchungen nennen die Ereignisse.
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}fertigung\".ausgang where art = 'fertigung.arbeitsgang.gemeldet' and daten->>'fertigungslos' = '{los}' and daten->>'art' = 'Teilmenge'"));
        Assert.Equal(2, await db.ZaehleAsync("select count(*) from \"{p}fertigung\".ausgang where art = 'fertigung.material.zugeordnet' and daten->>'charge' = 'FM1-A'"));
    }

    // ---- Umwege ----

    /// <summary>Zwei Chargen, die mittlere Zuordnung zurückgenommen, eine andere Charge, ein Rest zurück und in einem anderen Auftrag verbraucht: Beide Richtungen stimmen nach jedem Schritt.</summary>
    [DatenbankFact]
    public async Task Verfolgung_stimmt_nach_Teilmenge_Storno_Wechsel_und_Rest()
    {
        using var admin = db.Client();
        using var av = Av();
        using var meister = Meister();
        using var werker = Werker();
        foreach (var (nummer, kg) in new[] { ("FM2-A", 30m), ("FM2-B", 200m), ("FM2-C", 50m) })
        {
            await Zugang(admin, nummer, kg);
        }
        var a = await Achsen(av);
        var n = T(a, "nummer")!;
        // 30 kg reichen für 10 Zuschnitte (28,5 kg), die übrigen 17 kommen aus B (48,45 kg).
        var falsch = T(await Scan(werker, a, "FM2-A"), "buchung");
        await Scan(werker, a, "FM2-B");
        a = await Melden(werker, a, "0010", "Start");
        a = await Melden(werker, a, "0010", "Teilmenge", Gut(5));
        var los = T(a, "fertigungslos")!;
        Assert.Equal(["FM2-A 28.5", "FM2-B 48.45"], (await Woraus(admin, los)).Select(Punkt));

        // Es war gar nicht A, sondern C. Der Werker darf das nach der ersten Stückmeldung nicht mehr, der Meister nur mit Grund.
        await Zurueck(werker, falsch, "falsch gescannt", HttpStatusCode.Conflict);
        await Zurueck(meister, falsch, null, HttpStatusCode.BadRequest);
        await Zurueck(meister, falsch, "falsch gescannt", verbraucht: 0);
        Assert.Equal("true", T(await Zurueck(meister, falsch, "noch einmal"), "schongebucht"));
        Assert.Empty(await Wohin(admin, "FM2-A"));
        Assert.Equal(["FM2-B 48.45"], (await Woraus(admin, los)).Select(Punkt));
        Assert.Contains("10 Zuschnitte, 28,5 kg", T(await Scan(werker, a, "FM2-C"), "text"), StringComparison.Ordinal);
        Assert.Equal(["FM2-B 48.45", "FM2-C 28.5"], (await Woraus(admin, los)).Select(Punkt));

        // Rest der Stange B: Er war nie eingesetzt, der Einsatz bleibt. Ohne Aufkleber kein „Fertig“.
        var buchung = T(await Rest(werker, a, "FM2-B", 1200m), "buchung");
        a = await Get(werker, $"{A}/{n}");
        var rest = Liste(Material(a), "einsaetze").Single(e => T(e, "art") == "Rest");
        var restcharge = T(rest, "restcharge")!;
        Assert.True(rest["aufkleberFehlt"]!.GetValue<bool>());
        Assert.Contains(restcharge, T(await Melden(werker, a, "0010", "Fertig", HttpStatusCode.Conflict, Gut(22)), "detail"), StringComparison.Ordinal);
        using (var pdf = PdfDocument.Open(await werker.GetByteArrayAsync(U($"{F}/materialbuchungen/{buchung}/aufkleber.pdf"))))
        {
            var text = string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
            Assert.Contains(restcharge, text, StringComparison.Ordinal);
            Assert.Contains("S-FM2-B", text, StringComparison.Ordinal);
            Assert.Contains("200", text, StringComparison.Ordinal);
        }
        await Lies(await werker.PostAsync(U($"{F}/materialbuchungen/{buchung}/gedruckt"), null), HttpStatusCode.NoContent);
        var r = await Charge(admin, restcharge);
        Assert.Equal(("Reststueck", 1200m, 11.8375m, "S-FM2-B"), (T(r, "stufe"), D(r, "laengeMm"), Math.Round(D(r, "masseKg")!.Value, 4), T(r, "schmelze")));
        a = await Melden(werker, a, "0010", "Fertig", Gut(22));

        // Der Rest geht in einen zweiten Auftrag: vier ganze Zuschnitte aus 11,8375 kg = 11,4 kg.
        var b = await Achsen(av, 4);
        Assert.Contains("4 Zuschnitte, 11,4 kg", T(await Scan(werker, b, $"CH{restcharge}"), "text"), StringComparison.Ordinal);
        Assert.Equal([$"{n} FM2-B 48.45", $"{T(b, "nummer")} {restcharge} 11.4"], (await Wohin(admin, "FM2-B")).Select(Punkt));
        Assert.Contains("weiterverwendet", T(await Zurueck(meister, buchung, "doch nicht", HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        // Zweiter Auftrag nimmt seine Zuordnung zurück, dann geht auch der Rest wieder weg.
        b = await Get(werker, $"{A}/{T(b, "nummer")}");
        await Zurueck(werker, T(Liste(Material(b), "einsaetze").Single(), "id"));
        await Zurueck(meister, buchung, "doch nicht");
        Assert.False(await GibtEs(admin, restcharge));
        Assert.Equal([$"{n} FM2-B 48.45"], (await Wohin(admin, "FM2-B")).Select(Punkt));

        // Stückmeldung zurück und neu: Das Los folgt dem letzten Arbeitsgang, seine Herkunft bleibt.
        a = await Melden(werker, a, "0020", "Start");
        a = await Melden(werker, a, "0020", "Fertig", Gut(27));
        Assert.Equal(27m, D(await Charge(admin, los), "menge"));
        var letzte = (await Get(meister, $"{A}/{n}/meldungen")).AsArray().First(m => T(m, "art") == "Fertig" && T(m, "gangnummer") == "0020")!;
        await Post(meister, $"{F}/rueckmeldungen/{T(letzte, "id")}/storno", new { schluessel = Guid.NewGuid(), grund = "verzählt" });
        Assert.Equal(0m, D(await Charge(admin, los), "menge"));
        Assert.Equal(["FM2-B 48.45", "FM2-C 28.5"], (await Woraus(admin, los)).Select(Punkt));
    }

    private static string Punkt(string text) => text.Replace(',', '.');

    /// <summary>Ganze Charge zugeordnet, dann kommt etwas zurück: Der Rest mindert den Einsatz. Mehr als da war, kommt nie zurück.</summary>
    [DatenbankFact]
    public async Task Rest_mindert_den_Einsatz_wenn_die_Charge_ganz_zugeordnet_war()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FM3-A", 85.5m);
        var a = await Achsen(av, 30);
        // 30 × 2,85 = 85,5 kg: die ganze Charge. 1200 mm = 11,8375 kg zurück → 73,6625 kg bleiben.
        await Scan(werker, a, "FM3-A");
        // 9 m Ø 40 wögen 88,78 kg, mehr als die ganze Charge.
        Assert.NotNull(T((await Rest(werker, a, "FM3-A", 9_000m, HttpStatusCode.BadRequest))["errors"], "laengeMm"));
        await Rest(werker, a, "FM3-A", 1200m);
        a = await Get(av, $"{A}/{T(a, "nummer")}");
        Assert.Equal((73.6625m, -11.8375m), (Math.Round(D(Material(a), "zugeordnetKg")!.Value, 4), Math.Round(D(Material(a), "mehrKg")!.Value, 4)));
        // Zuerst der Rest, dann die Zuordnung: sonst hinge er in der Luft.
        var einsatz = Liste(Material(a), "einsaetze").Single(e => T(e, "art") == "Einsatz");
        Assert.Contains("zuerst den Rest", T(await Zurueck(werker, T(einsatz, "id"), erwartet: HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        // Die Charge ist jetzt rechnerisch leer. Mehr geht nur mit Menge und Grund.
        Assert.NotNull(T((await Scan(werker, await Achsen(av, 1), "FM3-A", erwartet: HttpStatusCode.BadRequest))["errors"], "menge"));
        Assert.NotNull(T((await Scan(werker, a, "FM3-A", menge: 1m, erwartet: HttpStatusCode.BadRequest))["errors"], "grund"));
        await Scan(werker, a, "FM3-A", menge: 1m, grund: "Stange war länger");
    }

    /// <summary>Sechs Geräte scannen gleichzeitig dasselbe, zwei Aufträge greifen gleichzeitig nach derselben Charge: nichts doppelt, nicht mehr als da ist.</summary>
    [DatenbankFact]
    public async Task Gleichzeitig_gescannt_bucht_einmal_und_nie_mehr_als_die_Charge()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FM4-A", 100m);
        var a = await Achsen(av);
        var b = await Achsen(av);
        var gleich = Guid.NewGuid();
        var pfad = U($"{A}/{T(a, "nummer")}/material");
        var antworten = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => werker.PostAsJsonAsync(pfad, new { schluessel = i < 3 ? gleich : Guid.NewGuid(), charge = "FM4-A" }))
            .Append(werker.PostAsJsonAsync(U($"{A}/{T(b, "nummer")}/material"), new { schluessel = Guid.NewGuid(), charge = "FM4-A" })));
        Assert.All(antworten, x => Assert.Equal(HttpStatusCode.OK, x.StatusCode));
        // Wer zuerst kommt, nimmt 27 Zuschnitte (76,95 kg); für den anderen bleiben 23,05 kg = 8 Zuschnitte (22,8 kg).
        decimal[] kg = [D(Material(await Get(av, $"{A}/{T(a, "nummer")}")), "zugeordnetKg")!.Value, D(Material(await Get(av, $"{A}/{T(b, "nummer")}")), "zugeordnetKg")!.Value];
        Assert.Equal([22.8m, 76.95m], kg.Order());
        Assert.Equal(2, await db.ZaehleAsync("select count(*) from \"{p}fertigung\".materialeinsatz where charge = 'FM4-A'"));
    }

    [DatenbankFact]
    public async Task Falsches_Material_wird_beim_Scan_abgewiesen()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FM5-G", 50m, "10000001");
        await Zugang(admin, "FM5-S", 50m);
        await Zugang(admin, "FM5-R", 50m);
        var a = await Achsen(av);
        const HttpStatusCode Nein = HttpStatusCode.Conflict;
        Assert.StartsWith("Falsches Material", T(await Scan(werker, a, "FM5-G", erwartet: Nein), "detail"), StringComparison.Ordinal);
        Assert.Contains("Auftragskarte", T((await Scan(werker, a, $"FA{T(a, "nummer")}-01", erwartet: HttpStatusCode.BadRequest))["errors"], "charge"), StringComparison.Ordinal);
        Assert.Contains("gibt es nicht", T((await Scan(werker, a, "CH99-123456", erwartet: HttpStatusCode.BadRequest))["errors"], "charge"), StringComparison.Ordinal);
        Assert.Contains("chargenpflichtig", T((await Scan(werker, a, null, material: T(Material(a), "id"), erwartet: HttpStatusCode.BadRequest))["errors"], "charge"), StringComparison.Ordinal);

        // Reststück von 100 mm für einen Zuschnitt von 123 mm.
        var kurz = await Achsen(av, 1);
        await Scan(werker, kurz, "FM5-R");
        await Rest(werker, kurz, "FM5-R", 100m);
        var rest = T(Liste(Material(await Get(av, $"{A}/{T(kurz, "nummer")}")), "einsaetze").Single(e => T(e, "art") == "Rest"), "restcharge");
        Assert.Contains("100 mm lang, gebraucht werden 123 mm", T(await Scan(werker, a, rest, erwartet: Nein), "detail"), StringComparison.Ordinal);

        // Regenerat in einem Neuware-Teil; die Platte 26-000004 hat 20 %.
        var platte = await Achsen(av, 1, new { bezeichnung = "Platte", artikel = "30000003", mengeJeTeil = 0m, einheit = "STK", masse = "100 × 100 × 5", teileJeZuschnitt = 1, kgJeZuschnitt = 1m });
        Assert.Contains("Regenerat", T(await Scan(werker, platte, "26-000004", erwartet: Nein), "detail"), StringComparison.Ordinal);

        // Verlangtes 3.1-Zeugnis: FM5-S hat keines, die Demostange schon.
        await db.AusfuehrenAsync($$"""update "{p}fertigung".fertigungsauftrag set zeugnis = '3.1 je Lieferung' where nummer = '{{T(a, "nummer")}}'""");
        Assert.Contains("Zeugnis 3.1", T(await Scan(werker, a, "FM5-S", erwartet: Nein), "detail"), StringComparison.Ordinal);
        await Scan(werker, a, "CH26-000013");
    }

    /// <summary>Material ohne Artikel: Die Menge genügt, vorbelegt mit dem Soll, und niemand muss sie melden.</summary>
    [DatenbankFact]
    public async Task Ohne_Chargenpflicht_genuegt_die_Menge()
    {
        using var av = Av();
        using var werker = Werker();
        var a = await Achsen(av, 10, Stahl(null, "S235JR"));
        var id = T(Material(a), "id");
        Assert.Null(T(a, "materialhinweis"));
        Assert.Contains("10 Zuschnitte, 28,5 kg", T(await Scan(werker, a, null, material: id), "text"), StringComparison.Ordinal);
        Assert.Equal("true", T(await Scan(werker, a, null, material: id), "schongebucht"));
        var pfad = $"{A}/{T(a, "nummer")}/rest";
        await Post(werker, pfad, new { schluessel = Guid.NewGuid(), material = id, menge = 11 }, HttpStatusCode.BadRequest);
        var rest = await Post(werker, pfad, new { schluessel = Guid.NewGuid(), material = id, menge = 2 });
        a = await Get(werker, $"{A}/{T(a, "nummer")}");
        // 28,5 − 2 × 2,85 = 22,8 kg.
        Assert.Equal(22.8m, D(Material(a), "zugeordnetKg"));
        Assert.True((await werker.GetByteArrayAsync(U($"{F}/materialbuchungen/{T(rest, "buchung")}/aufkleber.pdf"))).Length > 500);
        a = await Melden(werker, a, "0010", "Start");
        await Melden(werker, a, "0010", "Fertig", Gut(10));
        // Zugeordnetes Material verschwindet nicht aus dem Auftrag.
        a = await Get(av, $"{A}/{T(a, "nummer")}");
        await Put(av, $"{A}/{T(a, "nummer")}", new { version = I(a, "version"), menge = 10, einstellteile = 0, ausschussProzent = 0m, grund = "x", material = Array.Empty<object>() }, HttpStatusCode.BadRequest);
    }

    // ---- Karte ----

    /// <summary>Die Karte aus der Freigabe nennt keine Charge und bleibt nach dem Scan gültig. Steht eine darauf und kommt eine zweite dazu, gilt sie nicht mehr.</summary>
    [DatenbankFact]
    public async Task Karte_mit_Charge_gilt_nur_solange_sie_stimmt()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FM6-A", 30m);
        await Zugang(admin, "FM6-B", 100m);
        var a = await Achsen(av);
        var n = T(a, "nummer");
        await Scan(werker, a, "FM6-A", karte: 1);
        Assert.Null(T(await Get(werker, $"{F}/scan/FA{n}-01"), "kartenfehler"));
        a = await Get(av, $"{A}/{n}");
        await Post(av, $"{A}/{n}/karten", new { version = I(a, "version"), behaelter = 1 });
        using (var pdf = PdfDocument.Open(await av.GetByteArrayAsync(U($"{A}/karten.pdf?nummern={n}"))))
        {
            Assert.Contains("FM6-A", string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text)), StringComparison.Ordinal);
        }
        await Scan(werker, a, "FM6-B", karte: 2);
        Assert.Contains("ungültig", T(await Get(werker, $"{F}/scan/FA{n}-02"), "kartenfehler"), StringComparison.Ordinal);
        await Scan(werker, a, "FM6-B", menge: 1m, karte: 2, erwartet: HttpStatusCode.Conflict);
    }

    /// <summary>Die Menge des Auftrags ändert sich nach dem Zuordnen: Der Bedarf folgt ihr, nie einer gemerkten Menge. 27 → 30 = 3 Zuschnitte mehr (8,55 kg), → 20 = 28,5 kg zu viel. Nach dem Abbruch lässt sich alles zurücklegen.</summary>
    [DatenbankFact]
    public async Task Bedarf_folgt_der_geaenderten_Menge_und_nach_dem_Abbruch_kommt_alles_zurueck()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FM11-A", 200m);
        var a = await Achsen(av);
        var pfad = $"{A}/{T(a, "nummer")}";
        await Scan(werker, a, "FM11-A");
        async Task Menge(int menge)
        {
            var x = await Get(av, pfad);
            await Put(av, pfad, new { version = I(x, "version"), menge, einstellteile = 0, ausschussProzent = 0m, grund = "Kunde", arbeitsgaenge = Liste(x, "arbeitsgaenge").Select(g => g.DeepClone()).ToArray(), material = Liste(x, "material").Select(m => m.DeepClone()).ToArray() });
        }
        await Menge(30);
        await Scan(werker, a, "FM11-A", menge: 3m);
        Assert.Equal([$"{T(a, "nummer")} FM11-A 85.5"], (await Wohin(av, "FM11-A")).Select(Punkt));
        await Menge(20);
        Assert.Equal(28.5m, D(Material(await Get(av, pfad)), "mehrKg"));
        await Scan(werker, a, "FM11-A");
        Assert.Equal([$"{T(a, "nummer")} FM11-A 85.5"], (await Wohin(av, "FM11-A")).Select(Punkt));

        await Post(av, pfad + "/abbrechen", new { version = I(await Get(av, pfad), "version"), grund = "Menge ist schon gedeckt" });
        foreach (var e in Liste(Material(await Get(av, pfad)), "einsaetze"))
        {
            await Zurueck(werker, T(e, "id"));
        }
        Assert.Empty(await Wohin(av, "FM11-A"));
        var b = await Achsen(av, 70);
        await Scan(werker, b, "FM11-A");
        // 70 × 2,85 = 199,5 kg: Alle 200 kg sind wieder frei.
        Assert.Equal([$"{T(b, "nummer")} FM11-A 199.5"], (await Wohin(av, "FM11-A")).Select(Punkt));
    }

    // ---- Sperren ----

    /// <summary>Gesperrte Charge hält jeden Auftrag an, in dem sie oder ein Rest von ihr steckt; die Freigabe löst alle, ein Halt von Hand bleibt.</summary>
    [DatenbankFact]
    public async Task Gesperrte_Charge_haelt_alle_Auftraege_an_und_loest_sie_wieder()
    {
        using var admin = db.Client();
        using var av = Av();
        using var meister = Meister();
        using var werker = Werker();
        await Zugang(admin, "FM7-A", 200m);
        await Zugang(admin, "FM7-B", 200m);
        var a = await Achsen(av);
        await Scan(werker, a, "FM7-A");
        await Rest(werker, a, "FM7-A", 1200m);
        var rest = T(Liste(Material(await Get(av, $"{A}/{T(a, "nummer")}")), "einsaetze").Single(e => T(e, "art") == "Rest"), "restcharge")!;
        var b = await Achsen(av, 2);
        await Scan(werker, b, rest);
        var c = await Achsen(av, 2);
        await Scan(werker, c, "FM7-B");
        async Task<List<string>> Halte(JsonNode x) => [.. Liste(await Get(werker, $"{A}/{T(x, "nummer")}"), "halte").Select(h => T(h, "grund")!)];

        await Status(admin, "FM7-A", "Gesperrt", "Härte zu hoch");
        await Zustellen();
        Assert.Equal(["Charge FM7-A ist gesperrt: Härte zu hoch"], await Halte(a));
        Assert.Equal([$"Charge FM7-A ist gesperrt; {rest} ist daraus entstanden."], await Halte(b));
        Assert.Empty(await Halte(c));
        await Melden(werker, a, "0010", "Start", HttpStatusCode.Conflict);
        Assert.Contains("Härte zu hoch", T(await Scan(werker, c, "FM7-A", erwartet: HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await using (var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test"))
        {
            var quelle = scope.ServiceProvider.GetServices<IAufgabenquelle>().Single(q => q.Typ == "fertigung.sperre.offen");
            Assert.Equal([T(a, "nummer"), T(b, "nummer")], (await quelle.SollAsync([T(a, "nummer")!, T(b, "nummer")!, T(c, "nummer")!])).Select(s => s.Schluessel).Order(StringComparer.Ordinal));
        }
        // Von Hand lässt sich diese Sperre nicht lösen, und abschließen geht mit ihr auch nicht.
        a = await Get(meister, $"{A}/{T(a, "nummer")}");
        await Post(meister, $"{A}/{T(a, "nummer")}/halt/aufheben", new { version = I(a, "version") }, HttpStatusCode.Conflict);
        await Post(meister, $"{A}/{T(a, "nummer")}/halt", new { version = I(a, "version"), grund = "Meister prüft" });
        using (var pdf = PdfDocument.Open(await meister.GetByteArrayAsync(U($"{A}/{T(a, "nummer")}/sperrkarte.pdf"))))
        {
            var text = string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
            Assert.Contains("GESPERRT", text, StringComparison.Ordinal);
            Assert.Contains("Härte", text, StringComparison.Ordinal);
        }
        await Get(meister, $"{A}/{T(c, "nummer")}/sperrkarte.pdf", HttpStatusCode.Conflict);

        // Der Werker tauscht im zweiten Auftrag das Material: Zurücknehmen geht auch im Halt, danach läuft er.
        b = await Get(werker, $"{A}/{T(b, "nummer")}");
        await Zurueck(werker, T(Liste(Material(b), "einsaetze").Single(), "id"));
        Assert.Empty(await Halte(b));
        await Scan(werker, b, "FM7-B");

        await Status(admin, "FM7-A", "Frei");
        await Zustellen();
        Assert.Equal(["Meister prüft"], await Halte(a));
    }

    /// <summary>Das Gewicht am Artikel ist inzwischen berichtigt, die Masse der eingesetzten Charge rechnete sich heute anders: Sperren geht trotzdem, und die gespeicherte Masse bleibt.</summary>
    [DatenbankFact]
    public async Task Eingesetzte_Charge_laesst_sich_immer_sperren_aber_nicht_umrechnen()
    {
        using var admin = db.Client();
        using var av = Av();
        await Zugang(admin, "FM10-A", 200m);
        var a = await Achsen(av);
        await Scan(admin, a, "FM10-A");
        await db.AusfuehrenAsync("""update "{p}material".charge set masse_kg = 199 where nummer = 'FM10-A'""");
        await Status(admin, "FM10-A", "Gesperrt", "Riss");
        var c = await Charge(admin, "FM10-A");
        Assert.Equal(("Gesperrt", 199m), (T(c, "status"), D(c, "masseKg")));
        await Put(admin, $"{C}/{T(c, "id")}", new { nummer = "FM10-A", artikel = "20000001", stufe = "Zukauf", menge = 150m, einheit = "KG", version = I(c, "version") }, HttpStatusCode.Conflict);
    }

    /// <summary>Jemand sperrt die Charge, das Ereignis ist noch unterwegs: Die nächste Buchung am Auftrag liest den Stand nach und hält an.</summary>
    [DatenbankFact]
    public async Task Sperre_zwischen_Scan_und_Ereignis_haelt_trotzdem_an()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FM8-A", 200m);
        var a = await Achsen(av);
        await Scan(werker, a, "FM8-A");
        await Status(admin, "FM8-A", "Gesperrt", "Verwechslung");
        await Rest(werker, a, "FM8-A", 500m);
        a = await Get(werker, $"{A}/{T(a, "nummer")}");
        Assert.Equal("Charge FM8-A ist gesperrt: Verwechslung", T(Assert.Single(Liste(a, "halte")), "grund"));
        // Das Ereignis kommt danach und ändert nichts mehr.
        await Zustellen();
        Assert.Single(Liste(await Get(werker, $"{A}/{T(a, "nummer")}"), "halte"));
        await Status(admin, "FM8-A", "Frei");
        await Zustellen();
    }

    /// <summary>Neuer Index mitten im Auftrag: beibehalten, dann wird der alte gesperrt, umstellen, neue Karte.</summary>
    [DatenbankFact]
    public async Task Neuer_Index_wird_entschieden_und_ein_gesperrter_haelt_an()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        var a = await Achsen(av, 10, Stahl(null, "S235JR"), "50000001");
        var pfad = $"{A}/{T(a, "nummer")}";
        a = await Melden(werker, a, "0010", "Start");
        a = await Melden(werker, a, "0010", "Teilmenge", Gut(4));
        var artikel = T(Liste(await Get(admin, "/api/material/artikel?suche=50000001"), "zeilen").Single(x => T(x, "nummer") == "50000001"), "id");
        var m = $"/api/material/artikel/{artikel}";
        async Task<string?> Indexaktion(string index, string aktion, string? grund = null)
        {
            var stamm = await Get(admin, m);
            await Post(admin, $"{m}/indizes/{T(Liste(stamm, "indizes").Single(i => T(i, "index") == index), "id")}/{aktion}", new { version = I(stamm, "version"), grund });
            await Zustellen();
            return T(await Get(av, pfad), "neuerIndex");
        }
        await Post(admin, m + "/indizes", new { version = I(await Get(admin, m), "version"), index = "D", aenderungsgrund = "Fase größer" });
        Assert.Equal("D", await Indexaktion("D", "freigeben"));
        Assert.Contains(Liste(await Get(av, $"{A}?wartetAuf=Index"), "zeilen"), z => T(z, "nummer") == T(a, "nummer") && T(z, "neuerIndex") == "D");
        Assert.Contains((await Get(av, m + "/indizes/verwendung")).AsArray(), v => T(v, "beleg") == $"Fertigungsauftrag {T(a, "nummer")}" && T(v, "stand")!.Contains("zu entscheiden", StringComparison.Ordinal));
        // Bis zur Entscheidung läuft die Fertigung weiter.
        a = await Melden(werker, a, "0010", "Teilmenge", Gut(1));
        a = await Get(av, pfad);
        await Post(av, pfad + "/index", new { version = I(a, "version") - 1, umstellen = false }, HttpStatusCode.Conflict);
        a = await Post(av, pfad + "/index", new { version = I(a, "version"), umstellen = false });
        Assert.Equal((null, "A"), (T(a, "neuerIndex"), T(a, "index")));

        // A wird gesperrt: Halt, und die Frage kommt wieder. Beibehalten hilft jetzt nicht.
        Assert.Equal("D", await Indexaktion("A", "sperren", "Maßfehler"));
        a = await Get(av, pfad);
        Assert.Equal(("Zeichnungsindex A ist gesperrt.", true, 5), (T(Assert.Single(Liste(a, "halte")), "grund"), a["indexGesperrt"]!.GetValue<bool>(), I(a, "schonGemeldet")));
        await Post(av, pfad + "/index", new { version = I(a, "version"), umstellen = false }, HttpStatusCode.Conflict);
        // Der Arbeitsgang läuft noch; unterbrechen geht auch im Halt.
        await Post(av, pfad + "/index", new { version = I(a, "version"), umstellen = true }, HttpStatusCode.Conflict);
        await Post(werker, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(Gang(a), "id"), stand = I(Gang(a), "version"), art = "Unterbrechung", grund = "U_PAUSE" });
        a = await Get(av, pfad);
        a = await Post(av, pfad + "/index", new { version = I(a, "version"), umstellen = true, nachAltemIndex = 0 });
        Assert.Equal(("D", null), (T(a, "index"), T(a, "neuerIndex")));
        Assert.StartsWith("Umgestellt auf Index D", T(Assert.Single(Liste(a, "halte")), "grund"), StringComparison.Ordinal);
        Assert.DoesNotContain(Liste(a, "karten"), k => k["gueltig"]!.GetValue<bool>());
        Assert.Contains("angehalten", T(await Melden(werker, a, "0010", "Start", HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        // Schon Gemeldetes und der Plan bleiben.
        Assert.Equal((5, 2), (I(Gang(a)["mengen"]!, "gut"), Liste(a, "arbeitsgaenge").Count));
        a = await Post(av, pfad + "/karten", new { version = I(a, "version"), behaelter = 1 });
        Assert.Empty(Liste(a, "halte"));
        Assert.Null(T(await Get(werker, $"{F}/scan/FA{T(a, "nummer")}-02"), "kartenfehler"));
        await Melden(werker, a, "0010", "Start");

        // Auch der neue taugt nichts: B wird wieder der aktuelle, D gesperrt. Halt und Frage. Ist D wieder frei, läuft der Auftrag weiter; die Frage bleibt, denn aktuell ist B.
        await Indexaktion("B", "aktuell");
        Assert.Equal("B", await Indexaktion("D", "sperren", "Prüfung"));
        Assert.Single(Liste(await Get(av, pfad), "halte"));
        Assert.Equal("B", await Indexaktion("D", "freigeben"));
        Assert.Empty(Liste(await Get(av, pfad), "halte"));
    }

    // ---- Nachholen, Mandanten, Rechte ----

    /// <summary>Der Aufkleber im Befehlsfeld gescannt öffnet die Charge.</summary>
    [DatenbankFact]
    public async Task Aufkleber_im_Befehlsfeld_oeffnet_die_Charge()
    {
        using var av = Av();
        foreach (var eingabe in new[] { "CH26-000013", "ch26-000013", "26-000013" })
        {
            var treffer = Assert.Single((await Get(av, $"/api/system/nummern?nummer={eingabe}")).AsArray());
            Assert.Equal(("Charge", "MSC3 26-000013"), (T(treffer, "art"), T(treffer, "transaktion")));
        }
    }

    /// <summary>Server stirbt zwischen Buchung und Los: Der Nachholer legt es an, ein zweiter Lauf ändert nichts.</summary>
    [DatenbankFact]
    public async Task Nachholer_legt_ein_fehlendes_Los_an()
    {
        using var admin = db.Client();
        using var av = Av();
        using var werker = Werker();
        await Zugang(admin, "FM9-A", 100m);
        var a = await Achsen(av, 10);
        await Scan(werker, a, "FM9-A");
        await db.AusfuehrenAsync($$"""update "{p}fertigung".fertigungsauftrag set fertigungslos = 'FM9-L', abgleich_offen = true where nummer = '{{T(a, "nummer")}}'""");
        Assert.False(await GibtEs(admin, "FM9-L"));
        var lauf = db.Factory.Services.GetRequiredService<Losabgleichlauf>();
        Assert.Equal(1, await lauf.NachholenAsync(CancellationToken.None));
        Assert.Equal(["FM9-A 28.5"], (await Woraus(admin, "FM9-L")).Select(Punkt));
        Assert.Equal(0, await lauf.NachholenAsync(CancellationToken.None));
    }

    [DatenbankFact]
    public async Task Andere_Mandanten_sehen_und_buchen_nichts()
    {
        using var admin = db.Client();
        using var av = Av();
        await Zugang(admin, "FMX-A", 100m);
        var a = await Achsen(av, 10);
        var buchung = T(await Scan(admin, a, "FMX-A"), "buchung");
        var rest = T(await Rest(admin, a, "FMX-A", 1200m), "buchung");
        await Post(admin, $"{A}/{T(a, "nummer")}/halt", new { version = I(await Get(admin, $"{A}/{T(a, "nummer")}"), "version"), grund = "nur hier" });
        var vorher = (await Get(admin, $"{A}/{T(a, "nummer")}")).ToJsonString();
        var charge = (await Charge(admin, "FMX-A")).ToJsonString();

        await db.MandantAnlegenAsync("974");
        using var fremd = db.Client("974");
        const HttpStatusCode Fehlt = HttpStatusCode.NotFound;
        await Scan(fremd, a, "FMX-A", erwartet: Fehlt);
        await Rest(fremd, a, "FMX-A", 100m, Fehlt);
        await Zurueck(fremd, buchung, "x", Fehlt);
        await Lies(await fremd.PostAsync(U($"{F}/materialbuchungen/{rest}/gedruckt"), null), Fehlt);
        await Get(fremd, $"{F}/materialbuchungen/{rest}/aufkleber.pdf", Fehlt);
        await Get(fremd, $"{A}/{T(a, "nummer")}/sperrkarte.pdf", Fehlt);
        await Get(fremd, $"{F}/chargen/FMX-A/verfolgung", Fehlt);
        await Post(fremd, $"{A}/{T(a, "nummer")}/index", new { version = 1, umstellen = true }, Fehlt);
        Assert.Equal(vorher, (await Get(admin, $"{A}/{T(a, "nummer")}")).ToJsonString());
        Assert.Equal(charge, (await Charge(admin, "FMX-A")).ToJsonString());
    }

    /// <summary>Die Verfolgung nennt dem Büro Kunde und Auftrag, dem Werker nicht.</summary>
    [DatenbankFact]
    public async Task Verfolgung_nennt_den_Kunden_nur_wer_ihn_sehen_darf()
    {
        using var admin = db.Client();
        using var werker = Werker();
        var voll = Liste(await Get(admin, $"{F}/chargen/26-000013/verfolgung"), "auftraege").Single(z => T(z, "nummer") == "4000001");
        Assert.Equal(("Demokunde 10001", "3000003", 16.432m), (T(voll, "kunde"), T(voll, "auftrag"), D(voll, "masseKg")));
        foreach (var pfad in new[] { $"{F}/chargen/26-000013/verfolgung", $"{A}/4000001", $"{F}/scan/FA4000001-01" })
        {
            var text = (await Get(werker, pfad)).ToJsonString();
            Assert.Contains("26-000013", text, StringComparison.Ordinal);
            foreach (var geheim in new[] { "Demokunde", "3000003", "\"melder\"", "\"kunde\"" })
            {
                Assert.DoesNotContain(geheim, text, StringComparison.Ordinal);
            }
        }
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Contracts;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Partner.Contracts;
using TwErp.Testhilfen;
using UglyToad.PdfPig;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Angebot (Paket 1) gegen PostgreSQL: aus der Mappe anlegen, zwei Bearbeiter, Ausgeben mit abgelegtem PDF, Unveränderlichkeit und Versionen, Rechte,
/// Sperren, neuere Kalkulation, Löschschutz, Mandanten, Migration. Dazu die Verträge <see cref="IAnfragemappe"/>, <see cref="IKalkulationAuskunft"/> und
/// <see cref="IKundenAuskunft"/> (Paket V).
/// </summary>
public sealed partial class AngebotDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string K = "/api/kalkulation";
    private const string N = K + "/anfragen";
    private const string V = "/api/angebot/angebote";
    private const string P = "/api/partner";

    private static readonly int[] Mengen = [10, 50, 200];
    private static readonly string[] ImBeleg = ["C45", "brüniert", "AG-1", "34,16", "170,80", "132,00", "302,80", "79,20", "382,00"];
    private static readonly string[] NichtImBeleg = ["35,22", "120,00", "Vermerk", "Kalkulation", "Gemeinkosten"];

    private static readonly string[] ImEnglischen = ["Spacer bushing", "one-off, for item 15", "Your enquiry", "revision A"];
    private static readonly string[] NichtImEnglischen = ["Distanzbuchse", "Einmalkosten", "Zeichnung", "brüniert"];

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

    private static decimal D(JsonNode n, string feld) => n[feld]!.GetValue<decimal>();

    private static List<JsonNode> Liste(JsonNode n, string feld) => [.. n[feld]!.AsArray().Select(x => x!)];

    private static string Pfad(JsonNode angebot) => $"{V}/{angebot["id"]}";

    private static List<string> Hinweise(JsonNode a) => [.. Liste(a, "hinweise").Select(h => $"{T(h, "art")}: {T(h, "text")}")];

    private async Task<HttpClient> Angemeldet(string name, string passwort)
    {
        var client = db.Anonym();
        using var antwort = await client.PostAsJsonAsync(U("/api/system/anmeldung"), new { anmeldename = name, passwort });
        Assert.True(antwort.IsSuccessStatusCode, $"{name}: {antwort.StatusCode}");
        return client;
    }

    private Task<HttpClient> Vertrieb() => Angemeldet("demo.vertrieb", "Demo-Vertrieb-900!");

    private Task<HttpClient> Kalkulator() => Angemeldet("demo.kalkulator", "Demo-Kalkulator-900!");

    // ---- Anfrage mit Kalkulationen ----

    private static async Task<JsonNode> Anfrage(HttpClient c, string? partner, string zeichnung, int teile = 1) =>
        (await Post(c, N, new
        {
            kopf = new { kunde = "Freitext GmbH", partner, kundenreferenz = $"AN-{zeichnung}", staffelmengen = Mengen, hauptmenge = 50 },
            zeilen = Enumerable.Range(1, teile).Select(i => new { zeichnungsnummer = $"{zeichnung}-{i}", index = "A", bezeichnung = "Distanzbuchse", werkstoff = "C45", oberflaeche = "brüniert", gewicht = "0,150 kg" }),
        }, HttpStatusCode.Created))["anfrage"]!;

    private static Task<JsonNode> Mappe(HttpClient c, JsonNode mappe) => Get(c, $"{N}/{I(mappe, "nummer")}");

    private static JsonNode Pos(JsonNode mappe, int nummer) => Liste(mappe, "positionen").Single(p => I(p, "position") == nummer);

    /// <summary>
    /// 1 € Material je Stück, 30 min Rüsten und 1 min je Stück zu 60 €/h, 120 € Werkzeug als separate Einmalkosten. STANDARD 1 von Hand: Material + 8 %,
    /// darauf 9 % + 6 %, 12 % Gewinn, 2 % Skonto im Hundert. 10 Stk: (10,80 + 40) × 1,15 × 1,12 ÷ 0,98 = 66,7657; 50 Stk: (54 + 80) → 176,1143;
    /// 200 Stk: (216 + 230) → 586,1714 €. Preiseinheit 10 für alle Mengen (je 1 wäre 6,67657 → 6,68 um 0,051 % zu grob): 66,77, 35,22 und 29,31 je 10. Werkzeug 120 + 10 % = 132 €.
    ///</summary>
    private static async Task<JsonNode> Kalkuliert(HttpClient c, JsonNode mappe, int position = 1, decimal minuten = 1m, bool frei = true)
    {
        var p = Pos(await Mappe(c, mappe), position);
        var k = await Post(c, $"{K}?anfrageposition={T(p, "id")}", new
        {
            bezeichnung = T(p, "bezeichnung"),
            losgroesse = 50,
            materialeinzelkostenJeStueck = 1m,
            arbeitsgaenge = new[] { new { nummer = "0010", bezeichnung = "Drehen", ruestzeitMin = 30m, stueckzeitMin = minuten, maschinensatzEuro = 30m, lohnsatzEuro = 30m } },
            einmalkosten = new[] { new { art = "Werkzeug", bezeichnung = "Formdrehmeißel", betragEuro = 120m, verrechnung = "Separat" } },
            saetze = Array.Empty<object>(),
            preiseinheit = 1,
            teil = new { artikel = T(p, "artikel"), index = T(p, "index"), kunde = T(mappe, "kunde") },
            staffelmengen = Mengen,
        }, HttpStatusCode.Created);
        return frei ? await Freigeben(c, k) : k;
    }

    private static Task<JsonNode> Freigeben(HttpClient c, JsonNode k) => Post(c, $"{K}/{T(k, "id")}/freigeben", new { version = I(k, "version") });

    private static Task<JsonNode> Anlegen(HttpClient c, JsonNode mappe, HttpStatusCode erwartet = HttpStatusCode.Created, bool trotzdem = false) => Post(c, V, new { anfrage = I(mappe, "nummer"), trotzdem }, erwartet);

    /// <summary>Anfrage mit einem freigegebenen Teil und ihr Angebot.</summary>
    private async Task<(JsonNode Angebot, JsonNode Anfrage, JsonNode Kalkulation)> Fertig(string zeichnung, string partner = "100001")
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var mappe = await Anfrage(vertrieb, partner, zeichnung);
        var k = await Kalkuliert(kalkulator, mappe);
        return (await Anlegen(vertrieb, mappe), mappe, k);
    }

    /// <summary>Eingabe wie vom Bildschirm: Ein kalkulierter Preis geht nicht mit, nur Nachlass und Preis von Hand.</summary>
    private static JsonObject Eingabe(JsonNode a)
    {
        var e = a.DeepClone().AsObject();
        foreach (var z in Liste(e, "positionen").SelectMany(p => Liste(p, "mengen")))
        {
            if (z["nachlass"] is not null || z["ausgangspreis"]?.ToString() == z["preis"]?.ToString())
            {
                z["preis"] = null;
            }
        }
        if (!a["kopftextEigen"]!.GetValue<bool>())
        {
            e["kopftext"] = null;
        }
        if (!a["fusstextEigen"]!.GetValue<bool>())
        {
            e["fusstext"] = null;
        }
        return e;
    }

    // ---- Anlegen ----

    [DatenbankFact]
    public async Task Angebot_aus_der_Mappe_entsteht_ohne_weitere_Eingabe()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var mappe = await Anfrage(vertrieb, "100001", "AO", 3);
        Assert.Contains("noch keine Position freigegeben", T(await Anlegen(vertrieb, mappe, HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);
        await Kalkuliert(kalkulator, mappe);
        await Kalkuliert(kalkulator, mappe, 2, 2m, frei: false);

        var a = await Anlegen(vertrieb, mappe);
        var heute = DateOnly.FromDateTime(DateTime.Now);
        Assert.Matches("^2[0-9]{6}$", T(a, "nummer"));
        Assert.Equal(("Entwurf", 1, "100001", "AN-AO", I(mappe, "nummer")), (T(a, "status"), I(a, "versionsnummer"), T(a, "partner"), T(a, "kundenreferenz"), I(a, "anfrage")));
        Assert.Equal((heute.ToString("yyyy-MM-dd", null), heute.AddDays(30).ToString("yyyy-MM-dd", null)), (T(a, "angebotsdatum"), T(a, "gueltigBis")));
        Assert.Contains("Musterstadt", T(a, "anschrift"), StringComparison.Ordinal);
        Assert.NotNull(T(a, "zahlungsbedingung"));
        Assert.Contains("AN-AO", T(a, "kopftext"), StringComparison.Ordinal);

        // Von Hand (siehe Kalkuliert): 1 × 66,77; 5 × 35,22 = 176,10; 20 × 29,31 = 586,20 €.
        var positionen = Liste(a, "positionen");
        Assert.Equal(["Kalkulation 10", "Einmalkosten 20"], positionen.Select(p => $"{T(p, "art")} {I(p, "nummer")}"));
        var zeilen = Liste(positionen[0], "mengen");
        Assert.Equal([10m, 50m, 200m], zeilen.Select(z => D(z, "menge")));
        Assert.Equal([66.77m, 176.10m, 586.20m], zeilen.Select(z => D(z, "wert")));
        Assert.Equal([(66.77m, 10), (35.22m, 10), (29.31m, 10)], zeilen.Select(z => (D(z, "preis"), I(z, "preiseinheit"))));
        Assert.Equal(132.00m, D(Liste(positionen[1], "mengen").Single(), "wert"));
        // Eine Staffel ist eine Auswahl: keine Summe, für Grenzen zählt der größte Wert, 586,20 + 132.
        Assert.Equal((null, true, 718.20m), (a["summe"]!["netto"], a["summe"]!["staffel"]!.GetValue<bool>(), D(a["summe"]!, "angebotswert")));
        Assert.Contains(Hinweise(a), h => h.StartsWith("Warnung: Position 2", StringComparison.Ordinal) && h.Contains("in Arbeit", StringComparison.Ordinal));
        Assert.Contains(Hinweise(a), h => h.StartsWith("Warnung: Position 3", StringComparison.Ordinal));

        // Die zweite Position wird fertig und kommt mit einem Klick dazu, aber nur einmal.
        var zweite = Pos(await Mappe(vertrieb, mappe), 2);
        await Post(kalkulator, $"{K}/{(await Get(kalkulator, $"{K}?suche=AO-2"))["zeilen"]![0]!["id"]}/freigeben", new { version = 1 });
        a = await Get(vertrieb, Pfad(a));
        Assert.Contains(Liste(a, "hinweise"), h => h["anfrageposition"]?.GetValue<int>() == 2);
        a = await Post(vertrieb, Pfad(a) + "/anfrageposition", new { version = I(a, "version"), position = 2 });
        Assert.Equal([10, 20, 30, 40], Liste(a, "positionen").Select(p => I(p, "nummer")));
        Assert.Equal(T(zweite, "artikel"), T(Liste(a, "positionen")[2], "artikel"));
        await Post(vertrieb, Pfad(a) + "/anfrageposition", new { version = I(a, "version"), position = 2 }, HttpStatusCode.Conflict);
        await Post(vertrieb, Pfad(a) + "/anfrageposition", new { version = I(a, "version"), position = 3 }, HttpStatusCode.Conflict);
    }

    /// <summary>
    /// Was laut Anfrage gilt, steht an der Position und geht dem Artikel vor; ohne eigenen Wert gilt der Artikel. Fehlt eine Pflichtangabe, geht das Angebot nicht hinaus. Nach dem
    /// Ausgeben ändert nichts mehr den Beleg.
    /// </summary>
    [DatenbankFact]
    public async Task Angaben_kommen_von_Position_und_Artikel_Fehlendes_haelt_das_Ausgeben_an()
    {
        var (a, anfrage, _) = await Fertig("BA");
        using var vertrieb = await Vertrieb();
        var p = Liste(a, "positionen")[0];
        Assert.StartsWith("C45", T(p, "werkstoff"), StringComparison.Ordinal);
        Assert.Equal(("brüniert", 0.15m), (T(p, "oberflaeche"), D(p, "gewichtKg")));
        Assert.DoesNotContain(Hinweise(a), h => h.StartsWith("Fehlt", StringComparison.Ordinal));
        // Kunde 100001 nimmt kein Rezyklat; bei C45 ist das ohne Bedeutung, bei Kunststoff nicht.
        Assert.DoesNotContain(Hinweise(a), h => h.Contains("Regenerat", StringComparison.Ordinal));
        var kunststoff = Eingabe(a);
        Liste(kunststoff, "positionen")[0]["werkstoff"] = "PE 1000 natur";
        Assert.Contains("Warnung: Vorgabe des Kunden zum Regenerat: kein Regenerat. Betrifft Position 10.", Hinweise(await Post(vertrieb, Pfad(a) + "/rechnen", kunststoff)));

        var q = Pos(await Mappe(vertrieb, anfrage), 1);
        await Put(vertrieb, $"{N}/{T(anfrage, "id")}/positionen/{T(q, "id")}", new { version = I(q, "version"), bezeichnung = "Distanzbuchse", werkstoff = "C45", oberflaeche = "verzinkt", gewichtKg = 0.2m });
        a = await Get(vertrieb, Pfad(a));
        Assert.Equal(("brüniert", 0.15m), (T(Liste(a, "positionen")[0], "oberflaeche"), D(Liste(a, "positionen")[0], "gewichtKg")));

        var e = Eingabe(a);
        (Liste(e, "positionen")[0]["werkstoff"], Liste(e, "positionen")[0]["oberflaeche"]) = (null, " ");
        a = await Put(vertrieb, Pfad(a), e);
        // Der Artikel nennt den Werkstoff und die Oberfläche seiner Zeichnung.
        Assert.StartsWith("C45", Liste(a, "positionen")[0]["belegzeilen"]![0]!.ToString(), StringComparison.Ordinal);
        Assert.Empty(Liste(Liste(a, "positionen")[0], "abweichungen"));

        // Ein freies Teil nach Zeichnung ohne Werkstoff: gemeldet vor dem Ausgeben und beim Ausgeben, die Vorschau bleibt.
        e = Eingabe(a);
        e["positionen"]!.AsArray().Add(new JsonObject { ["art"] = "Frei", ["bezeichnung"] = "Bolzen", ["zeichnungsnummer"] = "FREI-1", ["index"] = "A", ["preisgrund"] = "Schätzung", ["mengen"] = new JsonArray(new JsonObject { ["menge"] = 5m, ["einheit"] = "STK", ["preis"] = 2m }) });
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Contains(Hinweise(a), h => h.StartsWith("Fehlt: ", StringComparison.Ordinal) && h.Contains("Werkstoff in Position 30", StringComparison.Ordinal));
        var haelt = await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") }, HttpStatusCode.BadRequest);
        Assert.Contains("Werkstoff in Position 30", haelt.ToJsonString(), StringComparison.Ordinal);
        using (var vorschau = await vertrieb.GetAsync(U(Pfad(a) + "/vorschau")))
        {
            Assert.Equal(HttpStatusCode.OK, vorschau.StatusCode);
        }
        e = Eingabe(a);
        Liste(e, "positionen")[2]["werkstoff"] = "S355";
        a = await Put(vertrieb, Pfad(a), e);
        var frei = await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") });

        // Der Artikel bekommt danach eine Beschichtung: Die ausgegebene Version bleibt, die neue zeigt sie.
        await db.AusfuehrenAsync($"update \"{{p}}material\".artikel set beschichtung = 'vernickelt' where nummer = '{T(Liste(a, "positionen")[0], "artikel")}'");
        Assert.Equal(frei["positionen"]!.ToJsonString(), (await Get(vertrieb, Pfad(a)))["positionen"]!.ToJsonString());
        var neu = await Post(vertrieb, Pfad(a) + "/version", new { version = I(await Get(vertrieb, Pfad(a)), "version"), grund = "Werkstoff ergänzt" }, HttpStatusCode.Created);
        Assert.Equal(0.15m, D(Liste(neu, "positionen")[0], "gewichtKg"));
        Assert.Contains("vernickelt", Liste(neu, "positionen")[0]["belegzeilen"]![0]!.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Kunde 100007 bekommt englische Belege: Bedingungen kommen in seiner Sprache, eine deutsche Bezeichnung hält das Ausgeben an, der Wechsel nimmt nur mit, was aus dem Stamm kam.</summary>
    [DatenbankFact]
    public async Task Englisches_Angebot_braucht_englische_Bezeichnungen_und_merkt_sich_den_Bezug_der_Einmalkosten()
    {
        var (a, _, _) = await Fertig("EN", "100007");
        using var vertrieb = await Vertrieb();
        Assert.Equal("en", T(a, "sprache"));
        Assert.Contains("days", T(a, "zahlungsbedingung"), StringComparison.Ordinal);
        Assert.Equal(DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd", null), T(a, "anfragedatum"));
        Assert.Equal(("000 000000-12", "vertrieb@demofirma.example"), (T(a, "betreuerTelefon"), T(a, "betreuerEMail")));
        Assert.Contains(Hinweise(a), h => h.StartsWith("Fehlt: ", StringComparison.Ordinal) && h.Contains("englische Bezeichnung in Position 10", StringComparison.Ordinal));
        await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") }, HttpStatusCode.BadRequest);

        var e = Eingabe(a);
        e["sprache"] = "de";
        e["lieferbedingung"] = "Eigener Text, einschließlich Verpackung";
        var deutsch = await Post(vertrieb, Pfad(a) + "/rechnen", e);
        Assert.Equal(("Eigener Text, einschließlich Verpackung", "de"), (T(deutsch, "lieferbedingung"), T(deutsch, "sprache")));
        Assert.Contains("Tage", T(deutsch, "zahlungsbedingung"), StringComparison.Ordinal);

        // Position 10 wird 15: Die Einmalkosten nennen im Beleg die neue Nummer.
        e = Eingabe(a);
        (Liste(e, "positionen")[0]["bezeichnungEn"], Liste(e, "positionen")[1]["bezeichnungEn"], Liste(e, "positionen")[1]["eigentum"]) = ("Spacer bushing", "Form turning tool", "Kunde");
        Liste(e, "positionen")[0]["nummer"] = 15;
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal(T(Liste(a, "positionen")[0], "id"), T(Liste(a, "positionen")[1], "bezug"));
        Assert.DoesNotContain(Hinweise(a), h => h.StartsWith("Fehlt", StringComparison.Ordinal));
        var frei = await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") });
        using (var pdf = PdfDocument.Open(await vertrieb.GetByteArrayAsync(U($"/api/dms/dokumente/{T(frei["beleg"], "dokument")}/versionen/1/inhalt"))))
        {
            var text = string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
            Assert.All(ImEnglischen, x => Assert.Contains(x, text, StringComparison.Ordinal));
            Assert.All(NichtImEnglischen, x => Assert.DoesNotContain(x, text, StringComparison.Ordinal));
        }
        var neu = await Post(vertrieb, Pfad(a) + "/version", new { version = I(frei, "version") }, HttpStatusCode.Created);
        Assert.Equal(T(Liste(neu, "positionen")[0], "id"), T(Liste(neu, "positionen")[1], "bezug"));
        Assert.Equal(("Spacer bushing", "Kunde"), (T(Liste(neu, "positionen")[0], "bezeichnungEn"), T(Liste(neu, "positionen")[1], "eigentum")));
    }

    [DatenbankFact]
    public async Task Gleichzeitige_Klicks_ergeben_ein_Angebot()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var mappe = await Anfrage(vertrieb, "100001", "GK");
        await Kalkuliert(kalkulator, mappe);
        var antworten = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => vertrieb.PostAsJsonAsync(U(V), new { anfrage = I(mappe, "nummer") })));
        Assert.Single(antworten, r => r.StatusCode == HttpStatusCode.Created);
        var nummer = T(await Lies(antworten.Single(r => r.StatusCode == HttpStatusCode.Created), HttpStatusCode.Created), "nummer");
        foreach (var r in antworten.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            Assert.Equal(nummer, T(await Lies(r, HttpStatusCode.Conflict), "angebot"));
        }
        var zweites = await Anlegen(vertrieb, mappe, trotzdem: true);
        Assert.NotEqual(nummer, T(zweites, "nummer"));
        Assert.Equal(2, I(await Get(vertrieb, $"{V}?anfrage={I(mappe, "nummer")}"), "treffer"));
    }

    // ---- Ändern ----

    [DatenbankFact]
    public async Task Zwei_Bearbeiter_ueberschreiben_sich_nicht_und_die_Vorschau_rechnet_wie_das_Sichern()
    {
        var (neu, _, _) = await Fertig("ZB");
        using var vertrieb = await Vertrieb();
        var a = await Get(vertrieb, Pfad(neu));
        var e = Eingabe(a);
        var zeilen = Liste(Liste(e, "positionen")[0], "mengen");
        zeilen[1]["nachlass"] = 3m;
        var gerechnet = await Post(vertrieb, Pfad(a) + "/rechnen", e);
        // 35,22 € − 3 % = 34,1634 → 34,16 je 10; 5 × 34,16 = 170,80 €. Die Vorschau sichert nichts.
        Assert.Equal(170.80m, D(Liste(Liste(gerechnet, "positionen")[0], "mengen")[1], "wert"));
        Assert.Equal(a.ToJsonString(), (await Get(vertrieb, Pfad(a))).ToJsonString());
        var gesichert = await Put(vertrieb, Pfad(a), e);
        Assert.Equal(gerechnet["summe"]!.ToJsonString(), gesichert["summe"]!.ToJsonString());
        Assert.Equal(gerechnet["positionen"]!.ToJsonString(), gesichert["positionen"]!.ToJsonString());
        Assert.Equal(3m, D(Liste(Liste(gesichert, "positionen")[0], "mengen")[1], "nachlass"));
        Assert.Equal(1, gesichert["abweichung"]!["nachlaesse"]!.GetValue<int>());

        // Der zweite Bearbeiter hatte den alten Stand offen.
        var konflikt = await Put(vertrieb, Pfad(a), e, HttpStatusCode.Conflict);
        Assert.Equal(I(gesichert, "version"), I(konflikt, "aktuelleVersion"));
        var antworten = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => vertrieb.PutAsJsonAsync(U(Pfad(a)), Eingabe(gesichert))));
        Assert.Single(antworten, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(3, antworten.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        // Positionen und Mengen tauschen: Nummern folgen der Reihenfolge, kein Preis bleibt an der falschen Menge.
        var stand = await Get(vertrieb, Pfad(a));
        e = Eingabe(stand);
        var positionen = e["positionen"]!.AsArray();
        var erste = positionen[0]!;
        positionen.RemoveAt(0);
        positionen.Add(erste);
        var m = erste["mengen"]!.AsArray();
        (m[0]!["menge"], m[2]!["menge"], m[1]!["nachlass"]) = (200m, 10m, null);
        stand = await Put(vertrieb, Pfad(a), e);
        Assert.Equal(["Einmalkosten", "Kalkulation"], Liste(stand, "positionen").Select(p => T(p, "art")));
        // Dieselben Werte wie vorher, nur an anderer Stelle: 10 Stk 66,77 €, 50 Stk 5 × 35,22 = 176,10 €, 200 Stk 20 × 29,31 = 586,20 €.
        Assert.Equal([66.77m, 176.10m, 586.20m], Liste(Liste(stand, "positionen")[1], "mengen").Select(z => D(z, "wert")));

        // Von Hand gilt eine andere Preiseinheit für die ganze Position: 6,68 × 10, 3,52 × 50, 2,93 × 200. Verschiedene lehnt der Server ab, eine neue Menge übernimmt sie.
        e = Eingabe(stand);
        m = Liste(e, "positionen")[1]["mengen"]!.AsArray();
        m[0]!["preiseinheit"] = 1;
        Assert.Contains("dieselbe Preiseinheit", (await Post(vertrieb, Pfad(a) + "/rechnen", e, HttpStatusCode.BadRequest)).ToJsonString(), StringComparison.Ordinal);
        (m[1]!["preiseinheit"], m[2]!["preiseinheit"], m[2]!["id"]) = (1, null, null);
        Assert.Equal([(66.80m, 1), (176.00m, 1), (586.00m, 1)], Liste(Liste(await Post(vertrieb, Pfad(a) + "/rechnen", e), "positionen")[1], "mengen").Select(z => (D(z, "wert"), I(z, "preiseinheit"))));

        // Eine nicht kalkulierte Menge bekommt keinen geschätzten Preis und steht dem Ausgeben im Weg.
        e = Eingabe(stand);
        Liste(Liste(e, "positionen")[1], "mengen")[0]["menge"] = 20m;
        stand = await Put(vertrieb, Pfad(a), e);
        Assert.Contains("20 Stk sind nicht kalkuliert", Liste(Liste(stand, "positionen")[1], "mengen").Select(z => T(z, "hinweis")).First(h => h is not null), StringComparison.Ordinal);
        Assert.Contains("Preis fehlt", T(await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(stand, "version") }, HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Preise_aendert_nur_wer_es_darf()
    {
        var (a, _, _) = await Fertig("PR");
        using var ohne = db.Factory.MitBerechtigungen("angebot.angebot.sehen", "angebot.angebot.aendern", KalkulationRechte.KalkulationSehen, KalkulationRechte.AnfrageSehen);
        var e = Eingabe(a);
        e["kundenreferenz"] = "neu";
        // Wer Ansprechpartner und Konditionen nicht sieht, bekommt sie nicht und überschreibt sie auch nicht mit leer.
        a = await Put(ohne, Pfad(a), e);
        Assert.Equal(("neu", null, null), (T(a, "kundenreferenz"), T(a, "ansprechpartner"), T(a, "zahlungsbedingung")));
        using var vertrieb = await Vertrieb();
        Assert.NotNull(T(await Get(vertrieb, Pfad(a)), "zahlungsbedingung"));

        foreach (var aendern in new Action<JsonNode>[] { z => z["nachlass"] = 2m, z => z["preis"] = 1m })
        {
            e = Eingabe(a);
            aendern(Liste(Liste(e, "positionen")[0], "mengen")[0]);
            foreach (var antwort in new[] { await ohne.PutAsJsonAsync(U(Pfad(a)), e), await ohne.PostAsJsonAsync(U(Pfad(a) + "/rechnen"), e) })
            {
                Assert.Contains("angebot.preis.aendern", (await Lies(antwort, HttpStatusCode.Forbidden)).ToJsonString(), StringComparison.Ordinal);
            }
        }
        e = Eingabe(a);
        e["positionen"]!.AsArray().Add(new JsonObject { ["art"] = "Frei", ["bezeichnung"] = "Prüfzeugnis", ["preisgrund"] = "Vorgabe", ["mengen"] = new JsonArray(new JsonObject { ["menge"] = 1, ["preis"] = 35 }) });
        await Put(ohne, Pfad(a), e, HttpStatusCode.Forbidden);
        Assert.Equal(I(a, "version"), I(await Get(ohne, Pfad(a)), "version"));

        // Was jemand mit Preisrecht geändert hat, darf ein anderer unverändert mitsichern.
        a = await Put(vertrieb, Pfad(a), e);
        a = await Put(ohne, Pfad(a), Eingabe(a));
        Assert.Equal("Prüfzeugnis", T(Liste(a, "positionen")[^1], "bezeichnung"));

        using var kalkulator = await Kalkulator();
        await Put(kalkulator, Pfad(a), Eingabe(a), HttpStatusCode.Forbidden);
        await Post(kalkulator, Pfad(a) + "/ausgeben", new { version = I(a, "version") }, HttpStatusCode.Forbidden);
    }

    /// <summary>Kein Feldname und kein Betrag der Kalkulation außer den Verkaufspreisen in Antworten, Fehlern, Protokoll und Liste.</summary>
    [DatenbankFact]
    public async Task Kosten_und_Zuschlaege_kommen_nirgends_vor()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var mappe = await Anfrage(vertrieb, "100001", "KS");
        // 120 € Werkzeug gehen mit 10 % Zuschlag als 132 € ins Angebot, 118,50 € kostet das Drehen von 50 Stück. Beide Beträge sieht hier niemand.
        await Kalkuliert(kalkulator, mappe, minuten: 2.37m);
        var a = await Anlegen(vertrieb, mappe);
        var texte = new List<string> { a.ToJsonString() };
        var e = Eingabe(a);
        Liste(Liste(e, "positionen")[0], "mengen")[0]["nachlass"] = 5m;
        a = await Put(vertrieb, Pfad(a), e);
        texte.Add(a.ToJsonString());
        Liste(Liste(e, "positionen")[0], "mengen")[0]["nachlass"] = 500m;
        texte.Add((await Put(vertrieb, Pfad(a), Mit(e, x => x["version"] = I(a, "version")), HttpStatusCode.BadRequest)).ToJsonString());
        texte.Add((await Get(vertrieb, Pfad(a) + "/aenderungen")).ToJsonString());
        texte.Add((await Get(vertrieb, $"{V}?anfrage={I(mappe, "nummer")}")).ToJsonString());
        // „Zuschlag“ heißt hier nur, was auch der Kunde im Angebot liest.
        string[] offen = ["Mindermengenzuschlag", "\"zuschlaege\"", "\"zuschlagVerdeckt\""];
        foreach (var text in texte.Select(t => offen.Aggregate(t, (rest, wort) => rest.Replace(wort, "", StringComparison.Ordinal))))
        {
            foreach (var verboten in new[] { "herstell", "selbstkosten", "zuschlag", "preisgrenze", "materialkosten", "maschinensatz", "lohnsatz", "gewinn", "grundpreis", "schnappschuss" })
            {
                Assert.DoesNotContain(verboten, text, StringComparison.OrdinalIgnoreCase);
            }
            Assert.DoesNotMatch(@"(?<![\d.,\-a-f])(120|118[.,]50?)(?![\d\-a-f])", text);
        }

        // Ohne Recht auf Kalkulationen gibt es weder ein Angebot noch über eine neue Menge einen kalkulierten Preis.
        using var ohne = db.Factory.MitBerechtigungen("angebot.angebot.sehen", "angebot.angebot.anlegen", "angebot.angebot.aendern", "angebot.preis.aendern");
        await Anlegen(ohne, mappe, HttpStatusCode.Forbidden, trotzdem: true);
        e = Eingabe(a);
        Liste(e, "positionen")[0]["mengen"] = new JsonArray(new JsonObject { ["menge"] = 200 });
        var blind = await Post(ohne, Pfad(a) + "/rechnen", e);
        Assert.Null(Liste(Liste(blind, "positionen")[0], "mengen").Single()["preis"]);
    }

    private static JsonNode Mit(JsonNode n, Action<JsonNode> aendern)
    {
        var kopie = n.DeepClone();
        aendern(kopie);
        return kopie;
    }

    // ---- Ausgeben und Versionen ----

    [DatenbankFact]
    public async Task Ausgeben_legt_das_PDF_ab_und_schreibt_die_Version_fest()
    {
        var (a, _, _) = await Fertig("AG");
        using var vertrieb = await Vertrieb();
        using (var vorschau = await vertrieb.GetAsync(U(Pfad(a) + "/vorschau")))
        {
            Assert.Equal((HttpStatusCode.OK, "application/pdf"), (vorschau.StatusCode, vorschau.Content.Headers.ContentType?.MediaType));
        }
        // Eine Menge statt der Staffel, 3 % Nachlass: 5 × 34,16 = 170,80; dazu 132,00: 302,80 €. Die Ware liegt 79,20 unter dem Mindestauftragswert 250,00: 382,00 €.
        var e = Eingabe(a);
        var mengen = Liste(e, "positionen")[0]["mengen"]!.AsArray();
        mengen.RemoveAt(2);
        mengen.RemoveAt(0);
        mengen[0]!["nachlass"] = 3m;
        Liste(e, "positionen")[0]["preisgrund"] = "interner Vermerk";
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal((302.80m, 382.00m), (D(a, "positionssumme"), D(a["summe"]!, "netto")));
        // Zwei Klicks gleichzeitig: ein PDF, eine Ausgabe.
        var antworten = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => vertrieb.PostAsJsonAsync(U(Pfad(a) + "/ausgeben"), new { version = I(a, "version") })));
        Assert.Single(antworten, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(2, antworten.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var frei = await Get(vertrieb, Pfad(a));
        Assert.Equal(("Freigegeben", "demo.vertrieb", "Demo Vertrieb"), (T(frei, "status"), T(frei, "ausgegebenVon"), T(frei, "betreuer")));
        var nummer = T(a, "nummer");
        var dokumente = Liste(await Get(vertrieb, $"/api/dms/dokumente?modul=angebot&objektart=Angebot&schluessel={nummer}"), "dokumente");
        Assert.Equal(($"DEMOBELEG_Angebot_{nummer}.pdf", T(frei["beleg"], "dokument")), (T(dokumente.Single(), "dateiname") ?? T(dokumente.Single()["versionen"]![0], "dateiname"), T(dokumente.Single(), "id")));
        var pdf = await vertrieb.GetByteArrayAsync(U($"/api/dms/dokumente/{T(frei["beleg"], "dokument")}/versionen/1/inhalt"));
        Assert.Equal(T(frei["beleg"], "pruefsumme"), Convert.ToHexStringLower(SHA256.HashData(pdf)));

        // Was im PDF steht, ist die Rechnung am Bildschirm; Kosten, kalkulierter Preis und interne Angaben stehen nicht darin.
        using (var gelesen = PdfDocument.Open(pdf))
        {
            var text = string.Join(' ', gelesen.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
            Assert.All(ImBeleg.Append(nummer!), x => Assert.Contains(x, text, StringComparison.Ordinal));
            Assert.All(NichtImBeleg, x => Assert.DoesNotContain(x, text, StringComparison.OrdinalIgnoreCase));
            // Demomandant und Entwicklung: jede Seite trägt den Aufdruck, und die Version merkt es sich.
            Assert.All(gelesen.GetPages(), s => Assert.Equal("DEMOBELEG", string.Concat(s.Letters.Where(l => l.PointSize > 40).Select(l => l.Value))));
            Assert.True((bool)frei["beleg"]!["demobeleg"]!);
        }

        // Unveränderlich über jeden Weg, auch für den Administrator.
        using var admin = db.Client();
        var v = new { version = I(frei, "version"), grund = "x", position = 1 };
        await Put(admin, Pfad(a), Eingabe(frei), HttpStatusCode.Conflict);
        foreach (var weg in new[] { "/rechnen", "/kundendaten", "/anfrageposition", $"/positionen/{T(Liste(frei, "positionen")[0], "id")}/neue-kalkulation", "/verwerfen", "/ausgeben" })
        {
            await Post(admin, Pfad(a) + weg, weg == "/rechnen" ? Eingabe(frei) : v, HttpStatusCode.Conflict);
        }
        await Get(vertrieb, Pfad(a) + "/vorschau", HttpStatusCode.Conflict);
        Assert.Equal(frei.ToJsonString(), (await Get(vertrieb, Pfad(a))).ToJsonString());

        // Neue Version: eine Kopie, nur ein Entwurf zur selben Zeit; erst „Versendet“ löst die alte ab.
        frei = await Post(vertrieb, Pfad(a) + "/versendet", new { version = I(frei, "version"), weg = "EMail", empfaenger = "einkauf@example.com" });
        Assert.Equal("Versendet", T(frei, "status"));
        var neu = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => vertrieb.PostAsJsonAsync(U(Pfad(a) + "/version"), new { version = I(frei, "version"), grund = "Kunde wünscht andere Menge" })));
        Assert.Single(neu, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(neu, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        var v2 = await Get(vertrieb, $"{V}/nummer/{nummer}");
        Assert.Equal((2, "Entwurf", "Kunde wünscht andere Menge"), (I(v2, "versionsnummer"), T(v2, "status"), T(v2, "aenderungsgrund")));
        Assert.Equal(Preise(frei), Preise(v2));
        Assert.Equal("Versendet", T(await Get(vertrieb, $"{V}/nummer/{nummer}?version=1"), "status"));
        v2 = await Post(vertrieb, Pfad(v2) + "/ausgeben", new { version = I(v2, "version") });
        v2 = await Post(vertrieb, Pfad(v2) + "/versendet", new { version = I(v2, "version"), weg = "Post" });
        Assert.Equal(["2 Versendet", "1 Abgeloest"], Liste(v2, "versionen").Select(x => $"{T(x, "versionsnummer")} {T(x, "status")}"));
        // Das PDF der ersten Version ist noch dasselbe.
        Assert.Equal(pdf, await vertrieb.GetByteArrayAsync(U($"/api/dms/dokumente/{T(frei["beleg"], "dokument")}/versionen/1/inhalt")));

        // Verwerfen braucht einen Grund, löscht nichts und macht den Weg für den nächsten Entwurf frei.
        var v3 = await Post(vertrieb, Pfad(v2) + "/version", new { version = I(v2, "version") }, HttpStatusCode.Created);
        await Post(vertrieb, Pfad(v3) + "/verwerfen", new { version = 1 }, HttpStatusCode.BadRequest);
        await Post(vertrieb, Pfad(v3) + "/verwerfen", new { version = 1, grund = "Doppelt" });
        Assert.Equal(2, I(await Get(vertrieb, $"{V}/nummer/{nummer}"), "versionsnummer"));
        Assert.Equal(4, I(await Post(vertrieb, Pfad(v2) + "/version", new { version = I(v2, "version") }, HttpStatusCode.Created), "versionsnummer"));
    }

    private static string Preise(JsonNode a) => string.Join('|', Liste(a, "positionen").SelectMany(p => Liste(p, "mengen")).Select(z => $"{z["menge"]}/{z["preiseinheit"]}/{z["ausgangspreis"]}/{z["preis"]}/{z["wert"]}"));

    [DatenbankFact]
    public async Task Neuere_Kalkulation_wird_gemeldet_und_erst_auf_Wunsch_uebernommen()
    {
        var (a, _, k) = await Fertig("NK");
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var e = Eingabe(a);
        var zeilen = Liste(Liste(e, "positionen")[0], "mengen");
        zeilen[0]["nachlass"] = 10m;
        zeilen[1]["preis"] = 35.00m;
        a = await Put(vertrieb, Pfad(a), e);
        await Post(vertrieb, $"{Pfad(a)}/positionen/{T(Liste(a, "positionen")[0], "id")}/neue-kalkulation", new { version = I(a, "version") }, HttpStatusCode.Conflict);

        // Neue Version mit 2 statt 1 min je Stück: 10 Stk (10,80 + 50) × 1,15 × 1,12 ÷ 0,98 = 79,9086 €, 200 Stk (216 + 430) → 849,0286 €, je Stück 4,2451.
        var v2 = await Post(kalkulator, $"{K}/{T(k, "id")}/neue-version", new { version = I(k, "version"), grund = "Zeit gemessen" }, HttpStatusCode.Created);
        var auftrag = v2["auftrag"]!.DeepClone();
        auftrag["arbeitsgaenge"]![0]!["stueckzeitMin"] = 2m;
        v2 = await Put(kalkulator, $"{K}/{T(v2, "id")}", new { version = I(v2, "version"), auftrag });
        await Freigeben(kalkulator, v2);

        a = await Get(vertrieb, Pfad(a));
        Assert.Contains("neuere Version 2 verfügbar", T(Liste(a, "positionen")[0]["neuer"], "text"), StringComparison.Ordinal);
        Assert.Equal(60.09m, D(Liste(Liste(a, "positionen")[0], "mengen")[0], "wert"));
        a = await Post(vertrieb, $"{Pfad(a)}/positionen/{T(Liste(a, "positionen")[0], "id")}/neue-kalkulation", new { version = I(a, "version") });
        // 79,91 € − 10 % = 71,919 → 71,92 €; der Preis von Hand bleibt, 5 × 35,00 = 175 €; 20 × 42,45 = 849 €.
        Assert.Equal([71.92m, 175.00m, 849.00m], Liste(Liste(a, "positionen")[0], "mengen").Select(z => D(z, "wert")));
        Assert.All(Liste(a, "positionen"), p => Assert.Equal((2, null), (I(p, "kalkulationsversion"), p["neuer"])));
    }

    // ---- Kunde ----

    [DatenbankFact]
    public async Task Auftragssperre_warnt_und_Stammsatzsperre_haelt_an()
    {
        var (a, _, _) = await Fertig("SP", "100002");
        Assert.Contains(Hinweise(a), h => h.StartsWith("Warnung:", StringComparison.Ordinal) && h.Contains("Auftragssperre", StringComparison.Ordinal));
        using var vertrieb = await Vertrieb();
        a = await Post(vertrieb, Pfad(a) + "/ausgeben", new { version = I(a, "version") });
        Assert.Equal("Freigegeben", T(a, "status"));
        Assert.Contains("trotz Warnung", (await Get(vertrieb, Pfad(a) + "/aenderungen")).ToJsonString(), StringComparison.Ordinal);

        using var admin = db.Client();
        using var kalkulator = await Kalkulator();
        var kunde = await Post(admin, P, new { name = "Muster Sperrkunde GmbH", strasse = "Weg 2", ort = "00002 Musterdorf" }, HttpStatusCode.Created);
        var partner = T(kunde, "nummer")!;
        var mappe = await Anfrage(vertrieb, partner, "SX");
        await Kalkuliert(kalkulator, mappe);
        var offen = await Anlegen(vertrieb, mappe);
        await Post(admin, $"{P}/{T(kunde, "id")}/sperren", new { art = "Stammsatzsperre", sperrgrund = "Sonstiges", sperrtext = "Insolvenz vertraulich" });
        await Post(vertrieb, Pfad(offen) + "/ausgeben", new { version = I(offen, "version") }, HttpStatusCode.Conflict);
        await Anlegen(vertrieb, mappe, HttpStatusCode.Conflict, trotzdem: true);
        Assert.Contains(Hinweise(await Get(vertrieb, Pfad(offen))), h => h.StartsWith("Fehlt:", StringComparison.Ordinal));
        // Der Sperrgrund ist nur für die, die Sperren sehen dürfen.
        using var ohne = db.Factory.MitBerechtigungen("angebot.angebot.sehen");
        Assert.DoesNotContain("vertraulich", (await Get(ohne, Pfad(offen))).ToJsonString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Kunde_ohne_Stammsatz_laesst_sich_spaeter_zuordnen()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var mappe = await Anfrage(vertrieb, null, "OS");
        await Kalkuliert(kalkulator, mappe);
        var a = await Anlegen(vertrieb, mappe);
        Assert.Equal(("Freitext GmbH", null, ""), (T(a, "kunde"), T(a, "partner"), T(a, "anschrift")));
        Assert.Contains("Fehlt: Die Anschrift des Kunden fehlt.", Hinweise(a));
        await Post(vertrieb, Pfad(a) + "/kundendaten", new { version = I(a, "version") }, HttpStatusCode.Conflict);
        using var admin = db.Client();
        await Post(admin, $"{P}/zuordnung", new { zeilen = new[] { new { text = "Freitext GmbH", bezug = "Kunde", partner = "100001" } } });
        a = await Post(vertrieb, Pfad(a) + "/kundendaten", new { version = I(a, "version") });
        Assert.Equal("100001", T(a, "partner"));
        Assert.Contains("Musterstadt", T(a, "anschrift"), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Angebotenes_laesst_sich_nicht_loeschen_und_andere_Mandanten_sehen_nichts()
    {
        using var admin = db.Client();
        // Ein Interessent: Ein aktiver Kunde ließe sich schon seiner Rolle wegen nicht löschen.
        var partner = await Post(admin, P, new { name = "Muster Interessent GmbH" }, HttpStatusCode.Created);
        var (a, mappe, _) = await Fertig("LS", T(partner, "nummer")!);
        Assert.Contains("1 Angebot", (await Lies(await admin.DeleteAsync(U($"{P}/{T(partner, "id")}")), HttpStatusCode.Conflict)).ToJsonString(), StringComparison.Ordinal);
        await using (var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test"))
        {
            var artikel = T(Pos(mappe, 1), "artikel")!;
            var verwendung = await Task.WhenAll(scope.ServiceProvider.GetServices<TwErp.Material.Contracts.IArtikelverwendung>().Where(x => x.GetType().Namespace!.StartsWith("TwErp.Angebot", StringComparison.Ordinal)).Select(x => x.VerwendungAsync([artikel])));
            Assert.Equal([$"Angebot {T(a, "nummer")}/1"], verwendung.Single()[artikel]);
        }
        await db.MandantAnlegenAsync("711");
        using var fremd = db.Client("711");
        await Get(fremd, Pfad(a), HttpStatusCode.NotFound);
        await Get(fremd, $"{V}/nummer/{T(a, "nummer")}", HttpStatusCode.NotFound);
        Assert.Equal(0, I(await Get(fremd, V), "treffer"));
        await Post(fremd, V, new { anfrage = I(mappe, "nummer") }, HttpStatusCode.BadRequest);
    }

    // ---- Einstellung und Demodaten ----

    [DatenbankFact]
    public async Task Demoangebote_Endbetrag_als_Schalter_und_Grenzen_nur_als_Hinweis()
    {
        await db.MandantAnlegenAsync("712", demo: true);
        using var admin = db.Client();
        // 50 × 18,32 = 916,00; 500 ÷ 100 × 313,27 = 1.566,35; dazu 450,00: 2.932,35 €. Mit 19 %: 557,1465 → 557,15; zusammen 3.489,50 €.
        var demo = await Get(admin, $"{V}/nummer/2000001");
        Assert.Equal((2932.35m, null, null), (D(demo["summe"]!, "netto"), demo["summe"]!["steuer"], demo["summe"]!["endbetrag"]));
        Assert.Null((await Get(admin, $"{V}/nummer/2000002"))["summe"]!["netto"]);

        var stand = await Get(admin, "/api/angebot/einstellung");
        Assert.Equal((30, false, 10000m, 5m), (I(stand, "gueltigkeitTage"), stand["endbetragAusweisen"]!.GetValue<bool>(), D(stand, "freigabeAbWert"), D(stand, "freigabeAbNachlass")));
        using var vertrieb = await Vertrieb();
        await Put(vertrieb, "/api/angebot/einstellung", stand, HttpStatusCode.Forbidden);
        try
        {
            stand = await Put(admin, "/api/angebot/einstellung", Mit(stand, x => (x["endbetragAusweisen"], x["freigabeAbWert"]) = (true, 2000m)));
            demo = await Put(admin, Pfad(demo), Eingabe(demo));
            Assert.Equal((557.15m, 3489.50m), (D(demo["summe"]!, "steuer"), D(demo["summe"]!, "endbetrag")));
            Assert.Single(Liste(demo["freigabe"]!, "gruende"));
            Assert.False(demo["freigabe"]!["sperrt"]!.GetValue<bool>());
        }
        finally
        {
            await Put(admin, "/api/angebot/einstellung", Mit(stand, x => (x["endbetragAusweisen"], x["freigabeAbWert"]) = (false, 10000m)));
        }
    }

    // ---- Migration ----

    /// <summary>Vorher gab es kein Modul angebot: Das Schema fehlt, Anfragen und Kalkulationen haben Daten. Danach entsteht aus einer alten Anfrage ein Angebot.</summary>
    [DatenbankFact]
    public async Task Migration_vom_vorigen_Stand_laesst_den_Bestand_und_bietet_ihn_an()
    {
        var q = db.Praefix + "a1_";
        string S(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        JsonNode mappe;
        await using (var alt = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q }))
        {
            using var c = alt.Als(Systemrollen.Administrator);
            mappe = await Anfrage(c, "100001", "MG");
            await Kalkuliert(c, mappe);
            await Post(c, V, new { anfrage = I(mappe, "nummer") }, HttpStatusCode.Created);
        }
        await db.AusfuehrenAsync(S("drop schema \"{q}angebot\" cascade"));
        var kalkulationen = await db.ZaehleAsync(S("select count(*) from \"{q}kalkulation\".kalkulation"));

        await using var neu = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var admin = neu.Als(Systemrollen.Administrator);
        Assert.Equal(kalkulationen, await db.ZaehleAsync(S("select count(*) from \"{q}kalkulation\".kalkulation")));
        var a = await Post(admin, V, new { anfrage = I(mappe, "nummer") }, HttpStatusCode.Created);
        Assert.Equal([66.77m, 176.10m, 586.20m], Liste(Liste(a, "positionen")[0], "mengen").Select(z => D(z, "wert")));
        await using var scope = neu.Services.CreateAsyncScope();
        foreach (var datenbank in scope.ServiceProvider.GetServices<IModulDatenbank>())
        {
            Assert.Empty(await datenbank.AusstehendeMigrationenAsync());
        }
    }

    // ---- Paket V: Verträge ----

    /// <summary>Bis v2026.12.23 stand „Einmalkosten zu Position 10“ als Text an der Position: Ein Entwurf bekommt daraus den Verweis, Ausgegebenes bleibt Wort für Wort, und beide bleiben deutsch.</summary>
    [DatenbankFact]
    public async Task Migration_macht_aus_dem_alten_Einmalkostentext_im_Entwurf_einen_Verweis()
    {
        var q = db.Praefix + "a2_";
        string S(string sql) => sql.Replace("{q}", q, StringComparison.Ordinal);
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = host.Als(Systemrollen.Administrator);
        var angebote = new List<JsonNode>();
        foreach (var kennung in new[] { "M1", "M2" })
        {
            var mappe = await Anfrage(c, "100001", kennung);
            await Kalkuliert(c, mappe);
            angebote.Add(await Post(c, V, new { anfrage = I(mappe, "nummer") }, HttpStatusCode.Created));
        }
        var typ = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name == "TwErp.Angebot").GetType("TwErp.Angebot.Persistenz.AngebotDbContext", throwOnError: true)!;
        var summen = angebote.ConvertAll(a => a["summe"]!.ToJsonString());
        await using (var scope = Systemkontext.Beginnen(host.Services, "900", "Test"))
        {
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync("20261223094459_Anfang");
            await db.AusfuehrenAsync(S("update \"{q}angebot\".position set text = 'Einmalkosten zu Position 10' where art = 'Einmalkosten'"));
            await db.AusfuehrenAsync(S("update \"{q}angebot\".angebot set sprache = 'en'"));
            await db.AusfuehrenAsync(S($"update \"{{q}}angebot\".angebot set status = 'Versendet' where id = '{T(angebote[1], "id")}'"));
            await wanderer.MigrateAsync();
        }
        var entwurf = await Get(c, Pfad(angebote[0]));
        Assert.Equal((T(Liste(entwurf, "positionen")[0], "id"), null, "de"), (T(Liste(entwurf, "positionen")[1], "bezug"), T(Liste(entwurf, "positionen")[1], "text"), T(entwurf, "sprache")));
        var versendet = await Get(c, Pfad(angebote[1]));
        Assert.Equal((null, "Einmalkosten zu Position 10", "de"), (T(Liste(versendet, "positionen")[1], "bezug"), T(Liste(versendet, "positionen")[1], "text"), T(versendet, "sprache")));
        // Zuschläge und Zählweise kamen erst danach: Die Summen bleiben, der Entwurf weist auf den Mindestauftragswert hin.
        Assert.Equal(summen, new[] { entwurf, versendet }.Select(a => a["summe"]!.ToJsonString()));
        Assert.All(new[] { entwurf, versendet }, a => Assert.All(Liste(a, "positionen"), p => Assert.Equal("Normal", T(p, "zaehlweise"))));
        Assert.Equal((0, 0, 1), (Liste(versendet, "zuschlaege").Count, Liste(versendet, "hinweise").Count, Liste(entwurf, "hinweise").Count(h => h["preiseNeu"]!.GetValue<bool>())));
    }

    [DatenbankFact]
    public async Task Vertraege_liefern_Mappe_Kalkulation_und_Kunden_fuer_das_Angebot()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var mappe = await Anfrage(vertrieb, "100001", "VT", 2);
        var k = await Kalkuliert(kalkulator, mappe);
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        var m = await scope.ServiceProvider.GetRequiredService<IAnfragemappe>().LesenAsync(I(mappe, "nummer"));
        Assert.Equal((Mappenstatus.Offen, "100001", "AN-VT", 2), (m!.Status, m.Partner, m.Kundenreferenz, m.Positionen.Count));
        Assert.Equal((Mappenpositionsstatus.Freigegeben, I(k, "nummer"), 1, 50), (m.Positionen[0].Status, m.Positionen[0].Kalkulation, m.Positionen[0].FreigegebeneVersion, m.Positionen[0].Hauptmenge));
        Assert.Equal(Mengen, m.Positionen[0].Mengen);
        Assert.Equal((Mappenpositionsstatus.Offen, null, null), (m.Positionen[1].Status, m.Positionen[1].Kalkulation, m.Positionen[1].FreigegebeneVersion));
        Assert.Null(await scope.ServiceProvider.GetRequiredService<IAnfragemappe>().LesenAsync(1));

        var info = await scope.ServiceProvider.GetRequiredService<IKalkulationAuskunft>().FreigegebeneAsync(m.Positionen[0].Kalkulation!.Value);
        // Verkaufspreise der ganzen Menge vor dem Runden je Preiseinheit.
        Assert.Equal([66.7657m, 176.1143m, 586.1714m], info!.Staffel.Select(s => Math.Round(s.VerkaufspreisUngerundet, 4)));
        Assert.Equal("100001", info.Partner);

        var kunde = await scope.ServiceProvider.GetRequiredService<IKundenAuskunft>().LesenAsync("100001");
        Assert.NotEmpty(kunde!.Ansprechpartner);
        Assert.True(kunde.Ansprechpartner[0].VorgabeAngebot);
        Assert.Single(kunde.Ansprechpartner, x => x.VorgabeAngebot);
        Assert.False(string.IsNullOrWhiteSpace(kunde.Zahlungsbedingung!.Belegtext));
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Pruefmittel.Contracts;
using TwErp.Testhilfen;
using UglyToad.PdfPig;

namespace TwErp.Datenbank.Tests;

/// <summary>Prüfmittel gegen PostgreSQL: Stamm, Kalibrierung, Sperre, Übersteuern, Rechte, Verträge, Etikett und der Umzug aus den Betriebsmitteln.</summary>
public sealed class PruefmittelDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Api = "/api/pruefmittel";
    private const string P = Api + "/pruefmittel";
    private const string K = Api + "/kalibrierungen";

    private static readonly DateOnly Heute = DateOnly.FromDateTime(DateTime.Now);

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

    private static int V(JsonNode n) => n["version"]!.GetValue<int>();

    private static List<JsonNode> Liste(JsonNode n, string feld) => [.. n[feld]!.AsArray().Select(x => x!)];

    /// <summary>Monatsende, von Hand gerechnet und nicht mit der Regel des Moduls.</summary>
    private static string Monatsende(DateOnly tag, int monate)
    {
        var erster = new DateOnly(tag.Year, tag.Month, 1).AddMonths(monate + 1);
        return erster.AddDays(-1).ToString("yyyy-MM-dd", null);
    }

    private HttpClient Beauftragter() => db.Factory.Als(Systemrollen.Pruefmittelbeauftragter);

    private HttpClient Av() => db.Factory.Als(Systemrollen.Arbeitsvorbereitung);

    private HttpClient Meister() => db.Factory.Als(Systemrollen.Meister);

    private HttpClient Werker() => db.Factory.Als(Systemrollen.Werker);

    private static JsonObject Neu(string? seriennummer = null) => new()
    {
        ["bezeichnung"] = "Messschieber Test",
        ["typ"] = "MESSSCHIEBER",
        ["klasse"] = "Ueberwacht",
        ["seriennummer"] = seriennummer ?? Guid.NewGuid().ToString("N"),
        ["messbereichVon"] = 0m,
        ["messbereichBis"] = 150m,
        ["einheit"] = "mm",
        ["aufloesung"] = 0.01m,
        ["fehlergrenzeFest"] = 0.03m,
        ["weg"] = "Intern",
        ["intervallMonate"] = 12,
        ["anschaffungswertEuro"] = 95m,
    };

    private static JsonObject Hilfsmittel()
    {
        var h = Neu();
        (h["typ"], h["klasse"], h["weg"], h["intervallMonate"]) = ("MASSBAND", "Hilfsmittel", "Keiner", null);
        return h;
    }

    private static object Kalibrierung(int version, DateOnly? datum = null, bool abschliessen = true, string vorgefunden = "Bestanden", string? hinterlassen = null, decimal? abweichung = 0.01m, string art = "Regel", string? rueckwirkung = null) =>
        new { version, art, weg = "Intern", datum = datum ?? Heute, pruefer = "Test", vorgefunden, hinterlassen, groessteAbweichung = abweichung, rueckwirkung, kostenEuro = 12m, abschliessen };

    /// <summary>Angelegt und an dem Tag bestanden.</summary>
    private static async Task<JsonNode> Frei(HttpClient c, DateOnly? kalibriert = null)
    {
        var p = await Post(c, P, Neu(), HttpStatusCode.Created);
        return (await Post(c, $"{P}/{T(p, "nummer")}/kalibrierungen", Kalibrierung(V(p), kalibriert, art: "Erstpruefung"), HttpStatusCode.Created))["pruefmittel"]!;
    }

    private static (string?, string?, bool) Stand(JsonNode p) => (T(p, "status"), T(p, "faelligAm"), p["einsetzbar"]!.GetValue<bool>());

    // ---- Stamm und Kalibrierung ----

    [DatenbankFact]
    public async Task Neu_ist_gesperrt_bis_zur_Erstpruefung_und_dann_bis_zum_Monatsende_frei()
    {
        using var c = Beauftragter();
        var p = await Post(c, P, Neu(), HttpStatusCode.Created);
        Assert.Matches("^PM-[0-9]{5}$", T(p, "nummer"));
        Assert.Equal(("Ungeprueft", null, false), Stand(p));
        Assert.Equal("Erstpruefung", T(p, "artVorschlag"));
        var pfad = $"{P}/{T(p, "nummer")}";

        // Bestanden trotz 0,031 bei Grenze 0,03: abgelehnt; genau auf der Grenze: angenommen.
        var fehler = await Post(c, $"{pfad}/kalibrierungen", Kalibrierung(V(p), abweichung: 0.031m), HttpStatusCode.BadRequest);
        Assert.Contains("Fehlergrenze", fehler["errors"]!["groessteAbweichung"]![0]!.ToString(), StringComparison.Ordinal);
        var antwort = await Post(c, $"{pfad}/kalibrierungen", Kalibrierung(V(p), abweichung: -0.03m, art: "Erstpruefung"), HttpStatusCode.Created);
        Assert.Equal(("Frei", Monatsende(Heute, 12), true), Stand(antwort["pruefmittel"]!));

        var v = (await Get(c, $"{K}/{T(antwort, "vorgang")}"))["vorgang"]!;
        Assert.Equal(("Abgeschlossen", "Bestanden", "Bestanden", 0.03m), (T(v, "status"), T(v, "vorgefunden"), T(v, "hinterlassen"), v["fehlergrenze"]!.GetValue<decimal>()));
        // Abgeschlossen ist unveränderlich.
        await Put(c, $"{K}/{T(antwort, "vorgang")}", Kalibrierung(V(v)), HttpStatusCode.Conflict);
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}pruefmittel\".ausgang where art = 'pruefmittel.kalibrierung.abgeschlossen' and daten::text like '%{T(p, "nummer")}%'"));
        Assert.Contains((await Get(c, $"{pfad}/aenderungen")).AsArray(), z => z!.ToJsonString().Contains("Frei", StringComparison.Ordinal));
    }

    [DatenbankFact]
    public async Task Storno_rechnet_Status_und_Faelligkeit_zurueck()
    {
        using var c = Beauftragter();
        var alt = Heute.AddMonths(-6);
        var p = await Frei(c, alt);
        var pfad = $"{P}/{T(p, "nummer")}";
        var schlecht = await Post(c, $"{pfad}/kalibrierungen", Kalibrierung(V(p), vorgefunden: "NichtBestanden", hinterlassen: "NichtBestanden", abweichung: 0.05m, rueckwirkung: "Seither nur Vorprüfungen"), HttpStatusCode.Created);
        Assert.Equal(("Gesperrt", Monatsende(alt, 12), false), Stand(schlecht["pruefmittel"]!));
        var vorgang = $"{K}/{T(schlecht, "vorgang")}";
        await Post(c, $"{vorgang}/storno", new { version = 1 }, HttpStatusCode.BadRequest);
        var storniert = await Post(c, $"{vorgang}/storno", new { version = 1, grund = "falsches Gerät" });
        Assert.Equal("Storniert", T(storniert["vorgang"], "status"));
        Assert.Equal(("Frei", Monatsende(alt, 12), true), Stand(await Get(c, pfad)));
        await Post(c, $"{vorgang}/storno", new { version = 2, grund = "noch einmal" }, HttpStatusCode.Conflict);
    }

    [DatenbankFact]
    public async Task Vorgefunden_schlecht_verlangt_eine_Aussage_zu_den_Teilen()
    {
        using var c = Beauftragter();
        var p = await Frei(c, Heute.AddMonths(-3));
        var ohne = await Post(c, $"{P}/{T(p, "nummer")}/kalibrierungen", Kalibrierung(V(p), vorgefunden: "NichtBestanden", hinterlassen: "Bestanden", abweichung: 0.05m), HttpStatusCode.BadRequest);
        Assert.NotNull(ohne["errors"]!["rueckwirkung"]);
        var mit = await Post(c, $"{P}/{T(p, "nummer")}/kalibrierungen", Kalibrierung(V(p), vorgefunden: "NichtBestanden", hinterlassen: "Bestanden", abweichung: 0.05m, rueckwirkung: "Teile nachgemessen"), HttpStatusCode.Created);
        Assert.Equal(("Frei", Monatsende(Heute, 12), true), Stand(mit["pruefmittel"]!));
    }

    [DatenbankFact]
    public async Task Meister_erfasst_der_Beauftragte_schliesst_ab()
    {
        using var c = Beauftragter();
        using var meister = Meister();
        var alt = Heute.AddMonths(-2);
        var p = await Frei(c, alt);
        var pfad = $"{P}/{T(p, "nummer")}";
        await Post(meister, $"{pfad}/kalibrierungen", Kalibrierung(V(p)), HttpStatusCode.Forbidden);
        var erfasst = await Post(meister, $"{pfad}/kalibrierungen", Kalibrierung(V(p), abschliessen: false), HttpStatusCode.Created);
        // Erfasst ändert noch nichts; ohne Feldrecht zählen gesendete Kosten nicht.
        Assert.Equal(("Frei", Monatsende(alt, 12), true), Stand(erfasst["pruefmittel"]!));
        var liste = await Get(c, $"{P}?zustand=Bewerten&nummern={T(p, "nummer")}");
        Assert.Equal(T(erfasst, "vorgang"), T(Liste(liste, "zeilen").Single(), "erfasst"));
        var v = (await Get(c, $"{K}/{T(erfasst, "vorgang")}"))["vorgang"]!;
        Assert.Null(v["kostenEuro"]);
        await Put(c, $"{K}/{T(erfasst, "vorgang")}", Kalibrierung(V(v) + 7), HttpStatusCode.Conflict);
        await Put(c, $"{K}/{T(erfasst, "vorgang")}", Kalibrierung(V(v)));
        Assert.Equal(("Frei", Monatsende(Heute, 12), true), Stand(await Get(c, pfad)));
    }

    [DatenbankFact]
    public async Task Ungueltige_Angaben_melden_ihr_Feld_und_ein_Geraet_gibt_es_nur_einmal()
    {
        using var av = Av();
        var fehler = await Post(av, P, new { bezeichnung = "", klasse = "Ueberwacht", messbereichVon = 10, messbereichBis = 5, arbeitsplatz = "9999", eigentum = "Kunde" }, HttpStatusCode.BadRequest);
        Assert.Equal(["arbeitsplatz", "bezeichnung", "einheit", "intervallMonate", "kunde", "messbereichBis", "typ", "weg"], fehler["errors"]!.AsObject().Select(f => f.Key).Order(StringComparer.Ordinal));
        var serie = Guid.NewGuid().ToString("N");
        var erstes = await Post(av, P, Neu(serie), HttpStatusCode.Created);
        var doppelt = await Post(av, P, Neu(serie), HttpStatusCode.BadRequest);
        Assert.Contains(T(erstes, "nummer")!, doppelt["errors"]!["seriennummer"]![0]!.ToString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Alter_Stand_bekommt_409_und_die_Klasse_aendert_nur_wer_freigeben_darf()
    {
        using var av = Av();
        using var c = Beauftragter();
        var p = await Post(av, P, Neu("K-" + Guid.NewGuid().ToString("N")), HttpStatusCode.Created);
        var e = Neu(T(p, "seriennummer"));
        e["version"] = V(p);
        e["standort"] = "Messraum";
        await Put(av, $"{P}/{T(p, "nummer")}", e);
        await Put(av, $"{P}/{T(p, "nummer")}", e, HttpStatusCode.Conflict);
        e["version"] = V(p) + 1;
        (e["klasse"], e["weg"], e["intervallMonate"]) = ("Hilfsmittel", "Keiner", null);
        await Put(av, $"{P}/{T(p, "nummer")}", e, HttpStatusCode.Forbidden);
        Assert.Equal(("Frei", null, true), Stand(await Put(c, $"{P}/{T(p, "nummer")}", e)));
    }

    // ---- Sperren, Freigeben, Übersteuern ----

    [DatenbankFact]
    public async Task Werker_sperrt_nur_eine_Kalibrierung_gibt_wieder_frei()
    {
        using var c = Beauftragter();
        using var werker = Werker();
        var p = await Frei(c, Heute.AddMonths(-1));
        var pfad = $"{P}/{T(p, "nummer")}";
        await Post(werker, $"{pfad}/sperren", new { }, HttpStatusCode.BadRequest);
        await Post(werker, $"{pfad}/sperren", new { grund = "Sonstiges" }, HttpStatusCode.BadRequest);
        var gesperrt = await Post(werker, $"{pfad}/sperren", new { grund = "Heruntergefallen" });
        Assert.Equal(("Gesperrt", "Gesperrt: Heruntergefallen"), (T(gesperrt, "status"), T(gesperrt, "hindernis")));
        await Post(c, $"{pfad}/freigeben", new { version = V(gesperrt), grund = "sieht gut aus" }, HttpStatusCode.Conflict);
        var frei = (await Post(c, $"{pfad}/kalibrierungen", Kalibrierung(V(gesperrt), art: "Ausserplanmaessig"), HttpStatusCode.Created))["pruefmittel"]!;
        Assert.Equal(("Frei", Monatsende(Heute, 12), true), Stand(frei));
        Assert.Equal(T(Liste(frei, "vorgaenge")[0], "nummer"), T(Liste(frei, "meldungen").Single(), "erledigtDurch"));
    }

    [DatenbankFact]
    public async Task Hilfsmittel_gibt_der_Beauftragte_frei_und_Verlorenes_muss_erst_zur_Kalibrierung()
    {
        using var c = Beauftragter();
        var h = await Post(c, P, Hilfsmittel(), HttpStatusCode.Created);
        Assert.Equal(("Frei", null, true), Stand(h));
        await Post(c, $"{P}/{T(h, "nummer")}/kalibrierungen", Kalibrierung(V(h)), HttpStatusCode.Conflict);
        h = await Post(c, $"{P}/{T(h, "nummer")}/sperren", new { grund = "Beschaedigt" });
        Assert.Equal(("Frei", null, true), Stand(await Post(c, $"{P}/{T(h, "nummer")}/freigeben", new { version = V(h), grund = "repariert" })));

        var p = await Frei(c);
        var pfad = $"{P}/{T(p, "nummer")}";
        p = await Post(c, $"{pfad}/sperren", new { grund = "Verloren" });
        Assert.Equal("Verloren", T(p, "status"));
        p = await Post(c, $"{pfad}/freigeben", new { version = V(p), grund = "im Spänewagen gefunden" });
        Assert.Equal("Gesperrt", T(p, "status"));
        p = await Post(c, $"{pfad}/ausmustern", new { version = V(p), grund = "verbogen" });
        Assert.Equal(("Ausgemustert", false), (T(p, "status"), p["einsetzbar"]!.GetValue<bool>()));
        await Post(c, $"{pfad}/sperren", new { grund = "Beschaedigt" }, HttpStatusCode.Conflict);
        Assert.Empty(Liste(await Get(c, $"{P}?suche={T(p, "nummer")}"), "zeilen"));
        Assert.Single(Liste(await Get(c, $"{P}?zustand=Ausgemustert&suche={T(p, "nummer")}"), "zeilen"));
    }

    [DatenbankFact]
    public async Task Ueberfaelliges_laesst_sich_hoechstens_14_Tage_uebersteuern()
    {
        using var c = Beauftragter();
        using var meister = Meister();
        // Vor 14 Monaten kalibriert: seit dem Ende des vorletzten Monats überfällig.
        var p = await Frei(c, Heute.AddMonths(-14));
        var pfad = $"{P}/{T(p, "nummer")}";
        Assert.Equal(("Frei", Monatsende(Heute.AddMonths(-14), 12), false), Stand(p));
        Assert.Equal(("Ueberfaellig", Heute.AddDays(14).ToString("yyyy-MM-dd", null)), (T(p, "frist"), T(p, "uebersteuerbarBis")));
        await Post(meister, $"{pfad}/uebersteuern", new { version = V(p), bis = Heute.AddDays(15), grund = "Eilauftrag" }, HttpStatusCode.BadRequest);
        await Post(meister, $"{pfad}/uebersteuern", new { version = V(p), bis = Heute.AddDays(3) }, HttpStatusCode.BadRequest);
        p = await Post(meister, $"{pfad}/uebersteuern", new { version = V(p), bis = Heute.AddDays(3), grund = "Eilauftrag" });
        Assert.True(p["einsetzbar"]!.GetValue<bool>());
        // Begonnen vor zehn Tagen: Es bleiben vier, nicht wieder vierzehn.
        await db.AusfuehrenAsync($"update \"{db.Praefix}pruefmittel\".pruefmittel set uebersteuert_seit = uebersteuert_seit - 10 where nummer = '{T(p, "nummer")}' and mandant_nummer = '900'");
        Assert.Equal(Heute.AddDays(4).ToString("yyyy-MM-dd", null), T(await Get(c, pfad), "uebersteuerbarBis"));
        // Eine Sperre lässt sich nicht übergehen, und eine neue Frist beginnt ohne die alte Übersteuerung.
        p = await Post(meister, $"{pfad}/sperren", new { grund = "Unplausibel" });
        Assert.False(p["einsetzbar"]!.GetValue<bool>());
        await Post(meister, $"{pfad}/uebersteuern", new { version = V(p), bis = Heute, grund = "Eilauftrag" }, HttpStatusCode.Conflict);
        p = (await Post(c, $"{pfad}/kalibrierungen", Kalibrierung(V(p)), HttpStatusCode.Created))["pruefmittel"]!;
        Assert.Null(p["uebersteuertBis"]);
    }

    private sealed class Uhr : TimeProvider
    {
        public DateTimeOffset Jetzt { get; private set; }

        public void Stelle(int jahr, int monat, int tag, int stunde) => Jetzt = new DateTimeOffset(new DateTime(jahr, monat, tag, stunde, 0, 0, DateTimeKind.Local)).ToUniversalTime();

        public override DateTimeOffset GetUtcNow() => Jetzt;
    }

    /// <summary>
    /// Ein Prüfmittel von Februar 2028 bis März 2029, alle Tage von Hand gerechnet: kalibriert am Schalttag, fällig am 28.02.2029, ab dem 01.03. überfällig, übersteuert ab dem 03.03. und damit höchstens bis zum 17.03.,
    /// gleich ob jemand das Intervall ändert oder eine Kalibrierung einträgt und storniert.
    /// </summary>
    [DatenbankFact]
    public async Task Ein_Jahr_mit_festen_Tagen()
    {
        var uhr = new Uhr();
        uhr.Stelle(2028, 2, 29, 9);
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(uhr)));
        using var c = host.Als(Systemrollen.Pruefmittelbeauftragter);
        using var werker = host.Als(Systemrollen.Werker);
        var schalttag = new DateOnly(2028, 2, 29);
        var stamm = Neu();
        var p = await Post(c, P, stamm, HttpStatusCode.Created);
        var pfad = $"{P}/{T(p, "nummer")}";
        await Post(c, $"{pfad}/kalibrierungen", Kalibrierung(V(p), schalttag.AddDays(1), art: "Erstpruefung"), HttpStatusCode.BadRequest);
        p = (await Post(c, $"{pfad}/kalibrierungen", Kalibrierung(V(p), schalttag, art: "Erstpruefung"), HttpStatusCode.Created))["pruefmittel"]!;
        Assert.Equal(("Frei", "2029-02-28", true), Stand(p));

        async Task Am(int monat, int tag, string frist, bool einsetzbar, string? uebersteuerbarBis)
        {
            uhr.Stelle(2029, monat, tag, 23);
            p = await Get(c, pfad);
            Assert.Equal((frist, einsetzbar, uebersteuerbarBis), (T(p, "frist"), p["einsetzbar"]!.GetValue<bool>(), T(p, "uebersteuerbarBis")));
        }

        // Vorlauf 30 Tage: 28.02. minus 30 = 29.01.
        await Am(1, 28, "InOrdnung", true, null);
        await Am(1, 29, "BaldFaellig", true, null);
        await Am(2, 28, "BaldFaellig", true, null);
        Assert.DoesNotContain(T(p, "nummer")!, (await Get(c, $"{P}?zustand=Ueberfaellig&nummern={T(p, "nummer")}")).ToJsonString(), StringComparison.Ordinal);
        await Am(3, 1, "Ueberfaellig", false, "2029-03-15");
        Assert.Equal("Die Kalibrierung ist seit dem 01.03.2029 überfällig.", T(p, "hindernis"));
        await Am(3, 3, "Ueberfaellig", false, "2029-03-17");
        await Post(c, $"{pfad}/uebersteuern", new { version = V(p), bis = "2029-03-18", grund = "Eilauftrag" }, HttpStatusCode.BadRequest);
        await Post(c, $"{pfad}/uebersteuern", new { version = V(p), bis = "2029-03-10", grund = "Eilauftrag" });

        // Intervall 12 → 11 → 12: Frist 31.01. und zurück, es bleiben dieselben Tage.
        await Am(3, 9, "Ueberfaellig", true, "2029-03-17");
        foreach (var (intervall, faellig) in new[] { (11, "2029-01-31"), (12, "2029-02-28") })
        {
            (stamm["version"], stamm["intervallMonate"]) = (V(p), intervall);
            p = await Put(c, pfad, stamm);
            Assert.Equal((faellig, "2029-03-10", "2029-03-17"), (T(p, "faelligAm"), T(p, "uebersteuertBis"), T(p, "uebersteuerbarBis")));
        }

        // Kalibriert (Frist 31.03.2030) und storniert: wie davor.
        var neu = await Post(c, $"{pfad}/kalibrierungen", Kalibrierung(V(p), new(2029, 3, 9)), HttpStatusCode.Created);
        Assert.Equal(("2030-03-31", null, null), (T(neu["pruefmittel"], "faelligAm"), T(neu["pruefmittel"], "uebersteuertBis"), T(neu["pruefmittel"], "uebersteuertGrund")));
        await Post(c, $"{K}/{T(neu, "vorgang")}/storno", new { version = 1, grund = "falsches Gerät" });
        await Am(3, 10, "Ueberfaellig", true, "2029-03-17");
        await Am(3, 11, "Ueberfaellig", false, "2029-03-17");
        await Am(3, 17, "Ueberfaellig", false, "2029-03-17");
        await Am(3, 18, "Ueberfaellig", false, null);

        // Morgens gemessen und eingetragen, mittags heruntergefallen, abends bewertet: bleibt gesperrt. Neu gemessen: frei bis 31.03.2030.
        uhr.Stelle(2029, 3, 20, 8);
        var morgens = await Post(c, $"{pfad}/kalibrierungen", Kalibrierung(V(p), new(2029, 3, 20), abschliessen: false), HttpStatusCode.Created);
        uhr.Stelle(2029, 3, 20, 12);
        await Post(werker, $"{pfad}/sperren", new { grund = "Heruntergefallen" });
        uhr.Stelle(2029, 3, 20, 17);
        await Put(c, $"{K}/{T(morgens, "vorgang")}", Kalibrierung(1, new(2029, 3, 20)));
        p = await Get(c, pfad);
        Assert.Equal(("Gesperrt", "2030-03-31", false), Stand(p));
        await Post(c, $"{pfad}/kalibrierungen", Kalibrierung(V(p), new(2029, 3, 20), art: "Erstpruefung"), HttpStatusCode.BadRequest);
        p = (await Post(c, $"{pfad}/kalibrierungen", Kalibrierung(V(p), new(2029, 3, 20), art: "Ausserplanmaessig"), HttpStatusCode.Created))["pruefmittel"]!;
        Assert.Equal(("Frei", "2030-03-31", true), Stand(p));
    }

    /// <summary>Der häufige Weg eines alten Messschiebers: durchgefallen, wird Hilfsmittel. Er ist dann benutzbar, nur nicht für die Abnahme.</summary>
    [DatenbankFact]
    public async Task Durchgefallenes_wird_Hilfsmittel_und_ist_wieder_benutzbar()
    {
        using var c = Beauftragter();
        var stamm = Neu();
        var p = await Post(c, P, stamm, HttpStatusCode.Created);
        var pfad = $"{P}/{T(p, "nummer")}";
        p = (await Post(c, $"{pfad}/kalibrierungen", Kalibrierung(V(p), vorgefunden: "NichtBestanden", hinterlassen: "NichtBestanden", abweichung: 0.09m, art: "Erstpruefung"), HttpStatusCode.Created))["pruefmittel"]!;
        Assert.Equal(("Gesperrt", null, false), Stand(p));
        (stamm["version"], stamm["klasse"], stamm["weg"], stamm["intervallMonate"]) = (V(p), "Hilfsmittel", "Keiner", null);
        Assert.Equal(("Frei", null, true), Stand(await Put(c, pfad, stamm)));
    }

    // ---- Liste, Rechte, Verträge ----

    [DatenbankFact]
    public async Task Demodaten_Liste_und_Suche()
    {
        using var c = Beauftragter();
        var liste = await Get(c, $"{P}?groesse=100");
        var demo = Liste(liste, "zeilen").Where(z => string.CompareOrdinal(T(z, "nummer"), "PM-00008") <= 0).ToDictionary(z => T(z, "nummer")!, z => (T(z, "status"), T(z, "frist")));
        Assert.Equal(("Frei", "Ueberfaellig"), demo["PM-00001"]);
        Assert.Equal(("Frei", "BaldFaellig"), demo["PM-00002"]);
        Assert.Equal("Gesperrt", demo["PM-00004"].Item1);
        Assert.Equal(("Ungeprueft", "Keine"), demo["PM-00005"]);
        Assert.Equal(("Frei", "Keine"), demo["PM-00006"]);
        // Ohne Frist steht am Ende, Gleiches nach Nummer.
        Assert.Equal(["PM-00005", "PM-00006"], Liste(liste, "zeilen").Where(z => T(z, "nummer") is "PM-00005" or "PM-00006").Select(z => T(z, "nummer")));
        // Fällige zuerst; Wörter in beliebiger Reihenfolge, die Seriennummer auch.
        Assert.Equal("PM-00001", T(Liste(await Get(c, $"{P}?zustand=Ueberfaellig&suche=demo-1001"), "zeilen").Single(), "nummer"));
        Assert.Equal(["PM-00002"], Liste(await Get(c, $"{P}?suche=25 bügel"), "zeilen").Select(z => T(z, "nummer")));
        var treffer = await Get(c, "/api/system/nummern?nummer=PMPM-00001");
        Assert.Contains("PM02 PM-00001", treffer.ToJsonString(), StringComparison.Ordinal);
        // Wer nur sperren darf, kommt nach dem Scan dorthin, wo er sperrt; wer nur liest, in die Anzeige.
        using var werker = Werker();
        Assert.Contains("PM02 PM-00001", (await Get(werker, "/api/system/nummern?nummer=PMPM-00001")).ToJsonString(), StringComparison.Ordinal);
        using var leser = db.Factory.Als(Systemrollen.NurLesen);
        Assert.Contains("PM03 PM-00001", (await Get(leser, "/api/system/nummern?nummer=PMPM-00001")).ToJsonString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Viele_ausgemusterte_Pruefmittel_bremsen_nicht()
    {
        using var c = Beauftragter();
        var p = await Frei(c);
        await db.AusfuehrenAsync($$"""
            do $$
            declare spalten text; quelle uuid;
            begin
              select id into quelle from "{p}pruefmittel".pruefmittel where nummer = '{{T(p, "nummer")}}';
              select string_agg(quote_ident(column_name), ',') into spalten from information_schema.columns where table_schema = '{p}pruefmittel' and table_name = 'pruefmittel' and is_generated = 'NEVER' and column_name not in ('id', 'nummer', 'status', 'bezeichnung', 'seriennummer', 'faellig_am');
              execute 'insert into "{p}pruefmittel".pruefmittel (id, nummer, status, bezeichnung, seriennummer, faellig_am, ' || spalten || ') select md5(''pm'' || g)::uuid, ''PM-7'' || lpad(g::text, 6, ''0''), case when g % 51 = 0 then ''Frei'' else ''Ausgemustert'' end, ''Massenlehre '' || g, ''ML'' || g, current_date + g % 300, ' || spalten || ' from "{p}pruefmittel".pruefmittel, generate_series(1, 20400) g where id = $1' using quelle;
            end $$;
            """);
        await db.AusfuehrenAsync("""vacuum analyze "{p}pruefmittel".pruefmittel""");
        try
        {
            Assert.True((await Get(c, P))["treffer"]!.GetValue<int>() >= 400);
            foreach (var pfad in new[] { P, $"{P}?suche=Massenlehre 4131", $"{P}?suche=ML4131", $"{P}?zustand=Ueberfaellig", $"{P}?zustand=BaldFaellig&sortierung=nummer", $"{P}?bis={Heute:yyyy-MM-dd}", $"{P}/{T(p, "nummer")}" })
            {
                var aufwand = await Abfragemesser.MessenAsync(db, c, x => Get(x, pfad));
                Assert.All(aufwand.Plaene, x => Assert.True(x.Angefasst < 3_000, $"{pfad}: {x.Angefasst} Zeilen angefasst\n{x.Sql}\n{x.Plan}"));
            }
        }
        finally
        {
            await db.AusfuehrenAsync("""delete from "{p}pruefmittel".pruefmittel where nummer like 'PM-7______'; analyze "{p}pruefmittel".pruefmittel;""");
        }
    }

    [DatenbankFact]
    public async Task Werker_sieht_keine_Kosten_und_andere_Mandanten_sehen_nichts()
    {
        using var c = Beauftragter();
        using var werker = Werker();
        var p = await Frei(c);
        var pfad = $"{P}/{T(p, "nummer")}";
        Assert.Contains("anschaffungswertEuro", (await Get(c, pfad)).ToJsonString(), StringComparison.Ordinal);
        var ohne = (await Get(werker, pfad)).ToJsonString() + (await Get(werker, $"{pfad}/aenderungen")).ToJsonString() + (await Get(werker, $"{K}/{T(Liste(p, "vorgaenge")[0], "nummer")}")).ToJsonString();
        Assert.DoesNotContain("Euro", ohne, StringComparison.OrdinalIgnoreCase);

        await db.MandantAnlegenAsync("130");
        using var fremd = db.Client("130");
        Assert.Empty(Liste(await Get(fremd, P), "zeilen"));
        await Get(fremd, pfad, HttpStatusCode.NotFound);
        await Post(fremd, $"{pfad}/sperren", new { grund = "Verloren" }, HttpStatusCode.NotFound);
        await Get(fremd, $"{K}/{T(Liste(p, "vorgaenge")[0], "nummer")}", HttpStatusCode.NotFound);
        Assert.Equal("PM-00001", T(await Post(fremd, P, Neu(), HttpStatusCode.Created), "nummer"));
    }

    [DatenbankFact]
    public async Task Auskunft_nennt_den_Grund_und_die_Sperre_zaehlt_je_Bezug_einmal()
    {
        using var c = Beauftragter();
        var nummer = T(await Frei(c), "nummer")!;
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        var auskunft = scope.ServiceProvider.GetRequiredService<IPruefmittelAuskunft>();
        var info = (await auskunft.LesenAsync(nummer))!;
        Assert.Equal((true, true, 0.03m), (info.Einsetzbar, info.FuerAbnahme, info.Fehlergrenze!.Bei(150m)));
        var spaeter = (await auskunft.LesenAsync(nummer, Heute.AddMonths(14)))!;
        Assert.Equal((false, Kalibrierfrist.Ueberfaellig), (spaeter.Einsetzbar, spaeter.Frist));
        Assert.Contains("überfällig", spaeter.Grund, StringComparison.Ordinal);
        Assert.Null(await auskunft.LesenAsync("PM-99999"));
        Assert.False((await auskunft.LesenAsync("PM-00006"))!.FuerAbnahme);

        var sperre = scope.ServiceProvider.GetRequiredService<IPruefmittelsperre>();
        var auftrag = new Sperrauftrag(nummer, Sperrgrund.Unplausibel, "weicht vom Vergleich ab", new Objektbezug("qualitaet", "Pruefauftrag", "1"));
        Assert.True(await sperre.SperrenAsync(auftrag));
        Assert.True(await sperre.SperrenAsync(auftrag));
        Assert.Single(Liste(await Get(c, $"{P}/{nummer}"), "meldungen"));
        Assert.False(await sperre.SperrenAsync(auftrag with { Nummer = "PM-99999" }));
    }

    [DatenbankFact]
    public async Task Gleichzeitig_gesperrt_und_kalibriert_geht_keine_Meldung_verloren()
    {
        using var c = Beauftragter();
        var p = await Frei(c, Heute.AddMonths(-1));
        var pfad = $"{P}/{T(p, "nummer")}";
        var antworten = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => c.PostAsJsonAsync(U($"{pfad}/sperren"), new { grund = "Sonstiges", text = $"Meldung {i}" })));
        Assert.All(antworten, a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));
        Assert.Equal(6, Liste(await Get(c, pfad), "meldungen").Count);
    }

    [DatenbankFact]
    public async Task Etikett_traegt_Nummer_und_Monat()
    {
        using var werker = Werker();
        using var pdf = PdfDocument.Open(await werker.GetByteArrayAsync(U($"{P}/etiketten.pdf?nummern=PM-00003&nummern=PM-00004&nummern=PM-00006")));
        string Text(int seite) => string.Join(' ', pdf.GetPage(seite).GetWords().Select(w => w.Text));
        Assert.Equal(3, pdf.NumberOfPages);
        Assert.Contains("PM-00003", Text(1), StringComparison.Ordinal);
        Assert.Matches("(0[1-9]|1[0-2])/[0-9]{2}", Text(1));
        Assert.Contains("GESPERRT", Text(2), StringComparison.Ordinal);
        Assert.Contains("nicht für Abnahme", Text(3), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Typen_und_Fristen_einstellen()
    {
        await db.MandantAnlegenAsync("131");
        using var c = db.Client("131");
        var typ = Liste(new JsonObject { ["t"] = (await Get(c, $"{Api}/typen")).DeepClone() }, "t").Single(t => T(t, "schluessel") == "WAAGE");
        Assert.Equal((0, true), (V(typ), typ["abWerk"]!.GetValue<bool>()));
        typ["intervallMonate"] = 6;
        var neu = await Put(c, $"{Api}/typen/WAAGE", typ);
        Assert.Equal(6, neu.AsArray().Single(t => T(t, "schluessel") == "WAAGE")!["intervallMonate"]!.GetValue<int>());
        await Put(c, $"{Api}/typen/WAAGE", typ, HttpStatusCode.Conflict);
        await Put(c, $"{Api}/einstellung", new { version = 0, vorlaufTage = 30, uebersteuernTage = 15 }, HttpStatusCode.BadRequest);
        Assert.Equal(60, (await Put(c, $"{Api}/einstellung", new { version = 0, vorlaufTage = 60, uebersteuernTage = 0 }))["vorlaufTage"]!.GetValue<int>());
        var p = await Frei(c, Heute.AddMonths(-14));
        Assert.Null(p["uebersteuerbarBis"]);
    }

    // ---- Umzug aus den Betriebsmitteln ----

    /// <summary>In den Betriebsmitteln gab es von Hand vergebene Nummern wie PM-00009. Der Kreis zählt an ihnen vorbei, statt beim Anlegen zu scheitern.</summary>
    [DatenbankFact]
    public async Task Uebernommene_Nummern_im_Muster_des_Kreises_werden_uebersprungen()
    {
        using var c = Beauftragter();
        var erste = T(await Post(c, P, Neu(), HttpStatusCode.Created), "nummer")!;
        var n = int.Parse(erste[3..], System.Globalization.CultureInfo.InvariantCulture);
        await db.AusfuehrenAsync($"update \"{db.Praefix}pruefmittel\".pruefmittel set nummer = 'PM-{n + 1:00000}' where nummer = '{erste}' and mandant_nummer = '900'");
        Assert.Equal($"PM-{n + 2:00000}", T(await Post(c, P, Neu(), HttpStatusCode.Created), "nummer"));
    }

    /// <summary>Gefüllter Bestand im Stand davor: zwei Mandanten, alle Status, eine von Hand vergebene Nummer, ein Kunde. Dann drei Starts, einer nach einem Abbruch mittendrin.</summary>
    [DatenbankFact]
    public async Task Umzug_aus_gefuelltem_Bestand_behaelt_Nummern_und_laesst_sich_wiederholen()
    {
        var q = db.Praefix + "umz_";
        Dictionary<string, string?> eigenes() => new() { ["Datenbank:SchemaPraefix"] = q };
        await using (var host = db.NeuerHost(eigenes()))
        {
            using var admin = host.Als(Systemrollen.Administrator, "900");
            await Get(admin, "/api/ressourcen/betriebsmittel");
        }
        static string Zeile(string mandant, string nummer, string status, string? faellig, string kunde = "null", string eigentum = "Eigen", string platz = "null") =>
            $"(gen_random_uuid(), '{mandant}', '{nummer}', 'Altbestand {nummer}', 'Pruefmittel', '{status}', '{eigentum}', {kunde}, {platz}, 'Messraum', {(faellig is null ? "null" : $"'{faellig}'")}, 77.5, now(), now(), 3)";
        await db.AusfuehrenAsync($"""
            drop schema "{q}pruefmittel" cascade;
            alter table "{q}ressourcen".betriebsmittel drop column uebergeben_am;
            delete from "{q}ressourcen".__ef_migrations_history where "MigrationId" like '%_Betriebsmitteluebergabe';
            insert into "{q}kern".mandant (nummer, name, ist_demo) select '140', 'Zweiter Testmandant', false where not exists (select 1 from "{q}kern".mandant where nummer = '140');
            insert into "{q}ressourcen".betriebsmittel (id, mandant_nummer, nummer, bezeichnung, art, status, eigentum, kunde, arbeitsplatz_nummer, standort, faellig_am, anschaffungswert_euro, erstellt_am, geaendert_am, version) values
            {Zeile("900", "BM-00100", "Verfuegbar", "2031-03-10", platz: "'2101'")},
            {Zeile("900", "BM-00101", "Verfuegbar", null)},
            {Zeile("900", "BM-00102", "Gesperrt", "2031-03-10")},
            {Zeile("900", "BM-00103", "Wartung", "2031-03-10")},
            {Zeile("900", "BM-00104", "Extern", "2031-03-10")},
            {Zeile("900", "BM-00105", "Ausgemustert", "2020-01-01")},
            {Zeile("900", "Lehre_7", "Verfuegbar", "2020-01-01", "'Demokunde 10001'", "Kunde")},
            {Zeile("140", "BM-00100", "Verfuegbar", "2031-05-05")};
            """);
        var werkzeuge = await db.ZaehleAsync($"select count(*) from \"{q}ressourcen\".betriebsmittel where art <> 'Pruefmittel'");

        Task<long> Umgezogen() => db.ZaehleAsync($"select count(*) from \"{q}pruefmittel\".pruefmittel where umgezogen");
        for (var start = 1; start <= 3; start++)
        {
            if (start == 3)
            {
                // Abbruch zwischen Anlegen und Bestätigen.
                await db.AusfuehrenAsync($"update \"{q}ressourcen\".betriebsmittel set uebergeben_am = null where nummer = 'BM-00100'");
            }
            await using var host = db.NeuerHost(eigenes());
            using var admin = host.Als(Systemrollen.Administrator, "900");
            var stand = Liste(await Get(admin, $"{P}?groesse=100&nummern=BM-00100&nummern=BM-00101&nummern=BM-00102&nummern=BM-00103&nummern=BM-00104&nummern=BM-00105&nummern=Lehre_7&sortierung=nummer"), "zeilen")
                .Select(z => (T(z, "nummer"), T(z, "status"), T(z, "faelligAm"))).ToList();
            Assert.Equal(
            [
                ("BM-00100", "Frei", "2031-03-10"), ("BM-00101", "Ungeprueft", null), ("BM-00102", "Gesperrt", "2031-03-10"), ("BM-00103", "Gesperrt", "2031-03-10"), ("BM-00104", "AusserHaus", "2031-03-10"),
                ("BM-00105", "Ausgemustert", "2020-01-01"), ("Lehre_7", "Frei", "2020-01-01"),
            ], stand.OrderBy(z => z.Item1, StringComparer.Ordinal));
            Assert.Equal(8, await Umgezogen());
            Assert.Equal(0, await db.ZaehleAsync($"select count(*) from \"{q}ressourcen\".betriebsmittel where art = 'Pruefmittel' and uebergeben_am is null"));

            // In den Betriebsmitteln sind sie fort, die übrigen stehen noch da, und ihre Nummern bleiben vergeben.
            var mittel = (await Get(admin, "/api/ressourcen/betriebsmittel")).AsArray();
            Assert.Equal(werkzeuge, mittel.Count);
            Assert.DoesNotContain(mittel, b => T(b, "nummer") == "BM-00100");
            var doppelt = await Post(admin, "/api/ressourcen/betriebsmittel", new { nummer = "BM-00100", bezeichnung = "x", art = "Werkzeug", status = "Verfuegbar", eigentum = "Eigen" }, HttpStatusCode.BadRequest);
            Assert.NotNull(doppelt["errors"]!["nummer"]);
            if (start < 3)
            {
                continue;
            }
            var lehre = await Get(admin, $"{P}/Lehre_7");
            Assert.Equal(("Kunde", "Demokunde 10001", "Messraum", 77.5m), (T(lehre, "eigentum"), T(lehre, "kunde"), T(lehre, "standort"), lehre["anschaffungswertEuro"]!.GetValue<decimal>()));
            Assert.Equal(["Typ", "Seriennummer", "Intervall", "Messpunkte"], Liste(lehre, "fehlt").Select(f => f.ToString()));
            Assert.Single((await Get(admin, $"{P}/Lehre_7/aenderungen")).AsArray(), z => z!.ToJsonString().Contains("bernommen. Typ", StringComparison.Ordinal));
            Assert.Contains("PM02 BM-00100", (await Get(admin, "/api/system/nummern?nummer=BM-00100")).ToJsonString(), StringComparison.Ordinal);
            // Zum Vervollständigen reicht PM02; Teilangaben sind erlaubt.
            lehre["seriennummer"] = "L-7";
            Assert.Equal(["Typ", "Intervall", "Messpunkte"], Liste(await Put(admin, $"{P}/Lehre_7", lehre), "fehlt").Select(f => f.ToString()));
            using var zweiter = host.Als(Systemrollen.Administrator, "140");
            Assert.Equal(["BM-00100"], Liste(await Get(zweiter, P), "zeilen").Select(z => T(z, "nummer")));
        }
    }
}

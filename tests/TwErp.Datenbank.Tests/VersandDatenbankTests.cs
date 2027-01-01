using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Vorgang.Contracts;
using UglyToad.PdfPig;

namespace TwErp.Datenbank.Tests;

/// <summary>Prüfmittel Stufe 3 gegen PostgreSQL: Ausgabe und Rückgabe, Sendung ans Labor, Rücklauf, Kosten, Wettläufe und Mandanten.</summary>
public sealed class VersandDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Api = "/api/pruefmittel";
    private const string P = Api + "/pruefmittel";
    private const string A = Api + "/ausgaben";
    private const string S = Api + "/sendungen";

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

    private static string? T(JsonNode? n, params string[] pfad) => pfad.Aggregate(n, (k, feld) => k?[feld])?.ToString();

    private static decimal? D(JsonNode? n, params string[] pfad) => pfad.Aggregate(n, (k, feld) => k?[feld])?.GetValue<decimal>();

    private static int V(JsonNode n) => n["version"]!.GetValue<int>();

    private static List<JsonNode> Liste(JsonNode n, string feld) => [.. n[feld]!.AsArray().Select(x => x!)];

    private static List<string> Liste(params string[] nummern) => [.. nummern];

    private static string Fehler(JsonNode n, string feld) => n["errors"]?[feld]?[0]?.ToString() ?? n.ToJsonString();

    private HttpClient Beauftragter() => db.Factory.Als(Systemrollen.Pruefmittelbeauftragter);

    private HttpClient Av() => db.Factory.Als(Systemrollen.Arbeitsvorbereitung);

    private HttpClient Werker() => db.Factory.Als(Systemrollen.Werker);

    private static object Zeugnis(int version, DateOnly? datum = null, string vorgefunden = "Bestanden", string? hinterlassen = null, string? sendung = null, decimal? kosten = null, string art = "Regel", bool abschliessen = true) =>
        new { version, art, weg = "Extern", datum = datum ?? Heute, pruefer = "Testlabor", zeugnisnummer = "Z-1", vorgefunden, hinterlassen, groessteAbweichung = vorgefunden == "Bestanden" ? 0.01m : 0.09m, rueckwirkung = vorgefunden == "Bestanden" ? null : "keine Teile betroffen", kostenEuro = kosten, abschliessen, sendung };

    /// <summary>Extern kalibriert; ohne <paramref name="kalibriert"/> heute.</summary>
    private static async Task<JsonNode> Frei(HttpClient c, DateOnly? kalibriert = null, string labor = "Testlabor", string klasse = "Ueberwacht")
    {
        var p = await Post(c, P, new { bezeichnung = "Messuhr Test", typ = "MESSUHR", klasse, seriennummer = Guid.NewGuid().ToString("N"), messbereichVon = 0m, messbereichBis = 10m, einheit = "mm", fehlergrenzeFest = 0.015m, weg = "Extern", labor, intervallMonate = 12, anschaffungswertEuro = 60m }, HttpStatusCode.Created);
        return (await Post(c, $"{P}/{T(p, "nummer")}/kalibrierungen", Zeugnis(V(p), kalibriert ?? Heute, art: "Erstpruefung"), HttpStatusCode.Created))["pruefmittel"]!;
    }

    private static string Nr(JsonNode p) => T(p, "nummer")!;

    private static async Task<JsonNode> Versendet(HttpClient c, params string[] nummern)
    {
        var s = await Post(c, S, new { nummern }, HttpStatusCode.Created);
        return await Post(c, $"{S}/{Nr(s)}/versenden", new { version = V(s) });
    }

    // ---- Ausgabe und Rückgabe ----

    [DatenbankFact]
    public async Task Wer_hat_was_seit_wann_und_wo()
    {
        using var pb = Beauftragter();
        using var werker = Werker();
        var nr = Nr(await Frei(pb));
        Assert.Contains("2101", T(await Get(werker, $"{A}/ziele"), "arbeitsplaetze")!, StringComparison.Ordinal);

        var aus = await Post(werker, A, new { pruefmittel = nr, an = "Person A", arbeitsplatz = "2101" }, HttpStatusCode.Created);
        Assert.Equal((nr, "Person A", "2101", null), (T(aus, "pruefmittel"), T(aus, "an"), T(aus, "arbeitsplatz"), T(aus, "zurueckAm")));
        Assert.InRange(aus["seit"]!.GetValue<DateTimeOffset>(), DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddHours(1));
        var p = await Get(werker, $"{P}/{nr}");
        Assert.Equal(("Frei", "Person A"), (T(p, "status"), T(p, "ausgegeben", "an")));
        Assert.Equal(nr, T(Liste(await Get(werker, $"{A}?suche=person {nr}"), "zeilen").Single(), "pruefmittel"));

        // Schon ausgegeben: Klartext, wer es hat.
        var nein = await Post(werker, A, new { pruefmittel = nr }, HttpStatusCode.Conflict);
        Assert.Equal($"{nr} hat Person A an Platz 2101.", T(nein, "detail"));

        var ein = await Post(werker, $"{A}/{nr}/rueckgabe", new { ausgabe = T(aus, "id") });
        Assert.Equal(("InOrdnung", null), (T(ein, "rueckgabe"), T(ein, "hindernis")));
        Assert.Contains("nicht ausgegeben", T(await Post(werker, $"{A}/{nr}/rueckgabe", new { }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        Assert.Empty(Liste(await Get(werker, $"{A}?nummern={nr}"), "zeilen"));
        Assert.Single(Liste(await Get(werker, $"{A}?verlauf=true&nummern={nr}"), "zeilen"));
        Assert.Null((await Get(werker, $"{P}/{nr}"))["ausgegeben"]);
        // Ausgeben ändert das Prüfmittel nicht: Wer nebenher den Stamm pflegt, bekommt keinen Konflikt.
        Assert.Equal(V(p), V(await Get(werker, $"{P}/{nr}")));
    }

    [DatenbankFact]
    public async Task Falsche_Eingaben_bekommen_Klartext()
    {
        using var werker = Werker();
        Assert.Contains("scannen", Fehler(await Post(werker, A, new { }, HttpStatusCode.BadRequest), "pruefmittel"), StringComparison.Ordinal);
        await Post(werker, A, new { pruefmittel = "PM-99999" }, HttpStatusCode.NotFound);
        Assert.Contains("9999", Fehler(await Post(werker, A, new { pruefmittel = "PM-00002", arbeitsplatz = "9999" }, HttpStatusCode.BadRequest), "arbeitsplatz"), StringComparison.Ordinal);
    }

    /// <summary>Benutzernamen dürfen länger sein als das Feld „An“: Wer sich selbst etwas ausgibt, bekommt es trotzdem.</summary>
    [DatenbankFact]
    public async Task Ein_langer_eigener_Name_stoert_nicht()
    {
        using var pb = Beauftragter();
        var nr = Nr(await Frei(pb));
        using var lang = db.Factory.AlsZweite(Systemrollen.Werker, new string('n', 95));
        Assert.Equal(new string('n', 80), T(await Get(lang, $"{A}/ziele"), "ich"));
        Assert.Equal(new string('n', 80), T(await Post(lang, A, new { pruefmittel = nr }, HttpStatusCode.Created), "an"));
    }

    [DatenbankFact]
    public async Task Gesperrt_ueberfaellig_ungeprueft_und_ausser_Haus_wird_abgewiesen()
    {
        using var pb = Beauftragter();
        using var werker = Werker();
        async Task Abgewiesen(string nr, string grund) => Assert.Contains(grund, T(await Post(werker, A, new { pruefmittel = nr }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        await Abgewiesen(Nr(await Frei(pb, Heute.AddMonths(-14))), "überfällig");
        await Abgewiesen("PM-00004", "Heruntergefallen");
        await Abgewiesen("PM-00005", "Erstprüfung");
        await Abgewiesen("PM-00007", "Normal");
        var weg = Nr(await Frei(pb));
        await Versendet(pb, weg);
        await Abgewiesen(weg, "Außer Haus");
        var fehlt = Nr(await Frei(pb));
        await Post(werker, $"{P}/{fehlt}/sperren", new { grund = "Verloren" });
        await Abgewiesen(fehlt, "erloren");
    }

    /// <summary>Beim Ausgeben war es gut, bei der Rückgabe nicht: Zurück geht es trotzdem, und die Antwort sagt, dass es niemand mehr nehmen darf.</summary>
    [DatenbankFact]
    public async Task Auffaellig_zurueck_sperrt_und_steht_im_Verlauf()
    {
        using var pb = Beauftragter();
        using var werker = Werker();
        var nr = Nr(await Frei(pb));
        var aus = await Post(werker, A, new { pruefmittel = nr }, HttpStatusCode.Created);
        await Post(werker, $"{A}/{nr}/rueckgabe", new { ausgabe = T(aus, "id") });
        var p = await Post(werker, $"{P}/{nr}/sperren", new { grund = "Heruntergefallen", ausgabe = T(aus, "id") });
        Assert.Equal("Gesperrt", T(p, "status"));
        Assert.Equal("Auffaellig", T(Liste(await Get(werker, $"{A}?verlauf=true&nummern={nr}"), "zeilen").Single(), "rueckgabe"));

        var zweites = Nr(await Frei(pb));
        await Post(werker, A, new { pruefmittel = zweites }, HttpStatusCode.Created);
        await Post(werker, $"{P}/{zweites}/sperren", new { grund = "Beschaedigt" });
        Assert.Contains("Beschädigt", T(Liste(await Get(werker, $"{A}?nummern={zweites}"), "zeilen").Single(), "hindernis"), StringComparison.Ordinal);
        Assert.Contains("Beschädigt", T(await Post(werker, $"{A}/{zweites}/rueckgabe", new { }), "hindernis"), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Zwei_Geraete_scannen_dasselbe_Pruefmittel()
    {
        using var pb = Beauftragter();
        using var werker = Werker();
        var nr = Nr(await Frei(pb));
        var aus = await Task.WhenAll(Enumerable.Range(1, 6).Select(i => werker.PostAsJsonAsync(U(A), new { pruefmittel = nr, an = $"Person {i}" })));
        var erste = Assert.Single(aus, a => a.StatusCode == HttpStatusCode.Created);
        var (id, wer) = (T(await Lies(erste, HttpStatusCode.Created), "id"), "");
        foreach (var a in aus.Where(a => a != erste))
        {
            wer = T(await Lies(a, HttpStatusCode.Conflict), "detail")!;
            Assert.StartsWith($"{nr} hat Person ", wer, StringComparison.Ordinal);
        }
        var zurueck = await Task.WhenAll(Enumerable.Range(1, 6).Select(_ => werker.PostAsJsonAsync(U($"{A}/{nr}/rueckgabe"), new { ausgabe = id })));
        Assert.Equal(5, zurueck.Count(a => a.StatusCode == HttpStatusCode.Conflict));
        Assert.Single(zurueck, a => a.StatusCode == HttpStatusCode.OK);
        // Neu ausgegeben: Wer noch die alte Ausgabe auf dem Schirm hat, nimmt sie nicht zurück.
        await Post(werker, A, new { pruefmittel = nr, an = "Person B" }, HttpStatusCode.Created);
        Assert.Contains("Person B", T(await Post(werker, $"{A}/{nr}/rueckgabe", new { ausgabe = id }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        Assert.Equal(2, Liste(await Get(werker, $"{A}?verlauf=true&nummern={nr}"), "zeilen").Count);
    }

    // ---- Sendung ----

    [DatenbankFact]
    public async Task Vom_Entwurf_bis_zur_bewerteten_Kalibrierung()
    {
        using var av = Av();
        using var pb = Beauftragter();
        using var werker = Werker();
        var eins = Nr(await Frei(pb, labor: "Labor Weg"));
        var zwei = Nr(await Frei(pb, labor: "Labor Weg"));
        var drei = Nr(await Frei(pb, labor: "Labor Weg"));
        await Post(werker, A, new { pruefmittel = eins, an = "Person A" }, HttpStatusCode.Created);

        var s = await Post(av, S, new { nummern = new[] { eins, zwei } }, HttpStatusCode.Created);
        var pfad = $"{S}/{Nr(s)}";
        Assert.Matches("^PS-[0-9]{4}-[0-9]{5}$", Nr(s));
        Assert.Equal(("Entwurf", "Labor Weg", Heute.AddDays(21).ToString("yyyy-MM-dd", null)), (T(s, "status"), T(s, "labor"), T(s, "ruecktermin")));
        Assert.Equal("Hat gerade Person A.", T(Liste(s, "positionen").Single(x => T(x, "pruefmittel") == eins), "hinweis"));
        // Im Entwurf ist noch alles im Haus.
        Assert.Equal(("Frei", "Vorgesehen"), (T(await Get(av, $"{P}/{eins}"), "status"), T(await Get(av, $"{P}/{eins}"), "sendung", "stand")));
        Assert.Contains(Nr(s), T(await Post(av, S, new { nummern = new[] { eins } }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        object Eingabe(JsonNode x, string[] nummern, DateOnly? tag = null) => new { version = V(x), labor = "Labor Weg", anschrift = " Weg 1 \n\n00000 Ort ", ruecktermin = tag ?? Heute.AddDays(10), bemerkung = "Bitte eilig", positionen = nummern.Select(n => new { pruefmittel = n, weg = "ExternAkkreditiert", justieren = false }) };
        await Put(av, pfad, Eingabe(s, [eins], Heute.AddDays(-1)), HttpStatusCode.BadRequest);
        var alt = s;
        s = await Put(av, pfad, Eingabe(s, [eins, zwei, drei]));
        Assert.Equal(("Weg 1\n00000 Ort", 3), (T(s, "anschrift"), Liste(s, "positionen").Count));
        await Put(av, pfad, Eingabe(alt, [eins]), HttpStatusCode.Conflict);

        await Post(av, $"{pfad}/versenden", new { version = V(s), versandtag = Heute.AddDays(1) }, HttpStatusCode.BadRequest);
        s = await Post(av, $"{pfad}/versenden", new { version = V(s) });
        Assert.Equal(("Unterwegs", Heute.ToString("yyyy-MM-dd", null)), (T(s, "status"), T(s, "versandtag")));
        await Post(av, $"{pfad}/versenden", new { version = V(s) }, HttpStatusCode.Conflict);
        var p = await Get(av, $"{P}/{eins}");
        Assert.Equal(("AusserHaus", false, null, Nr(s)), (T(p, "status"), p["einsetzbar"]!.GetValue<bool>(), T(p, "ausgegeben"), T(p, "sendung", "nummer")));
        Assert.Equal("Versendet", T(Liste(await Get(av, $"{A}?verlauf=true&nummern={eins}"), "zeilen").Single(), "rueckgabe"));
        // „Wieder da“ führt am Rücklauf nicht vorbei.
        Assert.Contains("Rücklauf", T(await Post(pb, $"{P}/{eins}/freigeben", new { version = V(p), grund = "ist da" }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        // Rücklauf: gesperrt, bis das Zeugnis bewertet ist. Der zweite Scan stört nicht.
        var r = await Post(av, $"{S}/ruecklauf", new { pruefmittel = eins });
        Assert.Equal((Nr(s), false, "Gesperrt"), (T(r, "sendung"), r["schonZurueck"]!.GetValue<bool>(), T(r, "pruefmittel", "status")));
        Assert.Contains("noch nicht bewertet", T(r, "pruefmittel", "hindernis"), StringComparison.Ordinal);
        Assert.Equal("Regel", T(r, "pruefmittel", "artVorschlag"));
        Assert.True((await Post(av, $"{S}/ruecklauf", new { pruefmittel = eins }))["schonZurueck"]!.GetValue<bool>());
        Assert.Contains("keiner Sendung", T(await Post(av, $"{S}/ruecklauf", new { pruefmittel = "PM-00002" }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Post(werker, A, new { pruefmittel = eins }, HttpStatusCode.Conflict);
        // Es wartet auf die Bewertung, nicht auf die nächste Reise: Der Vorschlag nennt es nicht.
        Assert.DoesNotContain(eins, (await Get(av, $"{S}/vorschlag")).ToJsonString(), StringComparison.Ordinal);

        // Zeugnis eintragen: nur zur richtigen Sendung und nicht von vor dem Versand; die Kosten landen an der Sendung.
        p = r["pruefmittel"]!;
        Assert.Contains("erst am", Fehler(await Post(av, $"{P}/{eins}/kalibrierungen", Zeugnis(V(p), Heute.AddDays(-1), sendung: Nr(s), abschliessen: false), HttpStatusCode.BadRequest), "datum"), StringComparison.Ordinal);
        await Post(av, $"{P}/{eins}/kalibrierungen", Zeugnis(V(p), sendung: "PS-2000-00001", abschliessen: false), HttpStatusCode.BadRequest);
        var kv = await Post(av, $"{P}/{eins}/kalibrierungen", Zeugnis(V(p), sendung: Nr(s), kosten: 48.50m, abschliessen: false), HttpStatusCode.Created);
        Assert.Equal("Gesperrt", T(kv, "pruefmittel", "status"));
        var zeile = Liste(await Get(av, pfad), "positionen").Single(x => T(x, "pruefmittel") == eins);
        Assert.Equal((T(kv, "vorgang"), "Erfasst", 48.50m), (T(zeile, "kalibrierung"), T(zeile, "kalibrierstatus"), D(zeile, "kostenEuro")));
        await Put(pb, $"{Api}/kalibrierungen/{T(kv, "vorgang")}", Zeugnis(1));
        p = await Get(av, $"{P}/{eins}");
        Assert.Equal(("Frei", true, null, 48.50m), (T(p, "status"), p["einsetzbar"]!.GetValue<bool>(), T(p, "sendung"), D(p, "kostenEuro")));

        // Teilrücklauf: Zwei fehlen noch, die Sendung bleibt offen.
        var offen = Liste(await Get(av, $"{S}?nummern={Nr(s)}"), "zeilen").Single();
        Assert.Equal(("Unterwegs", 3, 2, 0), (T(offen, "status"), offen["anzahl"]!.GetValue<int>(), offen["offen"]!.GetValue<int>(), offen["ohneKalibrierung"]!.GetValue<int>()));
    }

    [DatenbankFact]
    public async Task Nicht_bestanden_aus_dem_Labor_bleibt_gesperrt()
    {
        using var pb = Beauftragter();
        var nr = Nr(await Frei(pb));
        var s = await Versendet(pb, nr);
        var p = (await Post(pb, $"{S}/ruecklauf", new { pruefmittel = nr }))["pruefmittel"]!;
        var kv = await Post(pb, $"{P}/{nr}/kalibrierungen", Zeugnis(V(p), vorgefunden: "NichtBestanden", hinterlassen: "NichtBestanden", sendung: Nr(s)), HttpStatusCode.Created);
        Assert.Equal(("Gesperrt", $"Kalibrierung {T(kv, "vorgang")} nicht bestanden", "Ausserplanmaessig"), (T(kv, "pruefmittel", "status"), T(kv, "pruefmittel", "sperrtext"), T(kv, "pruefmittel", "artVorschlag")));
        Assert.Empty(Liste(await Get(pb, $"{S}?nummern={Nr(s)}"), "zeilen"));
        Assert.Equal("Erledigt", T(Liste(await Get(pb, $"{S}?alle=true&nummern={Nr(s)}"), "zeilen").Single(), "status"));
        // Es darf noch einmal hin.
        await Versendet(pb, nr);
    }

    [DatenbankFact]
    public async Task Unterwegs_verloren_und_doch_wieder_aufgetaucht()
    {
        using var pb = Beauftragter();
        var nr = Nr(await Frei(pb));
        var s = await Versendet(pb, nr);
        await Post(pb, $"{P}/{nr}/sperren", new { grund = "Verloren", text = "Paket weg" });
        s = await Get(pb, $"{S}/{Nr(s)}");
        Assert.Equal(("Erledigt", "NichtZurueck"), (T(s, "status"), T(Liste(s, "positionen").Single(), "stand")));
        var p = (await Post(pb, $"{S}/ruecklauf", new { pruefmittel = nr }))["pruefmittel"]!;
        Assert.Equal(("Gesperrt", "Wieder da, erst kalibrieren"), (T(p, "status"), T(p, "sperrtext")));
        p = (await Post(pb, $"{P}/{nr}/kalibrierungen", Zeugnis(V(p), sendung: Nr(s), art: "Ausserplanmaessig"), HttpStatusCode.Created))["pruefmittel"]!;
        Assert.Equal("Frei", T(p, "status"));
    }

    /// <summary>Verloren gemeldet, das Zeugnis kommt noch per E-Mail. Frei wird es erst, wenn es da ist und danach kalibriert; „Wieder da“ (PM02) gilt dabei wie der Rücklaufscan.</summary>
    [DatenbankFact]
    public async Task Ein_Zeugnis_bringt_Verlorenes_nicht_zurueck()
    {
        using var pb = Beauftragter();
        var nr = Nr(await Frei(pb));
        var s = await Versendet(pb, nr);
        await Post(pb, $"{P}/{nr}/sperren", new { grund = "Verloren" });
        foreach (var sendung in new[] { Nr(s), null })
        {
            var p = (await Post(pb, $"{P}/{nr}/kalibrierungen", Zeugnis(V(await Get(pb, $"{P}/{nr}")), sendung: sendung, art: "Ausserplanmaessig"), HttpStatusCode.Created))["pruefmittel"]!;
            Assert.Equal("Verloren", T(p, "status"));
        }
        await Post(pb, A, new { pruefmittel = nr }, HttpStatusCode.Conflict);
        var da = await Post(pb, $"{P}/{nr}/freigeben", new { version = V(await Get(pb, $"{P}/{nr}")), grund = "lag im Wareneingang" });
        Assert.Equal(("Gesperrt", "Wieder da, erst kalibrieren"), (T(da, "status"), T(da, "sperrtext")));
        Assert.Equal("Zurueck", T(Liste(await Get(pb, $"{S}/{Nr(s)}"), "positionen").Single(), "stand"));
        da = (await Post(pb, $"{P}/{nr}/kalibrierungen", Zeugnis(V(da), art: "Ausserplanmaessig"), HttpStatusCode.Created))["pruefmittel"]!;
        Assert.Equal("Frei", T(da, "status"));
    }

    [DatenbankFact]
    public async Task Beim_Labor_verschrottet()
    {
        using var pb = Beauftragter();
        var nr = Nr(await Frei(pb));
        var s = await Versendet(pb, nr);
        await Post(pb, $"{P}/{nr}/ausmustern", new { version = V(await Get(pb, $"{P}/{nr}")), grund = "nicht reparabel" });
        Assert.Equal("Erledigt", T(await Get(pb, $"{S}/{Nr(s)}"), "status"));
        await Post(pb, $"{S}/ruecklauf", new { pruefmittel = nr }, HttpStatusCode.Conflict);
    }

    /// <summary>Storno nimmt nur zurück, was noch weg ist, und stellt den Stand davor her: Gesperrtes bleibt gesperrt.</summary>
    [DatenbankFact]
    public async Task Storno_ganz_und_einzeln()
    {
        using var av = Av();
        using var pb = Beauftragter();
        var (frei, gestuerzt, da) = (Nr(await Frei(pb)), Nr(await Frei(pb)), Nr(await Frei(pb)));
        await Post(pb, $"{P}/{gestuerzt}/sperren", new { grund = "Heruntergefallen" });
        var s = await Versendet(av, frei, gestuerzt, da);
        var pfad = $"{S}/{Nr(s)}";
        await Post(av, $"{S}/ruecklauf", new { pruefmittel = da });

        await Post(av, $"{pfad}/storno", new { version = V(s), grund = "falsch gepackt" }, HttpStatusCode.Forbidden);
        await Post(pb, $"{pfad}/storno", new { version = V(s) }, HttpStatusCode.BadRequest);
        await Post(pb, $"{pfad}/storno", new { version = V(s), grund = "x", pruefmittel = da }, HttpStatusCode.Conflict);
        s = await Post(pb, $"{pfad}/storno", new { version = V(s), grund = "lag noch da", pruefmittel = gestuerzt });
        Assert.Equal(("Unterwegs", "Gesperrt", "Heruntergefallen"), (T(s, "status"), T(await Get(pb, $"{P}/{gestuerzt}"), "status"), T(await Get(pb, $"{P}/{gestuerzt}"), "sperrtext")));
        s = await Post(pb, $"{pfad}/storno", new { version = V(s), grund = "falsch gepackt" });
        // Eines ist schon zurück: Die Sendung hat es gegeben, sie heißt erledigt und nicht storniert.
        Assert.Equal(("Erledigt", "Frei", "Gesperrt"), (T(s, "status"), T(await Get(pb, $"{P}/{frei}"), "status"), T(await Get(pb, $"{P}/{da}"), "status")));
        await Post(pb, $"{pfad}/storno", new { version = V(s), grund = "x" }, HttpStatusCode.Conflict);
        Assert.Contains("lag noch da", (await Get(pb, $"{pfad}/aenderungen")).ToJsonString(), StringComparison.Ordinal);

        // Ein Entwurf geht ohne Grund weg, und das darf auch die Arbeitsvorbereitung.
        var entwurf = await Post(av, S, new { nummern = new[] { frei } }, HttpStatusCode.Created);
        Assert.Equal("Storniert", T(await Post(av, $"{S}/{Nr(entwurf)}/storno", new { version = V(entwurf) }), "status"));
        await Versendet(av, frei);
    }

    [DatenbankFact]
    public async Task Je_Labor_eine_Sendung_und_nur_was_ins_Paket_darf()
    {
        using var pb = Beauftragter();
        var (nord, sued) = (Nr(await Frei(pb, labor: "Labor N")), Nr(await Frei(pb, labor: "Labor S")));
        var nein = await Post(pb, S, new { nummern = new[] { nord, sued } }, HttpStatusCode.Conflict);
        Assert.Contains("Labor N, Labor S", T(nein, "detail"), StringComparison.Ordinal);
        Assert.Contains("Hilfsmittel", T(await Post(pb, S, new { nummern = Liste("PM-00006") }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Post(pb, S, new { nummern = Liste("PM-99999") }, HttpStatusCode.NotFound);

        // Vorschlag: überfällig ja, frisch kalibriert nein, was schon in einer Sendung liegt nein.
        var faellig = Nr(await Frei(pb, Heute.AddMonths(-14), "Labor V"));
        await Frei(pb, labor: "Labor V");
        var unterwegs = Nr(await Frei(pb, Heute.AddMonths(-14), "Labor V"));
        await Versendet(pb, unterwegs);
        async Task<JsonNode?> Vorschlag() => (await Get(pb, $"{S}/vorschlag")).AsArray().SingleOrDefault(v => T(v, "labor") == "Labor V");
        Assert.Equal([faellig], Liste((await Vorschlag())!, "nummern").Select(n => n.ToString()));
        var s = await Post(pb, S, new { labor = "Labor V" }, HttpStatusCode.Created);
        Assert.Equal(faellig, T(Liste(s, "positionen").Single(), "pruefmittel"));
        Assert.Null(await Vorschlag());
        // Leere Sendung: anlegen ja, versenden nein.
        var leer = await Post(pb, S, new { labor = "Labor X" }, HttpStatusCode.Created);
        Assert.Contains("leer", Fehler(await Post(pb, $"{S}/{Nr(leer)}/versenden", new { version = V(leer) }, HttpStatusCode.BadRequest), "positionen"), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Wettlauf_um_dasselbe_Pruefmittel_im_Paket()
    {
        using var av = Av();
        using var pb = Beauftragter();
        var (eins, zwei) = (Nr(await Frei(pb)), Nr(await Frei(pb)));
        var angelegt = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => av.PostAsJsonAsync(U(S), new { nummern = new[] { eins, zwei } })));
        var s = await Lies(Assert.Single(angelegt, a => a.StatusCode == HttpStatusCode.Created), HttpStatusCode.Created);
        Assert.All(angelegt.Where(a => a.StatusCode != HttpStatusCode.Created), a => Assert.Equal(HttpStatusCode.Conflict, a.StatusCode));

        // Versenden, während jemand dasselbe ausgeben will: Entweder war es vorher weg, oder es ist noch ausgegeben worden und die Ausgabe endet mit dem Versand.
        var ausgabe = av.PostAsJsonAsync(U(A), new { pruefmittel = eins });
        var versand = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => av.PostAsJsonAsync(U($"{S}/{Nr(s)}/versenden"), new { version = V(s) })));
        Assert.True((await ausgabe).StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict);
        Assert.Single(versand, a => a.StatusCode == HttpStatusCode.OK);
        Assert.Equal(("AusserHaus", null), (T(await Get(av, $"{P}/{eins}"), "status"), T(await Get(av, $"{P}/{eins}"), "ausgegeben")));

        // Zwei Scanner am Wareneingang, zugleich ein Storno: Jede Position endet in genau einem Stand.
        var scans = Enumerable.Range(0, 4).Select(_ => av.PostAsJsonAsync(U($"{S}/ruecklauf"), new { pruefmittel = eins })).ToList();
        var storno = pb.PostAsJsonAsync(U($"{S}/{Nr(s)}/storno"), new { version = V(await Get(av, $"{S}/{Nr(s)}")), grund = "Test", pruefmittel = zwei });
        Assert.All(await Task.WhenAll(scans), a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));
        Assert.Equal(HttpStatusCode.OK, (await storno).StatusCode);
        s = await Get(av, $"{S}/{Nr(s)}");
        Assert.Equal(["Zurueck", "Storniert"], Liste(s, "positionen").OrderBy(x => T(x, "pruefmittel") == zwei).Select(x => T(x, "stand")));
        Assert.Equal(("Gesperrt", "Frei"), (T(await Get(av, $"{P}/{eins}"), "status"), T(await Get(av, $"{P}/{zwei}"), "status")));
    }

    private sealed class Uhr : TimeProvider
    {
        private DateTimeOffset _jetzt;

        public void Stelle(int jahr, int monat, int tag) => _jetzt = new DateTimeOffset(new DateTime(jahr, monat, tag, 9, 0, 0, DateTimeKind.Local)).ToUniversalTime();

        public override DateTimeOffset GetUtcNow() => _jetzt;
    }

    /// <summary>Versand am 02.03.2028, Rücktermin 23.03. (21 Tage). Ab dem 24.03. eine Aufgabe, bis ein neuer Rücktermin steht oder alles zurück ist.</summary>
    [DatenbankFact]
    public async Task Ueberfaelliger_Ruecklauf_wird_zur_Aufgabe()
    {
        var uhr = new Uhr();
        uhr.Stelle(2028, 3, 2);
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(uhr)));
        using var pb = host.Als(Systemrollen.Pruefmittelbeauftragter);
        var tag = new DateOnly(2028, 3, 2);
        var (eins, zwei) = (Nr(await Frei(pb, tag)), Nr(await Frei(pb, tag)));
        var s = await Versendet(pb, eins, zwei);
        var pfad = $"{S}/{Nr(s)}";
        async Task<List<string>> Aufgaben(string automatik, string schluessel)
        {
            await using var scope = Systemkontext.Beginnen(host.Services, "900", "Test");
            return [.. (await scope.ServiceProvider.GetServices<IAufgabenquelle>().Single(q => q.Automatik == automatik).SollAsync([schluessel])).Select(a => a.Text!)];
        }
        Assert.Equal("2028-03-23", T(s, "ruecktermin"));
        uhr.Stelle(2028, 3, 23);
        Assert.Empty(await Aufgaben("pruefmittel.sendung.erinnern", Nr(s)));
        Assert.False((await Get(pb, pfad))["ueberfaellig"]!.GetValue<bool>());
        Assert.False(Liste(await Get(pb, $"{S}?suche={Nr(s)}"), "zeilen")[0]["ueberfaellig"]!.GetValue<bool>());
        uhr.Stelle(2028, 3, 24);
        await Post(pb, $"{S}/ruecklauf", new { pruefmittel = eins });
        var text = Assert.Single(await Aufgaben("pruefmittel.sendung.erinnern", Nr(s)));
        Assert.Contains($"Seit 23.03.2028 bei Testlabor überfällig: {zwei}.", text, StringComparison.Ordinal);
        Assert.True((await Get(pb, pfad))["ueberfaellig"]!.GetValue<bool>());
        Assert.True(Liste(await Get(pb, $"{S}?suche={Nr(s)}"), "zeilen")[0]["ueberfaellig"]!.GetValue<bool>());
        // Nach dem Versand ändert sich nur noch der Rücktermin; das Labor bleibt, wie es auf dem Begleitschein steht.
        s = await Put(pb, pfad, new { version = V(s), labor = "Anderes", ruecktermin = "2028-04-05" });
        Assert.Equal(("Testlabor", "2028-04-05"), (T(s, "labor"), T(s, "ruecktermin")));
        Assert.Empty(await Aufgaben("pruefmittel.sendung.erinnern", Nr(s)));

        // Zurück und ohne Zeugnis: Die Aufgabe heißt „Zeugnis eintragen“, bis es eingetragen ist.
        Assert.Contains("Zeugnis eintragen", Assert.Single(await Aufgaben("pruefmittel.meldung.melden", eins)), StringComparison.Ordinal);
        await Post(pb, $"{P}/{eins}/kalibrierungen", Zeugnis(V(await Get(pb, $"{P}/{eins}")), new(2028, 3, 20), sendung: Nr(s), abschliessen: false), HttpStatusCode.Created);
        Assert.Empty(await Aufgaben("pruefmittel.meldung.melden", eins));
        Assert.Single(await Aufgaben("pruefmittel.bewertung.melden", eins));
    }

    // ---- Kosten, Rechte, Mandanten ----

    /// <summary>Rechnung 100 € für drei Prüfmittel: 33,34 + 33,33 + 33,33. Dazu 12 € für eine Kalibrierung ohne Sendung.</summary>
    [DatenbankFact]
    public async Task Kosten_je_Sendung_und_Pruefmittel_nur_mit_Recht()
    {
        await db.MandantAnlegenAsync("141");
        using var pb = db.Client("141");
        var nummern = new[] { Nr(await Frei(pb)), Nr(await Frei(pb)), Nr(await Frei(pb)) };
        var s = await Versendet(pb, nummern);
        var pfad = $"{S}/{Nr(s)}";
        await Put(pb, $"{pfad}/kosten", new { version = V(s), kostenEuro = 1.005m }, HttpStatusCode.BadRequest);
        await Put(pb, $"{pfad}/kosten", new { version = V(s), kostenEuro = -1m }, HttpStatusCode.BadRequest);
        s = await Put(pb, $"{pfad}/kosten", new { version = V(s), kostenEuro = 100m });
        Assert.Equal(100m, D(s, "kostenEuro"));
        Assert.Equal([33.34m, 33.33m, 33.33m], Liste(s, "positionen").Select(p => D(p, "kostenEuro")!.Value));
        await Post(pb, $"{P}/{nummern[1]}/sperren", new { grund = "Unplausibel" });
        await Post(pb, $"{P}/{nummern[1]}/kalibrierungen", Zeugnis(V(await Get(pb, $"{P}/{nummern[1]}")), kosten: 12m, art: "Ausserplanmaessig"), HttpStatusCode.Created);

        var liste = await Get(pb, $"{Api}/kosten");
        Assert.Equal((3, 112m, 112m), (liste["treffer"]!.GetValue<int>(), D(liste, "kostenEuro"), D(liste, "kosten12MonateEuro")));
        Assert.Equal([33.34m, 45.33m, 33.33m], Liste(liste, "zeilen").Select(z => D(z, "kostenEuro")!.Value));
        Assert.Equal((60m, 2), (D(Liste(liste, "zeilen")[1], "anschaffungswertEuro"), Liste(liste, "zeilen")[1]["kalibrierungen"]!.GetValue<int>()));
        // Älter als zwölf Monate zählt nur noch insgesamt.
        await db.AusfuehrenAsync($"update \"{db.Praefix}pruefmittel\".sendung set versandtag = versandtag - 400 where nummer = '{Nr(s)}' and mandant_nummer = '141'");
        liste = await Get(pb, $"{Api}/kosten");
        Assert.Equal((112m, 12m), (D(liste, "kostenEuro"), D(liste, "kosten12MonateEuro")));
        Assert.Equal([0m, 12m, 0m], Liste(liste, "zeilen").Select(z => D(z, "kosten12MonateEuro")!.Value));

        // Ohne Feldrecht fehlen die Beträge überall, auch im Protokoll.
        var fertig = Nr(Liste(await Get(Beauftragter(), $"{S}?alle=true&suche=PM-00007"), "zeilen")[0]);
        using var meister = db.Factory.Als(Systemrollen.Meister);
        foreach (var lesen in new[] { $"{S}/{fertig}", $"{S}?alle=true", $"{P}/PM-00007", $"{S}/{fertig}/aenderungen" })
        {
            var text = (await Get(meister, lesen)).ToJsonString();
            Assert.DoesNotContain("kostenEuro", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("164", text, StringComparison.Ordinal);
        }
        await Get(meister, $"{Api}/kosten", HttpStatusCode.Forbidden);
        Assert.Equal(164m, D(await Get(Beauftragter(), $"{P}/PM-00007"), "kostenEuro"));
    }

    /// <summary>Rechnung 90 € für drei, eines war doch nicht im Paket: Die 90 € bleiben bezahlt und verteilen sich auf die zwei übrigen.</summary>
    [DatenbankFact]
    public async Task Storno_nach_der_Rechnung_verliert_kein_Geld()
    {
        await db.MandantAnlegenAsync("143");
        using var pb = db.Client("143");
        var nummern = new[] { Nr(await Frei(pb)), Nr(await Frei(pb)), Nr(await Frei(pb)) };
        var s = await Versendet(pb, nummern);
        var pfad = $"{S}/{Nr(s)}";
        s = await Put(pb, $"{pfad}/kosten", new { version = V(s), kostenEuro = 90m });
        s = await Post(pb, $"{pfad}/storno", new { version = V(s), grund = "lag noch da", pruefmittel = nummern[1] });
        Assert.Equal(90m, D(s, "kostenEuro"));
        Assert.Equal([45m, null, 45m], Liste(s, "positionen").Select(p => D(p, "kostenEuro")));
        Assert.Equal(90m, D(await Get(pb, $"{Api}/kosten"), "kostenEuro"));
        // Die ganze Sendung storniert: Dann gibt es auch keine Rechnung, und Sendung und Übersicht sagen dasselbe.
        s = await Post(pb, $"{pfad}/storno", new { version = V(s), grund = "nie abgeschickt" });
        Assert.Equal(("Storniert", null), (T(s, "status"), D(s, "kostenEuro")));
        Assert.Equal(0m, D(await Get(pb, $"{Api}/kosten"), "kostenEuro"));
    }

    /// <summary>Morgens im Haus durchgefallen, mittags ans Labor: Diese Kalibrierung ist nicht die aus dem Labor, auch wenn sie das Datum des Versands trägt.</summary>
    [DatenbankFact]
    public async Task Am_Versandtag_vorher_durchgefallen_ist_nicht_das_Ergebnis_des_Labors()
    {
        using var pb = Beauftragter();
        var nummer = Nr(await Frei(pb, Heute.AddDays(-30)));
        async Task Durchgefallen(string? sendung) => await Post(pb, $"{P}/{nummer}/kalibrierungen", Zeugnis(V(await Get(pb, $"{P}/{nummer}")), vorgefunden: "NichtBestanden", hinterlassen: "NichtBestanden", sendung: sendung), HttpStatusCode.Created);
        async Task<bool> Vorgeschlagen() => (await Get(pb, $"{S}/vorschlag")).ToJsonString().Contains(nummer, StringComparison.Ordinal);
        await Durchgefallen(null);
        Assert.True(await Vorgeschlagen());

        var s = Nr(await Versendet(pb, nummer));
        var r = await Post(pb, $"{S}/ruecklauf", new { pruefmittel = nummer });
        Assert.Equal($"Zurück aus {s}, Kalibrierung noch nicht bewertet", T(r, "pruefmittel", "sperrtext"));
        Assert.False(await Vorgeschlagen());

        await Durchgefallen(s);
        Assert.Contains("nicht bestanden", T(await Get(pb, $"{P}/{nummer}"), "sperrtext"), StringComparison.Ordinal);
        Assert.True(await Vorgeschlagen());
    }

    /// <summary>Mehrere Runden: In zufälliger Reihenfolge eingetragen, blockierten sich zwei Sendungen gegenseitig, und statt des Konflikts kam ein Serverfehler.</summary>
    [DatenbankFact]
    public async Task Zugleich_angelegt_oder_ergaenzt_bekommt_eine_Sendung_alles_und_die_anderen_Klartext()
    {
        using var av = Av();
        using var pb = Beauftragter();
        for (var runde = 0; runde < 6; runde++)
        {
            var nummern = new[] { Nr(await Frei(pb)), Nr(await Frei(pb)), Nr(await Frei(pb)) };
            await NurEine(await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => av.PostAsJsonAsync(U(S), new { nummern }))), HttpStatusCode.Created);

            nummern = [Nr(await Frei(pb)), Nr(await Frei(pb)), Nr(await Frei(pb))];
            var leere = new[] { await Post(av, S, new { }, HttpStatusCode.Created), await Post(av, S, new { }, HttpStatusCode.Created), await Post(av, S, new { }, HttpStatusCode.Created) };
            await NurEine(await Task.WhenAll(leere.Select(s => av.PutAsJsonAsync(U($"{S}/{Nr(s)}"), new { version = V(s), labor = "Testlabor", ruecktermin = Heute.AddDays(21), positionen = nummern.Select(n => new { pruefmittel = n, justieren = true }) }))), HttpStatusCode.OK);
        }

        static async Task NurEine(HttpResponseMessage[] antworten, HttpStatusCode gut)
        {
            var s = Nr(await Lies(Assert.Single(antworten, a => a.StatusCode == gut), gut));
            foreach (var a in antworten.Where(a => a.StatusCode != gut))
            {
                Assert.EndsWith($"ist schon in {s}.", T(await Lies(a, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
            }
        }
    }

    /// <summary>Eine selbst gebaute Rolle darf versenden, aber keine Beträge sehen: Dann trägt sie auch keine ein.</summary>
    [DatenbankFact]
    public async Task Wer_Kosten_nicht_sehen_darf_traegt_auch_keine_ein()
    {
        using var pb = Beauftragter();
        var s = await Versendet(pb, Nr(await Frei(pb)));
        using var c = db.Factory.MitBerechtigungen("pruefmittel.pruefmittel.sehen", "pruefmittel.sendung.bearbeiten");
        await Put(c, $"{S}/{Nr(s)}/kosten", new { version = V(s), kostenEuro = 90m }, HttpStatusCode.Forbidden);
        Assert.Null(D(await Get(pb, $"{S}/{Nr(s)}"), "kostenEuro"));
    }

    /// <summary>Konzept Abschnitt 8.2, hier von Hand abgeschrieben: wer bucht, wer versendet, wer Beträge sieht. Abgelehnt wird vor jeder Prüfung des Inhalts.</summary>
    [DatenbankTheory]
    [InlineData(Systemrollen.Werker, true, false, false)]
    [InlineData(Systemrollen.Meister, true, false, false)]
    [InlineData(Systemrollen.Arbeitsvorbereitung, true, true, true)]
    [InlineData(Systemrollen.Pruefmittelbeauftragter, true, true, true)]
    [InlineData(Systemrollen.NurLesen, false, false, false)]
    public async Task Rechte_je_Rolle(string rolle, bool bucht, bool versendet, bool siehtKosten)
    {
        using var c = db.Factory.Als(rolle);
        async Task Darf(bool darf, string methode, string pfad)
        {
            using var anfrage = new HttpRequestMessage(new HttpMethod(methode), U(pfad)) { Content = methode == "GET" ? null : JsonContent.Create(new { version = 0 }) };
            using var antwort = await c.SendAsync(anfrage);
            Assert.True(antwort.StatusCode == HttpStatusCode.Forbidden != darf, $"{rolle} {methode} {pfad}: {antwort.StatusCode}");
        }
        await Darf(bucht, "GET", $"{A}/ziele");
        await Darf(bucht, "POST", A);
        await Darf(bucht, "POST", $"{A}/PM-99999/rueckgabe");
        await Darf(versendet, "GET", $"{S}/vorschlag");
        await Darf(versendet, "POST", $"{S}/ruecklauf");
        await Darf(versendet, "PUT", $"{S}/PS-9999-99999");
        await Darf(versendet, "POST", $"{S}/PS-9999-99999/versenden");
        await Darf(versendet, "POST", $"{S}/PS-9999-99999/storno");
        await Darf(versendet && siehtKosten, "PUT", $"{S}/PS-9999-99999/kosten");
        await Darf(siehtKosten, "GET", $"{Api}/kosten");

        var fertig = Nr(Liste(await Get(c, $"{S}?alle=true&suche=PM-00007"), "zeilen")[0]);
        foreach (var lesen in new[] { $"{S}/{fertig}", $"{S}?alle=true", $"{P}/PM-00007", $"{S}/{fertig}/aenderungen", $"{P}/PM-00007/aenderungen", A })
        {
            var text = (await Get(c, lesen)).ToJsonString();
            Assert.Equal(siehtKosten && lesen != A && !lesen.EndsWith("aenderungen", StringComparison.Ordinal), text.Contains("kostenEuro", StringComparison.OrdinalIgnoreCase));
            Assert.True(siehtKosten || !NenntBetrag(text), lesen);
        }
    }

    /// <summary>Die 164 € der Kalibrierung, in welchem Feld oder Satz auch immer; dieselben Ziffern in Kennungen und Zeitpunkten sind Zufall.</summary>
    private static bool NenntBetrag(string json) => Regex.IsMatch(
        Regex.Replace(json, @"[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}|\d{4}-\d\d-\d\dT[^""]+", "", RegexOptions.IgnoreCase), @"(?<!\d)164(?!\d)");

    [Theory]
    [InlineData("""{"kosten":164}""", true)]
    [InlineData("""{"text":"Kosten 164,00 €"}""", true)]
    [InlineData("""{"betrag":164.00,"am":"2027-01-01T04:32:26.1Z"}""", true)]
    [InlineData("""{"id":"0164ab12-9164-4164-8164-164000000164","am":"2027-01-01T04:32:26.164Z","version":11645}""", false)]
    public void Betrag_wird_erkannt_Kennung_und_Uhrzeit_nicht(string json, bool erwartet) => Assert.Equal(erwartet, NenntBetrag(json));

    [DatenbankFact]
    public async Task Andere_Mandanten_sehen_und_buchen_nichts()
    {
        await db.MandantAnlegenAsync("142");
        using var fremd = db.Client("142");
        using var pb = Beauftragter();
        var (da, weg) = (Nr(await Frei(pb)), Nr(await Frei(pb)));
        var s = await Versendet(pb, weg);
        await Post(pb, A, new { pruefmittel = da, an = "Person A" }, HttpStatusCode.Created);
        foreach (var liste in new[] { $"{A}?verlauf=true", $"{S}?alle=true", $"{Api}/kosten" })
        {
            Assert.Empty(Liste(await Get(fremd, liste), "zeilen"));
        }
        Assert.Empty((await Get(fremd, $"{S}/vorschlag")).AsArray());
        Assert.DoesNotContain("Person A", (await Get(fremd, $"{A}/ziele")).ToJsonString(), StringComparison.Ordinal);
        foreach (var (pfad, inhalt) in new (string, object)[]
        {
            (A, new { pruefmittel = da }), ($"{A}/{da}/rueckgabe", new { }), (S, new { nummern = new[] { da } }), ($"{S}/ruecklauf", new { pruefmittel = weg }),
            ($"{S}/{Nr(s)}/versenden", new { version = V(s) }), ($"{S}/{Nr(s)}/storno", new { version = V(s), grund = "x" }),
        })
        {
            await Post(fremd, pfad, inhalt, HttpStatusCode.NotFound);
        }
        await Get(fremd, $"{S}/{Nr(s)}", HttpStatusCode.NotFound);
        await Get(fremd, $"{S}/{Nr(s)}/begleitschein.pdf", HttpStatusCode.NotFound);
        await Get(fremd, $"{S}/{Nr(s)}/aenderungen", HttpStatusCode.NotFound);
        await Put(fremd, $"{S}/{Nr(s)}/kosten", new { version = V(s), kostenEuro = 1m }, HttpStatusCode.NotFound);
        Assert.Equal("AusserHaus", T(await Get(pb, $"{P}/{weg}"), "status"));
    }

    // ---- Begleitschein, Suche, Demodaten, Update ----

    [DatenbankFact]
    public async Task Begleitschein_als_PDF()
    {
        using var av = Av();
        using var pb = Beauftragter();
        var (eins, zwei) = (Nr(await Frei(pb, labor: "Labor PDF")), Nr(await Frei(pb, labor: "Labor PDF")));
        var s = await Post(av, S, new { nummern = new[] { eins, zwei } }, HttpStatusCode.Created);
        async Task<string> Text()
        {
            using var pdf = PdfDocument.Open(await av.GetByteArrayAsync(U($"{S}/{Nr(s)}/begleitschein.pdf")));
            return string.Join(' ', pdf.GetPages().SelectMany(x => x.GetWords()).Select(w => w.Text));
        }
        Assert.Contains("ENTWURF", await Text(), StringComparison.OrdinalIgnoreCase);
        await Post(av, $"{S}/{Nr(s)}/versenden", new { version = V(s) });
        var text = await Text();
        foreach (var teil in new[] { "Begleitschein", Nr(s), "Labor PDF", eins, zwei, "Seriennummer", "Fehlergrenze ± 0,015 mm", "Kalibrierung mit Werkszeugnis" })
        {
            Assert.Contains(teil, text, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("ENTWURF", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("€", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Umsatzsteuer", text, StringComparison.Ordinal);
        // Belege auf Demo bleiben Demobelege.
        Assert.Contains("DEMO", text, StringComparison.OrdinalIgnoreCase);
        // Später geänderte Stammdaten ändern den Schein nicht mehr.
        await db.AusfuehrenAsync($"update \"{db.Praefix}pruefmittel\".pruefmittel set bezeichnung = 'Umbenannt', fehlergrenze_fest = 9 where nummer = '{eins}' and mandant_nummer = '900'");
        Assert.Equal(text, await Text());
        Assert.Contains($"PM31 {Nr(s)}", (await Get(av, $"/api/system/nummern?nummer={Nr(s)}")).ToJsonString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Demodaten_zeigen_Ausgabe_Sendung_und_Kosten()
    {
        using var pb = Beauftragter();
        Assert.Equal("Demo Werker", T(Liste(await Get(pb, $"{A}?nummern=PM-00003"), "zeilen").Single(), "an"));
        var p = await Get(pb, $"{P}/PM-00009");
        Assert.Equal(("AusserHaus", "Unterwegs", "Demolabor Nord"), (T(p, "status"), T(p, "sendung", "stand"), T(p, "sendung", "labor")));
        p = await Get(pb, $"{P}/PM-00007");
        Assert.Equal(("Frei", null, 164m), (T(p, "status"), T(p, "sendung"), D(p, "kostenEuro")));
        Assert.Contains("DREHMOMENT", T(await Get(pb, $"{P}/PM-00009"), "typ"), StringComparison.Ordinal);
    }

    /// <summary>Update aus Stufe 2: Prüfmittel, Vorgänge, Messwerte und Meldungen behalten jeden Wert; neu sind nur leere Tabellen.</summary>
    [DatenbankFact]
    public async Task Update_behaelt_alles_aus_Stufe_2()
    {
        var q = db.Praefix + "st2_";
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = host.Als(Systemrollen.Administrator, "900");
        await Get(c, P);
        string[] tabellen = ["pruefmittel", "messpunkt", "kalibriervorgang", "messwert", "meldung"];
        await using (var scope = Systemkontext.Beginnen(host.Services, "900", "Test"))
        {
            var typ = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name == "TwErp.Pruefmittel").GetTypes().Single(t => t.Name == "PruefmittelDbContext");
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync("20261231194201_Messprotokoll");
            foreach (var t in tabellen)
            {
                await db.AusfuehrenAsync($"create table \"{q}pruefmittel\".alt_{t} as select id, to_jsonb(x) as zeile from \"{q}pruefmittel\".{t} x");
                Assert.True(await db.ZaehleAsync($"select count(*) from \"{q}pruefmittel\".alt_{t}") > 0, t);
            }
            await wanderer.MigrateAsync();
            foreach (var t in tabellen)
            {
                Assert.Equal(0, await db.ZaehleAsync($"select count(*) from \"{q}pruefmittel\".alt_{t} a full join \"{q}pruefmittel\".{t} x using (id) where x.id is null or a.id is null or not to_jsonb(x) @> a.zeile"));
            }
            foreach (var t in new[] { "sendung", "sendungsposition", "ausleihe" })
            {
                Assert.Equal(0, await db.ZaehleAsync($"select count(*) from \"{q}pruefmittel\".{t}"));
            }
        }
        // „Außer Haus“ ohne Sendung, wie aus den Betriebsmitteln übernommen, gilt weiter; ausgegeben ist nichts.
        await db.AusfuehrenAsync($"update \"{q}pruefmittel\".pruefmittel set status = 'AusserHaus' where nummer = 'PM-00002'");
        var p = await Get(c, $"{P}/PM-00002");
        Assert.Equal(("AusserHaus", null, null), (T(p, "status"), T(p, "sendung"), T(p, "ausgegeben")));
        Assert.Contains("„Wieder da“", T(await Post(c, $"{S}/ruecklauf", new { pruefmittel = "PM-00002" }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        p = await Post(c, $"{P}/PM-00002/freigeben", new { version = V(p), grund = "liegt im Messraum" });
        Assert.Equal("Gesperrt", T(p, "status"));
        await Versendet(c, "PM-00003");
    }
}

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Messprotokoll (PM11) gegen PostgreSQL: Referenzfälle aus Abschnitt 6.3 des Konzepts, Normale, Unveränderlichkeit, Rechte, gleichzeitiges und doppeltes Senden, Update aus Stufe 1.</summary>
public sealed class MessprotokollDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string Api = "/api/pruefmittel";
    private const string P = Api + "/pruefmittel";
    private const string K = Api + "/kalibrierungen";
    private const string Schutzband = "Schutzband";

    private static readonly DateOnly Heute = DateOnly.FromDateTime(DateTime.Now);

    private static async Task<JsonNode> Lies(HttpResponseMessage antwort, HttpStatusCode? erwartet)
    {
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True(erwartet is { } e ? antwort.StatusCode == e : antwort.IsSuccessStatusCode, $"{antwort.RequestMessage!.Method} {antwort.RequestMessage.RequestUri}: {antwort.StatusCode} {text}");
        antwort.Dispose();
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static Uri U(string pfad) => new(pfad, UriKind.Relative);

    private static async Task<JsonNode> Get(HttpClient c, string pfad, HttpStatusCode? erwartet = null) => await Lies(await c.GetAsync(U(pfad)), erwartet);

    private static async Task<JsonNode> Post(HttpClient c, string pfad, object inhalt, HttpStatusCode? erwartet = null) => await Lies(await c.PostAsJsonAsync(U(pfad), inhalt), erwartet);

    private static async Task<JsonNode> Put(HttpClient c, string pfad, object inhalt, HttpStatusCode? erwartet = null) => await Lies(await c.PutAsJsonAsync(U(pfad), inhalt), erwartet);

    private static string? T(JsonNode? n, params string[] weg) => weg.Aggregate(n, (x, feld) => x?[feld])?.ToString();

    private static decimal? D(JsonNode? n, params string[] weg) => weg.Aggregate(n, (x, feld) => x?[feld])?.GetValue<decimal>();

    private static List<JsonNode> Liste(JsonNode n, params string[] weg) => [.. weg.Aggregate(n, (x, feld) => x[feld]!).AsArray().Select(x => x!)];

    private static string Fehler(JsonNode n, string feld) => n["errors"]?[feld]?[0]?.ToString() ?? "";

    private static string Monatsende(DateOnly tag, int monate) => new DateOnly(tag.Year, tag.Month, 1).AddMonths(monate + 1).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private HttpClient Beauftragter() => db.Factory.Als(Systemrollen.Pruefmittelbeauftragter);

    private HttpClient Meister() => db.Factory.Als(Systemrollen.Meister);

    private static object[] Punkte(params decimal[] soll) => [.. soll.Select(s => new { soll = s })];

    private static JsonObject Mittel(string regel = "Einfach", decimal? unsicherheit = 0.01m, decimal grenze = 0.03m, decimal? jeLaenge = null, string weg = "Intern", decimal von = 0m, decimal bis = 300m, params decimal[] soll) => new()
    {
        ["bezeichnung"] = "Messschieber Test",
        ["typ"] = "MESSSCHIEBER",
        ["klasse"] = "Ueberwacht",
        ["seriennummer"] = Guid.NewGuid().ToString("N"),
        ["messbereichVon"] = von,
        ["messbereichBis"] = bis,
        ["einheit"] = "mm",
        ["fehlergrenzeFest"] = grenze,
        ["fehlergrenzeJeLaenge"] = jeLaenge,
        ["weg"] = weg,
        ["intervallMonate"] = 12,
        ["plan"] = new JsonObject
        {
            ["regel"] = regel,
            ["unsicherheit"] = unsicherheit,
            ["temperaturVon"] = 18m,
            ["temperaturBis"] = 22m,
            ["normale"] = new JsonArray("ENDMASS"),
            ["punkte"] = new JsonArray([.. soll.Select(s => new JsonObject { ["soll"] = s })]),
        },
    };

    private static object Kopf(int version, string art, DateOnly datum, string urteil = "Bestanden") =>
        new { version, art, weg = "ExternAkkreditiert", datum, pruefer = "Demolabor", zeugnisnummer = "Z-4711", vorgefunden = urteil, hinterlassen = urteil, groessteAbweichung = 0.001m, rueckwirkung = "keine", abschliessen = true };

    /// <summary>Endmaßsatz, vom Labor kalibriert; das Datum bestimmt, ob er in der Frist ist (24 Monate).</summary>
    private static async Task<string> Normal(HttpClient c, DateOnly? kalibriert = null, string typ = "ENDMASS")
    {
        var n = await Post(c, P, new { bezeichnung = "Endmaßsatz Test", typ, klasse = "Normal", seriennummer = Guid.NewGuid().ToString("N"), einheit = "mm", weg = "ExternAkkreditiert", intervallMonate = 24 });
        await Post(c, $"{P}/{T(n, "nummer")}/kalibrierungen", Kopf(1, "Erstpruefung", kalibriert ?? Heute.AddMonths(-3)));
        return T(n, "nummer")!;
    }

    /// <summary>Eingabe zum Stand des Protokolls; die Werte in der Reihenfolge der Messpunkte.</summary>
    private static JsonObject Eingabe(JsonNode v, string schritt, decimal?[]? vorgefunden = null, decimal?[]? hinterlassen = null, decimal? temperatur = 20.5m, string? rueckwirkung = null, string? grund = null, string? art = null) => new()
    {
        ["version"] = v["vorgang"]!["version"]!.GetValue<int>(),
        ["schritt"] = schritt,
        ["art"] = art ?? T(v, "vorgang", "art"),
        ["pruefer"] = "Prüfer Test",
        ["temperatur"] = temperatur,
        ["messunsicherheit"] = D(v, "protokoll", "messunsicherheit"),
        ["justiert"] = hinterlassen is not null,
        ["rueckwirkung"] = rueckwirkung,
        ["entscheidungsgrund"] = grund,
        ["werte"] = new JsonArray([.. (vorgefunden ?? []).Select((w, i) => new JsonObject { ["nr"] = i + 1, ["vorgefunden"] = w, ["hinterlassen"] = hinterlassen?[i] })]),
    };

    private static string Pfad(JsonNode v) => $"{K}/{T(v, "vorgang", "nummer")}/protokoll";

    private static int Version(JsonNode v) => v["vorgang"]!["version"]!.GetValue<int>();

    private static Task<JsonNode> Verwerfen(HttpClient c, JsonNode v, bool? sperren, string? grund, HttpStatusCode? erwartet = null) =>
        Post(c, $"{K}/{T(v, "vorgang", "nummer")}/verwerfen", new { version = Version(v), sperren, grund }, erwartet);

    private static async Task<(string Nummer, JsonNode Protokoll)> Begonnen(HttpClient c, JsonObject mittel, string normal)
    {
        var nummer = T(await Post(c, P, mittel, HttpStatusCode.Created), "nummer")!;
        return (nummer, await Post(c, $"{P}/{nummer}/protokoll", new { normal }, HttpStatusCode.Created));
    }

    /// <summary>Referenzfall 1 über den ganzen Weg: G = 0,03; U = 0,01; Soll 100; Ist 100,03 ist genau die Grenze und bestanden.</summary>
    [DatenbankFact]
    public async Task Scannen_messen_abschliessen_gibt_frei_bis_zum_Monatsende()
    {
        using var c = Beauftragter();
        var normal = await Normal(c);
        // Der Scan des Etiketts trägt „PM“ vor der Nummer.
        var (nummer, v) = await Begonnen(c, Mittel(soll: [0m, 100m]), "PM" + normal);
        Assert.Equal(("InArbeit", "Erstpruefung", "Intern"), (T(v, "vorgang", "status"), T(v, "vorgang", "art"), T(v, "vorgang", "weg")));
        Assert.Equal((normal, "Z-4711"), (T(Liste(v, "protokoll", "normale").Single(), "nummer"), T(Liste(v, "protokoll", "normale").Single(), "zeugnisnummer")));
        Assert.Equal("Ungeprueft", T(await Get(c, $"{P}/{nummer}"), "status"));

        // Ein Wert nach dem anderen, jeder ist gleich gesichert und bewertet.
        v = await Put(c, Pfad(v), Eingabe(v, "Messen", [0m, null]));
        Assert.Equal((0, "Bestanden"), (Liste(v, "protokoll", "punkte")[0]["vorgefunden"]!["auslastung"]!.GetValue<int>(), T(Liste(v, "protokoll", "punkte")[0], "vorgefunden", "urteil")));
        Assert.Contains("Messpunkt 2", Fehler(await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [0m, null]), HttpStatusCode.BadRequest), "werte"), StringComparison.Ordinal);
        v = await Put(c, Pfad(v), Eingabe(v, "Messen", [0m, 100.03m]));
        var punkt = Liste(v, "protokoll", "punkte")[1];
        Assert.Equal((0.03m, 100, "Bestanden"), (D(punkt, "vorgefunden", "abweichung"), punkt["vorgefunden"]!["auslastung"]!.GetValue<int>(), T(punkt, "vorgefunden", "urteil")));
        Assert.Contains(Liste(v, "protokoll", "hinweise"), h => h.ToString() == "Grenze genau erreicht bei Messpunkt 2.");

        v = await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [0m, 100.03m]));
        Assert.Equal(("Abgeschlossen", "Bestanden", "Bestanden", 0.03m, 0.03m), (T(v, "vorgang", "status"), T(v, "vorgang", "vorgefunden"), T(v, "vorgang", "hinterlassen"), D(v, "vorgang", "groessteAbweichung"), D(v, "vorgang", "fehlergrenze")));
        Assert.Equal(Monatsende(Heute, 12), T(v, "vorgang", "naechsteFaelligkeit"));
        var p = await Get(c, $"{P}/{nummer}");
        Assert.Equal(("Frei", Monatsende(Heute, 12), null), (T(p, "status"), T(p, "faelligAm"), T(p, "inArbeit")));
        Assert.Contains((await Get(c, $"{K}/{T(v, "vorgang", "nummer")}/aenderungen")).AsArray(), z => z!.ToJsonString().Contains("Messpunkt 2.Vorgefunden", StringComparison.Ordinal));
    }

    /// <summary>Referenzfall 2: G = 0,004; vorgefunden 25,001 / 40,003 / 50,005, nach dem Justieren 24,999 / 40,001 / 50,002. Vorgefunden durchgefallen mit +0,005, hinterlassen bestanden.</summary>
    [DatenbankFact]
    public async Task Justiert_behaelt_vorgefunden_und_verlangt_die_Aussage_zu_den_Teilen()
    {
        using var c = Beauftragter();
        var (nummer, v) = await Begonnen(c, Mittel(unsicherheit: 0.001m, grenze: 0.004m, von: 25m, bis: 50m, soll: [25m, 40m, 50m]), await Normal(c));
        // Schon einmal in Gebrauch gewesen: Dann reicht „Erstprüfung“ nicht.
        await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [25m, 40m, 50m]));
        v = await Post(c, $"{P}/{nummer}/protokoll", new { normal = T(Liste((await Get(c, $"{K}/{T(v, "vorgang", "nummer")}"))["protokoll"]!, "normale")[0], "nummer") }, HttpStatusCode.Created);
        Assert.Equal("Regel", T(v, "vorgang", "art"));
        decimal?[] vorher = [25.001m, 40.003m, 50.005m];
        decimal?[] nachher = [24.999m, 40.001m, 50.002m];
        Assert.Contains("schon in Gebrauch", Fehler(await Put(c, Pfad(v), Eingabe(v, "Messen", vorher, art: "Erstpruefung"), HttpStatusCode.BadRequest), "art"), StringComparison.Ordinal);
        v = await Put(c, Pfad(v), Eingabe(v, "Messen", vorher));
        Assert.Equal("NichtBestanden", T(v, "protokoll", "vorgefunden"));
        Assert.Equal([25, 75, 125], Liste(v, "protokoll", "punkte").Select(p => p["vorgefunden"]!["auslastung"]!.GetValue<int>()));

        v = await Put(c, Pfad(v), Eingabe(v, "Messen", vorher, [24.999m, null, null]));
        Assert.Contains("Nach dem Justieren noch zu messen: Messpunkt 2, 3", Fehler(await Put(c, Pfad(v), Eingabe(v, "Einreichen", vorher, [24.999m, null, null]), HttpStatusCode.BadRequest), "werte"), StringComparison.Ordinal);
        Assert.NotEmpty(Fehler(await Put(c, Pfad(v), Eingabe(v, "Abschliessen", vorher, nachher), HttpStatusCode.BadRequest), "rueckwirkung"));
        v = await Put(c, Pfad(v), Eingabe(v, "Abschliessen", vorher, nachher, rueckwirkung: "Nur Vorprüfungen seit dem letzten Mal"));
        Assert.Equal(("NichtBestanden", "Bestanden", 0.005m), (T(v, "vorgang", "vorgefunden"), T(v, "vorgang", "hinterlassen"), D(v, "vorgang", "groessteAbweichung")));
        Assert.Equal([25, 25, 50], Liste(v, "protokoll", "punkte").Select(p => p["hinterlassen"]!["auslastung"]!.GetValue<int>()));
        Assert.Equal(25.001m, D(Liste(v, "protokoll", "punkte")[0], "vorgefunden", "ist"));
        Assert.Equal("Frei", T(await Get(c, $"{P}/{nummer}"), "status"));
    }

    /// <summary>Fall 1 mit Schutzband: 100,03 ist weder eindeutig gut (≤ 0,02) noch schlecht (&gt; 0,03) und gilt als nicht bestanden, bis der Beauftragte es begründet.</summary>
    [DatenbankFact]
    public async Task Nicht_eindeutig_gilt_als_nicht_bestanden_bis_jemand_es_begruendet()
    {
        using var c = Beauftragter();
        var normal = await Normal(c);
        var (erstes, v) = await Begonnen(c, Mittel(Schutzband, soll: [100m]), normal);
        v = await Put(c, Pfad(v), Eingabe(v, "Messen", [100.03m]));
        Assert.Equal("NichtEindeutig", T(v, "protokoll", "vorgefunden"));
        v = await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [100.03m]));
        Assert.Equal(("NichtBestanden", "Gesperrt"), (T(v, "vorgang", "hinterlassen"), T(await Get(c, $"{P}/{erstes}"), "status")));

        var (zweites, w) = await Begonnen(c, Mittel(Schutzband, soll: [100m]), normal);
        w = await Put(c, Pfad(w), Eingabe(w, "Abschliessen", [100.03m], grund: "Nur für Maße mit ± 0,2"));
        Assert.Equal(("Bestanden", "Nur für Maße mit ± 0,2", "Frei"), (T(w, "vorgang", "hinterlassen"), T(w, "protokoll", "entscheidungsgrund"), T(await Get(c, $"{P}/{zweites}"), "status")));

        // Über der Grenze hilft keine Begründung.
        var (drittes, x) = await Begonnen(c, Mittel(Schutzband, soll: [100m]), normal);
        x = await Put(c, Pfad(x), Eingabe(x, "Abschliessen", [100.04m], grund: "wird schon gehen"));
        Assert.Equal(("NichtBestanden", null, "Gesperrt"), (T(x, "vorgang", "hinterlassen"), T(x, "protokoll", "entscheidungsgrund"), T(await Get(c, $"{P}/{drittes}"), "status")));
        // Ohne Messunsicherheit kein Schutzband.
        Assert.NotEmpty(Fehler(await Post(c, P, Mittel(Schutzband, unsicherheit: null, soll: [100m]), HttpStatusCode.BadRequest), "messunsicherheit"));
    }

    /// <summary>
    /// Referenzfall 5 durch die Datenbank: G = 0,02 + 0,00005 · 300 = 0,035. Dazu G = 0,02 + 0,000000333 · 0,1 = 0,0200000333: Auf sechs Stellen gerundet wäre die Grenze 0,02 und das Ist 0,120001 läge mit A = 0,020001 richtig darüber;
    /// bei G = 0,02 + 0,000003333 · 300 = 0,0209999 liegt A = 0,021 knapp darüber, gerundet auf 0,021 wäre es bestanden.
    /// </summary>
    [DatenbankFact]
    public async Task Grenze_mit_Laengenanteil_wird_nicht_gerundet()
    {
        using var c = Beauftragter();
        var normal = await Normal(c);
        var (_, v) = await Begonnen(c, Mittel(grenze: 0.02m, jeLaenge: 0.00005m, soll: [300m]), normal);
        Assert.Equal(0.035m, D(Liste(v, "protokoll", "punkte")[0], "grenze"));
        v = await Put(c, Pfad(v), Eingabe(v, "Messen", [300.03m]));
        Assert.Equal("Bestanden", T(v, "protokoll", "vorgefunden"));
        v = await Put(c, Pfad(v), Eingabe(v, "Messen", [300.04m]));
        Assert.Equal("NichtBestanden", T(v, "protokoll", "vorgefunden"));

        var (_, w) = await Begonnen(c, Mittel(grenze: 0.02m, jeLaenge: 0.000003333m, soll: [300m]), normal);
        Assert.Equal(0.0209999m, D(Liste(w, "protokoll", "punkte")[0], "grenze"));
        w = await Put(c, Pfad(w), Eingabe(w, "Messen", [300.021m]));
        Assert.Equal(("NichtBestanden", 101), (T(w, "protokoll", "vorgefunden"), Liste(w, "protokoll", "punkte")[0]["vorgefunden"]!["auslastung"]!.GetValue<int>()));
        // Was sich nicht genau speichern lässt, wird abgewiesen statt gerundet.
        Assert.Contains("6 Nachkommastellen", Fehler(await Put(c, Pfad(w), Eingabe(w, "Messen", [300.0210001m]), HttpStatusCode.BadRequest), "vorgefunden1"), StringComparison.Ordinal);
    }

    // ---- Normale ----

    [DatenbankFact]
    public async Task Nur_ein_kalibriertes_freies_Normal_in_der_Frist_wird_angenommen()
    {
        using var c = Beauftragter();
        var gut = await Normal(c);
        var mittel = T(await Post(c, P, Mittel(soll: [100m])), "nummer")!;
        async Task Abgewiesen(string normal, string grund) =>
            Assert.Contains(grund, Fehler(await Post(c, $"{P}/{mittel}/protokoll", new { normal }, HttpStatusCode.BadRequest), "normale"), StringComparison.Ordinal);

        // Vor 25 Monaten kalibriert, 24 Monate Intervall: seit dem Ende des vorigen Monats überfällig. Übersteuern macht es nicht zum brauchbaren Normal.
        var alt = await Normal(c, Heute.AddMonths(-25));
        await Abgewiesen(alt, "überfällig");
        await Post(c, $"{P}/{alt}/uebersteuern", new { version = 2, bis = Heute.AddDays(3), grund = "Eilauftrag" });
        Assert.True((await Get(c, $"{P}/{alt}"))["einsetzbar"]!.GetValue<bool>());
        await Abgewiesen(alt, "überfällig");
        var gesperrt = await Normal(c);
        await Post(c, $"{P}/{gesperrt}/sperren", new { grund = "Heruntergefallen" });
        await Abgewiesen(gesperrt, "Heruntergefallen");
        await Abgewiesen(mittel, "gegen sich selbst");
        await Abgewiesen("PM-99999", "gibt es nicht");
        await Abgewiesen(T(await Post(c, P, Mittel(soll: [1m])), "nummer")!, "kein Normal");
        var neu = T(await Post(c, P, new { bezeichnung = "Endmaßsatz neu", typ = "ENDMASS", klasse = "Normal", weg = "ExternAkkreditiert", intervallMonate = 24 }), "nummer")!;
        await Abgewiesen(neu, "Erstprüfung");
        // Aus den Betriebsmitteln übernommen: frei mit Frist, aber ohne Zeugnis.
        await db.AusfuehrenAsync($"update \"{db.Praefix}pruefmittel\".pruefmittel set status = 'Frei', faellig_am = current_date + 90, uebernommene_frist = current_date + 90 where nummer = '{neu}' and mandant_nummer = '900'");
        await Abgewiesen(neu, "Rückführung");
        Assert.Null(T(await Get(c, $"{P}/{mittel}"), "inArbeit"));

        // Ohne Normal lässt sich messen, aber nicht abschließen; das falsche Normal genügt dem Plan nicht.
        var v = await Post(c, $"{P}/{mittel}/protokoll", new { }, HttpStatusCode.Created);
        Assert.Contains("Endmaßsatz", Fehler(await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [100m]), HttpStatusCode.BadRequest), "normale"), StringComparison.Ordinal);
        var ring = await Normal(c, typ: "EINSTELLRING");
        v = await Post(c, $"{K}/{T(v, "vorgang", "nummer")}/normale", new { nummer = ring });
        Assert.Contains("Endmaßsatz", Fehler(await Put(c, Pfad(v), Eingabe(v, "Einreichen", [100m]), HttpStatusCode.BadRequest), "normale"), StringComparison.Ordinal);
        v = await Post(c, $"{K}/{T(v, "vorgang", "nummer")}/normale", new { nummer = gut });
        // Doppelt gescannt ist einmal da.
        v = await Post(c, $"{K}/{T(v, "vorgang", "nummer")}/normale", new { nummer = "pm" + gut });
        Assert.Equal(2, Liste(v, "protokoll", "normale").Count);
        v = await Lies(await c.DeleteAsync(U($"{K}/{T(v, "vorgang", "nummer")}/normale/{ring}")), HttpStatusCode.OK);
        Assert.Equal("Abgeschlossen", T(await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [100m])), "vorgang", "status"));
    }

    [DatenbankFact]
    public async Task Faellt_das_Normal_vor_dem_Abschluss_aus_muss_neu_gemessen_werden()
    {
        using var c = Beauftragter();
        var (normal, ersatz) = (await Normal(c), await Normal(c));
        var (_, v) = await Begonnen(c, Mittel(soll: [100m]), normal);
        v = await Put(c, Pfad(v), Eingabe(v, "Messen", [100.01m]));
        await Post(c, $"{P}/{normal}/sperren", new { grund = "Beschaedigt" });
        v = await Get(c, $"{K}/{T(v, "vorgang", "nummer")}");
        Assert.Contains("Beschädigt", T(Liste(v, "protokoll", "normale")[0], "hindernis"), StringComparison.Ordinal);
        Assert.Contains("Beschädigt", Fehler(await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [100.01m]), HttpStatusCode.BadRequest), "normale"), StringComparison.Ordinal);
        // Das Normal austauschen und die alten Werte behalten: Dann stünde im Nachweis eines, an dem nie gemessen worden ist.
        var weg = U($"{K}/{T(v, "vorgang", "nummer")}/normale/{normal}");
        Assert.Contains("neu messen", T(await Lies(await c.DeleteAsync(weg), HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        v = await Post(c, $"{K}/{T(v, "vorgang", "nummer")}/normale", new { nummer = ersatz });
        Assert.Contains("Beschädigt", Fehler(await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [100.01m]), HttpStatusCode.BadRequest), "normale"), StringComparison.Ordinal);
        // Ohne Messwerte darf es weg, und mit neuen zählt das andere.
        v = await Put(c, Pfad(v), Eingabe(v, "Messen", [null]));
        v = await Lies(await c.DeleteAsync(weg), HttpStatusCode.OK);
        v = await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [100.02m]));
        Assert.Equal(ersatz, T(Liste(v, "protokoll", "normale").Single(), "nummer"));
    }

    /// <summary>Der Nachweis zeigt für immer, womit und wogegen gemessen worden ist, auch wenn danach Plan, Toleranz und Normal andere sind.</summary>
    [DatenbankFact]
    public async Task Abgeschlossenes_bleibt_wie_es_war()
    {
        using var c = Beauftragter();
        var normal = await Normal(c);
        var stamm = Mittel(soll: [0m, 100m]);
        var (nummer, v) = await Begonnen(c, stamm, normal);
        // Auch ein laufendes Protokoll behält den Plan vom Beginn.
        (stamm["version"], stamm["fehlergrenzeFest"]) = (1, 0.001m);
        await Put(c, $"{P}/{nummer}", stamm);
        v = await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [0.01m, 100.02m]));
        Assert.Equal("Bestanden", T(v, "vorgang", "vorgefunden"));
        var vorher = (await Get(c, $"{K}/{T(v, "vorgang", "nummer")}")).ToJsonString();

        var p = await Get(c, $"{P}/{nummer}");
        (stamm["version"], stamm["bezeichnung"]) = (p["version"]!.GetValue<int>(), T(p, "bezeichnung"));
        (stamm["plan"]!["regel"], stamm["plan"]!["punkte"]) = (Schutzband, new JsonArray(new JsonObject { ["soll"] = 50m, ["grenze"] = 0.5m, ["text"] = "Innenmaß" }));
        await Put(c, $"{P}/{nummer}", stamm);
        var n = await Get(c, $"{P}/{normal}");
        await Post(c, $"{P}/{normal}/kalibrierungen", Kopf(n["version"]!.GetValue<int>(), "Regel", Heute, "NichtBestanden"));
        await Post(c, $"{P}/{normal}/ausmustern", new { version = n["version"]!.GetValue<int>() + 1, grund = "Verschlissen" });
        Assert.Equal(vorher, (await Get(c, $"{K}/{T(v, "vorgang", "nummer")}")).ToJsonString());

        await Put(c, Pfad(v), Eingabe(v, "Messen", [0m, 100m]), HttpStatusCode.Conflict);
        await Put(c, $"{K}/{T(v, "vorgang", "nummer")}", Kopf(v["vorgang"]!["version"]!.GetValue<int>(), "Regel", Heute), HttpStatusCode.Conflict);
        await Post(c, $"{K}/{T(v, "vorgang", "nummer")}/normale", new { nummer = await Normal(c) }, HttpStatusCode.Conflict);
        await Lies(await c.DeleteAsync(U($"{K}/{T(v, "vorgang", "nummer")}/normale/{normal}")), HttpStatusCode.Conflict);
        await Post(c, $"{K}/{T(v, "vorgang", "nummer")}/verwerfen", new { version = v["vorgang"]!["version"]!.GetValue<int>() }, HttpStatusCode.Conflict);
        Assert.Equal(vorher, (await Get(c, $"{K}/{T(v, "vorgang", "nummer")}")).ToJsonString());
    }

    // ---- Rollen und Sperre ----

    /// <summary>Der Meister misst, der Beauftragte bewertet. Durchgefallenes ist sofort gesperrt, nicht erst nach der Bewertung.</summary>
    [DatenbankFact]
    public async Task Meister_misst_und_Durchgefallenes_ist_gleich_gesperrt()
    {
        using var c = Beauftragter();
        using var meister = Meister();
        var normal = await Normal(c);
        var (nummer, v) = await Begonnen(c, Mittel(soll: [100m]), normal);
        await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [100m]));
        Assert.Equal("Frei", T(await Get(c, $"{P}/{nummer}"), "status"));

        v = await Post(meister, $"{P}/{nummer}/protokoll", new { normal }, HttpStatusCode.Created);
        await Put(meister, Pfad(v), Eingabe(v, "Abschliessen", [100.05m], rueckwirkung: "x"), HttpStatusCode.Forbidden);
        v = await Put(meister, Pfad(v), Eingabe(v, "Einreichen", [100.05m]));
        Assert.Equal(("Erfasst", "NichtBestanden", 0.05m), (T(v, "vorgang", "status"), T(v, "vorgang", "hinterlassen"), D(v, "vorgang", "groessteAbweichung")));
        var p = await Get(c, $"{P}/{nummer}");
        Assert.Equal(("Gesperrt", $"Anzeige unplausibel: Messprotokoll {T(v, "vorgang", "nummer")} nicht bestanden"), (T(p, "status"), T(p, "sperrtext")));
        // Das Urteil lässt sich nicht von Hand übergehen, auch nicht über das Formular für Kalibrierungen außer Haus.
        await Put(c, $"{K}/{T(v, "vorgang", "nummer")}", Kopf(v["vorgang"]!["version"]!.GetValue<int>(), "Regel", Heute), HttpStatusCode.Conflict);
        await Post(meister, $"{K}/{T(v, "vorgang", "nummer")}/verwerfen", new { version = v["vorgang"]!["version"]!.GetValue<int>() }, HttpStatusCode.Conflict);

        // Weiter messen, Wert ändern, justieren, einreichen: Nichts davon macht es frei. Das tut erst das Urteil des Beauftragten.
        v = await Put(meister, Pfad(v), Eingabe(v, "Messen", [100.05m], [null]));
        Assert.Equal(("InArbeit", null), (T(v, "vorgang", "status"), T(v, "vorgang", "vorgefunden")));
        Assert.Equal("Gesperrt", T(await Get(c, $"{P}/{nummer}"), "status"));
        v = await Put(meister, Pfad(v), Eingabe(v, "Einreichen", [100m]));
        Assert.Equal(("Bestanden", "true"), (T(v, "vorgang", "hinterlassen"), T(v, "gesperrt")));
        Assert.Equal("Gesperrt", T(await Get(c, $"{P}/{nummer}"), "status"));
        v = await Put(meister, Pfad(v), Eingabe(v, "Einreichen", [100.05m], [100.01m]));
        Assert.Equal(("NichtBestanden", "Bestanden"), (T(v, "vorgang", "vorgefunden"), T(v, "vorgang", "hinterlassen")));
        p = await Get(c, $"{P}/{nummer}");
        Assert.Equal("Gesperrt", T(p, "status"));
        Assert.Single(Liste(p, "meldungen"));
        v = await Put(c, Pfad(v), Eingabe(v, "Abschliessen", rueckwirkung: "Nichts geprüft", hinterlassen: []));
        Assert.Equal(("Abgeschlossen", "false"), (T(v, "vorgang", "status"), T(v, "gesperrt")));
        p = await Get(c, $"{P}/{nummer}");
        Assert.Equal("Frei", T(p, "status"));
        Assert.Empty(Liste(p, "meldungen"));
    }

    /// <summary>Durchgefallen eingereicht: Verwerfen hebt die Sperre nicht auf, der Storno des Beauftragten schon.</summary>
    [DatenbankFact]
    public async Task Sperre_nach_dem_Einreichen_faellt_durch_Storno_nicht_durch_Verwerfen()
    {
        using var c = Beauftragter();
        using var meister = Meister();
        var normal = await Normal(c);
        var (nummer, v) = await Begonnen(c, Mittel(soll: [100m]), normal);
        v = await Put(meister, Pfad(v), Eingabe(v, "Einreichen", [100.05m]));
        await Post(c, $"{K}/{T(v, "vorgang", "nummer")}/storno", new { version = Version(v), grund = "Falsches Gerät" });
        Assert.Equal("Ungeprueft", T(await Get(c, $"{P}/{nummer}"), "status"));

        v = await Post(meister, $"{P}/{nummer}/protokoll", new { normal }, HttpStatusCode.Created);
        v = await Put(meister, Pfad(v), Eingabe(v, "Einreichen", [100.05m]));
        v = await Put(meister, Pfad(v), Eingabe(v, "Messen", [100.05m]));
        // Gesperrt ist es schon: Es gibt nichts mehr zu entscheiden, und „nicht sperren“ hebt nichts auf.
        v = await Verwerfen(meister, v, sperren: false, grund: "Falsch abgelesen");
        Assert.Equal(("Storniert", "Falsch abgelesen", "true"), (T(v, "vorgang", "status"), T(v, "vorgang", "stornogrund"), T(v, "gesperrt")));
        Assert.Equal("Gesperrt", T(await Get(c, $"{P}/{nummer}"), "status"));
        v = await Post(c, $"{P}/{nummer}/protokoll", new { normal }, HttpStatusCode.Created);
        await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [100m]));
        Assert.Equal("Frei", T(await Get(c, $"{P}/{nummer}"), "status"));
    }

    /// <summary>Wer ein Protokoll mit durchgefallenem Messpunkt verwirft, entscheidet über das Prüfmittel; ohne Sperre nur mit Grund.</summary>
    [DatenbankTheory]
    [InlineData(100.05, null)]
    // Nach dem Justieren wieder gut: Vorgefunden war es schlecht, und wie es jetzt steht, hat niemand abgeschlossen.
    [InlineData(100.05, 100.0)]
    public async Task Durchgefallenes_verwerfen_verlangt_eine_Entscheidung(double vorgefunden, double? hinterlassen)
    {
        using var c = Beauftragter();
        using var meister = Meister();
        var normal = await Normal(c);
        var (nummer, v) = await Begonnen(c, Mittel(soll: [0m, 100m]), normal);
        await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [0m, 100m]));
        async Task<JsonNode> Durchgefallen()
        {
            var x = await Post(meister, $"{P}/{nummer}/protokoll", new { normal }, HttpStatusCode.Created);
            return await Put(meister, Pfad(x), Eingabe(x, "Messen", [null, (decimal)vorgefunden], hinterlassen is { } h ? [null, (decimal)h] : null));
        }

        v = await Durchgefallen();
        Assert.Contains("nicht bestanden", Fehler(await Verwerfen(meister, v, null, null, HttpStatusCode.BadRequest), "sperren"), StringComparison.Ordinal);
        // Ein Grund allein ist noch keine Entscheidung.
        Assert.NotEmpty(Fehler(await Verwerfen(meister, v, null, "Falsch abgelesen", HttpStatusCode.BadRequest), "sperren"));
        Assert.Contains("falsch abgelesen", Fehler(await Verwerfen(meister, v, false, "  ", HttpStatusCode.BadRequest), "grund"), StringComparison.Ordinal);
        Assert.NotEmpty(Fehler(await Verwerfen(meister, v, false, new string('x', 301), HttpStatusCode.BadRequest), "grund"));
        Assert.Equal("InArbeit", T(await Get(c, $"{K}/{T(v, "vorgang", "nummer")}"), "vorgang", "status"));
        v = await Verwerfen(meister, v, false, "Falsch abgelesen");
        Assert.Equal(("Storniert", "Falsch abgelesen"), (T(v, "vorgang", "status"), T(v, "vorgang", "stornogrund")));
        Assert.Equal("Frei", T(await Get(c, $"{P}/{nummer}"), "status"));

        v = await Durchgefallen();
        v = await Verwerfen(meister, v, true, null);
        Assert.Equal(("Storniert", "true"), (T(v, "vorgang", "status"), T(v, "gesperrt")));
        var p = await Get(c, $"{P}/{nummer}");
        Assert.Equal(("Gesperrt", $"Anzeige unplausibel: Messprotokoll {T(v, "vorgang", "nummer")} nicht bestanden"), (T(p, "status"), T(p, "sperrtext")));
        // Frei macht es erst die nächste bestandene Kalibrierung.
        v = await Post(c, $"{P}/{nummer}/protokoll", new { normal }, HttpStatusCode.Created);
        await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [0m, 100m]));
        Assert.Equal("Frei", T(await Get(c, $"{P}/{nummer}"), "status"));
    }

    /// <summary>Ohne durchgefallenen Messpunkt gibt es nichts zu entscheiden; ein leerer Listeneintrag ist ein Eingabefehler, kein Serverfehler.</summary>
    [DatenbankFact]
    public async Task Gutes_verwerfen_fragt_nicht_und_leere_Listeneintraege_werden_abgewiesen()
    {
        using var c = Beauftragter();
        var (nummer, v) = await Begonnen(c, Mittel(soll: [0m, 100m]), await Normal(c));
        var mitLuecke = Eingabe(v, "Messen", [0m, null]);
        mitLuecke["werte"]!.AsArray().Add((JsonNode?)null);
        Assert.Contains("leer", Fehler(await Put(c, Pfad(v), mitLuecke, HttpStatusCode.BadRequest), "werte"), StringComparison.Ordinal);
        v = await Put(c, Pfad(v), Eingabe(v, "Messen", [0m, null]));
        v = await Verwerfen(c, v, null, null);
        Assert.Equal(("Storniert", "Messprotokoll verworfen"), (T(v, "vorgang", "status"), T(v, "vorgang", "stornogrund")));

        foreach (var (feld, fehler) in new[] { ("punkte", "messpunkte"), ("normale", "normale") })
        {
            var stamm = Mittel(soll: [0m]);
            stamm["version"] = (await Get(c, $"{P}/{nummer}"))["version"]!.GetValue<int>();
            stamm["plan"]![feld] = new JsonArray((JsonNode?)null);
            Assert.NotEmpty(Fehler(await Put(c, $"{P}/{nummer}", stamm, HttpStatusCode.BadRequest), fehler));
        }
    }

    [DatenbankFact]
    public async Task Eine_Sperre_waehrend_der_Messung_verlangt_ein_neues_Protokoll()
    {
        using var c = Beauftragter();
        using var werker = db.Factory.Als(Systemrollen.Werker);
        var normal = await Normal(c);
        var (nummer, v) = await Begonnen(c, Mittel(soll: [0m, 100m]), normal);
        v = await Put(c, Pfad(v), Eingabe(v, "Messen", [0m, null]));
        await Post(werker, $"{P}/{nummer}/sperren", new { grund = "Heruntergefallen" });
        Assert.Contains("während der Messung", (await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [0m, 100m]), HttpStatusCode.Conflict))["detail"]!.ToString(), StringComparison.Ordinal);
        v = await Post(c, $"{K}/{T(v, "vorgang", "nummer")}/verwerfen", new { version = v["vorgang"]!["version"]!.GetValue<int>() });
        Assert.Equal(("Storniert", 0m), (T(v, "vorgang", "status"), D(Liste(v, "protokoll", "punkte")[0], "vorgefunden", "ist")));
        v = await Post(c, $"{P}/{nummer}/protokoll", new { normal }, HttpStatusCode.Created);
        await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [0m, 100m]));
        Assert.Equal("Frei", T(await Get(c, $"{P}/{nummer}"), "status"));
    }

    /// <summary>Was zum Labor muss, lässt sich im Haus nur zwischenprüfen: Bestanden verschiebt keine Frist und hebt keine Sperre auf, durchgefallen sperrt.</summary>
    [DatenbankFact]
    public async Task Externes_laesst_sich_im_Haus_nur_zwischenpruefen()
    {
        using var c = Beauftragter();
        var normal = await Normal(c);
        var nummer = T(await Post(c, P, Mittel(weg: "Extern", soll: [100m])), "nummer")!;
        var alt = Heute.AddMonths(-2);
        await Post(c, $"{P}/{nummer}/kalibrierungen", Kopf(1, "Erstpruefung", alt));
        var v = await Post(c, $"{P}/{nummer}/protokoll", new { normal }, HttpStatusCode.Created);
        Assert.Equal("Zwischenpruefung", T(v, "vorgang", "art"));
        Assert.Contains("außer Haus", Fehler(await Put(c, Pfad(v), Eingabe(v, "Messen", art: "Regel"), HttpStatusCode.BadRequest), "art"), StringComparison.Ordinal);
        await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [100m]));
        var p = await Get(c, $"{P}/{nummer}");
        Assert.Equal(("Frei", Monatsende(alt, 12)), (T(p, "status"), T(p, "faelligAm")));
        v = await Post(c, $"{P}/{nummer}/protokoll", new { normal });
        await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [100.1m], rueckwirkung: "keine"));
        Assert.Equal("Gesperrt", T(await Get(c, $"{P}/{nummer}"), "status"));
        v = await Post(c, $"{P}/{nummer}/protokoll", new { normal });
        await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [100m]));
        Assert.Equal("Gesperrt", T(await Get(c, $"{P}/{nummer}"), "status"));
    }

    // ---- Gleichzeitig, doppelt, Mandanten ----

    [DatenbankFact]
    public async Task Doppelt_gesendet_zaehlt_einmal_und_ein_alter_Stand_bekommt_409()
    {
        using var c = Beauftragter();
        var normal = await Normal(c);
        var nummer = T(await Post(c, P, Mittel(soll: [0m, 100m])), "nummer")!;
        // Zwei Tablets scannen zugleich: ein Protokoll.
        var beide = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Post(c, $"{P}/{nummer}/protokoll", new { normal })));
        var v = beide[0];
        Assert.Single(beide.Select(b => T(b, "vorgang", "nummer")).Distinct());
        Assert.Single(Liste(await Get(c, $"{K}/{T(v, "vorgang", "nummer")}"), "protokoll", "normale"));
        Assert.Contains((await Get(c, $"{Api}/protokolle")).AsArray(), z => T(z, "vorgang") == T(v, "vorgang", "nummer") && T(z, "pruefmittel") == nummer);
        var version = (await Get(c, $"{P}/{nummer}"))["version"]!.GetValue<int>();

        v = await Get(c, $"{K}/{T(v, "vorgang", "nummer")}");
        var erste = Eingabe(v, "Messen", [0.01m, null]);
        var neu = await Put(c, Pfad(v), erste);
        // Die Antwort ging verloren, dieselbe Eingabe kommt noch einmal: gleicher Stand, keine neue Version.
        Assert.Equal(neu.ToJsonString(), (await Put(c, Pfad(v), erste)).ToJsonString());
        // Das zweite Tablet kennt den Wert noch nicht.
        var konflikt = await Put(c, Pfad(v), Eingabe(v, "Messen", [null, 100.01m]), HttpStatusCode.Conflict);
        Assert.Equal(neu["vorgang"]!["version"]!.GetValue<int>(), konflikt["aktuelleVersion"]!.GetValue<int>());
        // Messwerte ändern das Prüfmittel nicht: Wer nebenher den Stamm pflegt, behält seinen Stand.
        Assert.Equal(version, (await Get(c, $"{P}/{nummer}"))["version"]!.GetValue<int>());

        var schluss = Eingabe(neu, "Abschliessen", [0.01m, 100.01m]);
        var fertig = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => c.PutAsJsonAsync(U(Pfad(v)), schluss)));
        Assert.Contains(fertig, a => a.StatusCode == HttpStatusCode.OK);
        Assert.All(fertig, a => Assert.True(a.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict));
        Assert.Equal("Abgeschlossen", T(await Put(c, Pfad(v), schluss), "vorgang", "status"));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}pruefmittel\".ausgang where art = 'pruefmittel.kalibrierung.abgeschlossen' and daten::text like '%{T(v, "vorgang", "nummer")}%'"));
    }

    [DatenbankFact]
    public async Task Andere_Mandanten_sehen_kein_Protokoll_und_kein_Normal()
    {
        using var c = Beauftragter();
        var normal = await Normal(c);
        var (nummer, v) = await Begonnen(c, Mittel(soll: [100m]), normal);
        await db.MandantAnlegenAsync("132");
        using var fremd = db.Client("132");
        Assert.Empty((await Get(fremd, $"{Api}/protokolle")).AsArray());
        await Get(fremd, $"{K}/{T(v, "vorgang", "nummer")}", HttpStatusCode.NotFound);
        await Put(fremd, Pfad(v), Eingabe(v, "Messen", [100m]), HttpStatusCode.NotFound);
        await Post(fremd, $"{P}/{nummer}/protokoll", new { }, HttpStatusCode.NotFound);
        await Post(fremd, $"{K}/{T(v, "vorgang", "nummer")}/normale", new { nummer = normal }, HttpStatusCode.NotFound);
        await Lies(await fremd.DeleteAsync(U($"{K}/{T(v, "vorgang", "nummer")}/normale/{normal}")), HttpStatusCode.NotFound);
        await Post(fremd, $"{K}/{T(v, "vorgang", "nummer")}/verwerfen", new { version = 1 }, HttpStatusCode.NotFound);
        var eigenes = T(await Post(fremd, P, Mittel(soll: [100m])), "nummer")!;
        if (eigenes != normal)
        {
            Assert.Contains("gibt es nicht", Fehler(await Post(fremd, $"{P}/{eigenes}/protokoll", new { normal }, HttpStatusCode.BadRequest), "normale"), StringComparison.Ordinal);
        }
    }

    // ---- Tage ----

    private sealed class Uhr : TimeProvider
    {
        private DateTimeOffset _jetzt;

        public void Stelle(int jahr, int monat, int tag, int stunde) => _jetzt = new DateTimeOffset(new DateTime(jahr, monat, tag, stunde, 0, 0, DateTimeKind.Local)).ToUniversalTime();

        public override DateTimeOffset GetUtcNow() => _jetzt;
    }

    /// <summary>
    /// Am 31.01.2029 begonnen, am 01.02. fertig gemessen, am 05.03. bewertet: Es zählt der Tag der letzten Messung, also fällig am 28.02.2030. Das Normal ist bis zum 28.02.2029 gut; am Messtag war es das, das reicht für die späte Bewertung.
    /// </summary>
    [DatenbankFact]
    public async Task Es_zaehlt_der_Tag_der_letzten_Messung()
    {
        var uhr = new Uhr();
        uhr.Stelle(2027, 2, 10, 8);
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(uhr)));
        using var c = host.Als(Systemrollen.Pruefmittelbeauftragter);
        var normal = await Normal(c, new(2027, 2, 10));
        uhr.Stelle(2029, 1, 31, 15);
        var (nummer, v) = await Begonnen(c, Mittel(soll: [0m, 100m]), normal);
        Assert.Equal("2029-02-28", T(Liste(v, "protokoll", "normale")[0], "gueltigBis"));
        v = await Put(c, Pfad(v), Eingabe(v, "Messen", [0m, null]));
        uhr.Stelle(2029, 2, 1, 7);
        v = await Put(c, Pfad(v), Eingabe(v, "Messen", [0m, 100.01m]));
        // Nur die Temperatur: kein neuer Messtag.
        uhr.Stelle(2029, 2, 2, 7);
        v = await Put(c, Pfad(v), Eingabe(v, "Einreichen", [0m, 100.01m], temperatur: 21m));
        uhr.Stelle(2029, 3, 5, 9);
        v = await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [0m, 100.01m], temperatur: 21m));
        Assert.Equal(("2029-02-01", "2030-02-28"), (T(v, "vorgang", "datum"), T(v, "vorgang", "naechsteFaelligkeit")));
        Assert.Equal("2030-02-28", T(await Get(c, $"{P}/{nummer}"), "faelligAm"));
        // Ab dem 01.03. nimmt niemand mehr dieses Normal.
        Assert.Contains("überfällig", Fehler(await Post(c, $"{P}/{nummer}/protokoll", new { normal }, HttpStatusCode.BadRequest), "normale"), StringComparison.Ordinal);
    }

    /// <summary>Eingereicht mit guten Werten, dann heruntergefallen: Ein einzelner nachgereichter Wert macht aus der alten Messung keine nach dem Sturz.</summary>
    [DatenbankFact]
    public async Task Nach_einer_Sperre_macht_ein_geaenderter_Wert_ein_eingereichtes_Protokoll_nicht_neu()
    {
        var uhr = new Uhr();
        uhr.Stelle(2027, 3, 1, 8);
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(uhr)));
        using var c = host.Als(Systemrollen.Pruefmittelbeauftragter);
        var (nummer, v) = await Begonnen(c, Mittel(soll: [0m, 100m]), await Normal(c, new(2027, 2, 10)));
        v = await Put(c, Pfad(v), Eingabe(v, "Einreichen", [0m, 100m]));
        uhr.Stelle(2027, 3, 2, 8);
        await Post(c, $"{P}/{nummer}/sperren", new { grund = "Heruntergefallen" });
        uhr.Stelle(2027, 3, 3, 8);
        foreach (var schritt in new[] { "Einreichen", "Abschliessen" })
        {
            Assert.Contains("während der Messung", T(await Put(c, Pfad(v), Eingabe(v, schritt, [0m, 100.01m]), HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        }
        // Die Bewertung der alten Messung selbst geht; die Sperre bleibt.
        v = await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [0m, 100m]));
        Assert.Equal(("Abgeschlossen", "2027-03-01"), (T(v, "vorgang", "status"), T(v, "vorgang", "datum")));
        Assert.Equal("Gesperrt", T(await Get(c, $"{P}/{nummer}"), "status"));
    }

    /// <summary>Muss das Prüfmittel seit dem Beginn zum Labor, zählt die begonnene Zwischenprüfung nicht mehr als Kalibrierung.</summary>
    [DatenbankFact]
    public async Task Weg_waehrend_der_Messung_geaendert_gilt_beim_Abschluss()
    {
        using var c = Beauftragter();
        var stamm = Mittel(weg: "NurZwischenpruefung", soll: [100m]);
        var (nummer, v) = await Begonnen(c, stamm, await Normal(c));
        (stamm["version"], stamm["weg"]) = ((await Get(c, $"{P}/{nummer}"))["version"]!.GetValue<int>(), "ExternAkkreditiert");
        await Put(c, $"{P}/{nummer}", stamm);
        v = await Put(c, Pfad(v), Eingabe(v, "Abschliessen", [100m], art: "Zwischenpruefung"));
        Assert.Equal(("Intern", null), (T(v, "vorgang", "weg"), T(v, "vorgang", "naechsteFaelligkeit")));
        var p = await Get(c, $"{P}/{nummer}");
        Assert.Equal(("Ungeprueft", null), (T(p, "status"), T(p, "faelligAm")));
    }

    /// <summary>
    /// Normal am 10.02.2027 kalibriert, 24 Monate: gut bis 28.02.2029. Am 28.02. begonnen, am 01.03. fertig gemessen. Dass es am 02.03. neu kalibriert wird, macht es für den 01.03. nicht rückwirkend gültig.
    /// Umgekehrt trägt eine Messung vom 28.02. auch danach die alte Frist und das alte Zeugnis.
    /// </summary>
    [DatenbankFact]
    public async Task Spaeter_kalibriertes_Normal_gilt_nicht_rueckwirkend()
    {
        var uhr = new Uhr();
        uhr.Stelle(2027, 2, 10, 8);
        await using var host = db.NeuerHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(uhr)));
        using var c = host.Als(Systemrollen.Pruefmittelbeauftragter);
        var normal = await Normal(c, new(2027, 2, 10));
        uhr.Stelle(2029, 2, 28, 15);
        var (_, zuSpaet) = await Begonnen(c, Mittel(soll: [0m, 100m]), normal);
        zuSpaet = await Put(c, Pfad(zuSpaet), Eingabe(zuSpaet, "Messen", [0m, null]));
        var (_, rechtzeitig) = await Begonnen(c, Mittel(soll: [100m]), normal);
        rechtzeitig = await Put(c, Pfad(rechtzeitig), Eingabe(rechtzeitig, "Einreichen", [100m]));
        uhr.Stelle(2029, 3, 1, 8);
        zuSpaet = await Put(c, Pfad(zuSpaet), Eingabe(zuSpaet, "Messen", [0m, 100m]));
        uhr.Stelle(2029, 3, 2, 8);
        var alt = T(Liste(rechtzeitig, "protokoll", "normale")[0], "kalibrierung");
        await Post(c, $"{P}/{normal}/kalibrierungen", Kopf((await Get(c, $"{P}/{normal}"))["version"]!.GetValue<int>(), "Regel", new(2029, 3, 2)));
        Assert.Contains("überfällig", Fehler(await Put(c, Pfad(zuSpaet), Eingabe(zuSpaet, "Einreichen", [0m, 100m]), HttpStatusCode.BadRequest), "normale"), StringComparison.Ordinal);
        rechtzeitig = await Put(c, Pfad(rechtzeitig), Eingabe(rechtzeitig, "Abschliessen", [100m]));
        var n = Liste(rechtzeitig, "protokoll", "normale").Single();
        Assert.Equal((alt, "2027-02-10", "2029-02-28"), (T(n, "kalibrierung"), T(n, "kalibriertAm"), T(n, "gueltigBis")));
    }

    // ---- Vorgaben ----

    [DatenbankFact]
    public async Task Plan_am_Typ_und_am_Pruefmittel()
    {
        await db.MandantAnlegenAsync("133");
        using var c = db.Client("133");
        async Task<JsonNode> Typ(string s) => (await Get(c, $"{Api}/typen")).AsArray().Single(t => T(t, "schluessel") == s)!.DeepClone();
        var typ = await Typ("MESSSCHIEBER");
        Assert.Equal([0m, 30m, 41.3m, 131.4m], Liste(typ, "plan", "punkte").Select(p => p["soll"]!.GetValue<decimal>()));

        // Ein Typ, den jemand in Stufe 1 geändert hat, trägt keine Vorgabe und behält die ab Werk.
        await db.AusfuehrenAsync($"insert into \"{db.Praefix}pruefmittel\".pruefmitteltyp (id, mandant_nummer, schluessel, bezeichnung, messgroesse, klasse, weg, intervall_monate, einheit, messbereich_von, messbereich_bis, fehlergrenze_fest, gesperrt, regel, version) values (gen_random_uuid(), '133', 'TIEFENMASS', 'Tiefenmaß alt', 'Tiefe', 'Ueberwacht', 'Intern', 6, 'mm', 0, 200, 0.05, false, 'Einfach', 1)");
        Assert.Equal(("Tiefenmaß alt", 4), (T(await Typ("TIEFENMASS"), "bezeichnung"), Liste(await Typ("TIEFENMASS"), "plan", "punkte").Count));

        typ["plan"]!["punkte"] = new JsonArray(new JsonObject { ["soll"] = 25m, ["text"] = "Außenmaß" }, new JsonObject { ["soll"] = 25m, ["text"] = "Innenmaß", ["grenze"] = 0.04m });
        await Put(c, $"{Api}/typen/MESSSCHIEBER", typ);
        Assert.Equal(["Außenmaß", "Innenmaß"], Liste(await Typ("MESSSCHIEBER"), "plan", "punkte").Select(p => T(p, "text")));

        async Task<JsonNode> Abgewiesen(Action<JsonObject> tun)
        {
            var m = Mittel(soll: [10m, 20m]);
            tun(m);
            return await Post(c, P, m, HttpStatusCode.BadRequest);
        }
        Assert.Contains("außerhalb", Fehler(await Abgewiesen(m => m["plan"]!["punkte"]![1]!["soll"] = 301m), "punkt2"), StringComparison.Ordinal);
        Assert.Contains("schon", Fehler(await Abgewiesen(m => m["plan"]!["punkte"]![1]!["soll"] = 10m), "punkt2"), StringComparison.Ordinal);
        Assert.NotEmpty(Fehler(await Abgewiesen(m => m["plan"]!["punkte"]![0]!["grenze"] = 0m), "punkt1"));
        Assert.Contains("Grenze", Fehler(await Abgewiesen(m => m["fehlergrenzeFest"] = null), "punkt1"), StringComparison.Ordinal);
        Assert.NotEmpty(Fehler(await Abgewiesen(m => m["plan"]!["temperaturBis"] = 17m), "temperaturBis"));
        Assert.NotEmpty(Fehler(await Abgewiesen(m => m["plan"]!["normale"] = new JsonArray("MESSSCHIEBER")), "normale"));

        // Ohne Messpunkte: vollständig ist der Stamm dann nicht, und das Tablet sagt, wo es weitergeht.
        var ohne = await Post(c, P, Mittel());
        Assert.Contains("Messpunkte", Liste(ohne, "fehlt").Select(f => f.ToString()));
        Assert.Contains("Messpunkte", Liste(Liste(await Get(c, $"{P}?zustand=Unvollstaendig&nummern={T(ohne, "nummer")}"), "zeilen").Single(), "fehlt").Select(f => f.ToString()));
        Assert.Contains("PM02", T(await Post(c, $"{P}/{T(ohne, "nummer")}/protokoll", new { }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        // Eine Eingabe ohne Plan lässt ihn stehen.
        var mit = await Post(c, P, Mittel(soll: [10m]));
        var stamm = Mittel();
        (stamm["version"], stamm["seriennummer"]) = (1, T(mit, "seriennummer"));
        stamm.Remove("plan");
        Assert.Single(Liste(await Put(c, $"{P}/{T(mit, "nummer")}", stamm), "plan", "punkte"));
    }

    /// <summary>Demodaten: PM-00008 ist mit 0,00 / 50,01 / 100,02 / 200,01 mm eingereicht und lässt sich mit einem Klick bewerten.</summary>
    [DatenbankFact]
    public async Task Demodaten_haben_ein_eingereichtes_Protokoll()
    {
        using var c = Beauftragter();
        var p = await Get(c, $"{P}/PM-00008");
        var v = await Get(c, $"{K}/{T(Liste(p, "vorgaenge").Single(x => T(x, "status") == "Erfasst"), "nummer")}");
        Assert.Equal((0.02m, "Bestanden", "PM-00007"), (D(v, "vorgang", "groessteAbweichung"), T(v, "vorgang", "hinterlassen"), T(Liste(v, "protokoll", "normale").Single(), "nummer")));
        Assert.Empty(Liste(v, "protokoll", "fehlt"));
        Assert.Equal([0, 33, 67, 33], Liste(v, "protokoll", "punkte").Select(x => x["vorgefunden"]!["auslastung"]!.GetValue<int>()));
    }

    /// <summary>Update aus Stufe 1: Prüfmittel, Vorgänge, Meldungen und Typen behalten jeden Wert, und mit ihnen geht es weiter.</summary>
    [DatenbankFact]
    public async Task Update_behaelt_alles_aus_Stufe_1()
    {
        var q = db.Praefix + "alt_";
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = host.Als(Systemrollen.Administrator, "900");
        await Get(c, P);
        string[] tabellen = ["pruefmittel", "kalibriervorgang", "meldung", "pruefmitteltyp"];
        async Task<List<string>> Stand()
        {
            List<string> l = [];
            foreach (var t in tabellen)
            {
                l.Add($"{t} {await db.ZaehleAsync($"select count(*) from \"{q}pruefmittel\".{t}")}");
            }
            return l;
        }
        await Put(c, $"{Api}/typen/WAAGE", (await Get(c, $"{Api}/typen")).AsArray().Single(t => T(t, "schluessel") == "WAAGE")!.DeepClone());
        await using (var scope = Systemkontext.Beginnen(host.Services, "900", "Test"))
        {
            var typ = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name == "TwErp.Pruefmittel").GetTypes().Single(t => t.Name == "PruefmittelDbContext");
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync("20261229074856_Initial");
            var vorher = await Stand();
            Assert.Contains("pruefmittel 9", vorher);
            Assert.Contains("pruefmitteltyp 1", vorher);
            // Prüfsumme über jede Spalte der Stufe 1, Zeile für Zeile.
            foreach (var t in tabellen)
            {
                await db.AusfuehrenAsync($"create table \"{q}pruefmittel\".alt_{t} as select id, to_jsonb(x) as zeile from \"{q}pruefmittel\".{t} x");
            }
            await wanderer.MigrateAsync();
            Assert.Equal(vorher, await Stand());
            foreach (var t in tabellen)
            {
                Assert.Equal(0, await db.ZaehleAsync($"select count(*) from \"{q}pruefmittel\".alt_{t} a join \"{q}pruefmittel\".{t} x using (id) where not to_jsonb(x) @> a.zeile"));
            }
        }
        // Die Regel ist gesetzt, kein leerer Text; ein Vorgang aus Stufe 1 bleibt ein Kopf ohne Protokoll und lässt sich bewerten wie bisher.
        var p = await Get(c, $"{P}/PM-00008");
        Assert.Equal(("Einfach", 0), (T(p, "plan", "regel"), Liste(p, "plan", "punkte").Count));
        var alt = Liste(p, "vorgaenge").Single(x => T(x, "status") == "Erfasst");
        Assert.False(alt["mitProtokoll"]!.GetValue<bool>());
        Assert.Null((await Get(c, $"{K}/{T(alt, "nummer")}"))["protokoll"]);
        await Put(c, $"{K}/{T(alt, "nummer")}", new { version = 1, art = "Regel", weg = "Intern", datum = Heute, pruefer = "Test", vorgefunden = "Bestanden", groessteAbweichung = 0.01m, abschliessen = true });
        Assert.Equal(6, (await Get(c, $"{Api}/typen")).AsArray().Count(t => T(t, "schluessel") is "WAAGE" or "MESSSCHIEBER" or "TIEFENMASS" or "ENDMASS" or "BUEGELMESSSCHRAUBE" or "DICKE_KUNSTSTOFF"));
        // Nachgetragene Messpunkte genügen, um das erste Protokoll zu beginnen.
        p = await Get(c, $"{P}/PM-00001");
        p["plan"]!["punkte"] = new JsonArray(new JsonObject { ["soll"] = 100m });
        await Put(c, $"{P}/PM-00001", p);
        await Post(c, $"{P}/PM-00001/protokoll", new { normal = "PM-00007" }, HttpStatusCode.Created);
    }
}

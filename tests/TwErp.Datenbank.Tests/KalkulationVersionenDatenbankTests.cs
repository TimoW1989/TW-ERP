using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Contracts;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;
using TwErp.Vorgang;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Kalkulation Paket 3 gegen PostgreSQL: Artikel mit Index, strukturierte Materialposition aus dem Stamm, Staffel am Kopf, Freigabe mit
/// eigenem Recht, unveränderliche Versionen, Vertrag und Ereignis, Wiederholteil, Löschschutz und neuer Index.
/// </summary>
public sealed class KalkulationVersionenDatenbankTests(DatenbankFixture db) : IClassFixture<DatenbankFixture>
{
    private const string K = "/api/kalkulation";
    private const string A = "/api/material/artikel";
    private const string V = "/api/material/vorartikel";

    private static readonly string[] NurMitKostenrecht = ["preisEuro", "richtpreisEuro", "preisgrenze", "kostenJeLos", "kostenweg", "herstellkosten"];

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

    private static string T(JsonNode n, string feld) => n[feld]!.GetValue<string>();

    private static decimal D(JsonNode n, string feld) => n[feld]!.GetValue<decimal>();

    /// <summary>Vergleich nach Wert: die Datenbank liefert Zahlen mit anderer Zahl von Nullen am Ende.</summary>
    private static string Kanonisch(JsonNode? n) => n switch
    {
        JsonObject o => "{" + string.Join(',', o.Select(p => $"{p.Key}:{Kanonisch(p.Value)}")) + "}",
        JsonArray a => "[" + string.Join(',', a.Select(Kanonisch)) + "]",
        JsonValue v when v.GetValueKind() == JsonValueKind.Number => v.GetValue<decimal>().ToString("G29", System.Globalization.CultureInfo.InvariantCulture),
        null => "null",
        _ => n.ToJsonString(),
    };

    private static int Version(JsonNode k) => k["version"]!.GetValue<int>();

    private static string Pfad(JsonNode k) => $"{K}/{T(k, "id")}";

    private static async Task<string> Vorartikel(HttpClient c, string zeichnung, string index = "A", string kunde = "Demokunde 10009") =>
        T(await Post(c, V, new { kunde, zeichnungsnummer = zeichnung, index, bezeichnung = "Gleitleiste PE 1000 500×40×20", vorlage = "fraesteil", werkstoff = "PE1000" }, HttpStatusCode.Created), "artikel");

    /// <summary>Gleitleiste, vier je Zuschnitt 520 × 180 aus der 20-mm-Platte 30000001; Gewicht und Preis kommen vom Server.</summary>
    private static Kalkulationsauftrag Gleitleiste(string? artikel, string? index = "A", int menge = 50) => new("Gleitleiste PE 1000", menge, 0m, null,
        [
            new("0010", "Sägen", 10m, 2m, 0m, Arbeitsplatz: "2101", Zeitbezug: Zeitbezug.JeZuschnitt),
            new("0020", "Entgraten", 0m, 0.5m, 30m, 36m),
        ], [new(Einmalkostenart.Vorrichtung, "Vakuumplatte", 200m, Verrechnung.Separat)], [],
        Materialpositionen: [new("", Artikel: "30000001", Laenge: 520m, Breite: 180m, TeileJeZuschnitt: 4)],
        Teil: new Teilbezug(artikel, index), Staffelmengen: [200, 10, 50]);

    private async Task<T> ImMandantAsync<T>(Func<IServiceProvider, Task<T>> aufruf)
    {
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        return await aufruf(scope.ServiceProvider);
    }

    private static async Task RichtpreisAsync(HttpClient c, string werkstoff, decimal preisEuro)
    {
        var zeile = (await Get(c, $"{K}/richtpreise")).AsArray().Single(z => T(z!, "werkstoff") == werkstoff)!;
        await Put(c, $"{K}/richtpreise/{werkstoff}", new { preisEuro, version = Version(zeile) });
    }

    [DatenbankFact]
    public async Task Material_kommt_aus_Artikel_und_Richtpreis_und_die_Staffel_bleibt_am_Kopf()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        await RichtpreisAsync(kalkulator, "PE1000", 5m);
        var artikel = await Vorartikel(kalkulator, "GL-100");
        var k = await Post(kalkulator, K, Gleitleiste(artikel, "a"), HttpStatusCode.Created);

        // Teil: Index in der Schreibweise des Artikels, Kunde und Zeichnung aus dem Artikel.
        var teil = k["auftrag"]!["teil"]!;
        Assert.Equal((artikel, "A", "GL-100", "Demokunde 10009"), (T(teil, "artikel"), T(teil, "index"), T(teil, "zeichnungsnummer"), T(teil, "kunde")));
        Assert.Equal("KW", T(k["teilhinweis"]!, "zerspanungsgruppe"));
        // 520 × 180 × 20 mm × 0,93 g/cm³ = 1 872 cm³ × 0,93 = 1,74096 kg je Zuschnitt, Preis 5 €/kg vom Richtpreis.
        var m = k["auftrag"]!["materialpositionen"]![0]!;
        Assert.Equal((1.74096m, 5m, "Richtpreis", "PE1000", 20m, 0.93m), (D(m, "kgJeZuschnitt"), D(m, "preisEuro"), T(m, "preisherkunft"), T(m, "werkstoff"), D(m, "mass1"), D(m, "dichteGcm3")));
        // 50 / 4 → 13 Zuschnitte × 1,74096 × 5 = 113,1624 €.
        var bedarf = k["ergebnis"]!["material"]![0]!;
        Assert.Equal((13, 113.1624m), (bedarf["zuschnitte"]!.GetValue<int>(), D(bedarf, "kostenJeLos")));

        // Staffel: sortiert, Hauptmenge nicht doppelt, Preise im Schnappschuss gleich der Einzelrechnung.
        Assert.Equal([10, 200], k["auftrag"]!["staffelmengen"]!.AsArray().Select(x => x!.GetValue<int>()));
        var staffel = k["schnappschuss"]!["staffel"]!.AsArray();
        Assert.Equal([10, 50, 200], staffel.Select(x => x!["losgroesse"]!.GetValue<int>()));
        Assert.Equal(D(k["ergebnis"]!, "preisJePreiseinheit"), D(staffel[1]!, "preisJePreiseinheit"));

        // Ein neuer Richtpreis ändert die gesicherte Kalkulation nicht, der Abgleich meldet ihn (B7).
        await RichtpreisAsync(kalkulator, "PE1000", 6m);
        var danach = await Get(kalkulator, Pfad(k));
        Assert.Equal(5m, D(danach["auftrag"]!["materialpositionen"]![0]!, "preisEuro"));
        Assert.True(danach["materialabgleich"]![0]!["abweichung"]!.GetValue<bool>());
        Assert.Equal(k["ergebnis"]!.ToJsonString(), danach["ergebnis"]!.ToJsonString());

        // Vertrieb: Preise und Staffel ja, Kosten, Richtpreis und Preisgrenze nein; KA13 ist zu.
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        var gefiltert = (await Get(vertrieb, Pfad(k))).ToJsonString();
        Assert.Contains("\"positionswert\"", gefiltert, StringComparison.Ordinal);
        Assert.All(NurMitKostenrecht, f => Assert.DoesNotContain($"\"{f}\"", gefiltert, StringComparison.Ordinal));
        await Get(vertrieb, $"{K}/richtpreise", HttpStatusCode.Forbidden);
        // Der Vertrieb kann den Richtpreis auch nicht über eine Proberechnung erfragen.
        await Post(vertrieb, $"{K}/berechnen", Gleitleiste(artikel), HttpStatusCode.BadRequest);
        Assert.DoesNotContain("richtpreisEuro\"", (await Get(vertrieb, $"{K}/materialauswahl")).ToJsonString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Artikel_und_Index_werden_geprueft_ohne_Artikel_nur_ausdruecklich()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        await RichtpreisAsync(kalkulator, "PE1000", 5m);
        async Task Fehler(Kalkulationsauftrag a, string feld, string text)
        {
            var e = await Post(kalkulator, K, a, HttpStatusCode.BadRequest);
            Assert.Contains(text, e["errors"]![feld]![0]!.GetValue<string>(), StringComparison.Ordinal);
        }
        await Fehler(Gleitleiste(null) with { Teil = null }, "artikel", "Der Artikel fehlt");
        await Fehler(Gleitleiste("59999999"), "artikel", "gibt es nicht");
        await Fehler(Gleitleiste("50000001", ""), "index", "fehlt");
        await Fehler(Gleitleiste("50000001", "Z"), "index", "gibt es am Artikel");
        await Fehler(Gleitleiste("30000001", "A"), "artikel", "kein Zeichnungsteil");
        await Fehler(Gleitleiste("50000001") with { Staffelmengen = [.. Enumerable.Range(1, 11)] }, "staffelmengen", "Höchstens 10");
        var ohneBreite = Gleitleiste("50000001");
        await Fehler(ohneBreite with { Materialpositionen = [ohneBreite.Materialpositionen![0] with { Breite = null }] }, "materialpositionen", "Breite des Zuschnitts fehlt");
        await Fehler(ohneBreite with { Materialpositionen = [ohneBreite.Materialpositionen[0] with { Artikel = "30000005", Endstaerke = 18m }] }, "materialpositionen", "pressblank");
        await Fehler(ohneBreite with { Materialpositionen = [ohneBreite.Materialpositionen[0] with { Artikel = "39999999" }] }, "materialpositionen", "gibt es im Stamm nicht");

        // Älterer freigegebener Index ja, gesperrter nein; die bestehende Kalkulation behält ihn (F4).
        var alt = await Post(kalkulator, K, Gleitleiste("50000001", "A"), HttpStatusCode.Created);
        Assert.Equal("C", T(alt["teilhinweis"]!, "neuererIndex"));
        var artikel = (await Get(av, $"{A}?nummer=50000001")).Zeilen()[0]!;
        var indexA = artikel["indizes"]!.AsArray().Single(i => T(i!, "index") == "A")!;
        await Post(av, $"{A}/{T(artikel, "id")}/indizes/{T(indexA, "id")}/sperren", new { version = Version(artikel), grund = "Test" });
        await Fehler(Gleitleiste("50000001", "A"), "index", "gesperrt");
        var weiter = await Put(kalkulator, Pfad(alt), new { version = Version(alt), auftrag = alt["auftrag"] });
        Assert.Equal("Gesperrt", T(weiter["teilhinweis"]!, "indexstatus"));
        Assert.Contains("index", weiter["fassung"]!["freigabehindernisse"]!.AsObject().Select(h => h.Key));

        // Ausdrücklich ohne Artikel: sichern ja, freigeben nein.
        var frei = await Post(kalkulator, K, Gleitleiste(null) with { Teil = new Teilbezug(OhneArtikel: true) }, HttpStatusCode.Created);
        var problem = await Post(kalkulator, $"{Pfad(frei)}/freigeben", new { version = Version(frei) }, HttpStatusCode.BadRequest);
        Assert.Contains("ohne Artikel", problem["errors"]!["artikel"]![0]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Freigegeben_ist_unveraenderlich_und_eine_neue_Version_loest_ab()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        await RichtpreisAsync(kalkulator, "PE1000", 5m);
        var artikel = await Vorartikel(kalkulator, "GL-200");
        var k = await Post(av, K, Gleitleiste(artikel), HttpStatusCode.Created);
        var nummer = k["nummer"]!.GetValue<int>();

        // Eigenes Recht: AV und Vertrieb nicht. Veralteter Stand → 409.
        await Post(av, $"{Pfad(k)}/freigeben", new { version = 1 }, HttpStatusCode.Forbidden);
        await Post(vertrieb, $"{Pfad(k)}/freigeben", new { version = 1 }, HttpStatusCode.Forbidden);
        await Post(kalkulator, $"{Pfad(k)}/freigeben", new { version = 7 }, HttpStatusCode.Conflict);
        Assert.Null(await ImMandantAsync(sp => sp.GetRequiredService<IKalkulationAuskunft>().FreigegebeneAsync(nummer)));
        var frei = await Post(kalkulator, $"{Pfad(k)}/freigeben", new { version = 1 });
        Assert.Equal(("Freigegeben", 1), (T(frei["fassung"]!, "status"), frei["fassung"]!["versionsnummer"]!.GetValue<int>()));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}kalkulation\".ausgang where art = 'kalkulation.kalkulation.freigegeben' and daten->>'nummer' = '{nummer}' and daten->>'version' = '1' and daten->>'artikel' = '{artikel}'"));

        // Unveränderlich über jeden Weg.
        var auftrag = frei["auftrag"]!.DeepClone();
        auftrag["losgroesse"] = 60;
        await Put(kalkulator, Pfad(k), new { version = 2, auftrag }, HttpStatusCode.Conflict);
        await Put(kalkulator, $"{Pfad(k)}/arbeitsgaenge/0010/detail", new { version = 2, detail = (object?)null }, HttpStatusCode.Conflict);
        await Lies(await kalkulator.DeleteAsync(U($"{Pfad(k)}?version=2")), HttpStatusCode.Conflict);
        await Post(kalkulator, $"{Pfad(k)}/verwerfen", new { version = 2, grund = "x" }, HttpStatusCode.Conflict);
        Assert.Equal(frei["schnappschuss"]!.ToJsonString(), (await Get(kalkulator, Pfad(k)))["schnappschuss"]!.ToJsonString());

        // Neue Version: Grund Pflicht, alle Eingaben und derselbe Preis, höchstens eine in Arbeit.
        await Post(av, $"{Pfad(k)}/neue-version", new { version = 2, grund = " " }, HttpStatusCode.BadRequest);
        var neu = await Post(av, $"{Pfad(k)}/neue-version", new { version = 2, grund = "Kunde will 60 Stück" }, HttpStatusCode.Created);
        Assert.Equal((nummer, 2, "InArbeit"), (neu["nummer"]!.GetValue<int>(), neu["fassung"]!["versionsnummer"]!.GetValue<int>(), T(neu["fassung"]!, "status")));
        Assert.Equal(Kanonisch(frei["auftrag"]!), Kanonisch(neu["auftrag"]!));
        Assert.Equal(Kanonisch(frei["ergebnis"]!), Kanonisch(neu["ergebnis"]!));
        Assert.Contains("schon in Arbeit", T(await Post(av, $"{Pfad(k)}/neue-version", new { version = 2, grund = "noch eine" }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        // Liste: eine Zeile je Kalkulation mit der neuesten Version; der Vertrieb sieht, welche gilt.
        var zeile = (await Get(vertrieb, $"{K}?nummer={nummer}")).Zeilen().Single()!;
        Assert.Equal((2, "InArbeit", 1, artikel), (zeile["versionsnummer"]!.GetValue<int>(), T(zeile, "status"), zeile["freigegebeneVersion"]!.GetValue<int>(), T(zeile, "artikel")));
        Assert.Single((await Get(vertrieb, $"{K}?suche=GL-200")).Zeilen());

        var geaendert = await Put(kalkulator, Pfad(neu), new { version = 1, auftrag });
        await Post(kalkulator, $"{Pfad(neu)}/freigeben", new { version = Version(geaendert) });
        var versionen = (await Get(vertrieb, Pfad(neu)))["fassung"]!["versionen"]!.AsArray();
        Assert.Equal([(2, "Freigegeben"), (1, "Abgeloest")], versionen.Select(v => (v!["versionsnummer"]!.GetValue<int>(), T(v, "status"))));
        Assert.Equal("Kunde will 60 Stück", T(versionen[0]!, "aenderungsgrund"));

        // Vertrag: nur freigegebene Stände, die abgelöste bleibt über Nummer und Version lesbar.
        var (aktuell, erste, zuArtikel) = await ImMandantAsync(async sp =>
        {
            var a = sp.GetRequiredService<IKalkulationAuskunft>();
            return (await a.FreigegebeneAsync(nummer), await a.LesenAsync(nummer, 1), await a.ZuArtikelAsync(artikel, "A"));
        });
        Assert.Equal((2, 60, false), (aktuell!.Version, aktuell.Hauptmenge, aktuell.Abgeloest));
        Assert.Equal((1, 50, true), (erste!.Version, erste.Hauptmenge, erste.Abgeloest));
        Assert.Equal([10, 50, 200], erste.Staffel.Select(s => s.Menge));
        Assert.Equal(D(frei["ergebnis"]!, "preisJePreiseinheit"), erste.Staffel[1].PreisJePreiseinheit);
        // Vorrichtung 200 € separat, Zuschlag 10 % laut STANDARD 1.
        Assert.Equal(("Vorrichtung", 220m), (erste.Einmalkosten.Single().Art, erste.Einmalkosten.Single().Angebotswert));
        Assert.Equal([2], zuArtikel.Select(x => x.Version));

        // Verwerfen mit Grund; danach geht wieder eine neue Version.
        var dritte = await Post(kalkulator, $"{Pfad(neu)}/neue-version", new { version = 3, grund = "Preisstand" }, HttpStatusCode.Created);
        await Post(av, $"{Pfad(dritte)}/verwerfen", new { version = 1, grund = "doch nicht" }, HttpStatusCode.Forbidden);
        await Post(kalkulator, $"{Pfad(dritte)}/verwerfen", new { version = 1, grund = "" }, HttpStatusCode.BadRequest);
        await Post(kalkulator, $"{Pfad(dritte)}/verwerfen", new { version = 1, grund = "doch nicht" });
        var vierte = await Post(kalkulator, $"{Pfad(neu)}/neue-version", new { version = 3, grund = "Preisstand" }, HttpStatusCode.Created);
        Assert.Equal(4, vierte["fassung"]!["versionsnummer"]!.GetValue<int>());
        await Lies(await kalkulator.DeleteAsync(U($"{Pfad(vierte)}?version=1")), HttpStatusCode.NoContent);
        // Das Protokoll zeigt die ganze Geschichte der Nummer.
        Assert.Contains("Status", (await Get(kalkulator, $"{Pfad(neu)}/aenderungen")).ToJsonString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Gleichzeitige_Freigabe_und_neue_Version_gewinnt_genau_einer()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        await RichtpreisAsync(kalkulator, "PE1000", 5m);
        var k = await Post(kalkulator, K, Gleitleiste(await Vorartikel(kalkulator, "GL-300")), HttpStatusCode.Created);
        async Task<List<HttpStatusCode>> Zugleich(string aktion, object inhalt) =>
            [.. (await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => kalkulator.PostAsJsonAsync(U($"{Pfad(k)}/{aktion}"), inhalt)))).Select(r => r.StatusCode)];
        var frei = await Zugleich("freigeben", new { version = 1 });
        Assert.Single(frei, HttpStatusCode.OK);
        Assert.Equal(7, frei.Count(s => s == HttpStatusCode.Conflict));
        var neu = await Zugleich("neue-version", new { version = 2, grund = "zugleich" });
        Assert.Single(neu, HttpStatusCode.Created);
        Assert.Equal(7, neu.Count(s => s == HttpStatusCode.Conflict));
    }

    [DatenbankFact]
    public async Task Wiederholteil_schlaegt_die_letzte_Kalkulation_mit_heutigen_Werten_vor()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        await RichtpreisAsync(kalkulator, "PE1000", 5m);
        var artikel = await Vorartikel(kalkulator, "GL-400");
        await Get(kalkulator, $"{K}/wiederholteil?artikel={artikel}", HttpStatusCode.NoContent);
        var k = await Post(kalkulator, K, Gleitleiste(artikel), HttpStatusCode.Created);
        await Post(kalkulator, $"{Pfad(k)}/freigeben", new { version = 1 });
        // Eine spätere in Arbeit verdrängt die freigegebene nicht.
        await Post(kalkulator, K, Gleitleiste(artikel, menge: 7), HttpStatusCode.Created);
        await db.AusfuehrenAsync($"update \"{{p}}kalkulation\".kalkulation set freigegeben_am = now() - interval '100 days' where artikel = '{artikel}' and status = 'Freigegeben'");
        await RichtpreisAsync(kalkulator, "PE1000", 6m);

        var w = await Get(av, $"{K}/wiederholteil?artikel={artikel}&index=B");
        Assert.Equal((k["nummer"]!.GetValue<int>(), 1, 100, 1), (w["nummer"]!.GetValue<int>(), w["versionsnummer"]!.GetValue<int>(), w["alterTage"]!.GetValue<int>(), w["weitere"]!.GetValue<int>()));
        var texte = w["abweichungen"]!.AsArray().Select(x => x!.GetValue<string>()).ToList();
        Assert.Contains(texte, t => t.Contains("Kalkuliert ist Index A, angefragt Index B", StringComparison.Ordinal));
        Assert.Contains(texte, t => t.Contains("Richtpreis 5,00\u00a0€ → 6,00\u00a0€ je kg", StringComparison.Ordinal));
        Assert.Equal((6m, "B"), (D(w["auftrag"]!["materialpositionen"]![0]!, "preisEuro"), T(w["auftrag"]!["teil"]!, "index")));
        // Staffel damals und heute: teureres Material, höherer Preis.
        Assert.Equal([10, 50, 200], w["staffel"]!.AsArray().Select(s => s!["losgroesse"]!.GetValue<int>()));
        Assert.All(w["staffel"]!.AsArray(), s => Assert.True(D(s!, "preisHeute") > D(s!, "preisJePreiseinheit")));
        await Get(vertrieb, $"{K}/wiederholteil?artikel={artikel}", HttpStatusCode.Forbidden);

        // Der Vorschlag lässt sich unverändert sichern und ergibt den genannten Preis.
        var index = w["auftrag"]!.DeepClone();
        index["teil"]!["index"] = "A";
        var neu = await Post(kalkulator, K, index, HttpStatusCode.Created);
        Assert.Equal(D(w["staffel"]![1]!, "preisHeute"), D(neu["ergebnis"]!, "preisJePreiseinheit"));
    }

    [DatenbankFact]
    public async Task Kalkulierter_Artikel_ist_geschuetzt_und_ein_neuer_Index_nennt_die_offenen_Kalkulationen()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        await RichtpreisAsync(kalkulator, "PE1000", 5m);
        var artikel = await Vorartikel(kalkulator, "GL-500");
        async Task<JsonNode> Artikel(string nummer) => (await Get(av, $"{A}?nummer={nummer}")).Zeilen()[0]!;
        var a = await Artikel(artikel);
        await Put(av, $"{V}/{T(a, "id")}", new { version = 1, bezeichnung = "Gleitleiste lang" });
        var auftrag = Gleitleiste(artikel);
        auftrag = auftrag with { Materialpositionen = [.. auftrag.Materialpositionen!, new("", Materialart.Menge, Artikel: "70000001", Einheit: "STK", PreisEuro: 0.3m)] };
        var k = await Post(kalkulator, K, auftrag, HttpStatusCode.Created);
        var kennung = $"Kalkulation {k["nummer"]}/1";

        // Löschen nicht mehr, archivieren nicht, solange eine Version in Arbeit ist.
        Assert.Contains(kennung, T(await Lies(await av.DeleteAsync(U($"{A}/{T(a, "id")}")), HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        async Task<JsonNode> Archivieren() => await Post(av, $"{V}/archivieren", new { artikel = new[] { new { id = T(a, "id"), version = Version(await Artikel(artikel)) } } });
        Assert.Contains(kennung, (await Archivieren())["uebersprungen"]![0]!.GetValue<string>(), StringComparison.Ordinal);
        // Das Einsatzmaterial zählt mit.
        Assert.Contains("Kalkulation", T(await Lies(await av.DeleteAsync(U($"{A}/{T(await Artikel("70000001"), "id")}")), HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);

        // Neuer Index: die Kalkulation meldet ihn, der Artikel nennt die Kalkulation.
        await Post(av, $"{A}/{T(a, "id")}/indizes", new { index = "B", aenderungsgrund = "Länge 510", version = Version(await Artikel(artikel)) });
        Assert.Equal(("B", "InArbeit"), (T((await Get(kalkulator, Pfad(k)))["teilhinweis"]!, "neuererIndex"), T((await Get(kalkulator, Pfad(k)))["teilhinweis"]!, "neuererIndexstatus")));
        var offen = (await Get(vertrieb, $"{A}/{T(a, "id")}/indizes/verwendung")).AsArray().Single()!;
        Assert.Equal((kennung, "A", "in Arbeit", $"KA02 {k["nummer"]}"), (T(offen, "beleg"), T(offen, "index"), T(offen, "stand"), T(offen, "transaktion")));

        // Freigegeben: Beleg ja (kein Löschen), offener Vorgang nein (Archivieren geht).
        await Post(kalkulator, $"{Pfad(k)}/freigeben", new { version = 1 });
        await Lies(await av.DeleteAsync(U($"{A}/{T(a, "id")}")), HttpStatusCode.Conflict);
        Assert.Equal(artikel, (await Archivieren())["archiviert"]![0]!.GetValue<string>());
    }

    [DatenbankFact]
    public async Task Vertrieb_berichtigt_den_eigenen_Vorartikel_nur_bis_zur_ersten_Kalkulation()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        await RichtpreisAsync(kalkulator, "PE1000", 5m);
        var artikel = await Vorartikel(vertrieb, "GL-600");
        async Task<JsonNode> Zeile() => (await Get(vertrieb, $"{V}?nummern={artikel}")).Zeilen().Single()!;
        var z = await Zeile();
        Assert.True(z["berichtigbar"]!.GetValue<bool>());
        await Put(vertrieb, $"{V}/{T(z, "id")}", new { version = 1, bezeichnung = "Gleitleiste kurz" });

        await Post(kalkulator, K, Gleitleiste(artikel), HttpStatusCode.Created);
        Assert.False((await Zeile())["berichtigbar"]!.GetValue<bool>());
        Assert.Contains("schon kalkuliert", T(await Put(vertrieb, $"{V}/{T(z, "id")}", new { version = 2, bezeichnung = "Gleitleiste" }, HttpStatusCode.Conflict), "detail"), StringComparison.Ordinal);
        await Put(kalkulator, $"{V}/{T(z, "id")}", new { version = 2, bezeichnung = "Gleitleiste" });
    }

    [DatenbankFact]
    public async Task Freigabe_meldet_sich_beim_Vertrieb_und_die_naechste_Version_ersetzt_die_Aufgabe()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        using var vertrieb = db.Factory.Als(Systemrollen.Vertrieb);
        using var admin = db.Factory.Als(Systemrollen.Administrator);
        await RichtpreisAsync(kalkulator, "PE1000", 5m);
        var k = await Post(kalkulator, K, Gleitleiste(await Vorartikel(kalkulator, "GL-700")), HttpStatusCode.Created);
        var nummer = k["nummer"]!.GetValue<int>();
        var waechter = db.Factory.Services.GetRequiredService<Fristenwaechter>();
        async Task<List<string>> Aufgaben()
        {
            await waechter.LaufAsync(abgleichen: true);
            return [.. (await Get(vertrieb, $"/api/vorgang/aufgaben?groesse=200&nummern={nummer}")).Zeilen().Select(a => T(a!, "text"))];
        }
        Assert.Empty(await Aufgaben());
        await Post(kalkulator, $"{Pfad(k)}/freigeben", new { version = 1 });
        Assert.Contains($"Kalkulation {nummer}/1 ist freigegeben", Assert.Single(await Aufgaben()), StringComparison.Ordinal);
        Assert.Single(await Aufgaben());
        var neu = await Post(kalkulator, $"{Pfad(k)}/neue-version", new { version = 2, grund = "Preisstand" }, HttpStatusCode.Created);
        await Post(kalkulator, $"{Pfad(neu)}/freigeben", new { version = 1 });
        Assert.Contains($"Kalkulation {nummer}/2 ist freigegeben", Assert.Single(await Aufgaben()), StringComparison.Ordinal);

        // Abschaltbar je Mandant: aus = zurückgezogen.
        var schalter = (await Get(admin, "/api/system/automatiken")).AsArray().Single(a => T(a!, "kennung") == "kalkulation.freigabe.melden")!;
        await Put(admin, "/api/system/automatiken/kalkulation.freigabe.melden", new { aktiv = false, version = Version(schalter) });
        Assert.Empty(await Aufgaben());
    }

    [DatenbankFact]
    public async Task Verschobene_Arbeitsgaenge_behalten_ihre_Saetze_auch_nach_einer_Stammaenderung()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        var auftrag = Gleitleiste(null) with
        {
            Teil = new Teilbezug(OhneArtikel: true),
            Materialpositionen = [],
            Arbeitsgaenge = [new("0010", "Drehen", 5m, 1m, 0m, Arbeitsplatz: "2101"), new("0020", "Laser", 5m, 1m, 0m, Arbeitsplatz: "3101")],
        };
        var k = await Post(kalkulator, K, auftrag, HttpStatusCode.Created);
        var satz = D(k["auftrag"]!["arbeitsgaenge"]![0]!, "maschinensatzEuro");
        await db.AusfuehrenAsync("update \"{p}ressourcen\".arbeitsplatz set maschinenstundensatz_euro = maschinenstundensatz_euro + 7 where nummer = '2101'");
        try
        {
            var neu = k["auftrag"]!.DeepClone();
            var liste = neu["arbeitsgaenge"]!.AsArray();
            var (erster, zweiter) = (liste[0]!.DeepClone(), liste[1]!.DeepClone());
            (erster["nummer"], zweiter["nummer"]) = ("0020", "0010");
            neu["arbeitsgaenge"] = new JsonArray(zweiter, erster);
            var danach = await Put(kalkulator, Pfad(k), new { version = 1, auftrag = neu });
            Assert.Equal(("2101", satz), (T(danach["auftrag"]!["arbeitsgaenge"]![1]!, "arbeitsplatz"), D(danach["auftrag"]!["arbeitsgaenge"]![1]!, "maschinensatzEuro")));
            Assert.Equal(D(k["ergebnis"]!, "verkaufspreisExakt"), D(danach["ergebnis"]!, "verkaufspreisExakt"));
        }
        finally
        {
            await db.AusfuehrenAsync("update \"{p}ressourcen\".arbeitsplatz set maschinenstundensatz_euro = maschinenstundensatz_euro - 7 where nummer = '2101'");
        }
    }

    [DatenbankFact]
    public async Task Richtpreis_wird_geprueft_protokolliert_und_ist_nur_fuer_den_Kalkulator_aenderbar()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        const string P = $"{K}/richtpreise/POM-C";
        await Put(av, P, new { preisEuro = 4m, version = 0 }, HttpStatusCode.Forbidden);
        await Put(kalkulator, P, new { preisEuro = 0m, version = 0 }, HttpStatusCode.BadRequest);
        await Put(kalkulator, P, new { preisEuro = 4m, stand = "2099-01-01", version = 0 }, HttpStatusCode.BadRequest);
        await Put(kalkulator, $"{K}/richtpreise/GIBTSNICHT", new { preisEuro = 4m, version = 0 }, HttpStatusCode.NotFound);
        var z = await Put(kalkulator, P, new { preisEuro = 7.35m, stand = "2026-01-15", version = 0 });
        Assert.Equal((1, true), (Version(z), z["alt"]!.GetValue<bool>()));
        await Put(kalkulator, P, new { preisEuro = 8m, version = 0 }, HttpStatusCode.Conflict);
        await Put(kalkulator, P, new { preisEuro = (decimal?)null, version = 1 });
        Assert.Null((await Get(av, $"{K}/richtpreise")).AsArray().Single(x => T(x!, "werkstoff") == "POM-C")!["richtpreisEuro"]);
        Assert.Contains("7.35", (await Get(av, $"{P}/aenderungen")).ToJsonString(), StringComparison.Ordinal);
    }

    [DatenbankFact]
    public async Task Rechenhilfe_Oberflaeche_und_Teileauswahl_liefern_was_die_Kalkulation_uebernimmt()
    {
        using var kalkulator = db.Factory.Als(Systemrollen.Kalkulator);
        Assert.Equal(0.0616m, D(await Post(kalkulator, $"{K}/oberflaeche", new { form = "Quader", laenge = 500, breite = 40, hoehe = 20 }), "oberflaecheM2"));
        var teil = (await Get(kalkulator, $"{K}/teile?suche=Halteplatte")).AsArray().Single()!;
        Assert.Equal(("50000005", "Vorartikel", "B", 0.36m, "N1"), (T(teil, "nummer"), T(teil, "status"), T(teil, "indexVorschlag"), D(teil, "stueckgewichtKg"), T(teil, "zerspanungsgruppe")));
        var platte = (await Get(kalkulator, $"{K}/teile?nummer=30000001")).AsArray().Single()!;
        Assert.Equal(("Platte", 20m, "Gehobelt"), (T(platte, "form"), D(platte["masse"]!, "mass1"), T(platte, "oberflaeche")));
        Assert.Contains((await Get(kalkulator, $"{K}/materialauswahl"))["formen"]!.AsArray(), f => T(f!, "form") == "Platte");
    }
}

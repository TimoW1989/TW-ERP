using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Kalkulation ohne Anfrage (KA01) direkt ins Angebot. Preise von Hand wie in <see cref="Kalkuliert"/>.</summary>
public sealed partial class AngebotDatenbankTests
{
    private static readonly int[] AndereMengen = [10, 100];

    /// <summary>Kalkulation zum Artikel der Anfrage, aber nicht aus ihr; ohne <paramref name="artikel"/> bleibt das Teil ohne Zuordnung.</summary>
    private static Task<JsonNode> Frei(HttpClient c, JsonNode? artikel, string? kunde, int[]? mengen = null) => Post(c, K, new
    {
        bezeichnung = "Freie Buchse",
        losgroesse = 50,
        materialeinzelkostenJeStueck = 1m,
        arbeitsgaenge = new[] { new { nummer = "0010", bezeichnung = "Drehen", ruestzeitMin = 30m, stueckzeitMin = 1m, maschinensatzEuro = 30m, lohnsatzEuro = 30m } },
        einmalkosten = new[] { new { art = "Werkzeug", bezeichnung = "Formdrehmeißel", betragEuro = 120m, verrechnung = "Separat" } },
        saetze = Array.Empty<object>(),
        preiseinheit = 1,
        teil = new { artikel = T(artikel, "artikel"), index = T(artikel, "index"), zeichnungsnummer = T(artikel, "zeichnungsnummer"), kunde, ohneArtikel = artikel is null },
        staffelmengen = mengen ?? Mengen,
    }, HttpStatusCode.Created);

    /// <summary>10 Stk 66,77, 50 Stk 5 × 35,22 = 176,10, 200 Stk 20 × 29,31 = 586,20 €, Werkzeug 120 + 10 % = 132 €.</summary>
    [DatenbankFact]
    public async Task Freie_Kalkulation_wird_ein_Angebot_und_eine_Position()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var teil = Pos(await Anfrage(vertrieb, "100001", "FK"), 1);
        var k = await Frei(kalkulator, teil, "Freitext GmbH");
        var nummer = I(k, "nummer");

        var fehler = await Post(vertrieb, V, new { kalkulation = nummer, partner = "100002" }, HttpStatusCode.BadRequest);
        Assert.Contains("noch nicht freigegeben. In KA02 freigeben", fehler.ToJsonString(), StringComparison.Ordinal);
        Assert.Contains("gibt es nicht", (await Post(vertrieb, V, new { kalkulation = 999_999_999, partner = "100002" }, HttpStatusCode.BadRequest)).ToJsonString(), StringComparison.Ordinal);
        var lose = await Frei(kalkulator, null, null);
        Assert.Contains("Artikel oder Vorartikel eintragen und freigeben", (await Post(vertrieb, V, new { kalkulation = I(lose, "nummer"), partner = "100002" }, HttpStatusCode.BadRequest)).ToJsonString(), StringComparison.Ordinal);

        k = await Freigeben(kalkulator, k);
        // Ohne Angabe gilt der Kunde der Kalkulation, hier nur ein Name.
        var a = await Post(vertrieb, V, new { kalkulation = nummer }, HttpStatusCode.Created);
        Assert.Equal((null, "Freitext GmbH", null), (T(a, "partner"), T(a, "kunde"), a["anfrage"]));
        a = await Post(vertrieb, V, new { kalkulation = nummer, partner = "100002" }, HttpStatusCode.Created);
        var positionen = Liste(a, "positionen");
        Assert.Equal(["Kalkulation 10", "Einmalkosten 20"], positionen.Select(p => $"{T(p, "art")} {I(p, "nummer")}"));
        Assert.Equal(("Freie Buchse", T(teil, "artikel"), "A", "FK-1", nummer, 1), (T(positionen[0], "bezeichnung"), T(positionen[0], "artikel"), T(positionen[0], "index"), T(positionen[0], "zeichnungsnummer"), I(positionen[0], "kalkulation"), I(positionen[0], "kalkulationsversion")));
        Assert.Equal([(10m, 66.77m), (50m, 176.10m), (200m, 586.20m)], Liste(positionen[0], "mengen").Select(z => (D(z, "menge"), D(z, "wert"))));
        Assert.Equal((T(positionen[0], "id"), 132.00m), (T(positionen[1], "bezug"), D(Zeile(a, 1), "wert")));
        Assert.Null(positionen[0]["anfrageposition"]);

        // Als Position in einen vorhandenen Entwurf; nur einmal.
        var b = await Telefon(vertrieb, "100001", Zuschnitt([1]));
        var ziele = await Get(vertrieb, $"/api/angebot/kalkulationen/{nummer}/ziele?partner=100001");
        Assert.Contains(T(b, "nummer"), Liste(ziele, "entwuerfe").Select(z => T(z, "nummer")));
        Assert.Empty(Liste(await Get(vertrieb, $"/api/angebot/kalkulationen/{nummer}/ziele"), "entwuerfe"));
        Assert.Contains("eintragen und freigeben", T(await Get(vertrieb, $"/api/angebot/kalkulationen/{I(lose, "nummer")}/ziele"), "grund"), StringComparison.Ordinal);
        b = await Post(vertrieb, Pfad(b) + "/kalkulation", new { version = I(b, "version"), kalkulation = nummer });
        Assert.DoesNotContain(T(b, "nummer"), Liste(await Get(vertrieb, $"/api/angebot/kalkulationen/{nummer}/ziele?partner=100001"), "entwuerfe").Select(z => T(z, "nummer")));
        Assert.Equal(["Zuschnitt 10", "Kalkulation 20", "Einmalkosten 30"], Liste(b, "positionen").Select(p => $"{T(p, "art")} {I(p, "nummer")}"));
        Assert.Contains("schon in Position 20", (await Post(vertrieb, Pfad(b) + "/kalkulation", new { version = I(b, "version"), kalkulation = nummer }, HttpStatusCode.Conflict)).ToJsonString(), StringComparison.Ordinal);
        await Post(vertrieb, Pfad(b) + "/kalkulation", new { version = I(b, "version") - 1, kalkulation = nummer }, HttpStatusCode.Conflict);
        // Sichern vom Bildschirm behält sie samt Preis.
        b = await Put(vertrieb, Pfad(b), Eingabe(b));
        Assert.Equal(176.10m, D(Liste(Liste(b, "positionen")[1], "mengen")[1], "wert"));

        // Neue Fassung mit 2 min: derselbe Hinweis wie bei Positionen aus der Anfrage, 66,77 → 79,91; ein Klick übernimmt.
        await NeueFassung(kalkulator, k, 2m);
        a = await Get(vertrieb, Pfad(a));
        Assert.Equal("neuere Version 2 verfügbar, Preis 66,77 → 79,91 und 2 weitere", T(Liste(a, "positionen")[0]["neuer"], "text"));
        a = await Post(vertrieb, $"{Pfad(a)}/positionen/{T(Liste(a, "positionen")[0], "id")}/neue-kalkulation", new { version = I(a, "version") });
        Assert.Equal((79.91m, 2), (D(Zeile(a), "preis"), I(Liste(a, "positionen")[0], "kalkulationsversion")));
    }

    /// <summary>Mengen der neuen Fassung treten an die Stelle der alten, solange niemand andere gewählt hat. 100 Stk: (108 + 130) × 1,15 × 1,12 ÷ 0,98 = 312,80 €.</summary>
    [DatenbankFact]
    public async Task Neue_Staffel_der_freien_Kalkulation_kommt_mit_es_sei_denn_der_Vertrieb_hat_eigene_Mengen()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var k = await Freigeben(kalkulator, await Frei(kalkulator, Pos(await Anfrage(vertrieb, "100001", "FS"), 1), null));
        var a = await Post(vertrieb, V, new { kalkulation = I(k, "nummer"), partner = "100001" }, HttpStatusCode.Created);
        var b = await Post(vertrieb, V, new { kalkulation = I(k, "nummer"), partner = "100002" }, HttpStatusCode.Created);
        var e = Eingabe(b);
        Liste(Liste(e, "positionen")[0], "mengen")[2]!.Parent!.AsArray().RemoveAt(2);
        b = await Put(vertrieb, Pfad(b), e);
        var v = await Post(kalkulator, $"{K}/{T(k, "id")}/neue-version", new { version = I(await Get(kalkulator, $"{K}/{T(k, "id")}"), "version"), grund = "Andere Mengen" }, HttpStatusCode.Created);
        var auftrag = v["auftrag"]!.DeepClone();
        auftrag["staffelmengen"] = new JsonArray([.. AndereMengen.Select(m => (JsonNode)m)]);
        await Freigeben(kalkulator, await Put(kalkulator, $"{K}/{T(v, "id")}", new { version = I(v, "version"), auftrag }));
        async Task<JsonNode> Uebernehmen(JsonNode x) => await Post(vertrieb, $"{Pfad(x)}/positionen/{T(Liste(x, "positionen")[0], "id")}/neue-kalkulation", new { version = I(x, "version") });
        a = await Uebernehmen(a);
        Assert.Contains((100m, 312.80m), Liste(Liste(a, "positionen")[0], "mengen").Select(z => (D(z, "menge"), D(z, "wert"))));
        Assert.DoesNotContain(200m, Liste(Liste(a, "positionen")[0], "mengen").Select(z => D(z, "menge")));
        b = await Uebernehmen(b);
        Assert.Equal([10m, 50m], Liste(Liste(b, "positionen")[0], "mengen").Select(z => D(z, "menge")));
    }

    [DatenbankFact]
    public async Task Dieselbe_Kalkulation_zweimal_fragt_nach_und_nennt_die_Anfrage()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var mappe = await Anfrage(vertrieb, "100001", "FZ");
        var k = await Kalkuliert(kalkulator, mappe);
        var frage = await Post(vertrieb, V, new { kalkulation = I(k, "nummer") }, HttpStatusCode.Conflict);
        Assert.Contains($"offenen Anfrage {I(mappe, "nummer")}", Liste(frage, "warnungen").Single().ToString(), StringComparison.Ordinal);

        var frei = await Freigeben(kalkulator, await Frei(kalkulator, Pos(mappe, 1), null));
        var eingabe = new { kalkulation = I(frei, "nummer"), partner = "100001" };
        var antworten = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => vertrieb.PostAsJsonAsync(U(V), eingabe)));
        Assert.Single(antworten, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, antworten.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        frage = await Post(vertrieb, V, eingabe, HttpStatusCode.Conflict);
        Assert.Contains("schon in Angebot 2", Liste(frage, "warnungen").Single().ToString(), StringComparison.Ordinal);
        await Post(vertrieb, V, new { eingabe.kalkulation, eingabe.partner, trotzdem = true }, HttpStatusCode.Created);
    }

    /// <summary>Verkaufspreis ungerundet je Stück: 176,1143 ÷ 50 = 3,522286; Selbstkosten und Herstellkosten stehen auch in keiner Suche.</summary>
    [DatenbankFact]
    public async Task Ohne_Recht_auf_Kosten_kommen_keine_Kosten_ueber_Suche_und_Angebot()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var k = await Freigeben(kalkulator, await Frei(kalkulator, Pos(await Anfrage(vertrieb, "100001", "FG"), 1), null));
        var suche = await Get(vertrieb, $"{K}?suche={I(k, "nummer")}");
        Assert.Equal(1, I(Liste(suche, "zeilen").Single(z => I(z, "nummer") == I(k, "nummer")), "freigegebeneVersion"));
        Assert.Contains("herstellkostenJeStueck", (await Get(kalkulator, $"{K}?suche={I(k, "nummer")}")).ToJsonString(), StringComparison.Ordinal);
        var a = await Post(vertrieb, V, new { kalkulation = I(k, "nummer"), partner = "100001" }, HttpStatusCode.Created);
        var kopie = await Kopievorschau(vertrieb, a);
        foreach (var text in new[] { suche.ToJsonString(), a.ToJsonString(), kopie.ToJsonString() })
        {
            foreach (var verboten in new[] { "herstellkosten", "selbstkosten", "preisgrenze", "ungerundet", "exakt", "grundpreis", "zuschlagssatz", "verkaufspreisJeStueck", "3.5222", "3.522286" })
            {
                Assert.DoesNotContain(verboten, text, StringComparison.OrdinalIgnoreCase);
            }
        }
        // Wer keine Kalkulationen sehen darf, übernimmt auch keine.
        using var ohne = db.Factory.MitBerechtigungen("angebot.angebot.sehen", "angebot.angebot.anlegen", "angebot.angebot.aendern");
        await Post(ohne, V, new { kalkulation = I(k, "nummer"), partner = "100001" }, HttpStatusCode.Forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, (await ohne.GetAsync(U($"/api/angebot/kalkulationen/{I(k, "nummer")}/ziele"))).StatusCode);
        var b = await Telefon(vertrieb, "100001", Zuschnitt([1]));
        await Post(ohne, Pfad(b) + "/kalkulation", new { version = I(b, "version"), kalkulation = I(k, "nummer") }, HttpStatusCode.Forbidden);
        await Post(kalkulator, V, new { kalkulation = I(k, "nummer"), partner = "100001" }, HttpStatusCode.Forbidden);
    }
}

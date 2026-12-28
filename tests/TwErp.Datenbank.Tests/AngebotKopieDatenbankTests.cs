using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Angebot kopieren und offene Positionen übernehmen. Preise von Hand wie in <see cref="Kalkuliert"/> und <see cref="Zuschnitt"/>.</summary>
public sealed partial class AngebotDatenbankTests
{
    private static readonly int[] NurTeil = [10];
    private static readonly int[] MitRest = [10, 20, 30];
    private static readonly int[] Unbekannte = [999];

    private static Task<JsonNode> Kopievorschau(HttpClient c, JsonNode a, object? eingabe = null, HttpStatusCode erwartet = HttpStatusCode.OK) => Post(c, Pfad(a) + "/kopie/vorschau", eingabe ?? new { }, erwartet);

    private static Task<JsonNode> Kopieren(HttpClient c, JsonNode a, JsonNode vorschau, string? art = null, int[]? positionen = null, string? partner = null, bool handpreise = false, HttpStatusCode erwartet = HttpStatusCode.Created) =>
        Post(c, Pfad(a) + "/kopie", new { art = art ?? T(vorschau, "art"), positionen, partner, handpreise, version = I(vorschau, "version"), schluessel = T(vorschau, "schluessel") }, erwartet);

    private static string Mengentext(JsonNode position) => string.Join('|', Liste(position, "mengen").Select(z => $"{D(z, "menge").ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}: {z["altpreis"] ?? "-"} -> {z["preis"] ?? "-"} ({z["aenderung"] ?? "-"})"));

    private static async Task<JsonNode> NeueFassung(HttpClient c, JsonNode k, decimal minuten)
    {
        var v = await Post(c, $"{K}/{T(k, "id")}/neue-version", new { version = I(await Get(c, $"{K}/{T(k, "id")}"), "version"), grund = "Zeit gemessen" }, HttpStatusCode.Created);
        var auftrag = v["auftrag"]!.DeepClone();
        auftrag["arbeitsgaenge"]![0]!["stueckzeitMin"] = minuten;
        return await Freigeben(c, await Put(c, $"{K}/{T(v, "id")}", new { version = I(v, "version"), auftrag }));
    }

    /// <summary>
    /// Fassung 2 mit 2 min je Stück: 10 Stk 79,9086 → 79,91 je 10 (+19,7 %); 50 Stk (54 + 130) × 1,3142857 = 241,8286 → 48,37 je 10, gegen 34,16 sind das +41,6 %; 200 Stk 849,0286 → 42,45 (+44,8 %).
    /// Mit dem alten Nachlass von 3 %: 48,37 × 0,97 = 46,9189 → 46,92 (+37,4 %).
    /// </summary>
    [DatenbankFact]
    public async Task Kopie_holt_Preise_neu_zeigt_die_alten_daneben_und_laesst_das_alte_Angebot_wie_es_ist()
    {
        var (a, anfrage, k) = await Fertig("KP");
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var e = Eingabe(a);
        Liste(Liste(e, "positionen")[0], "mengen")[1]["nachlass"] = 3m;
        Liste(e, "positionen")[0]["kundenSachnummer"] = "SN-1";
        a = await Ausgeben(vertrieb, await Put(vertrieb, Pfad(a), e));
        await NeueFassung(kalkulator, k, 2m);
        var vorher = (await Get(vertrieb, Pfad(a))).ToJsonString();

        var v = await Kopievorschau(vertrieb, a);
        Assert.Equal(("Alles", false, true, 1, true), (T(v, "art"), v["offeneMoeglich"]!.GetValue<bool>(), v["gleicherKunde"]!.GetValue<bool>(), I(v, "handpreise"), v["darfHandpreise"]!.GetValue<bool>()));
        var teil = Liste(v, "positionen")[0];
        Assert.Equal("10: 66.77 -> 79.91 (19.7)|50: 34.16 -> 48.37 (41.6)|200: 29.31 -> 42.45 (44.8)", Mengentext(teil));
        Assert.Contains("Fassung 1 → 2", string.Join(' ', Liste(teil, "hinweise")), StringComparison.Ordinal);
        Assert.Equal("3 % Nachlass", T(Liste(teil, "mengen")[1], "handpreis")!.Replace('\u00a0', ' '));
        Assert.Equal((10, 132.00m, 0m), (I(Liste(v, "positionen")[1], "teil"), D(Liste(Liste(v, "positionen")[1], "mengen")[0], "preis"), D(Liste(Liste(v, "positionen")[1], "mengen")[0], "aenderung")));
        Assert.Contains(Liste(v, "hinweise"), h => h.ToString().Contains("bleibt offen", StringComparison.Ordinal));
        var mit = await Kopievorschau(vertrieb, a, new { handpreise = true });
        Assert.Equal("50: 34.16 -> 46.92 (37.4)", Mengentext(Liste(mit, "positionen")[0]).Split('|')[1]);
        // Die Vorschau legt nichts an.
        Assert.Equal(vorher, (await Get(vertrieb, Pfad(a))).ToJsonString());

        var neu = await Kopieren(vertrieb, a, v);
        Assert.Equal(("Entwurf", 1, null, null, "100001"), (T(neu, "status"), I(neu, "versionsnummer"), neu["anfrage"], T(neu, "kundenreferenz"), T(neu, "partner")));
        Assert.NotEqual(T(a, "nummer"), T(neu, "nummer"));
        Assert.Equal((T(a, "nummer"), 1, "Alles"), (T(neu["herkunft"], "nummer"), I(neu["herkunft"]!, "versionsnummer"), T(neu["herkunft"], "art")));
        var zeilen = Liste(Liste(neu, "positionen")[0], "mengen");
        Assert.Equal([79.91m, 241.85m, 849.00m], zeilen.Select(z => D(z, "wert")));
        Assert.Equal((34.16m, 10, "EUR", 41.6m), (D(zeilen[1]["altpreis"]!, "preis"), I(zeilen[1]["altpreis"]!, "preiseinheit"), T(zeilen[1]["altpreis"], "waehrung"), D(zeilen[1]["altpreis"]!, "aenderung")));
        Assert.Equal((2, "SN-1", T(Liste(neu, "positionen")[0], "id")), (I(Liste(neu, "positionen")[0], "kalkulationsversion"), T(Liste(neu, "positionen")[0], "kundenSachnummer"), T(Liste(neu, "positionen")[1], "bezug")));

        // Am alten kommt nur der Verweis dazu; Inhalt, Stand und Version bleiben.
        var alt = (await Get(vertrieb, Pfad(a))).AsObject();
        Assert.Equal((T(neu, "nummer"), "Entwurf"), (T(Liste(alt, "kopien").Single(), "nummer"), T(Liste(alt, "kopien").Single(), "status")));
        alt["kopien"] = new JsonArray();
        Assert.Equal(vorher, alt.ToJsonString());

        // Andere Menge: Der alte Preis gehört nicht mehr dazu. Der Vergleich steht nie im Beleg.
        e = Eingabe(neu);
        Liste(Liste(e, "positionen")[0], "mengen")[0]["menge"] = 11;
        neu = await Put(vertrieb, Pfad(neu), e);
        zeilen = Liste(Liste(neu, "positionen")[0], "mengen");
        Assert.Equal((null, 34.16m), (zeilen[0]["altpreis"], D(zeilen[1]["altpreis"]!, "preis")));
        Assert.DoesNotContain("34,16", await Pdftext(vertrieb, neu), StringComparison.Ordinal);
        Assert.Equal(I(anfrage, "nummer"), I(a, "anfrage"));
    }

    /// <summary>Zuschnitt 1000 × 625 × 20: Kunde 100001 zahlt 11,625 × 6,50 = 75,56, Kunde 100002 die Liste, 79,05: 3,49 ÷ 75,56 = +4,6 %. Kunde 100007 bekommt englische Belege.</summary>
    [DatenbankFact]
    public async Task Fuer_einen_anderen_Kunden_gelten_dessen_Preise_Sprache_und_Bedingungen()
    {
        using var vertrieb = await Vertrieb();
        var zuschnitt = Zuschnitt([1]);
        zuschnitt["kundenSachnummer"] = "ALT-4711";
        var frei = new JsonObject { ["art"] = "Frei", ["bezeichnung"] = "Montage", ["preisgrund"] = "Schätzung", ["lieferzeitAt"] = 8, ["mengen"] = new JsonArray(new JsonObject { ["menge"] = 1, ["preis"] = 12m }) };
        var a = await Telefon(vertrieb, "100001", zuschnitt, frei);
        Assert.Equal(75.56m, D(Zeile(a), "preis"));

        var v = await Kopievorschau(vertrieb, a, new { partner = "100002" });
        Assert.Equal((false, "100002", null), (v["gleicherKunde"]!.GetValue<bool>(), T(v, "partner"), v["sperre"]));
        Assert.Equal("1: 75.56 -> 79.05 (4.6)", Mengentext(Liste(v, "positionen")[0]));
        Assert.Equal(("1: 12.00 -> - (-)", "Preis neu angeben."), (Mengentext(Liste(v, "positionen")[1]), T(Liste(Liste(v, "positionen")[1], "mengen")[0], "hinweis")));
        Assert.Contains("Lieferzeit neu angeben (bisher 8 Arbeitstage).", Liste(Liste(v, "positionen")[1], "hinweise").Select(h => h.ToString()));
        var neu = await Kopieren(vertrieb, a, v, partner: "100002");
        Assert.Equal((79.05m, null, null), (D(Zeile(neu), "preis"), T(Liste(neu, "positionen")[0], "kundenSachnummer"), Zeile(neu, 1)["preis"]));
        Assert.Equal((null, null), (T(Liste(neu, "positionen")[1], "preisgrund"), Liste(neu, "positionen")[1]["lieferzeitAt"]));
        Assert.DoesNotContain("ALT-4711", neu.ToJsonString(), StringComparison.Ordinal);
        Assert.NotEqual(T(a, "anschrift"), T(neu, "anschrift"));
        Assert.Contains(Hinweise(neu), h => h.StartsWith("Fehlt: Preis fehlt bei Position 20", StringComparison.Ordinal));

        // Mit Preisen von Hand kommt auch der freie Preis samt Grund mit und zählt für die Freigabegrenzen.
        neu = await Kopieren(vertrieb, a, await Kopievorschau(vertrieb, a, new { partner = "100007", handpreise = true }), partner: "100007", handpreise: true);
        Assert.Equal((12m, "Schätzung", "en"), (D(Zeile(neu, 1), "preis"), T(Liste(neu, "positionen")[1], "preisgrund"), T(neu, "sprache")));
        Assert.Equal(1, neu["abweichung"]!["ohneKalkulation"]!.GetValue<int>());

        await Kopievorschau(vertrieb, a, new { partner = "199999" }, HttpStatusCode.BadRequest);
        var name = await Kopievorschau(vertrieb, a, new { kunde = "Neuer Anrufer" });
        Assert.Equal((null, "Neuer Anrufer", "1: 75.56 -> 79.05 (4.6)"), (T(name, "partner"), T(name, "kunde"), Mengentext(Liste(name, "positionen")[0])));
    }

    /// <summary>
    /// Kunde 100002: Zuschnitt 10 Stk (72,08 je Stück), bestellt sind 4 zu 79,05. Bleiben 6 Stk: 69,75 kg liegen unter 100 kg, also 79,05 je Stück, +9,7 % gegen 72,08. Der Lagerartikel (10 × 14,50) ist nicht bestellt.
    /// </summary>
    [DatenbankFact]
    public async Task Offene_Positionen_nach_Teilbestellung_die_Restmenge_nur_als_Vorschlag()
    {
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, "100002", Zuschnitt([10]), new() { ["art"] = "Artikel", ["artikel"] = "40000001", ["mengen"] = Stueck(10) }, new() { ["art"] = "Text", ["bezeichnung"] = "Hinweis" });
        a = await Ausgeben(vertrieb, a);
        Assert.False((await Kopievorschau(vertrieb, a))["offeneMoeglich"]!.GetValue<bool>());
        await Kopieren(vertrieb, a, await Kopievorschau(vertrieb, a, new { art = "Offene" }), "Offene", Unbekannte, erwartet: HttpStatusCode.BadRequest);
        var positionen = new[] { new { position = 10, menge = 4 } };
        var warnungen = Liste(await Post(vertrieb, Pfad(a) + "/annahme/pruefen", new { positionen }), "warnungen").Select(w => T(w, "schluessel")).Append("sperre").ToList();
        a = await Post(vertrieb, Pfad(a) + "/annahme", new { version = I(a, "version"), bestellnummer = "B-K1", bestelldatum = Heute(), positionen, restgrund = "Termin", entscheidung = "abgestimmt", geseheneWarnungen = warnungen });
        Assert.Equal(("TeilweiseAngenommen", true), (T(a, "status"), a["restpositionen"]!.GetValue<bool>()));

        // Ohne Angabe schlägt die Vorschau gleich die offenen Positionen vor.
        var v = await Kopievorschau(vertrieb, a);
        var p = Liste(v, "positionen");
        Assert.Equal("Offene", T(v, "art"));
        Assert.Equal(["10 False 4 von 10 sind bestellt", "20 True ", "30 False Text"], p.Select(x => $"{x["nummer"]} {x["uebernehmen"]!.GetValue<bool>()} {T(x, "grund")}"));
        Assert.Equal("6: 72.08 -> 79.05 (9.7)", Mengentext(p[0]));
        var neu = await Kopieren(vertrieb, a, v);
        Assert.Equal((145.00m, 10, "40000001"), (D(Zeile(neu), "wert"), I(Liste(neu, "positionen").Single(), "nummer"), T(Liste(neu, "positionen")[0], "artikel")));

        v = await Kopievorschau(vertrieb, a);
        Assert.Contains(Liste(v, "hinweise"), h => h.ToString().Contains($"schon in Angebot {T(neu, "nummer")}", StringComparison.Ordinal));
        neu = await Kopieren(vertrieb, a, v, positionen: MitRest);
        Assert.Equal((3, 6m, 474.30m), (Liste(neu, "positionen").Count, D(Zeile(neu), "menge"), D(Zeile(neu), "wert")));
        Assert.Equal(2, Liste(await Get(vertrieb, Pfad(a)), "kopien").Count);
    }

    [DatenbankFact]
    public async Task Offene_nach_Teilabsage_bleiben_bei_ihrer_Anfrage()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var mappe = await Anfrage(vertrieb, "100001", "KT", 2);
        await Kalkuliert(kalkulator, mappe);
        await Kalkuliert(kalkulator, mappe, 2);
        var a = await Ausgeben(vertrieb, await Anlegen(vertrieb, mappe));
        a = await Post(vertrieb, Pfad(a) + "/absage", new { version = I(a, "version"), grund = "Preis", positionen = NurTeil });
        var neu = await Kopieren(vertrieb, a, await Kopievorschau(vertrieb, a));
        Assert.Equal((I(mappe, "nummer"), "AN-KT", "Offene"), (I(neu, "anfrage"), T(neu, "kundenreferenz"), T(neu["herkunft"], "art")));
        Assert.Equal(["Kalkulation 10", "Einmalkosten 20"], Liste(neu, "positionen").Select(x => $"{T(x, "art")} {I(x, "nummer")}"));
        Assert.DoesNotContain(Hinweise(neu), h => h.Contains("der Anfrage", StringComparison.Ordinal));
        // Eine neue Version des neuen behält den Verweis.
        neu = await Ausgeben(vertrieb, neu);
        neu = await Post(vertrieb, Pfad(neu) + "/version", new { version = I(neu, "version") }, HttpStatusCode.Created);
        Assert.Equal(T(a, "nummer"), T(neu["herkunft"], "nummer"));
        Assert.Equal(2, I(Liste(await Get(vertrieb, Pfad(a)), "kopien").Single(), "versionsnummer"));
    }

    [DatenbankFact]
    public async Task Doppelklick_beim_Kopieren_ergibt_ein_Angebot()
    {
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, "100002", Zuschnitt([1]));
        var v = await Kopievorschau(vertrieb, a);
        var eingabe = new { art = "Alles", version = I(v, "version"), schluessel = T(v, "schluessel") };
        var antworten = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => vertrieb.PostAsJsonAsync(U(Pfad(a) + "/kopie"), eingabe)));
        Assert.Single(antworten, r => r.StatusCode == HttpStatusCode.Created);
        List<string?> nummern = [];
        foreach (var r in antworten)
        {
            nummern.Add(T(await Lies(r, r.StatusCode == HttpStatusCode.Created ? HttpStatusCode.Created : HttpStatusCode.OK), "nummer"));
        }
        Assert.Single(nummern.Distinct());
        Assert.Single(Liste(await Get(vertrieb, Pfad(a)), "kopien"));
        // Bewusst noch einmal: neue Vorschau, zweites Angebot. Ohne Schlüssel oder mit altem Stand geht nichts.
        Assert.DoesNotContain(T(await Kopieren(vertrieb, a, await Kopievorschau(vertrieb, a)), "nummer"), nummern);
        await Post(vertrieb, Pfad(a) + "/kopie", new { art = "Alles", version = I(v, "version") }, HttpStatusCode.BadRequest);
        v = await Kopievorschau(vertrieb, a);
        await Put(vertrieb, Pfad(a), Eingabe(a));
        await Kopieren(vertrieb, a, v, erwartet: HttpStatusCode.Conflict);
    }

    [DatenbankFact]
    public async Task Kopie_achtet_Sperren_Rechte_und_ungueltige_Kalkulationen()
    {
        var (a, _, k) = await Fertig("KR");
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        using var admin = db.Client();
        var kunde = await Post(admin, P, new { name = "Muster Kopiersperre GmbH", strasse = "Weg 3", ort = "00003 Musterdorf" }, HttpStatusCode.Created);
        await Post(admin, $"{P}/{T(kunde, "id")}/sperren", new { art = "Stammsatzsperre", sperrgrund = "Sonstiges", sperrtext = "Insolvenz vertraulich" });
        var v = await Kopievorschau(vertrieb, a, new { partner = T(kunde, "nummer") });
        Assert.NotNull(T(v, "sperre"));
        await Kopieren(vertrieb, a, v, partner: T(kunde, "nummer"), erwartet: HttpStatusCode.Conflict);
        // Auftragssperre warnt nur.
        v = await Kopievorschau(vertrieb, a, new { partner = "100002" });
        Assert.Contains(Liste(v, "hinweise"), h => h.ToString().Contains("Auftragssperre", StringComparison.Ordinal));
        Assert.Contains("trotz Warnung", (await Get(vertrieb, Pfad(await Kopieren(vertrieb, a, v, partner: "100002")) + "/aenderungen")).ToJsonString(), StringComparison.Ordinal);

        await Kopievorschau(kalkulator, a, erwartet: HttpStatusCode.Forbidden);
        // Ohne Preisrecht: kopieren ja, Preise von Hand nein. Ohne Recht auf Kalkulationen kein Preis, aber ein Satz dazu.
        using var ohne = db.Factory.MitBerechtigungen("angebot.angebot.sehen", "angebot.angebot.anlegen");
        v = await Kopievorschau(ohne, a, new { handpreise = true });
        Assert.False(v["darfHandpreise"]!.GetValue<bool>());
        Assert.Contains("fehlt das Recht", string.Join(' ', Liste(Liste(v, "positionen")[0], "hinweise")), StringComparison.Ordinal);
        Assert.All(Liste(Liste(v, "positionen")[0], "mengen"), z => Assert.Null(z["preis"]));
        Assert.Contains("angebot.preis.aendern", (await Kopieren(ohne, a, v, handpreise: true, erwartet: HttpStatusCode.Forbidden)).ToJsonString(), StringComparison.Ordinal);

        // Artikel und Index gesperrt, die Kalkulation verworfen: gemeldet, aber nicht verschwiegen und nicht mit altem Preis.
        await db.AusfuehrenAsync($"update {{p}}kalkulation.kalkulation set status = 'Verworfen' where nummer = {I(k, "nummer")}");
        await db.AusfuehrenAsync($"update {{p}}material.artikel set gesperrt = true where nummer = '{T(Liste(a, "positionen")[0], "artikel")}'");
        v = await Kopievorschau(vertrieb, a);
        var hinweise = string.Join(' ', Liste(Liste(v, "positionen")[0], "hinweise"));
        Assert.Contains("keine gültige freigegebene Fassung", hinweise, StringComparison.Ordinal);
        Assert.Contains("ist gesperrt", hinweise, StringComparison.Ordinal);
        var neu = await Kopieren(vertrieb, a, v);
        Assert.All(Liste(Liste(neu, "positionen")[0], "mengen"), z => Assert.Null(z["preis"]));
    }

    /// <summary>
    /// Kalkulationen rechnen in Euro: 10 Stk 66,77 € je 10 werden für einen Kunden mit CHF nicht 66,77 CHF. Ohne Umrechnung fehlt der Preis, der Vertrieb trägt 70,00 CHF ein, und weil sich die Preisgrenze
    /// nicht vergleichen lässt, entscheidet eine zweite Person; ihre Freigabe gilt dann auch.
    /// </summary>
    [DatenbankFact]
    public async Task Kalkulierte_Euro_werden_in_anderer_Waehrung_nicht_eins_zu_eins_uebernommen()
    {
        var (a, _, k) = await Fertig("KW");
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var kunde = T(await Post(admin, P, new { name = $"Beispiel Alpen {Guid.NewGuid():N}", strasse = "Weg 1", ort = "00001 Musterlingen", trotzdem = true }, HttpStatusCode.Created), "nummer")!;
        await db.AusfuehrenAsync($"update {{p}}partner.partner set waehrung = 'CHF' where nummer = '{kunde}'");

        var v = await Kopievorschau(vertrieb, a, new { partner = kunde });
        Assert.Equal(("CHF", "EUR"), (T(v, "waehrung"), T(v, "altwaehrung")));
        Assert.Equal("10: 66.77 -> - (-)|50: 35.22 -> - (-)|200: 29.31 -> - (-)", Mengentext(Liste(v, "positionen")[0]));
        Assert.All(Liste(v, "positionen").SelectMany(p => Liste(p, "mengen")), z => Assert.Contains("umgerechnet wird nicht", T(z, "hinweis"), StringComparison.Ordinal));
        var neu = await Kopieren(vertrieb, a, v, partner: kunde);
        Assert.All(Liste(neu, "positionen").SelectMany(p => Liste(p, "mengen")), z => Assert.Null(z["preis"]));

        // Dasselbe auf dem Weg über die Kalkulation, beim Ändern der Menge und beim Zuordnen des Kunden.
        var frei = await Post(vertrieb, V, new { kalkulation = I(k, "nummer"), kunde = "Beispiel Freitext Alpen", trotzdem = true }, HttpStatusCode.Created);
        Assert.Equal(66.77m, D(Zeile(frei), "preis"));
        frei = await Post(vertrieb, Pfad(frei) + "/kundendaten", new { version = I(frei, "version"), partner = kunde });
        Assert.Equal(("CHF", null, null), (T(frei, "waehrung"), Zeile(frei)["preis"], Zeile(frei, 1)["preis"]));
        frei = await Post(vertrieb, V, new { kalkulation = I(k, "nummer"), partner = kunde, trotzdem = true }, HttpStatusCode.Created);
        Assert.Null(Zeile(frei)["preis"]);

        var e = Eingabe(frei);
        var position = Liste(e, "positionen")[0];
        position["preisgrund"] = "Zum Tageskurs";
        position["mengen"] = new JsonArray(new JsonObject { ["menge"] = 10, ["preiseinheit"] = 10, ["preis"] = 70m });
        var werkzeug = Liste(e, "positionen")[1];
        werkzeug["preisgrund"] = "Zum Tageskurs";
        Liste(werkzeug, "mengen")[0]["preis"] = 140m;
        frei = await Put(vertrieb, Pfad(frei), e);
        Assert.Equal((70m, true), (D(Zeile(frei), "wert"), frei["freigabe"]!["sperrt"]!.GetValue<bool>()));
        // Auch der Angebotswert (70,00 + 140,00 = 210,00 CHF) lässt sich ohne Kurs nicht mit der Grenze in Euro vergleichen; der Grund an der Preisgrenze bleibt für den Vertrieb dann unerwähnt.
        Assert.Equal(["Angebotswert 210,00 CHF: ohne Umrechnung nicht mit der Grenze in Euro vergleichbar"], Gruende(frei));
        frei = await Entscheiden(admin, await Anfordern(vertrieb, frei), true);
        Assert.False(frei["freigabe"]!["sperrt"]!.GetValue<bool>());
        await Ausgeben(vertrieb, frei);
    }

    private async Task<string> Daene(HttpClient admin)
    {
        var nr = T(await Post(admin, P, new { name = $"Beispiel Nord {Guid.NewGuid():N}", strasse = "Weg 1", ort = "00001 Musterlingen", trotzdem = true }, HttpStatusCode.Created), "nummer")!;
        await db.AusfuehrenAsync($"update {{p}}partner.partner set waehrung = 'DKK' where nummer = '{nr}'");
        return nr;
    }

    /// <summary>Kalkuliert ist in Euro: Auf keinem Weg steht die Zahl in einem Angebot anderer Währung; statt des Preises stehen Grund und nächster Schritt da.</summary>
    [DatenbankTheory]
    [InlineData("Anfrage")]
    [InlineData("Freie Kalkulation")]
    [InlineData("Position angehängt")]
    [InlineData("Kopie")]
    [InlineData("Kunde zugeordnet")]
    [InlineData("Neue Menge")]
    [InlineData("Neue Fassung")]
    [InlineData("Preise neu")]
    public async Task Kein_Weg_bringt_die_Euro_Zahl_in_ein_Angebot_anderer_Waehrung(string weg)
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var daene = await Daene(admin);
        var (a, _, k) = await Fertig("DK" + weg.Length + weg[0], weg == "Anfrage" ? daene : "100001");
        Task<JsonNode> Frei(string? partner) => Post(vertrieb, V, new { kalkulation = I(k, "nummer"), partner, kunde = partner is null ? "Beispiel Freitext Nord" : null, trotzdem = true }, HttpStatusCode.Created);
        switch (weg)
        {
            case "Freie Kalkulation":
                a = await Frei(daene);
                break;
            case "Position angehängt":
                a = await Post(vertrieb, V, new { partner = daene, trotzdem = true }, HttpStatusCode.Created);
                a = await Post(vertrieb, Pfad(a) + "/kalkulation", new { version = I(a, "version"), kalkulation = I(k, "nummer"), trotzdem = true });
                break;
            case "Kopie":
                a = await Kopieren(vertrieb, a, await Kopievorschau(vertrieb, a, new { partner = daene }), partner: daene);
                break;
            case "Kunde zugeordnet":
                a = await Frei(null);
                Assert.Equal(66.77m, D(Zeile(a), "preis"));
                a = await Post(vertrieb, Pfad(a) + "/kundendaten", new { version = I(a, "version"), partner = daene });
                break;
            case "Neue Menge":
                a = await Frei(daene);
                var e = Eingabe(a);
                var mengen = Liste(e, "positionen")[0]["mengen"]!.AsArray();
                mengen.RemoveAt(0);
                mengen.Add(new JsonObject { ["menge"] = 10 });
                a = await Put(vertrieb, Pfad(a), e);
                break;
            case "Neue Fassung":
                a = await Frei(daene);
                using (var kalkulator = await Kalkulator())
                {
                    await NeueFassung(kalkulator, k, 2m);
                }
                a = await Post(vertrieb, $"{Pfad(a)}/positionen/{T(Liste(a, "positionen")[0], "id")}/neue-kalkulation", new { version = I(a, "version") });
                break;
            case "Preise neu":
                a = await Post(vertrieb, Pfad(a = await Frei(daene)) + "/preise", new { version = I(a, "version") });
                break;
        }
        Assert.Equal("DKK", T(a, "waehrung"));
        var zeilen = Liste(a, "positionen").SelectMany(p => Liste(p, "mengen")).ToList();
        Assert.Equal(4, zeilen.Count);
        Assert.All(zeilen, z => Assert.Equal((null, null, "Kalkulation in EUR, Angebot in DKK; umgerechnet wird nicht. Preis in DKK eingeben."), (z["preis"], z["ausgangspreis"], T(z, "hinweis"))));
        Assert.Contains(Liste(a, "hinweise"), h => T(h, "art") == "Fehlt" && T(h, "text")!.Contains("Kalkulation in EUR, Angebot in DKK", StringComparison.Ordinal));
        await Ausgeben(vertrieb, a, HttpStatusCode.BadRequest);
    }

    /// <summary>Entwurf aus v2026.12.30 mit der Euro-Zahl als DKK: sichtbar beanstandet und nicht auszugeben, auch nach dem Sichern und in einer neuen Version; ein eigener Preis oder „Preise neu holen“ löst es.</summary>
    [DatenbankFact]
    public async Task Entwurf_mit_nicht_umgerechneter_Euro_Zahl_geht_nicht_hinaus_ein_ausgegebenes_Angebot_bleibt()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var daene = await Daene(admin);
        var (_, _, k) = await Fertig("DKALT");
        async Task<JsonNode> Alt()
        {
            var x = await Post(vertrieb, V, new { kalkulation = I(k, "nummer"), partner = daene, trotzdem = true }, HttpStatusCode.Created);
            await db.AusfuehrenAsync($"update {{p}}angebot.mengenzeile set grundpreis = 6.677, ausgangspreis = round(6.677 * preiseinheit, 2), preis = round(6.677 * preiseinheit, 2), wert = round(6.677 * menge, 2) where angebot_id = '{T(x, "id")}'");
            return await Get(vertrieb, Pfad(x));
        }
        static List<string> Euro(JsonNode x) => [.. Liste(x, "hinweise").Where(h => T(h, "art") == "Fehlt" && h["preiseNeu"]!.GetValue<bool>()).Select(h => T(h, "text")!)];

        var a = await Alt();
        Assert.Equal(66.77m, D(Zeile(a), "preis"));
        Assert.Equal(["Position 10", "Position 20"], Euro(a).Select(t => t[..11]));
        Assert.Contains("Kalkulation in EUR, Angebot in DKK", Euro(a)[0], StringComparison.Ordinal);
        Assert.True(a["freigabe"]!["sperrt"]!.GetValue<bool>());
        await Ausgeben(vertrieb, a, HttpStatusCode.BadRequest);
        await Post(vertrieb, Pfad(a) + "/freigabe/anfordern", new { version = I(a, "version") }, HttpStatusCode.BadRequest);

        // Unverändert sichern macht aus der Zahl keinen Preis von Hand, auch wenn sie ausdrücklich mitkommt.
        var e = Eingabe(a);
        Liste(Liste(e, "positionen")[0], "mengen")[0]["preis"] = 66.77m;
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal(2, Euro(a).Count);

        // Eigener Preis für jede Zeile: Der Hinweis geht, eine zweite Person entscheidet.
        e = Eingabe(a);
        foreach (var p in Liste(e, "positionen"))
        {
            p["preisgrund"] = "Zum Tageskurs";
            foreach (var z in Liste(p, "mengen"))
            {
                z["preis"] = 500m;
            }
        }
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Empty(Euro(a));
        Assert.All(Liste(a, "positionen").SelectMany(p => Liste(p, "mengen")), z => Assert.Null(z["ausgangspreis"]));
        Assert.True(a["freigabe"]!["sperrt"]!.GetValue<bool>());

        a = await Alt();
        a = await Post(vertrieb, Pfad(a) + "/preise", new { version = I(a, "version") });
        Assert.All(Liste(a, "positionen").SelectMany(p => Liste(p, "mengen")), z => Assert.Null(z["preis"]));
        Assert.DoesNotContain(Euro(a), t => t.Contains("nicht umgerechnete", StringComparison.Ordinal));

        // Schon ausgegeben: Es bleibt, wie der Kunde es hat; erst die neue Version ist beanstandet.
        a = await Alt();
        await db.AusfuehrenAsync($"update {{p}}angebot.angebot set status = 'Versendet', versendet_am = now(), versendet_von = 'demo.vertrieb' where id = '{T(a, "id")}'");
        a = await Get(vertrieb, Pfad(a));
        Assert.Equal((66.77m, 0), (D(Zeile(a), "preis"), Euro(a).Count));
        var neu = await Post(vertrieb, Pfad(a) + "/version", new { version = I(a, "version") }, HttpStatusCode.Created);
        Assert.Equal(2, Euro(neu).Count);
        await Ausgeben(vertrieb, neu, HttpStatusCode.BadRequest);
        Assert.Equal(66.77m, D(Zeile(await Get(vertrieb, Pfad(a))), "preis"));
    }

    /// <summary>Der Satz „bieten wir nicht an“ folgt der Sprache des neuen Kunden; Werkstoff, Oberfläche und Gewicht gelten nur für ihre Zeichnung, auch wenn die Kopie keine Anfrage mehr hat.</summary>
    [DatenbankFact]
    public async Task Kopie_uebersetzt_die_Absage_und_behaelt_keine_Angaben_einer_alten_Zeichnung()
    {
        var (a, _, k) = await Fertig("KZ");
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var e = Eingabe(a);
        e["positionen"]!.AsArray().Add(new JsonObject { ["art"] = "Text", ["bezeichnung"] = "Sonderteil", ["text"] = "Diese Position bieten wir nicht an." });
        a = await Put(vertrieb, Pfad(a), e);
        var neu = await Kopieren(vertrieb, a, await Kopievorschau(vertrieb, a, new { partner = "100007" }), partner: "100007");
        Assert.Equal(("en", "We do not quote this item."), (T(neu, "sprache"), T(Liste(neu, "positionen")[^1], "text")));

        neu = await Kopieren(vertrieb, a, await Kopievorschau(vertrieb, a));
        var teil = Liste(neu, "positionen")[0];
        Assert.Equal(("A", true), (T(teil, "index"), T(teil, "werkstoff")!.StartsWith("C45", StringComparison.Ordinal)));
        await NeueFassung(kalkulator, k, 2m);
        await db.AusfuehrenAsync($"update {{p}}kalkulation.kalkulation set zeichnungsindex = 'B' where nummer = {I(k, "nummer")} and versionsnummer = 2");
        neu = await Post(vertrieb, $"{Pfad(neu)}/positionen/{T(teil, "id")}/neue-kalkulation", new { version = I(neu, "version") });
        teil = Liste(neu, "positionen")[0];
        Assert.Equal(("B", 2, null, null, null), (T(teil, "index"), I(teil, "kalkulationsversion"), T(teil, "werkstoff"), T(teil, "oberflaeche"), teil["gewichtKg"]));
    }

    [DatenbankFact]
    public async Task Migration_Angebotskopie_laesst_den_Bestand_wie_er_ist()
    {
        var q = db.Praefix + "a4_";
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = host.Als(Systemrollen.Administrator);
        var mappe = await Anfrage(c, "100001", "M4");
        await Kalkuliert(c, mappe);
        var a = await Ausgeben(c, await Anlegen(c, mappe));
        var typ = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name == "TwErp.Angebot").GetType("TwErp.Angebot.Persistenz.AngebotDbContext", throwOnError: true)!;
        var vorher = (await Get(c, Pfad(a))).ToJsonString();
        await using (var scope = Systemkontext.Beginnen(host.Services, "900", "Test"))
        {
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync("20261223223609_Abschluss");
            await wanderer.MigrateAsync();
        }
        Assert.Equal(vorher, (await Get(c, Pfad(a))).ToJsonString());
        Assert.Equal((null, 0), ((await Get(c, Pfad(a)))["herkunft"], Liste(await Get(c, Pfad(a)), "kopien").Count));
        Assert.Equal(T(a, "nummer"), T((await Kopieren(c, a, await Kopievorschau(c, a)))["herkunft"], "nummer"));
    }
}

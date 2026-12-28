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

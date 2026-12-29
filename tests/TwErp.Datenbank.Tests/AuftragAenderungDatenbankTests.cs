using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Auftrag, Paket 3: Änderung nach der Bestätigung, Storno, Halt, Teillieferung und Prüfliste. Beträge von Hand: Zuschnitt 1000 × 625 × 20 mm 75,56 €, 500 × 625 mm 37,78 €; Mindestauftragswert 250,00 €;
/// Angebotsteil je 10 Stück 66,77 / 35,22 / 29,31 € bei 10 / 50 / 200, Werkzeug 132,00 €.
/// </summary>
public sealed partial class AuftragDatenbankTests
{
    private static object Aenderung(JsonNode a, params object[] positionen) => new { version = I(a, "version"), ausloeser = "Kunde", grund = "Anruf", positionen };

    private static string Id(JsonNode a, int position = 10) => T(Position(a, position), "id")!;

    private static Task<JsonNode> Beantragen(HttpClient c, JsonNode a, HttpStatusCode erwartet, params object[] positionen) => Put(c, Pfad(a) + "/aenderung", Aenderung(a, positionen), erwartet);

    private static Task<JsonNode> Beantragen(HttpClient c, JsonNode a, params object[] positionen) => Beantragen(c, a, HttpStatusCode.OK, positionen);

    private static Task<JsonNode> Aenderungsschritt(HttpClient c, JsonNode a, string schritt, HttpStatusCode erwartet = HttpStatusCode.OK) => Post(c, $"{Pfad(a)}/aenderung/{schritt}", new { version = I(a, "version") }, erwartet);

    private static Task<JsonNode> Liefern(HttpClient c, JsonNode a, string schein, decimal menge, HttpStatusCode erwartet = HttpStatusCode.OK, int position = 10, string? vermerk = null) =>
        Post(c, Pfad(a) + "/lieferung", new { datum = Tag(Heute), lieferschein = schein, vermerk, zeilen = new[] { new { position, menge } } }, erwartet);

    private static List<(int? Position, string Merkmal, string? Alt, string? Neu)> Vergleich(JsonNode n, string feld = "vergleich")
    {
        static string? Wert(JsonNode? w) => w is null ? null : T(w, "betrag") ?? (w["menge"] is { } m ? m.GetValue<decimal>().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : null) ?? T(w, "tag") ?? T(w, "text") ?? w["teile"]?.ToJsonString();
        return [.. Liste(n, feld).Select(z => (z["position"]?.GetValue<int>(), T(z, "merkmal")!, Wert(z["alt"]), Wert(z["neu"])))];
    }

    private async Task<JsonNode> Bestaetigt(string zeichnung)
    {
        using var vertrieb = await Vertrieb();
        return await Bestaetigen(vertrieb, await Bestaetigbar(zeichnung, "45-" + zeichnung));
    }

    private Task<long> Ereignisse(string art, JsonNode a) => db.ZaehleAsync($"select count(*) from \"{{p}}auftrag\".ausgang where art = 'auftrag.auftrag.{art}' and daten::text like '%{T(a, "nummer")}%'");

    // ---- Kunde will eine andere Menge ----

    /// <summary>
    /// 4 × 75,56 = 302,24; mit 6 Stück 6 × 75,56 = 453,36. Der Zuschnitt kostet je Stück gleich viel, also gibt es keine Frage; der Vertrieb bestätigt allein. Version 1 bleibt bytegleich.
    /// </summary>
    [DatenbankFact]
    public async Task Andere_Menge_eines_Zuschnitts_bestaetigt_der_Vertrieb_allein()
    {
        using var vertrieb = await Vertrieb();
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4)));
        await Beantragen(vertrieb, a, HttpStatusCode.BadRequest);
        await Beantragen(vertrieb, a, HttpStatusCode.BadRequest, new { id = Id(a), menge = 4 });
        await Beantragen(vertrieb, a, HttpStatusCode.BadRequest, new { id = Id(a), menge = 0 });
        var beleg = Liste(a, "bestaetigungen").Single()["beleg"]!;
        var eins = $"/api/dms/dokumente/{T(beleg, "dokument")}/versionen/{I(beleg, "version")}/inhalt";
        var vorher = await vertrieb.GetByteArrayAsync(U(eins));

        var probe = await Post(vertrieb, Pfad(a) + "/aenderung/rechnen", Aenderung(a, new { id = Id(a), menge = 6 }));
        Assert.Equal([(10, "Menge", "4", "6"), (null, "Netto", "302.24", "453.36")], Vergleich(probe));
        Assert.Equal((0, false, false, true), (Liste(probe, "offen").Count, probe["brauchtStand"]!.GetValue<bool>(), probe["storno"]!.GetValue<bool>(), probe["darfBestaetigen"]!.GetValue<bool>()));
        Assert.Null((await Get(vertrieb, Pfad(a)))["aenderung"]);

        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 6 });
        // Bis zur Bestätigung gilt der alte Stand.
        Assert.Equal((4m, 302.24m, "Vertrieb", 1), (D(Position(a), "menge"), D(a, "netto"), T(a, "wartetAuf"), Liste(a, "bestaetigungen").Count));
        Assert.Contains("ENTWURF", await Pdftext(vertrieb, Pfad(a) + "/aenderung/vorschau"), StringComparison.OrdinalIgnoreCase);
        a = await Aenderungsschritt(vertrieb, a, "bestaetigen");
        Assert.Equal((6m, 453.36m, 453.36m, "Bestaetigt"), (D(Position(a), "menge"), D(Position(a), "wert"), D(a, "netto"), T(a, "status")));
        Assert.Null(a["aenderung"]);
        Assert.Equal([(2, "Aenderung"), (1, "Bestaetigung")], Liste(a, "bestaetigungen").Select(b => (I(b, "nummer"), T(b, "art")!)));
        Assert.Equal([(10, "Menge", "4", "6"), (null, "Netto", "302.24", "453.36")], Vergleich(Liste(a, "bestaetigungen")[0], "aenderungen"));

        var zwei = Liste(a, "bestaetigungen")[0]["beleg"]!;
        var text = await Pdftext(vertrieb, $"/api/dms/dokumente/{T(zwei, "dokument")}/versionen/{I(zwei, "version")}/inhalt");
        Assert.All(["Änderungen gegenüber Version 1", $"Diese Version ersetzt Version 1 vom {Heute:dd.MM.yyyy}.", "Bisher", "4 Stk", "6 Stk", "302,24 €", "453,36 €", "Geändert, siehe oben"], x => Assert.Contains(x, text, StringComparison.Ordinal));
        Assert.Equal(vorher, await vertrieb.GetByteArrayAsync(U(eins)));
        Assert.Equal(1, await Ereignisse("geaendert", a));

        // Auch die zweite Version geht hinaus, und ein zweiter Klick ist keine dritte.
        await Post(vertrieb, Pfad(a) + "/versendet", new { version = I(a, "version"), weg = "EMail" });
        await Aenderungsschritt(vertrieb, a, "bestaetigen", HttpStatusCode.Conflict);
        Assert.Contains((await Get(vertrieb, Pfad(a) + "/aenderungen")).AsArray(), x => x!.ToJsonString().Contains("Menge", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 100 Stück zu 35,22 je 10. Bei 200 nennt das Angebot 29,31: Der Vertrieb entscheidet, nichts ändert sich still. Mit 29,31: 586,20 + 132,00 = 718,20; der alte Preis ergäbe 704,40 + 132,00 = 836,40.
    /// Die Arbeitsvorbereitung antwortet mit einem Klick und sieht dabei keinen Preis.
    /// </summary>
    [DatenbankFact]
    public async Task Andere_Menge_eines_Fertigteils_prueft_die_Staffel_und_fragt_die_Arbeitsvorbereitung()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Bestaetigt("AE-1");
        var termin = T(Position(a)["einteilung"], "bestaetigterTermin");
        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 200 });
        var x = a["aenderung"]!;
        var p = Liste(x, "positionen").Single();
        Assert.Equal((true, 35.22m, 29.31m), (p["preisfrage"]!.GetValue<bool>(), D(p["position"]!, "preis"), D(p["position"]!, "fundpreis")));
        Assert.Equal(("Arbeitsvorbereitung", 836.40m), (T(a, "wartetAuf"), D(x, "netto")));
        Assert.Contains(Offen(x), t => t == "Position 10: Zur neuen Menge gehört ein anderer Preis. Bitte entscheiden.");

        var beiAv = await Get(av, Pfad(a));
        Assert.All(["\"preis\":", "\"fundpreis\":", "35.22", "29.31", "\"netto\":", "704.4", "\"Netto\"", "\"grund\":\"Anruf\"", "\"freigabegruende\":"], t => Assert.DoesNotContain(t, beiAv.ToJsonString(), StringComparison.Ordinal));
        Assert.Contains((10, "Menge", "100", "200"), Vergleich(beiAv["aenderung"]!));
        await Get(av, Pfad(a) + "/aenderung/vorschau", HttpStatusCode.Forbidden);
        await Beantragen(av, a, HttpStatusCode.Forbidden, new { id = Id(a), menge = 150 });
        await Aenderungsschritt(vertrieb, a, "stand", HttpStatusCode.Forbidden);
        Assert.Contains(await Soll("auftrag.klaerung.melden", T(a, "nummer")!), s => s.Text.Contains("Stand der Fertigung", StringComparison.Ordinal));
        await Aenderungsschritt(av, beiAv, "stand");
        a = await Get(vertrieb, Pfad(a));
        Assert.Equal(("Noch nicht begonnen", "Vertrieb"), (T(a["aenderung"], "fertigungsstand"), T(a, "wartetAuf")));
        Assert.Contains(await Soll("auftrag.bestaetigung.erinnern", T(a, "nummer")!), s => s.Text.Contains("Rückmeldung", StringComparison.Ordinal));
        await Aenderungsschritt(vertrieb, a, "bestaetigen", HttpStatusCode.BadRequest);

        // Der Preis betrifft die Fertigung nicht: Ihre Antwort bleibt, wenn der Vertrieb ihn danach entscheidet.
        var bleibt = await Post(vertrieb, Pfad(a) + "/aenderung/rechnen", Aenderung(a, new { id = Id(a), menge = 200, preisBleibt = true }));
        Assert.Equal((836.40m, 0, false), (D(bleibt, "netto"), Liste(bleibt, "offen").Count, bleibt["freigabepflichtig"]!.GetValue<bool>()));
        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 200, preisBleibt = false });
        Assert.Equal(("Noch nicht begonnen", 718.20m, 0), (T(a["aenderung"], "fertigungsstand"), D(a["aenderung"]!, "netto"), Liste(a["aenderung"]!, "offen").Count));
        a = await Aenderungsschritt(vertrieb, a, "bestaetigen");
        Assert.Equal((200m, 29.31m, 586.20m, 718.20m, termin), (D(Position(a), "menge"), D(Position(a), "preis"), D(Position(a), "wert"), D(a, "netto"), T(Position(a)["einteilung"], "bestaetigterTermin")));
    }

    /// <summary>10 Stück kosten 66,77 je 10. Sollen 35,22 bleiben, sind das (66,77 − 35,22) ÷ 66,77 = 47,25 % weniger: Das gibt jemand anderes frei. Ändert sich danach der Preis, gilt die Freigabe nicht mehr.</summary>
    [DatenbankFact]
    public async Task Alter_Staffelpreis_zur_kleineren_Menge_braucht_eine_zweite_Person()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        var a = await Bestaetigt("AE-2");
        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 10, preisBleibt = true });
        Assert.Contains("47,25 % unter dem gefundenen Preis", Liste(a["aenderung"]!, "freigabegruende").Single().ToString().Replace('\u00a0', ' '), StringComparison.Ordinal);
        a = await Get(vertrieb, Pfad(await Aenderungsschritt(av, a, "stand")));
        Assert.Equal("Freigabe", T(a, "wartetAuf"));
        Assert.NotEmpty(await Soll("auftrag.freigabe.melden", T(a, "nummer")!));
        await Aenderungsschritt(vertrieb, a, "bestaetigen", HttpStatusCode.BadRequest);
        await Aenderungsschritt(vertrieb, a, "freigeben", HttpStatusCode.Forbidden);
        a = await Aenderungsschritt(admin, a, "freigeben");
        Assert.Equal(("test", false), (T(a["aenderung"], "freigabeVon"), a["aenderung"]!["freigabepflichtig"]!.GetValue<bool>()));
        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 10, vonHand = true, preis = 30.00m });
        Assert.Equal((null, true), (T(a["aenderung"], "freigabeVon"), a["aenderung"]!["freigabepflichtig"]!.GetValue<bool>()));
        // Wer selbst am Antrag gearbeitet hat, gibt ihn nicht frei, auch kein Administrator.
        a = await Beantragen(admin, a, new { id = Id(a), menge = 10, vonHand = true, preis = 31.00m });
        await Aenderungsschritt(admin, a, "freigeben", HttpStatusCode.Forbidden);
        a = await Aenderungsschritt(vertrieb, a, "verwerfen");
        Assert.Null(a["aenderung"]);
        Assert.Equal((100m, 35.22m, 484.20m, 1), (D(Position(a), "menge"), D(Position(a), "preis"), D(a, "netto"), Liste(a, "bestaetigungen").Count));
    }

    /// <summary>Vereinbart 75,56. Erst 72,00 (4,71 %, frei), dann 69,00: 4,17 % unter 72,00, aber (75,56 − 69,00) ÷ 75,56 = 8,68 % unter dem vereinbarten Preis.</summary>
    [DatenbankFact]
    public async Task Mehrere_kleine_Preisaenderungen_umgehen_die_Freigabe_nicht()
    {
        using var vertrieb = await Vertrieb();
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4)));
        a = await Beantragen(vertrieb, a, new { id = Id(a), vonHand = true, preis = 72.00m });
        a = await Aenderungsschritt(vertrieb, a, "bestaetigen");
        Assert.Equal((72.00m, 288.00m), (D(Position(a), "preis"), D(a, "netto")));
        a = await Beantragen(vertrieb, a, new { id = Id(a), vonHand = true, preis = 69.00m });
        Assert.Contains("8,68 %", Liste(a["aenderung"]!, "freigabegruende").Single().ToString().Replace('\u00a0', ' '), StringComparison.Ordinal);
        await Aenderungsschritt(vertrieb, a, "bestaetigen", HttpStatusCode.BadRequest);
        // Auch nicht über Storno und eine neue, gleiche Position.
        var umweg = await Post(vertrieb, Pfad(a) + "/aenderung/rechnen", new { version = I(a, "version"), positionen = new object[] { new { id = Id(a), storno = "Preis" }, new { neu = new { art = "Zuschnitt", werkstoff = "PE1000", sorte = "REIN", oberflaeche = "Gehobelt", rezyklat = "Neuware", laengeMm = 1000, breiteMm = 625, staerkeMm = 20, kante = "Saegerau", menge = 4, einheit = "STK", vonHand = true, preis = 69.00m, preisgrund = "Kunde" } } } });
        Assert.True(umweg["freigabepflichtig"]!.GetValue<bool>());
        using var ohne = db.Factory.MitBerechtigungen("auftrag.auftrag.sehen", "auftrag.preis.sehen", "auftrag.auftrag.aendern", "preise.liste.sehen");
        await Beantragen(ohne, a, HttpStatusCode.Forbidden, new { id = Id(a), vonHand = true, preis = 80.00m });
    }

    /// <summary>
    /// Je 60 Stück von 75,56 auf 71,80: (75,56 − 71,80) ÷ 75,56 = 4,98 %, also frei, und 60 × 3,76 = 225,60 € weniger. Zwei Positionen ergeben 451,20 €. Die dritte in einer zweiten Änderung bringt 676,80 € und damit mehr als 500 €.
    /// Die Freigabe gilt für genau diesen Stand: Ein Stück mehr, und sie ist verfallen.
    /// </summary>
    [DatenbankFact]
    public async Task Summe_aller_Abweichungen_zaehlt_ueber_mehrere_Aenderungen()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(60), Zuschnitt(60), Zuschnitt(60)));
        object Neu(int position) => new { id = Id(a, position), vonHand = true, preis = 71.80m };
        a = await Beantragen(vertrieb, a, Neu(10), Neu(20));
        Assert.Empty(Liste(a["aenderung"]!, "freigabegruende"));
        a = await Aenderungsschritt(vertrieb, a, "bestaetigen");
        a = await Beantragen(vertrieb, a, Neu(30));
        Assert.Contains("676,80", Liste(a["aenderung"]!, "freigabegruende").Single().ToString(), StringComparison.Ordinal);
        await Aenderungsschritt(vertrieb, a, "bestaetigen", HttpStatusCode.BadRequest);
        a = await Aenderungsschritt(admin, a, "freigeben");
        a = await Beantragen(vertrieb, a, new { id = Id(a, 30), menge = 61, vonHand = true, preis = 71.80m });
        Assert.True(a["aenderung"]!["freigabepflichtig"]!.GetValue<bool>());
        a = await Beantragen(vertrieb, a, Neu(30));
        a = await Aenderungsschritt(admin, a, "freigeben");
        a = await Aenderungsschritt(vertrieb, a, "bestaetigen");
        Assert.Equal(3 * 60 * 71.80m, D(a, "netto"));
    }

    // ---- Storno ----

    /// <summary>
    /// 4 × 75,56 + 37,78 = 340,02 €. Fällt Position 10 weg, bleiben 37,78 €, und bis 250,00 € fehlen 212,22 € (wie Beispiel 8). Den Storno bestätigt der Administrator; Kosten stehen nur als Hinweis da.
    /// </summary>
    [DatenbankFact]
    public async Task Storno_einer_Position_bestaetigt_wer_stornieren_darf()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4), Zuschnitt(1, 500)));
        Assert.Equal(340.02m, D(a, "netto"));
        a = await Beantragen(vertrieb, a, new { id = Id(a), storno = "BedarfEntfallen" });
        Assert.Contains(Liste(a["aenderung"]!, "hinweise"), h => h.ToString().Contains("Stornokosten", StringComparison.Ordinal) && h.ToString().Contains("fachkundig", StringComparison.Ordinal));
        Assert.Contains((10, "Storno", "4", null), Vergleich(a["aenderung"]!));
        Assert.Contains((null, "Netto", "340.02", "250"), Vergleich(a["aenderung"]!).Select(z => z with { Neu = z.Neu?.Replace(".00", "", StringComparison.Ordinal) }));
        a = await Get(vertrieb, Pfad(await Aenderungsschritt(av, a, "stand")));
        Assert.Equal(("Freigabe", false), (T(a, "wartetAuf"), a["aenderung"]!["darfBestaetigen"]!.GetValue<bool>()));
        await Aenderungsschritt(vertrieb, a, "bestaetigen", HttpStatusCode.Forbidden);
        using var leitung = await Angemeldet("demo.vertriebsleitung", "Demo-Vertriebsleitung-900!");
        // Die Aufgabe geht an Personen: An der Rolle Administrator sähe die Vertriebsleitung sie nicht.
        Assert.NotNull((await Aufgabe("auftrag.freigabe.melden", a))!.Person);
        a = await Aenderungsschritt(leitung, a, "bestaetigen");
        Assert.Equal(("Storniert", "Bedarf entfallen", "Bestaetigt", 37.78m, 250.00m), (T(Position(a), "status"), T(Position(a), "stornogrund"), T(a, "status"), D(a, "warenwert"), D(a, "netto")));
        var beleg = Liste(a, "bestaetigungen")[0]["beleg"]!;
        var text = await Pdftext(vertrieb, $"/api/dms/dokumente/{T(beleg, "dokument")}/versionen/{I(beleg, "version")}/inhalt");
        Assert.All(["Storniert: 4 Stk", "212,22 €", "250,00 €"], x => Assert.Contains(x, text, StringComparison.Ordinal));
        Assert.Equal((1L, 0L), (await Ereignisse("storniert", a), await Ereignisse("geaendert", a)));
        await Beantragen(vertrieb, a, HttpStatusCode.BadRequest, new { id = Id(a), menge = 2 });
        // Die nächste Version nennt die stornierte Position nicht noch einmal.
        a = await Beantragen(vertrieb, a, new { id = Id(a, 20), menge = 2 });
        a = await Aenderungsschritt(vertrieb, a, "bestaetigen");
        beleg = Liste(a, "bestaetigungen")[0]["beleg"]!;
        Assert.DoesNotContain("Storniert", await Pdftext(vertrieb, $"/api/dms/dokumente/{T(beleg, "dokument")}/versionen/{I(beleg, "version")}/inhalt"), StringComparison.Ordinal);
    }

    /// <summary>Der ganze Auftrag aus einem Angebot ist storniert: Dieselbe Bestellung lässt sich nicht noch einmal übernehmen, und das Angebot gilt weiter als bestellt.</summary>
    [DatenbankFact]
    public async Task Storno_macht_die_Menge_am_Angebot_nicht_noch_einmal_bestellbar()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        var a = await Bestaetigt("AE-3");
        var angebot = T(a, "angebot");
        a = await Beantragen(vertrieb, a, new { id = Id(a), storno = "Fehlbestellung" });
        Assert.Contains(Liste(a["aenderung"]!, "hinweise"), h => h.ToString().Contains("Position 20", StringComparison.Ordinal));
        a = await Beantragen(vertrieb, a, new { id = Id(a), storno = "Fehlbestellung" }, new { id = Id(a, 20), storno = "Fehlbestellung" });
        a = await Aenderungsschritt(av, a, "stand");
        a = await Aenderungsschritt(admin, a, "bestaetigen");
        Assert.Equal(("Storniert", "Storno"), (T(a, "status"), T(Liste(a, "bestaetigungen")[0], "art")));
        var beleg = Liste(a, "bestaetigungen")[0]["beleg"]!;
        Assert.Contains("Der Auftrag ist storniert.", await Pdftext(vertrieb, $"/api/dms/dokumente/{T(beleg, "dokument")}/versionen/{I(beleg, "version")}/inhalt"), StringComparison.Ordinal);
        Assert.Equal(T(a, "nummer"), T(await Post(vertrieb, A, new { angebot }, HttpStatusCode.Conflict), "auftrag"));
        Assert.DoesNotContain((JsonArray)await Get(vertrieb, "/api/auftrag/angebote"), x => T(x, "nummer") == angebot);
        var q = await Get(vertrieb, $"{V}/nummer/{angebot}");
        await Post(vertrieb, $"{V}/{T(q, "id")}/oeffnen", new { version = I(q, "version"), grund = "Test" }, HttpStatusCode.Conflict);
        // Der Kunde weiß noch nichts davon: Der Auftrag bleibt in der Liste, bis die Bestätigung hinaus ist.
        Task<JsonNode> Arbeitsliste() => Get(vertrieb, $"{A}?wartetAuf=Vertrieb&groesse=100");
        Assert.Contains(Liste(await Arbeitsliste(), "zeilen"), z => T(z, "nummer") == T(a, "nummer"));
        await Post(vertrieb, Pfad(a) + "/versendet", new { version = I(a, "version"), weg = "EMail" });
        Assert.DoesNotContain(Liste(await Arbeitsliste(), "zeilen"), z => T(z, "nummer") == T(a, "nummer"));
    }

    // ---- Teillieferung ----

    /// <summary>
    /// 100 Stück, 40 gehen vorab hinaus, dann 60. Dazwischen sind 40 nicht mehr zu ändern; der Storno trifft nur den Rest: 40 × 35,22 ÷ 10 = 140,88 €, bei 40 Stück gälten aber 66,77 (267,08 €): Auch das entscheidet ein Mensch.
    /// </summary>
    [DatenbankFact]
    public async Task Geliefertes_ist_fest_und_der_Rest_laesst_sich_liefern_oder_stornieren()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Bestaetigt("AE-4");
        await Liefern(vertrieb, a, "LS-1", 40, HttpStatusCode.Forbidden);
        await Liefern(av, a, "LS-1", 106, HttpStatusCode.BadRequest);
        await Liefern(av, a, "LS-1", 0.5m, HttpStatusCode.BadRequest);
        await Post(av, Pfad(a) + "/lieferung", new { zeilen = new[] { new { position = 10, menge = 40 } } }, HttpStatusCode.BadRequest);
        await Post(av, Pfad(a) + "/lieferung", new { datum = Tag(Heute.AddDays(1)), lieferschein = "LS-1", zeilen = new[] { new { position = 10, menge = 40 } } }, HttpStatusCode.BadRequest);
        var geliefert = await Liefern(av, a, "LS-1", 40);
        Assert.Equal(("Teilgeliefert", "Teilgeliefert", 40m, "LS-1"), (T(geliefert, "status"), T(Position(geliefert), "status"), D(Position(geliefert)["einteilung"]!, "geliefert"), T(Liste(geliefert, "lieferungen").Single(), "lieferschein")));
        await Liefern(av, a, "LS-1", 10, HttpStatusCode.BadRequest);

        // Die Liefermeldung nimmt dem Vertrieb seinen Stand nicht weg, aber Geliefertes ist fest.
        await Beantragen(vertrieb, a, HttpStatusCode.BadRequest, new { id = Id(a), menge = 30 });
        await Beantragen(vertrieb, a, HttpStatusCode.BadRequest, new { id = Id(a), index = "B" });
        var rest = await Post(vertrieb, Pfad(a) + "/aenderung/rechnen", Aenderung(a, new { id = Id(a), storno = "BedarfEntfallen" }));
        Assert.Contains((10, "Menge", "100", "40"), Vergleich(rest));
        var p = Liste(rest, "positionen").Single();
        Assert.Equal((true, 66.77m, 140.88m), (p["preisfrage"]!.GetValue<bool>(), D(p["position"]!, "fundpreis"), D(p["position"]!, "wert")));

        a = await Liefern(av, a, "LS-2", 60);
        Assert.Equal(("Geliefert", "Geliefert", "Geliefert"), (T(a, "status"), T(Position(a), "status"), T(Position(a, 20), "status")));
        Assert.Equal(1, await Ereignisse("abgeschlossen", a));
        await Beantragen(vertrieb, a, HttpStatusCode.Conflict, new { id = Id(a), menge = 200 });
        await Liefern(av, a, "LS-3", 1, HttpStatusCode.Conflict);

        // Irrtum: zurücknehmen, mit Grund; die Zeile bleibt stehen, derselbe Lieferschein geht danach wieder.
        var zeile = Liste(a, "lieferungen").Single(l => T(l, "lieferschein") == "LS-2");
        await Post(av, $"{Pfad(a)}/lieferung/{T(zeile, "id")}/zurueck", new { grund = "" }, HttpStatusCode.BadRequest);
        a = await Post(av, $"{Pfad(a)}/lieferung/{T(zeile, "id")}/zurueck", new { grund = "Falscher Auftrag" });
        Assert.Equal(("Teilgeliefert", 40m, 2), (T(a, "status"), D(Position(a)["einteilung"]!, "geliefert"), Liste(a, "lieferungen").Count));
        await Post(av, $"{Pfad(a)}/lieferung/{T(zeile, "id")}/zurueck", new { grund = "noch einmal" }, HttpStatusCode.Conflict);
        a = await Liefern(av, a, "LS-2", 60);
        Assert.Equal("Geliefert", T(a, "status"));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}auftrag\".liefermeldung l join \"{{p}}auftrag\".auftrag a on a.id = l.auftrag_id where a.nummer = '{T(a, "nummer")}' and l.ruecknahme_am is not null"));
    }

    /// <summary>Beispiel 11: 100 = 40 + 60 mit eigenen Terminen. 70 Stück füllen erst 40, dann 30; offen sind 30.</summary>
    [DatenbankFact]
    public async Task Teillieferungen_mit_eigenen_Terminen_fuellen_sich_der_Reihe_nach()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Bestaetigt("AE-5");
        var (frueh, spaet) = (Heute.AddDays(40), Heute.AddDays(60));
        await Beantragen(vertrieb, a, HttpStatusCode.BadRequest, new { id = Id(a), einteilungen = new[] { new { nummer = (int?)1, menge = 40 }, new { nummer = (int?)null, menge = 50 } } });
        a = await Beantragen(vertrieb, a, new { id = Id(a), einteilungen = new[] { new { nummer = (int?)1, menge = 40, wunschtermin = Tag(frueh) }, new { nummer = (int?)null, menge = 60, wunschtermin = Tag(spaet) } } });
        a = await Aenderungsschritt(av, a, "stand");
        a = await Aenderungsschritt(vertrieb, await Get(vertrieb, Pfad(a)), "bestaetigen");
        var teile = Liste(Position(a), "einteilungen");
        Assert.Equal([(1, 40m), (2, 60m)], teile.Select(t => (I(t, "nummer"), D(t, "menge"))));
        // Fällt der Wunsch auf einen freien Tag, gilt der letzte Arbeitstag davor.
        Assert.All(teile.Zip([frueh, spaet]), x => Assert.InRange(x.Second.DayNumber - DateOnly.Parse(T(x.First, "bestaetigterTermin")!, null).DayNumber, 0, 14));
        Assert.NotEmpty(Liste(a, "terminhistorie"));
        Assert.Equal(484.20m, D(a, "netto"));
        var beleg = Liste(a, "bestaetigungen")[0]["beleg"]!;
        Assert.Contains("40 Stk Versand am", await Pdftext(vertrieb, $"/api/dms/dokumente/{T(beleg, "dokument")}/versionen/{I(beleg, "version")}/inhalt"), StringComparison.Ordinal);
        a = await Liefern(av, a, "LS-T", 70);
        teile = Liste(Position(a), "einteilungen");
        Assert.Equal([(40m, true), (30m, false)], teile.Select(t => (D(t, "geliefert"), t["erledigt"]!.GetValue<bool>())));
        Assert.Equal((2, "Teilgeliefert"), (Liste(a, "lieferungen").Count, T(a, "status")));
    }

    /// <summary>Kundenvorgaben: 10 % Überlieferung lässt 110 von 100 zu, mit 10 % Unterlieferung sind 90 vollständig, und „keine Teillieferung“ verlangt einen Vermerk.</summary>
    [DatenbankFact]
    public async Task Ueber_Unter_und_Teillieferung_folgen_den_Kundenvorgaben()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        var k = await Post(admin, P, new { name = "Muster Toleranz GmbH", strasse = "Weg 3", ort = "00003 Musterdorf" }, HttpStatusCode.Created);
        var nummer = T(k, "nummer")!;
        await Vorgabe(admin, T(k, "id")!, "Ueberlieferung", "10");
        await Vorgabe(admin, T(k, "id")!, "Unterlieferung", "10");
        await Vorgabe(admin, T(k, "id")!, "Teillieferung", "Gesperrt");
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(100), Zuschnitt(100, 500)));
        await db.AusfuehrenAsync($"update \"{{p}}auftrag\".auftrag set partner = '{nummer}' where nummer = '{T(a, "nummer")}'");
        await Liefern(av, a, "T-1", 111, HttpStatusCode.BadRequest);
        Assert.Contains("keine Teillieferungen", T(await Liefern(av, a, "T-1", 90, HttpStatusCode.BadRequest), "detail"), StringComparison.Ordinal);
        a = await Liefern(av, a, "T-1", 90, vermerk: "Mit dem Kunden besprochen");
        Assert.Equal(("Geliefert", "Teilgeliefert"), (T(Position(a), "status"), T(a, "status")));
        a = await Liefern(av, a, "T-2", 110, position: 20);
        Assert.Equal("Geliefert", T(a, "status"));
    }

    private static Task<JsonNode> Vorgabe(HttpClient c, string partner, string art, string wert) => Post(c, $"{P}/{partner}/vorgaben", new { art, wert, gueltigAb = Tag(Heute) });

    // ---- Gleichzeitig ----

    /// <summary>Zwei stellen zugleich einen Antrag, vier bestätigen zugleich, und eine Lieferung kommt dazwischen: Jedes Mal gilt genau eines.</summary>
    [DatenbankFact]
    public async Task Gleichzeitige_Aenderungen_ueberschreiben_sich_nicht()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(10)));
        var antraege = await Task.WhenAll(new[] { (vertrieb, 12), (admin, 14) }.Select(x => x.Item1.PutAsJsonAsync(U(Pfad(a) + "/aenderung"), Aenderung(a, new { id = Id(a), menge = x.Item2 }))));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], antraege.Select(x => x.StatusCode).Order());
        a = await Get(vertrieb, Pfad(a));
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}auftrag\".aenderungsantrag x join \"{{p}}auftrag\".auftrag a on a.id = x.auftrag_id where a.nummer = '{T(a, "nummer")}'"));
        var klicks = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => vertrieb.PostAsJsonAsync(U(Pfad(a) + "/aenderung/bestaetigen"), new { version = I(a, "version") })));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.Conflict], klicks.Select(x => x.StatusCode).Order());
        a = await Get(vertrieb, Pfad(a));
        Assert.Equal(2, Liste(a, "bestaetigungen").Count);

        // Der Antrag verkleinert auf 3; inzwischen gehen 5 hinaus.
        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 3 });
        await Liefern(admin, a, "GZ-1", 5);
        var spaet = await Aenderungsschritt(vertrieb, a, "bestaetigen", HttpStatusCode.Conflict);
        Assert.Contains("inzwischen geliefert", T(spaet, "detail"), StringComparison.Ordinal);
        a = await Get(vertrieb, Pfad(a));
        Assert.Contains(Offen(a["aenderung"]!), x => x.Contains("inzwischen geliefert", StringComparison.Ordinal));

        // Änderung und Lieferung im selben Augenblick: Nie ist mehr geliefert als bestellt.
        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 6 });
        await Task.WhenAll(vertrieb.PostAsJsonAsync(U(Pfad(a) + "/aenderung/bestaetigen"), new { version = I(a, "version") }), admin.PostAsJsonAsync(U(Pfad(a) + "/lieferung"), new { lieferschein = "GZ-2", zeilen = new[] { new { position = 10, menge = 2 } } }));
        a = await Get(vertrieb, Pfad(a));
        Assert.True(D(Position(a)["einteilung"]!, "geliefert") <= D(Position(a), "menge"));
    }

    // ---- Halt und Prüfliste ----

    [DatenbankFact]
    public async Task Halt_haelt_die_Lieferung_an_und_meldet_es_den_Folgemodulen()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(10), Zuschnitt(5, 500)));
        Task<JsonNode> Halt(HttpClient c, bool halt, string? grund, int? position, HttpStatusCode erwartet = HttpStatusCode.OK) => Post(c, Pfad(a) + "/halt", new { version = I(a, "version"), halt, grund, position }, erwartet);
        await Halt(av, true, "x", 10, HttpStatusCode.Forbidden);
        await Halt(vertrieb, true, null, 10, HttpStatusCode.BadRequest);
        await Halt(vertrieb, true, "x", 70, HttpStatusCode.BadRequest);
        a = await Halt(vertrieb, true, "Zeichnung in Klärung", 10);
        Assert.Equal((true, "Zeichnung in Klärung"), (Position(a)["halt"]!.GetValue<bool>(), T(Position(a), "haltgrund")));
        await Liefern(av, a, "H-1", 1, HttpStatusCode.BadRequest);
        a = await Liefern(av, a, "H-1", 5, position: 20);
        a = await Halt(vertrieb, true, "Kunde baut um", null);
        await Liefern(av, a, "H-2", 1, HttpStatusCode.Conflict);
        Assert.True(Liste(await Get(vertrieb, $"{A}?suche={T(a, "nummer")}"), "zeilen").Single()["halt"]!.GetValue<bool>());
        a = await Halt(vertrieb, false, null, null);
        a = await Halt(vertrieb, false, null, 10);
        Assert.Equal(4, await Ereignisse("geaendert", a));
        await Liefern(av, a, "H-3", 10);
    }

    /// <summary>Kundensperre und geänderte Vorgabe kommen als Ereignis, die Sperre des Index fragt die Liste selbst ab. Jede Zeile entscheidet ein Mensch.</summary>
    [DatenbankFact]
    public async Task Pruefliste_nennt_Sperren_und_Vorgaben_und_merkt_sich_die_Entscheidung()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        var a = await Bestaetigt("AE-6");
        var nummer = T(a, "nummer")!;
        async Task<List<JsonNode>> Zeilen() => [.. ((JsonArray)await Get(vertrieb, "/api/auftrag/pruefliste")).Select(z => z!).Where(z => T(z, "auftrag") == nummer)];
        Task Zustellen() => db.Factory.Services.GetRequiredService<Ereigniszusteller>().ZustellenAsync();
        Assert.Empty(await Zeilen());

        var k = await Post(admin, P, new { name = "Muster Prüfliste GmbH", strasse = "Weg 4", ort = "00004 Musterdorf" }, HttpStatusCode.Created);
        await db.AusfuehrenAsync($"update \"{{p}}auftrag\".auftrag set partner = '{T(k, "nummer")}' where nummer = '{nummer}'");
        await Post(admin, $"{P}/{T(k, "id")}/sperren", new { art = "Auftragssperre", sperrgrund = "Sonstiges", sperrtext = "vertraulicher Grund" });
        await Vorgabe(admin, T(k, "id")!, "Zeugnis", "A31Charge");
        await Zustellen();
        await Zustellen();
        var zeilen = await Zeilen();
        Assert.Equal(["Kundensperre", "Vorgabe"], zeilen.Select(z => T(z, "anlass")!).Order());
        Assert.DoesNotContain("vertraulich", string.Join("", zeilen.Select(z => z.ToJsonString())), StringComparison.Ordinal);
        Assert.Equal(2, Liste(await Get(av, Pfad(a)), "pruefung").Count);

        Task<JsonNode> Entscheiden(HttpClient c, JsonNode z, string entscheidung, string? vermerk = null, HttpStatusCode erwartet = HttpStatusCode.OK) =>
            Post(c, "/api/auftrag/pruefliste", new { auftrag = nummer, position = I(z, "position"), anlass = T(z, "anlass"), merkmal = T(z, "merkmal"), entscheidung, vermerk }, erwartet);
        var vorgabe = zeilen.Single(z => T(z, "anlass") == "Vorgabe");
        await Entscheiden(av, vorgabe, "Weiter", null, HttpStatusCode.Forbidden);
        await Entscheiden(vertrieb, vorgabe, "Weiter");
        await Entscheiden(vertrieb, vorgabe, "Weiter", null, HttpStatusCode.Conflict);
        await Entscheiden(vertrieb, zeilen.Single(z => T(z, "anlass") == "Kundensperre"), "Halt");
        Assert.Empty(await Zeilen());
        a = await Get(vertrieb, Pfad(a));
        Assert.True(Position(a)["halt"]!.GetValue<bool>());

        await db.AusfuehrenAsync($"update \"{{p}}material\".artikel_index set status = 'Gesperrt' where artikel_id = (select id from \"{{p}}material\".artikel where nummer = '{T(Position(a), "artikel")}')");
        var gesperrt = Assert.Single(await Zeilen());
        Assert.Equal(("Artikelsperre", "Index A ist gesperrt."), (T(gesperrt, "anlass"), T(gesperrt, "text")));
        await Entscheiden(av, gesperrt, "Weiter", null, HttpStatusCode.BadRequest);
        await Entscheiden(av, gesperrt, "Weiter", "Teile sind schon gefertigt");
        Assert.Empty(await Zeilen());
    }

    // ---- Termin, Sprache, Position dazu ----

    /// <summary>Der Kunde will ein Fertigteil früher. Die Arbeitsvorbereitung nennt einen anderen Tag; die Historie zeigt beide.</summary>
    [DatenbankFact]
    public async Task Frueherer_Termin_geht_an_die_Arbeitsvorbereitung_und_steht_in_der_Historie()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Bestaetigt("AE-7");
        var alt = DateOnly.Parse(T(Position(a)["einteilung"], "bestaetigterTermin")!, null);
        await Beantragen(vertrieb, a, HttpStatusCode.BadRequest, new { id = Id(a), wunschtermin = Tag(Heute.AddDays(-1)) });
        // Mittwoch vor dem zugesagten Tag: früher als zugesagt geht nur mit Grund, vorbelegt bleibt der zugesagte.
        var frueher = alt.AddDays(-1);
        while (frueher.DayOfWeek is not DayOfWeek.Wednesday)
        {
            frueher = frueher.AddDays(-1);
        }
        a = await Beantragen(vertrieb, a, new { id = Id(a), wunschtermin = Tag(frueher) });
        Assert.Equal(Tag(alt), T(Liste(a["aenderung"]!, "positionen").Single()["position"]!["einteilung"], "vorschlag"));
        await Post(av, Pfad(a) + "/aenderung/stand", new { version = I(a, "version"), termine = new[] { new { position = 10, termin = Tag(Heute.AddDays(-3)) } } }, HttpStatusCode.BadRequest);
        a = await Post(av, Pfad(a) + "/aenderung/stand", new { version = I(a, "version"), stand = "Material liegt da", termine = new[] { new { position = 10, termin = Tag(frueher), grund = "Vorgezogen" } } });
        a = await Aenderungsschritt(vertrieb, await Get(vertrieb, Pfad(a)), "bestaetigen");
        Assert.Equal((Tag(frueher), 484.20m), (T(Position(a)["einteilung"], "bestaetigterTermin"), D(a, "netto")));
        Assert.Contains(Liste(a, "terminhistorie"), h => T(h, "alt") == Tag(alt) && T(h, "neu") == Tag(frueher) && T(h, "grund") == "Vorgezogen" && T(h, "art") == "Bestaetigt");
    }

    /// <summary>
    /// Mehr Teile, dazu ein Wunsch, der vor dem frühesten Termin liegt: Ein Klick sagt den frühesten zu, nicht den Wunsch. Früher geht es wie vor der ersten Bestätigung nur mit Grund.
    /// </summary>
    [DatenbankFact]
    public async Task Mehrmenge_wird_mit_einem_Klick_nie_frueher_zugesagt_als_moeglich()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Bestaetigt("AE-71");
        var frueh = Heute.AddDays(3);
        while (frueh.DayOfWeek is not DayOfWeek.Wednesday)
        {
            frueh = frueh.AddDays(1);
        }
        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 200, preisBleibt = true, wunschtermin = Tag(frueh) });
        object Mit(string? grund) => new { version = I(a, "version"), termine = new[] { new { position = 10, einteilung = 1, termin = Tag(frueh), grund } } };
        var abgelehnt = await Post(av, Pfad(a) + "/aenderung/stand", Mit(null), HttpStatusCode.BadRequest);
        Assert.Contains("Früher als der früheste Termin", abgelehnt.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), StringComparison.Ordinal);
        var t = Liste(a["aenderung"]!, "positionen").Single()["position"]!["einteilung"]!;
        var fruehester = T(t, "fruehester")!;
        Assert.True(string.CompareOrdinal(Tag(frueh), fruehester) < 0);
        Assert.Equal((fruehester, Tag(frueh)), (T(t, "vorschlag"), T(t, "wunschtermin")));
        await Post(av, Pfad(a) + "/aenderung/stand", Mit("Doppelschicht"));

        // Andere Menge, neue Auskunft: jetzt mit einem Klick.
        a = await Beantragen(vertrieb, await Get(vertrieb, Pfad(a)), new { id = Id(a), menge = 210, preisBleibt = true, wunschtermin = Tag(frueh) });
        a = await Aenderungsschritt(av, a, "stand");
        Assert.Equal(fruehester, T(Liste(a["aenderung"]!, "positionen").Single()["position"]!["einteilung"], "bestaetigterTermin"));
    }

    /// <summary>Position dazu: 4 × 75,56 + 2 × 37,78 = 377,80 €; der Kunde bekommt die Änderung auf Englisch.</summary>
    [DatenbankFact]
    public async Task Position_dazu_und_der_Vergleich_auf_Englisch()
    {
        using var vertrieb = await Vertrieb();
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4)));
        await db.AusfuehrenAsync($"update \"{{p}}auftrag\".auftrag set sprache = 'en' where nummer = '{T(a, "nummer")}'");
        await Beantragen(vertrieb, a, HttpStatusCode.BadRequest, new { neu = new { art = "Zuschnitt", menge = 0, einheit = "STK" } });
        a = await Beantragen(vertrieb, a, new { neu = Zuschnitt(2, 500) });
        Assert.Equal([(20, "NeuePosition", null, "2"), (20, "Preis", null, "37.78")], Vergleich(a["aenderung"]!).Take(2));
        Assert.Equal(377.80m, D(a["aenderung"]!, "netto"));
        var text = await Pdftext(vertrieb, Pfad(a) + "/aenderung/vorschau");
        Assert.All(["Changes from version 1", "This version replaces version 1 of", "Previously", "New item", "2 pcs", "Net total"], x => Assert.Contains(x, text, StringComparison.Ordinal));
        Assert.All(["Änderung", "Bisher", "Neue Position", "Versand am", "ersetzt"], x => Assert.DoesNotContain(x, text, StringComparison.Ordinal));
        await db.AusfuehrenAsync($"update \"{{p}}auftrag\".auftrag set sprache = 'de' where nummer = '{T(a, "nummer")}'");
        a = await Aenderungsschritt(vertrieb, await Get(vertrieb, Pfad(a)), "bestaetigen");
        Assert.Equal((2, 377.80m, "Bestaetigt"), (Liste(a, "positionen").Count, D(a, "netto"), T(Position(a, 20), "status")));
    }

    // ---- Betrieb und Migration ----

    /// <summary>Ohne Angebote, Preise, Belegdruck, Kundenauskunft und Kalender gehen Änderung, Storno und Lieferung weiter, nur ohne PDF und ohne Vergleichspreis.</summary>
    [DatenbankFact]
    public async Task Aenderung_ohne_Nachbarmodule()
    {
        await using var basis = db.NeuerHost();
        await using var host = basis.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.Replace(ServiceDescriptor.Scoped<TwErp.Angebot.Contracts.IAngebotAuskunft>(_ => null!));
            s.Replace(ServiceDescriptor.Scoped<TwErp.Preise.Contracts.IPreisAuskunft>(_ => null!));
            s.Replace(ServiceDescriptor.Scoped<TwErp.Druck.Contracts.IBelegdruck>(_ => null!));
            s.Replace(ServiceDescriptor.Scoped<TwErp.Druck.Contracts.IBelegtexte>(_ => null!));
            s.Replace(ServiceDescriptor.Scoped<TwErp.Kernel.Kalender.IBetriebskalender>(_ => null!));
        }));
        using var c = host.Als(Systemrollen.Administrator);
        var a = await Post(c, A, new { partner = "100001", bestellnummer = "ON-2", positionen = new object[] { Zuschnitt(1) } }, HttpStatusCode.Created);
        (Position(a)["vonHand"], Position(a)["preis"], Position(a)["preisgrund"], Position(a)["farbe"]) = (true, 80m, "Telefonisch vereinbart", "natur");
        a = await Bestaetigen(c, await Put(c, Pfad(a), a));
        a = await Beantragen(c, a, new { id = Id(a), menge = 2 });
        Assert.Contains(Offen(a["aenderung"]!), x => x.Contains("gibt es keinen Preis", StringComparison.Ordinal));
        a = await Beantragen(c, a, new { id = Id(a), menge = 2, preisBleibt = true });
        a = await Aenderungsschritt(c, a, "bestaetigen");
        Assert.Equal((160m, 2, null), (D(a, "netto"), Liste(a, "bestaetigungen").Count, T(Liste(a, "bestaetigungen")[0], "beleg")));
        a = await Liefern(c, a, "ON-1", 2);
        Assert.Equal("Geliefert", T(a, "status"));
    }

    /// <summary>Bestätigte Aufträge von früher behalten Belege und Beträge; ihr Preis gilt als vereinbart, offene haben noch keinen.</summary>
    [DatenbankFact]
    public async Task Migration_laesst_bestaetigte_Auftraege_und_Belege_unveraendert()
    {
        var q = db.Praefix + "m3_";
        await using var host = db.NeuerHost(new() { ["Datenbank:SchemaPraefix"] = q });
        using var c = host.Als(Systemrollen.Administrator);
        var a = await Bestaetigen(c, await Telefon(c, HttpStatusCode.Created, Zuschnitt(4)));
        var beleg = Liste(a, "bestaetigungen").Single()["beleg"]!;
        var pfad = $"/api/dms/dokumente/{T(beleg, "dokument")}/versionen/{I(beleg, "version")}/inhalt";
        var vorher = await c.GetByteArrayAsync(U(pfad));
        var typ = AppDomain.CurrentDomain.GetAssemblies().Single(x => x.GetName().Name == "TwErp.Auftrag").GetTypes().Single(t => t.Name == "AuftragDbContext");
        await using (var scope = Systemkontext.Beginnen(host.Services, "900", "Test"))
        {
            var wanderer = ((DbContext)scope.ServiceProvider.GetRequiredService(typ)).GetService<IMigrator>();
            await wanderer.MigrateAsync("20261228060859_AuftragssucheUndTeilbestellung");
            await wanderer.MigrateAsync();
        }
        Assert.Equal(vorher, await c.GetByteArrayAsync(U(pfad)));
        var danach = await Get(c, Pfad(a));
        Assert.Equal((302.24m, I(a, "version"), 1), (D(danach, "netto"), I(danach, "version"), Liste(danach, "bestaetigungen").Count));
        Assert.Equal(0, await db.ZaehleAsync($"select count(*) from \"{q}auftrag\".position where (status = 'Offen') <> (vereinbart is null) or (status <> 'Offen' and (vereinbart, vereinbart_je) is distinct from (preis, preiseinheit))"));
        danach = await Beantragen(c, danach, new { id = Id(danach), menge = 5 });
        Assert.Equal(377.80m, D(await Aenderungsschritt(c, danach, "bestaetigen"), "netto"));
    }
}

using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Tenancy;
using TwErp.Vorgang.Contracts;

namespace TwErp.Datenbank.Tests;

/// <summary>Dieselben Wege an der zweiten Person vorbei wie vor der ersten Bestätigung, diesmal über „Ändern“; dazu Aufgaben, „bei:“ und Termine einer Änderung.</summary>
public sealed partial class AuftragDatenbankTests
{
    private async Task<Aufgabensoll?> Aufgabe(string automatik, JsonNode a)
    {
        await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
        return (await scope.ServiceProvider.GetServices<IAufgabenquelle>().Single(s => s.Automatik == automatik).SollAsync([T(a, "nummer")!])) is [var erste, ..] ? erste : null;
    }

    private static List<string> Hinweise(JsonNode aenderung) => [.. Liste(aenderung, "hinweise").Select(h => h.ToString())];

    /// <summary>
    /// Kalkuliert 35,22 je 10, angeboten und bestätigt 33,81. Auf 32,50 sind es gegen das Vereinbarte nur 3,87 %, mit dem Nachlass im Angebot aber 7,72 %. Danach das Werkzeug zu 132,00 € storniert, während das Teil bestellt bleibt:
    /// ein Nachlass in voller Höhe. Ist er bestätigt, fragt die nächste Änderung nicht noch einmal danach.
    /// </summary>
    [DatenbankFact]
    public async Task Aenderung_zaehlt_den_Nachlass_im_Angebot_und_stornierte_Einmalkosten()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        var a = await Post(vertrieb, A, new { angebot = await Angenommen("AF-1", 100, "AF-1", lieferzeit: 10, nachlass: 4m) }, HttpStatusCode.Created);
        await ArtikelFreigeben(T(Position(a), "artikel")!);
        await Zusagen(av, await Get(av, Pfad(a)));
        a = await Bestaetigen(vertrieb, await Get(vertrieb, Pfad(a)));
        Assert.Equal(33.81m, D(Position(a), "preis"));

        a = await Beantragen(vertrieb, a, new { id = Id(a), vonHand = true, preis = 32.50m });
        Assert.Equal("Position 10: mit dem Nachlass im Angebot zusammen 7,72 % unter dem ursprünglichen Preis", Assert.Single(Gruende(a["aenderung"]!)));
        Assert.Equal(("Freigabe", "Änderung freigeben"), (T(a, "wartetAuf"), (await Aufgabe("auftrag.freigabe.melden", a))!.Titel));

        a = await Beantragen(vertrieb, a, new { id = Id(a, 20), storno = "Preis" });
        Assert.Equal("Einmalkosten „Formdrehmeißel“ aus dem Angebot entfernt (132,00 €)", Assert.Single(Gruende(a["aenderung"]!)));
        await Aenderungsschritt(admin, a, "bestaetigen", HttpStatusCode.BadRequest);
        a = await Aenderungsschritt(admin, a, "freigeben");
        Assert.Equal(("Freigabe", "Storno bestätigen"), (T(a, "wartetAuf"), (await Aufgabe("auftrag.freigabe.melden", a))!.Titel));
        a = await Aenderungsschritt(admin, a, "bestaetigen");
        Assert.Empty(Gruende((await Beantragen(vertrieb, a, new { id = Id(a), vonHand = true, preis = 34.00m }))["aenderung"]!));
    }

    /// <summary>Freigegeben ist genau das Teil im Antrag. Ein anderer Artikel ist ein anderes Geschäft, auch zum selben Preis; ist er aus PA66 statt PA6, steht das dabei.</summary>
    [DatenbankFact]
    public async Task Anderer_Artikel_nimmt_der_Aenderung_die_Freigabe_und_nennt_den_Werkstoff()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        await Post(av, "/api/material/werkstoffe", new { nummer = "PA66", bezeichnung = "PA 66 (Polyamid 66)", kurzname = "PA 66", art = "Kunststoff", dichteGcm3 = 1.14m }, HttpStatusCode.Created);
        var (a, b) = (await Bestaetigt("AF-2"), await Bestaetigt("AF-3"));
        var anderer = T(Position(b), "artikel")!;
        await db.AusfuehrenAsync($"update \"{{p}}material\".artikel x set werkstoff_id = (select id from \"{{p}}material\".werkstoff where mandant_nummer = '900' and nummer = case when x.nummer = '{anderer}' then 'PA66' else 'PA6' end) where nummer in ('{anderer}', '{T(Position(a), "artikel")}')");

        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 10, preisBleibt = true });
        a = await Aenderungsschritt(av, a, "stand");
        a = await Aenderungsschritt(admin, await Get(admin, Pfad(a)), "freigeben");
        Assert.Equal(("test", "Vertrieb"), (T(a["aenderung"], "freigabeVon"), T(a, "wartetAuf")));
        // Unverändert noch einmal gesichert bleibt sie stehen.
        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 10, preisBleibt = true });
        Assert.Equal("test", T(a["aenderung"], "freigabeVon"));

        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 10, artikel = anderer, vonHand = true, preis = 35.22m });
        var x = a["aenderung"]!;
        Assert.Equal((null, true, "Arbeitsvorbereitung"), (T(x, "freigabeVon"), x["freigabepflichtig"]!.GetValue<bool>(), T(a, "wartetAuf")));
        Assert.Contains(Hinweise(x), h => h.Contains("Bestätigt ist PA 6", StringComparison.Ordinal) && h.Contains("ist aus PA 66", StringComparison.Ordinal));
    }

    /// <summary>
    /// Standardpreis 6,80 €/kg. Wer die Änderung schreibt, hat 5,00 selbst vereinbart. Solange das wartet, rechnet auch die Änderung mit 6,80; hat eine zweite Person die Vereinbarung freigegeben, gilt 5,00 ohne zweite Entscheidung.
    /// Artikel 50000001 hat keinen Standardpreis: Dort bleibt die eigene Vereinbarung ein Preis ohne Vergleich, 10 × 60,00 = 600,00 € über 500 €.
    /// </summary>
    [DatenbankFact]
    public async Task Vereinbarung_zaehlt_in_der_Aenderung_wie_im_Auftrag()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        using var leitung = await Angemeldet("demo.vertriebsleitung", "Demo-Vertriebsleitung-900!");
        var kunde = T(await Post(admin, P, new { name = $"Beispiel Vereinbarung {Guid.NewGuid():N} GmbH", trotzdem = true }, HttpStatusCode.Created), "nummer");
        async Task<JsonNode> Vereinbare(string artikel, string? index, string einheit, decimal preis) => (await Post(vertrieb, "/api/preise/vereinbarungen", new { kunde, artikel, index, einheit, stufen = new[] { new { abMenge = 0m, preis } }, gueltigAb = Tag(Heute), belegart = "Bestellung", belegnummer = "4711" }, HttpStatusCode.Created))["vereinbarung"]!;
        var wartend = await Vereinbare("30000001", null, "KG", 5.00m);
        await Vereinbare("50000001", "B", "STK", 60m);
        var a = await Bestaetigen(admin, await Telefon(admin, HttpStatusCode.Created, Zuschnitt(4)));
        await db.AusfuehrenAsync($"update \"{{p}}auftrag\".auftrag set partner = '{kunde}' where nummer = '{T(a, "nummer")}'");
        object dazu = new { neu = new { art = "Artikel", artikel = "30000001", menge = 20, einheit = "KG" } };
        async Task<JsonNode> Rechne(object position) => await Post(vertrieb, Pfad(a) + "/aenderung/rechnen", Aenderung(a, position));
        static decimal? Preis(JsonNode probe) => D(Liste(probe, "positionen").Select(x => x["position"]!).Single(x => I(x, "nummer") == 20), "preis");

        var probe = await Rechne(dazu);
        Assert.Equal((6.80m, 0), (Preis(probe), Gruende(probe).Count));
        var v = Liste(await Get(leitung, $"/api/preise/vereinbarungen?nummern={T(wartend, "nummer")}"), "zeilen").Single();
        await Post(leitung, $"/api/preise/vereinbarungen/{T(v, "id")}/freigeben", new { version = 1 });
        probe = await Rechne(dazu);
        Assert.Equal((5.00m, 0), (Preis(probe), Gruende(probe).Count));

        object ohneStandard = new { neu = new { art = "Artikel", artikel = "50000001", artikelIndex = "B", menge = 10, einheit = "STK" } };
        Assert.Matches("^Position 20: Preis ohne Vergleich über 500 € \\(Preisvereinbarung .+ selbst angelegt\\)$", Assert.Single(Gruende(await Rechne(ohneStandard))));
        a = await Beantragen(vertrieb, a, ohneStandard);
        // Auch wer den Antrag nur liest, sieht denselben Grund.
        Assert.Matches("ohne Vergleich über 500 €", Assert.Single(Gruende((await Get(admin, Pfad(a)))["aenderung"]!)));
        await Aenderungsschritt(vertrieb, a, "bestaetigen", HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Niemand kennt die Lieferzeit: Auch zur Änderung ist kein Termin vorbelegt, und „Stand melden“ ohne Tag geht nicht. „bei:“, Liste, Aufgabe, ihr Titel und ihr Bedarf sagen dabei dasselbe, für Änderung, Halt und Storno.
    /// </summary>
    [DatenbankFact]
    public async Task Aenderung_ohne_Lieferzeit_und_ihre_Aufgaben()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        var a = await Post(vertrieb, A, new { angebot = await Angenommen("AF-4", 100, "AF-4") }, HttpStatusCode.Created);
        await ArtikelFreigeben(T(Position(a), "artikel")!);
        var tag = Heute.AddDays(30);
        while (tag.DayOfWeek is not DayOfWeek.Wednesday)
        {
            tag = tag.AddDays(1);
        }
        await Zusagen(av, await Get(av, Pfad(a)), termin: _ => Tag(tag));
        a = await Bestaetigen(vertrieb, await Get(vertrieb, Pfad(a)));
        async Task<string?> InDerListe() => T(Liste(await Get(vertrieb, $"{A}?suche={T(a, "nummer")}"), "zeilen").Single(), "wartetAuf");

        var wunsch = Tag(tag.AddDays(-7));
        a = await Beantragen(vertrieb, a, new { id = Id(a), wunschtermin = wunsch });
        var t = Liste(a["aenderung"]!, "positionen").Single()["position"]!["einteilung"]!;
        Assert.Equal((wunsch, null, null), (T(t, "wunschtermin"), T(t, "vorschlag"), T(t, "bestaetigterTermin")));
        var aufgabe = (await Aufgabe("auftrag.klaerung.melden", a))!;
        Assert.Equal(("Arbeitsvorbereitung", "Arbeitsvorbereitung", "Stand der Fertigung nennen", wunsch), (T(a, "wartetAuf"), await InDerListe(), aufgabe.Titel, Tag(aufgabe.Bedarf!.Value)));
        Assert.Null(await Aufgabe("auftrag.freigabe.melden", a));

        // Halt ändert nicht, wer dran ist.
        a = await Post(vertrieb, Pfad(a) + "/halt", new { version = I(a, "version"), halt = true, grund = "Kunde prüft" });
        Assert.Equal(("Arbeitsvorbereitung", "Stand der Fertigung nennen"), (T(a, "wartetAuf"), (await Aufgabe("auftrag.klaerung.melden", a))!.Titel));

        await Aenderungsschritt(av, a, "stand", HttpStatusCode.BadRequest);
        a = await Post(av, Pfad(a) + "/aenderung/stand", new { version = I(a, "version"), termine = new[] { new { position = 10, einteilung = 1, termin = wunsch } } });
        a = await Get(vertrieb, Pfad(a));
        aufgabe = (await Aufgabe("auftrag.bestaetigung.erinnern", a))!;
        Assert.Equal(("Vertrieb", "Vertrieb", "Änderung bestätigen", wunsch), (T(a, "wartetAuf"), await InDerListe(), aufgabe.Titel, Tag(aufgabe.Bedarf!.Value)));
        Assert.Null(await Aufgabe("auftrag.klaerung.melden", a));

        a = await Beantragen(vertrieb, a, new { id = Id(a), storno = "BedarfEntfallen" }, new { id = Id(a, 20), storno = "BedarfEntfallen" });
        Assert.Equal(("Arbeitsvorbereitung", "Storno: Stand nennen"), (T(a, "wartetAuf"), (await Aufgabe("auftrag.klaerung.melden", a))!.Titel));
        // Fällt alles weg, sind die Einmalkosten kein Nachlass.
        Assert.Empty(Gruende(a["aenderung"]!));
        a = await Aenderungsschritt(av, a, "stand");
        Assert.Equal(("Freigabe", "Storno bestätigen"), (T(a, "wartetAuf"), (await Aufgabe("auftrag.freigabe.melden", a))!.Titel));
        a = await Aenderungsschritt(admin, a, "bestaetigen");
        Assert.Equal("Storniert", T(a, "status"));
        Assert.Null(await Aufgabe("auftrag.freigabe.melden", a));
    }
}

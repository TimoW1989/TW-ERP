using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Tenancy;
using TwErp.Vorgang.Contracts;

namespace TwErp.Datenbank.Tests;

/// <summary>Zusagen ohne Lieferzeit und Wege an der zweiten Person vorbei, nachgestellt aus der Testrunde auf v2026.12.33.</summary>
public sealed partial class AuftragDatenbankTests
{
    private static readonly string[] Anhaengsel = ["0", "6", "R", "-GF30", " Regenerat"];

    private static readonly int[] PositionZehn = [10];

    private static object FreiesTeil(string zeichnung, decimal preis, string? wunsch = null) => new
    {
        art = "Frei",
        bezeichnung = "Halteplatte",
        zeichnungsnummer = zeichnung,
        index = "A",
        werkstoff = "C45",
        oberflaeche = "brüniert",
        menge = 10,
        einheit = "STK",
        vonHand = true,
        preis,
        preisgrund = "Telefonisch vereinbart",
        wunschtermin = wunsch,
    };

    private static List<string> Gruende(JsonNode a) => [.. Liste(a, "freigabegruende").Select(g => g.ToString().Replace('\u00a0', ' '))];

    /// <summary>„Wie vorgeschlagen“ darf nicht den Wunsch des Kunden zusagen, wenn niemand die Lieferzeit kennt.</summary>
    [DatenbankFact]
    public async Task Ohne_Lieferzeit_ist_kein_Termin_vorbelegt()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Post(vertrieb, A, new { partner = "100001", bestellnummer = "FG-1", positionen = new[] { FreiesTeil("FG-1", 10m, Tag(Heute.AddDays(1))) } }, HttpStatusCode.Created);
        var t = Position(await Get(av, Pfad(a)))["einteilung"]!;
        Assert.Equal((Tag(Heute.AddDays(1)), null, null), (T(t, "wunschtermin") ?? T(Position(a), "wunschtermin"), T(t, "fruehester"), T(t, "vorschlag")));
        // Bewusst eingegeben geht jeder Arbeitstag weiterhin.
        var tag = Heute.AddDays(30);
        while (tag.DayOfWeek is not DayOfWeek.Wednesday)
        {
            tag = tag.AddDays(1);
        }
        Assert.Equal(Tag(tag), T(Position(await Zusagen(av, await Get(av, Pfad(a)), termin: _ => Tag(tag)))["einteilung"], "bestaetigterTermin"));
    }

    /// <summary>10 × 60,00 = 600,00 € ohne Vergleich: freigegeben. Danach ist jede Angabe, die Teil, Preis oder Bedingungen bestimmt, ein anderes Geschäft.</summary>
    [DatenbankFact]
    public async Task Freigabe_verfaellt_mit_jeder_Aenderung_an_Teil_Preis_oder_Bedingungen()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var a = await Post(vertrieb, A, new { partner = "100001", bestellnummer = "FG-2", positionen = new[] { FreiesTeil("Z-2041-12", 60m) } }, HttpStatusCode.Created);
        (string Was, Action<JsonNode> Tun)[] aenderungen =
        [
            ("Artikel", e => Position(e)["artikel"] = "50000002"),
            ("Bezeichnung", e => Position(e)["bezeichnung"] = "Grundplatte"),
            ("Menge und Preis bei gleichem Wert", e => (Position(e)["menge"], Position(e)["preis"]) = (20, 30m)),
            ("Lieferbedingung", e => e["lieferbedingung"] = "Unfrei ab Werk"),
            ("Zahlungsbedingung", e => e["zahlungsbedingung"] = "90 Tage netto"),
            ("Text", e => Position(e)["text"] = "Mit Prüfprotokoll"),
        ];
        foreach (var (was, tun) in aenderungen)
        {
            a = await Post(admin, Pfad(a) + "/freigeben", new { version = I(a, "version") });
            Assert.Equal("test", T(a, "freigabeVon"));
            var e = (await Get(vertrieb, Pfad(a))).DeepClone();
            tun(e);
            a = await Put(vertrieb, Pfad(a), e);
            Assert.True(T(a, "freigabeVon") is null && a["freigabepflichtig"]!.GetValue<bool>(), $"{was}: Die Freigabe steht noch.");
        }
        // Unverändert gesichert bleibt sie stehen.
        a = await Post(admin, Pfad(a) + "/freigeben", new { version = I(a, "version") });
        Assert.Equal("test", T(await Put(vertrieb, Pfad(a), a.DeepClone()), "freigabeVon"));
    }

    /// <summary>Jede Angabe des freien Teils einzeln: Zeichnung, Index, Werkstoff, Oberfläche.</summary>
    [DatenbankTheory]
    [InlineData("zeichnungsnummer", "FG-3X")]
    [InlineData("index", "B")]
    [InlineData("werkstoff", "S235JR")]
    [InlineData("oberflaeche", "verzinkt")]
    public async Task Freigabe_gilt_nur_fuer_dieses_Teil(string feld, string neu)
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var a = await Post(vertrieb, A, new { partner = "100001", bestellnummer = $"FG-3{feld}", positionen = new[] { FreiesTeil("FG-3", 60m) } }, HttpStatusCode.Created);
        a = await Post(admin, Pfad(a) + "/freigeben", new { version = I(a, "version") });
        var e = (await Get(vertrieb, Pfad(a))).DeepClone();
        Position(e)[feld] = neu;
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal((neu, null), (T(Position(a), feld), T(a, "freigabeVon")));
    }

    /// <summary>Im Kopf eingetragen statt aus der Bestellung übernommen: dieselbe Freigabe. Zurück auf das Vereinbarte braucht keine.</summary>
    [DatenbankFact]
    public async Task Andere_Lieferbedingung_im_Kopf_braucht_die_zweite_Person()
    {
        using var vertrieb = await Vertrieb();
        var a = await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4));
        Assert.Empty(Gruende(a));
        var (e, vereinbart) = (a.DeepClone(), T(a, "lieferbedingung"));
        e["lieferbedingung"] = "Frei Haus, Lieferant zahlt den Expressversand";
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal(("Andere Lieferbedingung als vereinbart", vereinbart, "Freigabe"), (Assert.Single(Gruende(a)), T(a, "lieferungsvorgabe"), T(a, "wartetAuf")));
        await Bestaetigen(vertrieb, a, HttpStatusCode.BadRequest);
        e = a.DeepClone();
        e["lieferbedingung"] = vereinbart;
        Assert.Empty(Gruende(await Put(vertrieb, Pfad(a), e)));

        // Gleich beim Anlegen eingetragen ist es dasselbe.
        a = await Post(vertrieb, A, new { partner = "100001", bestellart = "Telefonisch", besteller = "Erika Beispiel", lieferbedingung = "Unfrei", positionen = new[] { Zuschnitt(4) } }, HttpStatusCode.Created);
        Assert.Equal("Andere Lieferbedingung als vereinbart", Assert.Single(Gruende(a)));
    }

    /// <summary>Drei Teile zu 10 × 20,00 = 200,00 €: jedes unter 500 €, zusammen 600,00 €.</summary>
    [DatenbankFact]
    public async Task Freie_Preise_auf_mehrere_Positionen_verteilt()
    {
        using var vertrieb = await Vertrieb();
        var a = await Post(vertrieb, A, new { partner = "100001", bestellnummer = "FG-5", positionen = new[] { FreiesTeil("FG-5A", 20m), FreiesTeil("FG-5B", 20m) } }, HttpStatusCode.Created);
        Assert.Empty(Gruende(a));
        a = await Post(vertrieb, A, new { partner = "100001", bestellnummer = "FG-5b", positionen = new[] { FreiesTeil("FG-5A", 20m), FreiesTeil("FG-5B", 20m), FreiesTeil("FG-5C", 20m) } }, HttpStatusCode.Created);
        Assert.Equal("Nachlässe und freie Preise zusammen 600,00 €, mehr als 500 €", Assert.Single(Gruende(a)));
    }

    /// <summary>
    /// Kalkuliert 35,22 je 10, angeboten mit 4 %: 33,81. Im Auftrag 32,50: gegen das Angebot 3,87 %, zusammen (35,22 − 32,50) ÷ 35,22 = 7,72 %. Der angebotene Preis selbst braucht nichts.
    /// Danach das Werkzeug zu 132,00 € gestrichen.
    /// </summary>
    [DatenbankFact]
    public async Task Zweimal_Nachlass_und_gestrichene_Einmalkosten()
    {
        using var vertrieb = await Vertrieb();
        var angebot = await Angenommen("FG-6", 100, "FG-6", nachlass: 4m);
        var a = await Post(vertrieb, A, new { angebot }, HttpStatusCode.Created);
        Assert.Equal((33.81m, 0), (D(Position(a), "preis"), Gruende(a).Count));
        var e = a.DeepClone();
        (Position(e)["vonHand"], Position(e)["preis"], Position(e)["preisgrund"]) = (true, 32.50m, "Nachverhandelt");
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal("Position 10: mit dem Nachlass im Angebot zusammen 7,72 % unter dem ursprünglichen Preis", Assert.Single(Gruende(a)));

        e = a.DeepClone();
        (Position(e)["vonHand"], Position(e)["preis"], Position(e)["preisgrund"]) = (false, null, null);
        e["positionen"]!.AsArray().Remove(Position(e, 20));
        a = await Put(vertrieb, Pfad(a), e);
        Assert.Equal((33.81m, 1), (D(Position(a), "preis"), Liste(a, "positionen").Count));
        Assert.Equal("Einmalkosten „Formdrehmeißel“ aus dem Angebot entfernt (132,00 €)", Assert.Single(Gruende(a)));
    }

    /// <summary>
    /// Standardpreis der Platte 6,80 €/kg. Der Vertrieb vereinbart selbst 5,00: Solange das wartet, rechnet der Auftrag mit 6,80. Hat eine zweite Person es freigegeben, gilt 5,00, und am Auftrag entscheidet niemand
    /// noch einmal. 6,46 liegt in der Grenze und braucht beides nicht.
    /// </summary>
    [DatenbankFact]
    public async Task Freigegebene_Vereinbarung_ist_ein_gefundener_Preis_eine_wartende_nicht()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        using var leitung = await Angemeldet("demo.vertriebsleitung", "Demo-Vertriebsleitung-900!");
        var kunde = T(await Post(admin, P, new { name = $"Beispiel Vereinbarung {Guid.NewGuid():N} GmbH", trotzdem = true }, HttpStatusCode.Created), "nummer");
        async Task<string> Vereinbare(decimal preis) => T((await Post(vertrieb, "/api/preise/vereinbarungen", new { kunde, artikel = "30000001", einheit = "KG", stufen = new[] { new { abMenge = 0m, preis } }, gueltigAb = Tag(Heute), belegart = "Bestellung", belegnummer = "4711" }, HttpStatusCode.Created))["vereinbarung"], "nummer")!;
        async Task<JsonNode> Bestelle(string nummer) => await Post(vertrieb, A, new { partner = kunde, bestellnummer = nummer, positionen = new[] { new { art = "Artikel", artikel = "30000001", menge = 20, einheit = "KG" } } }, HttpStatusCode.Created);

        await Vereinbare(6.46m);
        var a = await Bestelle("FG-7a");
        Assert.Equal((6.46m, 0), (D(Position(a), "preis"), Gruende(a).Count));

        var wartend = await Vereinbare(5.00m);
        a = await Bestelle("FG-7b");
        Assert.Equal((6.46m, 0), (D(Position(a), "preis"), Gruende(a).Count));
        Assert.Contains($"{wartend} wartet auf die Freigabe", Position(a).ToJsonString(System.Text.Json.JsonSerializerOptions.Web), StringComparison.Ordinal);

        var v = Liste(await Get(leitung, $"/api/preise/vereinbarungen?nummern={wartend}"), "zeilen").Single();
        await Post(vertrieb, $"/api/preise/vereinbarungen/{T(v, "id")}/freigeben", new { version = 1 }, HttpStatusCode.Forbidden);
        await Post(leitung, $"/api/preise/vereinbarungen/{T(v, "id")}/freigeben", new { version = 1 });
        a = await Bestelle("FG-7c");
        Assert.Equal((5.00m, 0), (D(Position(a), "preis"), Gruende(a).Count));
    }

    /// <summary>Ohne Standardpreis gilt eine Vereinbarung sofort, der Auftrag behandelt die eigene aber wie einen Preis ohne Vergleich: 10 × 60,00 = 600,00 € über 500 €. Die eines anderen nicht.</summary>
    [DatenbankTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Eigene_Vereinbarung_ohne_Standardpreis_bleibt_ein_Preis_ohne_Vergleich(bool selbst)
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var kunde = T(await Post(admin, P, new { name = $"Beispiel Vereinbarung {Guid.NewGuid():N} GmbH", trotzdem = true }, HttpStatusCode.Created), "nummer");
        var artikel = await Get(vertrieb, "/api/material/artikel/50000001");
        var index = T(artikel, "zeichnungsindex");
        var v = await Post(selbst ? vertrieb : admin, "/api/preise/vereinbarungen", new { kunde, artikel = "50000001", index, einheit = "STK", stufen = new[] { new { abMenge = 0m, preis = 60m } }, gueltigAb = Tag(Heute), belegart = "Bestellung", belegnummer = "4712" }, HttpStatusCode.Created);
        Assert.Contains("keinen Standardpreis", T(v, "freigabehinweis"), StringComparison.Ordinal);
        Assert.False(v["vereinbarung"]!["wartetAufFreigabe"]!.GetValue<bool>());
        var a = await Post(vertrieb, A, new { partner = kunde, bestellnummer = "FG-8v", positionen = new[] { new { art = "Artikel", artikel = "50000001", artikelIndex = index, menge = 10, einheit = "STK" } } }, HttpStatusCode.Created);
        Assert.Equal((60m, selbst ? 1 : 0), (D(Position(a), "preis"), Gruende(a).Count));
    }

    /// <summary>Ein Teil nach Zeichnung hat keinen Standardpreis. Der Preis des angenommenen Angebots, als Vereinbarung festgehalten, gilt beim Folgeauftrag ohne zweite Person: Normalfall.</summary>
    [DatenbankFact]
    public async Task Vereinbarung_aus_dem_angenommenen_Angebot_braucht_im_Folgeauftrag_nichts()
    {
        using var vertrieb = await Vertrieb();
        var angebot = await Angenommen("FG-12", 100, "FG-12");
        var q = await Get(vertrieb, $"{V}/nummer/{angebot}");
        Assert.Equal("Angelegt", T(Liste(await Post(vertrieb, $"{V}/{T(q, "id")}/vereinbarung", new { positionen = PositionZehn }), "zeilen").Single(), "befund"));
        // Solange das Angebot gilt, geht es vor; danach zählt die Vereinbarung.
        await db.AusfuehrenAsync($"update \"{{p}}angebot\".angebot set angebotsdatum = '{Tag(Heute.AddDays(-30))}', gueltig_bis = '{Tag(Heute.AddDays(-2))}' where nummer = '{angebot}'");
        var a = await Post(vertrieb, A, new { partner = "100001", bestellnummer = "FG-12b", positionen = new[] { new { art = "Artikel", artikel = T(Position(q), "artikel"), menge = 100, einheit = "STK" } } }, HttpStatusCode.Created);
        Assert.Equal(35.22m, D(Position(a), "preis"));
        Assert.Contains("Vereinbarung V-", Position(a).ToJsonString(System.Text.Json.JsonSerializerOptions.Web), StringComparison.Ordinal);
        Assert.Empty(Gruende(a));
    }

    /// <summary>„bei:“ am Auftrag und die Aufgaben sagen dasselbe: erst die Arbeitsvorbereitung, dann die zweite Person. Ohne Preis gibt es nichts freizugeben.</summary>
    [DatenbankFact]
    public async Task Freigabeaufgabe_erst_wenn_der_Auftrag_dort_liegt()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var wunsch = Tag(Heute.AddDays(40));
        async Task<Aufgabensoll?> Aufgabe(string automatik, JsonNode x)
        {
            await using var scope = Systemkontext.Beginnen(db.Factory.Services, "900", "Test");
            return (await scope.ServiceProvider.GetServices<IAufgabenquelle>().Single(s => s.Automatik == automatik).SollAsync([T(x, "nummer")!])) is [var erste, ..] ? erste : null;
        }

        // Freies Teil zu 600,00 €: Der Artikel fehlt, also ist die Arbeitsvorbereitung dran.
        var a = await Post(vertrieb, A, new { partner = "100001", bestellnummer = "FG-13", positionen = new[] { FreiesTeil("FG-13", 60m, wunsch) } }, HttpStatusCode.Created);
        Assert.Equal((1, "Arbeitsvorbereitung"), (Gruende(a).Count, T(a, "wartetAuf")));
        Assert.Null(await Aufgabe("auftrag.freigabe.melden", a));
        var klaeren = await Aufgabe("auftrag.klaerung.melden", a);
        Assert.Equal((null, wunsch), (klaeren!.Titel, Tag(klaeren.Bedarf!.Value)));

        a = await Post(av, Pfad(a) + "/klaerung", new { position = 10, art = "Rueckfrage", vermerk = "Gilt die Zeichnung vom Mai?" });
        Assert.Equal("Rückfrage beantworten", (await Aufgabe("auftrag.bestaetigung.erinnern", a))!.Titel);

        // Zuschnitt mit anderer Lieferbedingung: fertig bis auf die zweite Person.
        a = await Post(vertrieb, A, new { partner = "100001", bestellart = "Telefonisch", besteller = "Erika Beispiel", lieferbedingung = "Unfrei", positionen = new[] { Zuschnitt(4) } }, HttpStatusCode.Created);
        Assert.Equal("Freigabe", T(a, "wartetAuf"));
        Assert.NotNull(await Aufgabe("auftrag.freigabe.melden", a));
        using var admin = db.Client();
        a = await Post(admin, Pfad(a) + "/freigabe/zurueck", new { version = I(a, "version"), grund = "Bitte klären" });
        Assert.Null(await Aufgabe("auftrag.freigabe.melden", a));
        Assert.Equal("Freigabe zurückgegeben", (await Aufgabe("auftrag.bestaetigung.erinnern", a))!.Titel);

        // Preis unbekannt: erst der Preis, dann die Freigabe.
        a = await Post(vertrieb, A, new { partner = "100001", bestellart = "Telefonisch", besteller = "Erika Beispiel", lieferbedingung = "Unfrei", positionen = new object[] { new { art = "Artikel", artikel = "50000003", menge = 100, einheit = "STK" } } }, HttpStatusCode.Created);
        Assert.Null(T(Position(a), "preis"));
        Assert.NotEqual("Freigabe", T(a, "wartetAuf"));
        Assert.Null(await Aufgabe("auftrag.freigabe.melden", a));
    }

    /// <summary>Das Angebot galt bis vorgestern; mit einem Eingang davor gilt es wieder. Das geht nur mit Grund, und der steht am Auftrag.</summary>
    [DatenbankFact]
    public async Task Frueherer_Eingang_fuer_ein_abgelaufenes_Angebot_braucht_einen_Grund()
    {
        using var vertrieb = await Vertrieb();
        var angebot = await Angenommen("FG-8", 100, "", annehmen: false);
        var artikel = T(Position(await Get(vertrieb, $"{V}/nummer/{angebot}")), "artikel");
        await db.AusfuehrenAsync($"update \"{{p}}angebot\".angebot set angebotsdatum = '{Tag(Heute.AddDays(-30))}', gueltig_bis = '{Tag(Heute.AddDays(-2))}' where nummer = '{angebot}'");
        object Neu(int tage, string? grund = null) => new
        {
            partner = "100001",
            bestellnummer = "FG-8",
            bestelldatum = Tag(Heute.AddDays(-tage)),
            eingang = Tag(Heute.AddDays(-tage)),
            eingangsgrund = grund,
            positionen = new[] { new { art = "Artikel", artikel, menge = 100, einheit = "STK" } },
        };
        var heute = await Post(vertrieb, A + "/rechnen", Neu(0));
        Assert.Equal((null, null), (T(Position(heute), "preis"), T(heute, "altangebot")));
        var probe = await Post(vertrieb, A + "/rechnen", Neu(3));
        Assert.Equal(35.22m, D(Position(probe), "preis"));
        Assert.Contains("galt nur bis", T(probe, "altangebot"), StringComparison.Ordinal);
        Assert.Contains("Bitte angeben, warum", (await Post(vertrieb, A, Neu(3), HttpStatusCode.BadRequest)).ToJsonString(), StringComparison.Ordinal);
        var a = await Post(vertrieb, A, Neu(3, "Lag im Posteingang der Zentrale"), HttpStatusCode.Created);
        Assert.Contains(a["hinweise"]!.AsArray(), h => h!.ToString().Contains("Lag im Posteingang der Zentrale", StringComparison.Ordinal));
    }

    /// <summary>Wer freigibt, sieht am Auftrag, dass jemand an den Grenzen gedreht hat; der Vertrieb und die Arbeitsvorbereitung nicht.</summary>
    [DatenbankFact]
    public async Task Geaenderte_Freigabegrenzen_stehen_am_Auftrag()
    {
        const string E = "/api/auftrag/einstellung";
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        var a = await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4));
        var stand = await Get(admin, E);
        stand["freigabeProzent"] = 40;
        stand = await Put(admin, E, stand);
        try
        {
            Assert.Equal("test", T((await Get(admin, Pfad(a)))["grenzenstand"], "von"));
            Assert.Null((await Get(vertrieb, Pfad(a)))["grenzenstand"]);
            Assert.Null((await Get(av, Pfad(a)))["grenzenstand"]);
        }
        finally
        {
            stand["freigabeProzent"] = 5;
            await Put(admin, E, stand);
        }
    }

    /// <summary>Der zugeordnete Artikel wird nachträglich auf einen anderen Werkstoff gestellt: Das steht am Auftrag, bevor er hinausgeht.</summary>
    [DatenbankFact]
    public async Task Geaenderter_Werkstoff_am_Artikel_ist_vor_dem_Bestaetigen_sichtbar()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var a = await Bestaetigbar("FG-9", "FG-9");
        Assert.DoesNotContain(a["hinweise"]!.AsArray(), h => h!.ToString().Contains("Bitte vor dem Bestätigen prüfen", StringComparison.Ordinal));
        await db.AusfuehrenAsync($"update \"{{p}}material\".artikel set werkstoff_id = (select id from \"{{p}}material\".werkstoff where nummer = 'EN AW-6082' and mandant_nummer = '900') where nummer = '{T(Position(a), "artikel")}'");
        a = await Get(vertrieb, Pfad(a));
        Assert.Contains(a["hinweise"]!.AsArray(), h => h!.ToString().Contains("EN AW-6082", StringComparison.Ordinal) && h.ToString().Contains("Bitte vor dem Bestätigen prüfen", StringComparison.Ordinal));
    }

    /// <summary>Alle Werkstoffe der Demodaten gegeneinander, unter jedem ihrer Namen: gleich ist jeder nur mit sich selbst, und angehängte Zeichen machen einen anderen daraus.</summary>
    [DatenbankFact]
    public async Task Kein_Werkstoff_der_Demodaten_gilt_als_ein_anderer()
    {
        using var admin = db.Client();
        var alle = (await Get(admin, "/api/material/werkstoffe")).AsArray().Select(w => (Nummer: T(w, "nummer")!, Namen: new[] { T(w, "nummer"), T(w, "bezeichnung"), T(w, "kurzname"), T(w, "werkstoffnummer") }.OfType<string>().Distinct().ToList())).ToList();
        Assert.True(alle.Count > 10);
        foreach (var a in alle)
        {
            var artikel = new Artikelangaben(null, [], a.Namen, null);
            foreach (var b in alle)
            {
                Assert.All(b.Namen, n => Assert.True(Artikelvergleich.GleicherWerkstoff(n, artikel) == (a.Nummer == b.Nummer), $"„{n}“ gegen {a.Nummer}"));
            }
            Assert.All(a.Namen, n => Assert.All(Anhaengsel, z => Assert.False(Artikelvergleich.GleicherWerkstoff(n + z, artikel), n + z)));
            Assert.All(a.Namen, n => Assert.False(Artikelvergleich.GleicherWerkstoff(n, artikel with { Regenerat = true }), n));
        }
    }
}

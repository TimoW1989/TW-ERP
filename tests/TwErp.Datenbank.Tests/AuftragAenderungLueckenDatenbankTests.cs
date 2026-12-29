using System.Net;
using System.Text.Json.Nodes;

namespace TwErp.Datenbank.Tests;

/// <summary>Lücken im Änderungsweg, die erst die Prüfung der fertigen Welle gezeigt hat.</summary>
public sealed partial class AuftragDatenbankTests
{
    /// <summary>Der interne Vermerk zur Änderung nennt oft einen Preis. Die Arbeitsvorbereitung sieht ihn nicht am Antrag, also auch danach nicht im Terminverlauf oder im Protokoll.</summary>
    [DatenbankFact]
    public async Task Vermerk_der_Aenderung_kommt_nicht_ueber_den_Terminverlauf_zur_Arbeitsvorbereitung()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4)));
        const string vermerk = "Kunde zahlt höchstens 71,11 je Stück";
        a = await Put(vertrieb, Pfad(a) + "/aenderung", new { version = I(a, "version"), ausloeser = "Kunde", grund = vermerk, positionen = new[] { new { id = Id(a), wunschtermin = Tag(Heute.AddDays(60)) } } });
        Assert.Equal(vermerk, T(a["aenderung"], "grund"));
        Assert.DoesNotContain("71,11", (await Get(av, Pfad(a))).ToJsonString(System.Text.Json.JsonSerializerOptions.Web), StringComparison.Ordinal);
        a = await Aenderungsschritt(vertrieb, a, "bestaetigen");
        Assert.NotEmpty(Liste(a, "terminhistorie"));
        foreach (var pfad in new[] { Pfad(a), Pfad(a) + "/aenderungen", $"{A}?suche={T(a, "nummer")}" })
        {
            Assert.DoesNotContain("71,11", (await Get(av, pfad)).ToJsonString(System.Text.Json.JsonSerializerOptions.Web), StringComparison.Ordinal);
        }
    }

    /// <summary>Während der Antrag offen ist, geht der ganze Auftrag hinaus. Bestätigen lässt er sich nicht mehr, verwerfen schon; sonst bliebe die Aufgabe für immer.</summary>
    [DatenbankFact]
    public async Task Antrag_laesst_sich_verwerfen_auch_wenn_inzwischen_alles_geliefert_ist()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4)));
        a = await Post(vertrieb, Pfad(a) + "/versendet", new { version = I(a, "version"), weg = "EMail" });
        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 6 });
        await Liefern(av, a, "LV-1", 4);
        a = await Get(vertrieb, Pfad(a));
        Assert.Equal("Geliefert", T(a, "status"));
        await Aenderungsschritt(vertrieb, a, "bestaetigen", HttpStatusCode.Conflict);
        a = await Aenderungsschritt(vertrieb, a, "verwerfen");
        Assert.Equal(("Geliefert", null), (T(a, "status"), T(a, "wartetAuf")));
        Assert.Null(a["aenderung"]);
        Assert.Null(await Aufgabe("auftrag.bestaetigung.erinnern", a));
    }

    /// <summary>
    /// Zwei Zuschnitte, einen storniert der Administrator: Der Vertrieb bekommt die Aufgabe, die neue Fassung zu versenden, genau einmal und ohne Preis. Jede neue Fassung löst die alte Aufgabe ab, „Versendet“ erledigt sie. Die erste Fassung meldet sich nicht.
    /// </summary>
    [DatenbankFact]
    public async Task Nach_Storno_und_Aenderung_bekommt_der_Vertrieb_die_Aufgabe_zu_versenden()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        const string Automatik = "auftrag.bestaetigung.erinnern";
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(4), Zuschnitt(2, 500)));
        Assert.Null(await Aufgabe(Automatik, a));

        a = await Beantragen(vertrieb, a, new { id = Id(a, 20), storno = "BedarfEntfallen" });
        a = await Aenderungsschritt(admin, await Aenderungsschritt(av, a, "stand"), "bestaetigen");
        Assert.Equal((2, "Vertrieb"), (Liste(a, "bestaetigungen").Count, T(a, "wartetAuf")));
        var zwei = (await Aufgabe(Automatik, a))!;
        Assert.Equal(("Auftragsbestätigung versenden", "versenden:2"), (zwei.Titel, zwei.Anlass));
        Assert.DoesNotMatch("[0-9]+,[0-9]{2}|€", zwei.Text);
        Assert.Single(await Soll(Automatik, T(a, "nummer")!));

        a = await Beantragen(vertrieb, a, new { id = Id(a), menge = 6 });
        // Der Kunde kennt die zweite Fassung noch immer nicht, auch wenn schon die nächste Änderung läuft.
        Assert.Equal("versenden:2", (await Aufgabe(Automatik, a))!.Anlass);
        a = await Aenderungsschritt(vertrieb, a, "bestaetigen");
        Assert.Single(await Soll(Automatik, T(a, "nummer")!));
        Assert.Equal("versenden:3", (await Aufgabe(Automatik, a))!.Anlass);

        a = await Post(vertrieb, Pfad(a) + "/versendet", new { version = I(a, "version"), weg = "EMail" });
        Assert.Null(await Aufgabe(Automatik, a));
    }

    /// <summary>Leer gemeldet heißt nach einer Teillieferung nicht „Noch nicht begonnen“.</summary>
    [DatenbankFact]
    public async Task Stand_ohne_Eingabe_heisst_nach_einer_Teillieferung_teilweise_geliefert()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        var a = await Bestaetigt("AL-TG");
        await Liefern(av, a, "LT-1", 40);
        a = await Beantragen(vertrieb, await Get(vertrieb, Pfad(a)), new { id = Id(a), menge = 200 });
        await Aenderungsschritt(av, a, "stand");
        Assert.Equal("Teilweise geliefert", T((await Get(vertrieb, Pfad(a)))["aenderung"], "fertigungsstand"));
    }

    /// <summary>
    /// Vereinbart 0,04 € je kg. Der andere Artikel kostet 4,45 € je 100 kg, also 0,0445 je kg: Auf Cent gerundet sähe es gleich aus. (4,45 − 4,00) ÷ 4,45 = 10,11 %.
    /// </summary>
    [DatenbankFact]
    public async Task Andere_Preiseinheit_versteckt_keinen_Nachlass()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        using var leitung = await Angemeldet("demo.vertriebsleitung", "Demo-Vertriebsleitung-900!");
        var partner = await Post(admin, P, new { name = $"Beispiel Preiseinheit {Guid.NewGuid():N} GmbH", strasse = "Weg 3", ort = "00003 Musterdorf" }, HttpStatusCode.Created);
        var kunde = T(partner, "nummer");
        await db.AusfuehrenAsync($"update \"{{p}}partner\".rolle set status = 'Aktiv' where partner_id = '{T(partner, "id")}'");
        foreach (var (artikel, je, preis) in new[] { ("30000001", 1m, 0.04m), ("30000005", 100m, 4.45m) })
        {
            var v = (await Post(vertrieb, "/api/preise/vereinbarungen", new { kunde, artikel, einheit = "KG", preismenge = je, stufen = new[] { new { abMenge = 0m, preis } }, gueltigAb = Tag(Heute), belegart = "Bestellung", belegnummer = "4711" }, HttpStatusCode.Created))["vereinbarung"]!;
            // Weit unter der Liste: Erst nach der Freigabe durch eine zweite Person gilt die Vereinbarung.
            if (v["wartetAufFreigabe"]!.GetValue<bool>())
            {
                var zeile = Liste(await Get(leitung, $"/api/preise/vereinbarungen?nummern={T(v, "nummer")}"), "zeilen").Single();
                await Post(leitung, $"/api/preise/vereinbarungen/{T(zeile, "id")}/freigeben", new { version = I(zeile, "version") });
            }
        }
        var a = await Post(vertrieb, A, new { partner = kunde, bestellnummer = "FP-1", positionen = new[] { new { art = "Artikel", artikel = "30000001", menge = 5000, einheit = "KG" } } }, HttpStatusCode.Created);
        Assert.Equal((0.04m, 1, 200m), (D(Position(a), "preis"), I(Position(a), "preiseinheit"), D(Position(a), "wert")));
        a = await Bestaetigen(vertrieb, a);
        var probe = await Post(vertrieb, Pfad(a) + "/aenderung/rechnen", Aenderung(a, new { id = Id(a), artikel = "30000005", preisBleibt = true }));
        Assert.Equal("Position 10: 10,11 % unter dem gefundenen Preis", Assert.Single(Gruende(probe)));
    }

    /// <summary>
    /// 1000 × 625 × 20 mm PE 1000 wiegt 11,625 kg: 5 Stück 58,13 kg, 6 Stück 69,75 kg, nach Lieferung von 2 und Storno des Rests 23,25 kg. Alles, was nicht von der Menge abhängt,
    /// bleibt, wie es bestätigt wurde, auch wenn der Werkstoff inzwischen anders heißt.
    /// </summary>
    [DatenbankFact]
    public async Task Gesamtgewicht_im_Beleg_folgt_der_neuen_Menge()
    {
        using var vertrieb = await Vertrieb();
        using var av = Av();
        using var admin = db.Client();
        static string Angaben(JsonNode a) => string.Join('\n', Position(a)["angaben"]!.AsArray().Select(x => x!.ToString())).Replace('\u00a0', ' ');
        var a = await Bestaetigen(vertrieb, await Telefon(vertrieb, HttpStatusCode.Created, Zuschnitt(5)));
        var vorher = Angaben(a);
        Assert.Contains("gesamt 58,13 kg", vorher, StringComparison.Ordinal);
        await db.AusfuehrenAsync("update \"{p}material\".werkstoff set kurzname = 'PE umbenannt' where mandant_nummer = '900' and nummer = 'PE1000'");
        try
        {
            a = await Aenderungsschritt(vertrieb, await Beantragen(vertrieb, a, new { id = Id(a), menge = 6 }), "bestaetigen");
            Assert.Equal(vorher.Replace("58,13", "69,75", StringComparison.Ordinal), Angaben(a));
            await Liefern(av, a, "GW-1", 2);
            a = await Beantragen(vertrieb, await Get(vertrieb, Pfad(a)), new { id = Id(a), storno = "BedarfEntfallen" });
            a = await Aenderungsschritt(admin, await Aenderungsschritt(av, a, "stand"), "bestaetigen");
            Assert.Equal(vorher.Replace("58,13", "23,25", StringComparison.Ordinal), Angaben(a));
            var text = await Pdftext(vertrieb, $"/api/dms/dokumente/{T(Liste(a, "bestaetigungen")[0]["beleg"], "dokument")}/versionen/{I(Liste(a, "bestaetigungen")[0]["beleg"]!, "version")}/inhalt");
            Assert.Contains("gesamt 23,25 kg", text, StringComparison.Ordinal);
        }
        finally
        {
            await db.AusfuehrenAsync("update \"{p}material\".werkstoff set kurzname = 'PE 1000' where mandant_nummer = '900' and nummer = 'PE1000'");
        }
    }
}

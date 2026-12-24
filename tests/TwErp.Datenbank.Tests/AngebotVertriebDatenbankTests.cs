using System.Net;
using System.Text.Json.Nodes;
using TwErp.Kernel.Sicherheit;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>Funde der Testrunde zu v2026.12.26 (docs/welle10-vertrieb.md).</summary>
public sealed partial class AngebotDatenbankTests
{
    /// <summary>Bestellt am letzten Tag der Frist, erfasst erst einen Tag später: Das ist rechtzeitig und braucht keinen Grund.</summary>
    [DatenbankFact]
    public async Task Rechtzeitig_bestellt_und_spaeter_erfasst_braucht_keinen_Grund()
    {
        var a = await Versendet("SE");
        using var vertrieb = await Vertrieb();
        await db.AusfuehrenAsync($"update \"{{p}}angebot\".angebot set angebotsdatum = '{Heute(-40)}', gueltig_bis = '{Heute(-1)}' where id = '{T(a, "id")}'");
        a = await Get(vertrieb, Pfad(a));
        async Task<(List<string?> Warnungen, List<string> Hinweise)> Vorher(string? tag)
        {
            var x = await Get(vertrieb, $"{Pfad(a)}/annahme{(tag is null ? "" : $"?bestelldatum={tag}")}");
            return ([.. Liste(x, "warnungen").Select(w => T(w, "schluessel"))], [.. Liste(x, "hinweise").Select(h => h.ToString())]);
        }
        Assert.Equal(["abgelaufen"], (await Vorher(null)).Warnungen);
        Assert.Equal(["abgelaufen"], (await Vorher(Heute())).Warnungen);
        var (warnungen, hinweise) = await Vorher(Heute(-1));
        Assert.Empty(warnungen);
        Assert.Contains("innerhalb der Frist", Assert.Single(hinweise), StringComparison.Ordinal);

        object Bestellung(string tag) => new { version = I(a, "version"), bestellnummer = "SE-1", bestelldatum = tag, positionen = new[] { new { position = 10, menge = 50 } } };
        Assert.Contains("Zukunft", Feld(await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(Heute(1)), HttpStatusCode.BadRequest), "bestelldatum"), StringComparison.Ordinal);
        Assert.Equal(["abgelaufen"], Liste(await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(Heute()), HttpStatusCode.BadRequest), "warnungen").Select(w => T(w, "schluessel")));
        a = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(Heute(-1)));
        Assert.Equal(("Angenommen", null), (T(a, "status"), T(a["abschluss"], "entscheidung")));
    }

    /// <summary>
    /// Zwei gleiche Teile, je 200 Stück zu 29,31 je 10 = 586,20 und Werkzeug 132,00, zusammen 718,20 €. Angeboten sind 1.436,40 €; ist das erste Teil abgesagt, sind noch 718,20 € offen,
    /// denn sein Werkzeug geht mit.
    /// </summary>
    [DatenbankFact]
    public async Task Teilabsage_trennt_den_angebotenen_vom_offenen_Wert_und_laesst_sich_einzeln_zuruecknehmen()
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var mappe = await Anfrage(vertrieb, "100001", "TW", 2);
        await Kalkuliert(kalkulator, mappe);
        await Kalkuliert(kalkulator, mappe, 2);
        var a = await Ausgeben(vertrieb, await Anlegen(vertrieb, mappe));
        var teile = Liste(a, "positionen").Where(p => T(p, "art") == "Kalkulation").Select(p => I(p, "nummer")).ToList();
        async Task<JsonNode> InListe(string filter = "") => Liste(await Get(vertrieb, $"{V}?suche={T(a, "nummer")}{filter}"), "zeilen").Single();
        Assert.Equal((1436.40m, null), (D(a["summe"]!, "angebotswert"), a["offenerWert"]));
        Assert.Null((await InListe())["offenerWert"]);

        a = await Post(vertrieb, Pfad(a) + "/absage", new { version = I(a, "version"), grund = "Preis", positionen = teile.Take(1) });
        Assert.Equal((1436.40m, 718.20m), (D(a["summe"]!, "angebotswert"), D(a, "offenerWert")));
        foreach (var filter in new[] { "", "&nachfassen=Offen" })
        {
            Assert.Equal((1436.40m, 718.20m), (D(await InListe(filter), "angebotswert"), D(await InListe(filter), "offenerWert")));
        }

        var pfad = Pfad(a) + "/absage/zuruecknehmen";
        await Post(kalkulator, pfad, new { version = I(a, "version"), position = teile[0] }, HttpStatusCode.Forbidden);
        await Post(vertrieb, pfad, new { version = I(a, "version"), position = teile[1] }, HttpStatusCode.BadRequest);
        await Post(vertrieb, pfad, new { version = I(a, "version") - 1, position = teile[0] }, HttpStatusCode.Conflict);
        a = await Post(vertrieb, pfad, new { version = I(a, "version"), position = teile[0] });
        Assert.All(Liste(a, "positionen"), p => Assert.Null(p["antwort"]));
        Assert.Null(a["offenerWert"]);
        Assert.Contains($"Absage zu Position {teile[0]} zur\\u00FCckgenommen", (await Get(vertrieb, Pfad(a) + "/aenderungen")).ToJsonString(), StringComparison.Ordinal);

        // Ganz abgesagt ist nichts mehr offen; einzeln zurücknehmen geht dann nicht, dafür gibt es „Wieder öffnen“.
        a = await Post(vertrieb, Pfad(a) + "/absage", new { version = I(a, "version"), grund = "Preis" });
        await Post(vertrieb, pfad, new { version = I(a, "version"), position = teile[0] }, HttpStatusCode.Conflict);
    }

    [DatenbankFact]
    public async Task Wieder_geoeffnet_hat_ein_versendetes_Angebot_wieder_einen_Nachfasstermin()
    {
        var a = await Versendet("WN");
        using var vertrieb = await Vertrieb();
        var termin = T(a, "nachfassenAm");
        Assert.NotNull(termin);
        a = await Post(vertrieb, Pfad(a) + "/absage", new { version = I(a, "version"), grund = "Preis" });
        Assert.Null(a["nachfassenAm"]);
        a = await Post(vertrieb, Pfad(a) + "/oeffnen", new { version = I(a, "version"), grund = "Kunde ruft wieder an" });
        Assert.Equal(("Versendet", termin), (T(a, "status"), T(a, "nachfassenAm")));
    }

    /// <summary>Der Preis ist mit Index A vereinbart, der Artikel hat ihn erst „in Arbeit“: Das Angebot sagt, wer ihn freigibt, und holt ihn danach.</summary>
    [DatenbankFact]
    public async Task Vereinbarter_Preis_mit_Index_in_Arbeit_sagt_wer_ihn_freigibt_und_gilt_danach()
    {
        var a = await Versendet("VI");
        using var vertrieb = await Vertrieb();
        a = await Post(vertrieb, Pfad(a) + "/annahme", new { version = I(a, "version"), bestellnummer = "VI-1", bestelldatum = Heute(), positionen = new[] { new { position = 10, menge = 50 } } });
        await Post(vertrieb, Pfad(a) + "/vereinbarung", new { positionen = Zehn });
        var nummer = T(Liste(a, "positionen")[0], "artikel")!;

        var neu = await Telefon(vertrieb, "100001", new JsonObject { ["art"] = "Artikel", ["artikel"] = nummer, ["mengen"] = Stueck([50]) });
        const string Wer = "Index A ist noch nicht freigegeben. Die Arbeitsvorbereitung muss ihn freigeben";
        Assert.Contains(Liste(Liste(neu, "positionen")[0], "hinweise"), h => h.ToString().Contains(Wer, StringComparison.Ordinal));
        var fehlt = Liste(neu, "hinweise").Single(h => T(h, "text")!.Contains("Zeichnung mit Index", StringComparison.Ordinal));
        Assert.Contains("Index A ist in Arbeit", T(fehlt, "text"), StringComparison.Ordinal);
        Assert.DoesNotContain("MM02", T(fehlt, "text"), StringComparison.Ordinal);
        Assert.Null(fehlt["sprungziel"]);

        using var av = db.Factory.Als(Systemrollen.Arbeitsvorbereitung);
        var artikel = Liste(await Get(av, $"/api/material/artikel?nummer={nummer}"), "zeilen").Single();
        await Post(av, $"/api/material/artikel/{T(artikel, "id")}/indizes/{T(Liste(artikel, "indizes")[0], "id")}/freigeben", new { version = I(artikel, "version") });
        neu = await Get(vertrieb, Pfad(neu));
        Assert.True(Liste(neu, "hinweise").Single(h => T(h, "text")!.Contains("Index A ist jetzt freigegeben", StringComparison.Ordinal))["preiseNeu"]!.GetValue<bool>());
        neu = await Post(vertrieb, Pfad(neu) + "/preise", new { version = I(neu, "version") });
        // 50 Stück zu 35,22 je 10 wie vereinbart.
        Assert.Equal(("A", 35.22m), (T(Liste(neu, "positionen")[0], "index"), D(Liste(Liste(neu, "positionen")[0], "mengen")[0], "preis")));
    }

    [DatenbankFact]
    public async Task Eine_fehlende_Lieferzeit_steht_vor_dem_Ausgeben_da()
    {
        using var vertrieb = await Vertrieb();
        var mit = Zuschnitt([1]);
        mit["lieferzeitAt"] = 5;
        var a = await Telefon(vertrieb, "100001", mit, Zuschnitt([1]));
        Assert.Contains(Liste(a, "hinweise"), h => T(h, "text")!.Contains("Lieferzeit in Position 20", StringComparison.Ordinal));
    }
}

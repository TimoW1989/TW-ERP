using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// „Rest bestelle ich später“: Der Rest bleibt im Nachfassen und lässt sich zu den Bedingungen des Angebots bestellen, solange es gilt; nichts lässt sich zweimal bestellen. Dazu die Suche über alle Stände und
/// der Mengenhinweis im Bestelldialog. Zwei Teile, je 10 Stück 66,77 / 35,22 / 29,31 €, je 132,00 € Werkzeug.
/// </summary>
public sealed partial class AngebotDatenbankTests
{
    private async Task<(JsonNode Angebot, List<int> Teile)> ZweiTeile(string zeichnung)
    {
        using var vertrieb = await Vertrieb();
        using var kalkulator = await Kalkulator();
        var mappe = await Anfrage(vertrieb, "100001", zeichnung, 2);
        await Kalkuliert(kalkulator, mappe);
        await Kalkuliert(kalkulator, mappe, 2);
        var a = await Ausgeben(vertrieb, await Anlegen(vertrieb, mappe));
        a = await Post(vertrieb, Pfad(a) + "/versendet", new { version = I(a, "version"), weg = "EMail" });
        return (a, [.. Liste(a, "positionen").Where(p => T(p, "art") == "Kalkulation").Select(p => I(p, "nummer"))]);
    }

    private static object Bestellung(JsonNode a, string nummer, int position, decimal menge, bool restOffen = false, string? grund = null, int tage = 0, string[]? gesehen = null) =>
        new { version = I(a, "version"), bestellnummer = nummer, bestelldatum = Heute(tage), restOffen, restgrund = grund, positionen = new[] { new { position, menge } }, geseheneWarnungen = gesehen };

    private static bool B(JsonNode n, string feld) => n[feld]!.GetValue<bool>();

    private static async Task<int> Treffer(HttpClient c, JsonNode a, string filter) => I(await Get(c, $"{V}?{filter}&suche={T(a, "nummer")}"), "treffer");

    [DatenbankFact]
    public async Task Rest_offen_bleibt_im_Nachfassen_und_wird_spaeter_bestellt()
    {
        var (a, teile) = await ZweiTeile("RO");
        using var vertrieb = await Vertrieb();

        // Teil 1 mit 50: 50 × 35,22 ÷ 10 = 176,10 + 132,00 = 308,10. Offen bleibt höchstens Teil 2 mit 200: 586,20 + 132,00 = 718,20.
        a = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(a, "RO-1", teile[0], 50, restOffen: true));
        Assert.Equal(("TeilweiseAngenommen", true, 308.10m, 718.20m), (T(a, "status"), B(a, "restOffen"), D(a["abschluss"]!, "wert"), D(a, "offenerWert")));
        Assert.Equal(["Bestellt", "Bestellt", null, null], Liste(a, "positionen").Select(p => T(p["antwort"], "antwort")));
        Assert.NotNull(T(a, "nachfassenAm"));

        // Er steht weiter in VA25 und unter den laufenden Angeboten und kommt wieder als Aufgabe.
        Assert.Equal((1, 0, 1), (await Treffer(vertrieb, a, "nachfassen=Offen"), await Treffer(vertrieb, a, "nachfassen=Faellig"), await Treffer(vertrieb, a, "x=1")));
        var id = T(a, "id");
        await db.AusfuehrenAsync($"update \"{{p}}angebot\".angebot set nachfassen_am = '{Heute()}' where id = '{id}'");
        Assert.Contains("Rest", T(Assert.Single(await Aufgaben(vertrieb, a)), "text"), StringComparison.Ordinal);
        Assert.Equal(1, await Treffer(vertrieb, a, "nachfassen=Faellig"));
        a = await Post(vertrieb, Pfad(a) + "/nachfassen", new { version = I(a, "version"), text = "Rest nächste Woche" });
        Assert.Empty(await Aufgaben(vertrieb, a));

        // Teil 1 gibt es kein zweites Mal, auch nicht in anderer Menge.
        var doppelt = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(a, "RO-2", teile[0], 10, restOffen: true), HttpStatusCode.BadRequest);
        Assert.Contains("schon bestellt", doppelt["errors"]![$"position.{teile[0]}"]!.ToJsonString(), StringComparison.Ordinal);

        // Zwei gleichzeitige Bestellungen des Rests: nur eine gilt.
        var antworten = await Task.WhenAll(Enumerable.Range(2, 3).Select(i => vertrieb.PostAsJsonAsync(U(Pfad(a) + "/annahme"), Bestellung(a, $"RO-{i}", teile[1], 200))));
        a = await Lies(Assert.Single(antworten, r => r.StatusCode == HttpStatusCode.OK), HttpStatusCode.OK);
        Assert.Equal(2, antworten.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(("Angenommen", false, null), (T(a, "status"), B(a, "restOffen"), T(a, "nachfassenAm")));
        Assert.Equal([(1, 308.10m), (2, 718.20m)], Liste(a, "bestellungen").Select(b => (I(b, "nummer"), D(b, "wert"))));
        Assert.Equal("RO-1", T(a["abschluss"], "bestellnummer"));
        Assert.Equal(0, await Treffer(vertrieb, a, "nachfassen=Offen"));
        await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(a, "RO-9", teile[1], 200), HttpStatusCode.Conflict);

        // Zurück geht zuerst nur die letzte Bestellung.
        a = await Post(vertrieb, Pfad(a) + "/oeffnen", new { version = I(a, "version"), grund = "Doppelt erfasst" });
        Assert.Equal(("TeilweiseAngenommen", true, 1), (T(a, "status"), B(a, "restOffen"), Liste(a, "bestellungen").Count));
        a = await Post(vertrieb, Pfad(a) + "/oeffnen", new { version = I(a, "version"), grund = "Kunde zieht zurück" });
        Assert.Equal(("Versendet", false, 0), (T(a, "status"), B(a, "restOffen"), Liste(a, "bestellungen").Count));
    }

    [DatenbankFact]
    public async Task Rest_abgesagt_braucht_einen_Grund_und_Rest_offen_laesst_sich_spaeter_absagen()
    {
        var (a, teile) = await ZweiTeile("RA");
        using var vertrieb = await Vertrieb();
        var fehlt = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(a, "RA-1", teile[0], 50), HttpStatusCode.BadRequest);
        Assert.NotNull(fehlt["errors"]!["restgrund"]);
        var abgesagt = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(a, "RA-1", teile[0], 50, grund: "Preis"));
        Assert.Equal(("TeilweiseAngenommen", false, "Preis", null), (T(abgesagt, "status"), B(abgesagt, "restOffen"), T(Liste(abgesagt, "positionen").Single(p => I(p, "nummer") == teile[1])["antwort"], "grund"), T(abgesagt, "nachfassenAm")));
        Assert.Equal((0, 0), (await Treffer(vertrieb, abgesagt, "nachfassen=Offen"), await Treffer(vertrieb, abgesagt, "x=1")));

        // Der Kunde überlegt es sich anders: Solange das Angebot gilt, ist die Position wieder offen.
        a = await Post(vertrieb, Pfad(a) + "/absage/zuruecknehmen", new { version = I(abgesagt, "version"), position = teile[1] });
        Assert.Equal((true, "TeilweiseAngenommen"), (B(a, "restOffen"), T(a, "status")));

        // Bestelltes lässt sich nicht absagen; der Rest schon, und die Bestellung bleibt.
        await Post(vertrieb, Pfad(a) + "/absage", new { version = I(a, "version"), grund = "Preis", positionen = teile }, HttpStatusCode.BadRequest);
        a = await Post(vertrieb, Pfad(a) + "/absage", new { version = I(a, "version"), grund = "Entfallen" });
        Assert.Equal(("TeilweiseAngenommen", false, null, "RA-1"), (T(a, "status"), B(a, "restOffen"), T(a, "nachfassenAm"), T(a["abschluss"], "bestellnummer")));
        Assert.Equal(["Bestellt", "Bestellt", "Abgesagt", "Abgesagt"], Liste(a, "positionen").Select(p => T(p["antwort"], "antwort")));
        await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(a, "RA-2", teile[1], 50), HttpStatusCode.Conflict);
    }

    [DatenbankFact]
    public async Task Rest_gilt_nur_bis_zum_Ablauf_und_es_zaehlt_der_Tag_der_Bestellung()
    {
        var (a, teile) = await ZweiTeile("RG");
        using var vertrieb = await Vertrieb();
        a = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(a, "RG-1", teile[0], 50, restOffen: true));
        await db.AusfuehrenAsync($"update \"{{p}}angebot\".angebot set angebotsdatum = '{Heute(-30)}', gueltig_bis = '{Heute(-2)}', nachfassen_am = '{Heute(-3)}' where id = '{T(a, "id")}'");
        a = await Get(vertrieb, Pfad(a));
        Assert.Equal((false, true), (B(a, "restOffen"), B(a, "restAbgelaufen")));
        Assert.Equal((0, 0, 0), (await Treffer(vertrieb, a, "nachfassen=Offen"), await Treffer(vertrieb, a, "nachfassen=Faellig"), await Treffer(vertrieb, a, "x=1")));
        Assert.Empty(await Aufgaben(vertrieb, a));
        var spaet = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(a, "RG-2", teile[1], 50), HttpStatusCode.BadRequest);
        Assert.Contains("galt nur bis", spaet["errors"]!["bestelldatum"]!.ToJsonString(), StringComparison.Ordinal);
        a = await Post(vertrieb, Pfad(a) + "/annahme", Bestellung(a, "RG-2", teile[1], 50, tage: -2));
        Assert.Equal(("Angenommen", 2), (T(a, "status"), Liste(a, "bestellungen").Count));
    }

    /// <summary>180 × 35,22 ÷ 10 = 633,96 €; 200 × 29,31 ÷ 10 = 586,20 €: 47,76 € Unterschied. Ohne Vorteil kein Hinweis: 166 Stück kosten 584,65 €.</summary>
    [DatenbankFact]
    public async Task Bestelldialog_nennt_die_guenstigere_groessere_Menge()
    {
        var a = await Versendet("BM");
        using var vertrieb = await Vertrieb();
        async Task<JsonNode> Zeile(decimal menge) => Liste(await Post(vertrieb, Pfad(a) + "/annahme/pruefen", new { positionen = new[] { new { position = 10, menge } } }), "positionen").First();
        var z = await Zeile(180);
        Assert.Equal((633.96m, 200m, "200 Stk wären 47,76 € günstiger"), (D(z, "wert"), D(z["vorschlag"]!, "menge"), T(z["vorschlag"], "text")!.Replace('\u00a0', ' ')));
        Assert.Null((await Zeile(166))["vorschlag"]);
        Assert.Null((await Zeile(200))["vorschlag"]);
        // Die Menge bleibt, wie sie bestellt ist.
        a = await Post(vertrieb, Pfad(a) + "/annahme", new { version = I(a, "version"), bestellnummer = "BM-1", bestelldatum = Heute(), positionen = new[] { new { position = 10, menge = 180 } } });
        Assert.Equal((180m, 633.96m), (D(Liste(a, "positionen")[0]["antwort"]!, "menge"), D(Liste(a, "positionen")[0]["antwort"]!, "wert")));
    }

    [DatenbankFact]
    public async Task Suche_kennt_das_Teil_und_zaehlt_Treffer_in_anderen_Staenden()
    {
        var a = await Versendet("SV-88");
        using var vertrieb = await Vertrieb();
        await db.AusfuehrenAsync($"update \"{{p}}angebot\".position set kunden_sachnummer = 'KN-31.007', bezeichnung = 'Spannpratze' where angebot_id = '{T(a, "id")}' and nummer = 10");
        async Task<(int Treffer, int Andere)> Suche(string suche, string filter = "")
        {
            var s = await Get(vertrieb, $"{V}?suche={Uri.EscapeDataString(suche)}{filter}");
            return (I(s, "treffer"), I(s, "andereStaende"));
        }
        foreach (var suche in new[] { "SV-88-1", "sv881", "KN-31.007", "kn31007", "Spannpratze", $"Spannpratze {T(a, "nummer")}", T(Liste(a, "positionen")[0], "artikel")! })
        {
            Assert.Equal((suche, (1, 0)), (suche, await Suche(suche)));
        }

        // Bestellt gehört es nicht mehr zu den laufenden; die Suche sagt, dass es das gibt.
        a = await Post(vertrieb, Pfad(a) + "/annahme", new { version = I(a, "version"), bestellnummer = "SV-1", bestelldatum = Heute(), positionen = new[] { new { position = 10, menge = 50 } } });
        Assert.Equal((0, 1), await Suche("Spannpratze"));
        Assert.Equal((1, 0), await Suche("Spannpratze", "&alleStaende=true"));
        Assert.Equal((1, 0), await Suche("Spannpratze", "&status=Angenommen"));
        Assert.Equal((0, 1), await Suche("Spannpratze", "&nachfassen=Offen"));
        // Mehrzahl und Tippfehler: gekennzeichnet, und auch dort zählen die anderen Stände.
        async Task<(bool, int, int)> Aehnlich(string suche, string filter = "")
        {
            var s = await Get(vertrieb, $"{V}?suche={Uri.EscapeDataString(suche)}{filter}");
            return (s["aehnlich"]!.GetValue<bool>(), I(s, "treffer"), I(s, "andereStaende"));
        }
        Assert.Equal((false, 0, 1), await Aehnlich("Spannpratze"));
        Assert.Equal((true, 0, 1), await Aehnlich("Spannpratzen"));
        Assert.Equal((true, 1, 0), await Aehnlich("Spanpratze", "&alleStaende=true"));
        Assert.Equal((false, 0, 0), await Aehnlich("Zahnriemen"));
        // Ohne Suche zählt niemand: Dort ist „Laufende“ gewollt.
        Assert.Equal(0, I(await Get(vertrieb, V), "andereStaende"));
    }
}

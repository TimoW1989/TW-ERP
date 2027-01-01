using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Npgsql;
using TwErp.Testhilfen;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Auftrag, Paket 5: Funde der Abnahme. Beträge von Hand: Zuschnitt 1000 × 625 × 20 mm 75,56 €; 72,54 € liegen 3,02 € oder 4,00 % darunter, also unter der Grenze von 5 %. Ohne zweite Person gehen Nachlässe bis zusammen 500 €.
/// </summary>
public sealed partial class AuftragDatenbankTests
{
    private static JsonNode VonHandZuschnitt(decimal menge, decimal preis)
    {
        var p = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(Zuschnitt(menge)))!;
        (p["vonHand"], p["preis"], p["preisgrund"]) = (true, preis, "Jahresmenge");
        return p;
    }

    private static async Task<JsonNode> Rahmenaus(HttpClient c, string bestellnummer, object ware) =>
        await Bestaetigen(c, await Post(c, A, new { art = "Rahmen", partner = "100001", bestellnummer, positionen = new[] { ware } }, HttpStatusCode.Created));

    /// <summary>
    /// 10 × 3,02 = 30,20 € Nachlass: Den Rahmen bestätigt der Vertrieb allein. 200 Stück über dem Rest sind 200 × 3,02 = 604,00 € Nachlass, die niemand freigegeben hat: Der Grund allein genügt nicht, eine zweite Person entscheidet.
    /// Genau wie ein Rahmen über 210 Stück, der von vornherein freizugeben wäre.
    /// </summary>
    [DatenbankFact]
    public async Task Mehr_als_im_Rahmen_vereinbart_umgeht_die_Freigabe_nicht()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var r = await Rahmenaus(vertrieb, "RB-1", VonHandZuschnitt(10, 72.54m));
        // Was vereinbart ist, ist entschieden.
        var a = await Abruf(vertrieb, r, 10, "1");
        Assert.Equal((false, 0), (a["freigabepflichtig"]!.GetValue<bool>(), Offen(a).Count));
        // 100 × 3,02 = 302,00 € liegen noch unter der Grenze.
        var b = await Abruf(vertrieb, r, 100, "2", "Mit Einkauf besprochen");
        Assert.False(b["freigabepflichtig"]!.GetValue<bool>());

        b = await Put(vertrieb, Pfad(b), Eingabe(b, x => Position(x)["menge"] = 200));
        Assert.Equal(["Nachlässe und freie Preise zusammen 604,00 €, mehr als 500 €"], Gruende(b));
        Assert.Contains("eine zweite Person muss freigeben", Assert.Single(Offen(b)), StringComparison.Ordinal);
        await Bestaetigen(vertrieb, b, HttpStatusCode.BadRequest);
        // Unverändert gesichert, bleibt es dabei.
        b = await Put(vertrieb, Pfad(b), Eingabe(b, x => x["besteller"] = "Erika Beispiel"));
        Assert.True(b["freigabepflichtig"]!.GetValue<bool>());
        b = await Post(admin, Pfad(b) + "/freigeben", new { version = I(b, "version") });
        b = await Bestaetigen(vertrieb, await Get(vertrieb, Pfad(b)));
        Assert.Equal(("Bestaetigt", 14508.00m), (T(b, "status"), D(b, "netto")));
        // Der erste Abruf lag im Rahmen und bleibt es, auch wenn ein anderer darüber hinausgeht.
        a = await Put(vertrieb, Pfad(a), Eingabe(a, x => x["besteller"] = "Erika Beispiel"));
        Assert.False(a["freigabepflichtig"]!.GetValue<bool>());
        await Bestaetigen(vertrieb, a);
    }

    /// <summary>Dasselbe nach der Bestätigung: Aus 10 werden 210, 200 davon über dem Rahmen. Wer die Mehrmenge einträgt, gibt sie nicht selbst frei.</summary>
    [DatenbankFact]
    public async Task Mehrmenge_eines_bestaetigten_Abrufs_umgeht_die_Freigabe_nicht()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var r = await Rahmenaus(vertrieb, "RB-2", VonHandZuschnitt(10, 72.54m));
        var a = await Bestaetigen(vertrieb, await Abruf(vertrieb, r, 10, "1"));
        a = await Beantragen(admin, a, new { id = Id(a), menge = 210 });
        Assert.Equal(["Nachlässe und freie Preise zusammen 604,00 €, mehr als 500 €"], Gruende(a["aenderung"]!));
        await Aenderungsschritt(admin, a, "bestaetigen", HttpStatusCode.BadRequest);
        await Aenderungsschritt(admin, a, "freigeben", HttpStatusCode.Forbidden);
        using var leitung = await Angemeldet("demo.vertriebsleitung", "Demo-Vertriebsleitung-900!");
        a = await Aenderungsschritt(leitung, a, "freigeben");
        a = await Aenderungsschritt(vertrieb, await Get(vertrieb, Pfad(a)), "bestaetigen");
        // 210 × 72,54 = 15.233,40.
        Assert.Equal(15233.40m, D(a, "netto"));
    }

    /// <summary>Ein Preis ohne Vergleich ist bis 500 € frei: 10 × 40,00 = 400,00 €. 1.000 Stück darüber sind 40.000,00 €. Wer den Preis im Rahmen genannt hat, gibt ihn auch hier nicht frei.</summary>
    [DatenbankFact]
    public async Task Freier_Preis_eines_kleinen_Rahmens_gilt_nicht_fuer_eine_grosse_Menge()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var r = await Rahmenaus(admin, "RB-3", new { art = "Frei", bezeichnung = "Lohnbearbeitung", menge = 10, einheit = "STK", vonHand = true, preis = 40m, preisgrund = "Telefonisch vereinbart" });
        var a = await Abruf(vertrieb, r, 1010, "1", "Kunde will mehr");
        Assert.Equal(["Position 10: Preis von Hand ohne Vergleich über 500 € (mehr als im Rahmen vereinbart)"], Gruende(a));
        await Post(admin, Pfad(a) + "/freigeben", new { version = I(a, "version") }, HttpStatusCode.Forbidden);
    }

    /// <summary>Während die Auftragsbestätigung entsteht, ändert jemand den Preis im Rahmen. Bestätigt wird nie ein Preis, der dort nicht mehr steht.</summary>
    [DatenbankFact]
    public async Task Preis_aendert_sich_waehrend_der_Abruf_bestaetigt_wird()
    {
        using var vertrieb = await Vertrieb();
        var r = await Rahmen(vertrieb, "RB-4", 100);
        var a = await Abruf(vertrieb, r, 10, "1");
        // Erst wenn die Bestätigung an der Sperre des Rahmens wartet, ist ihr Beleg mit dem alten Preis fertig.
        var (antwort, status) = await Zwischendurch(r, () => vertrieb.PostAsJsonAsync(U(Pfad(a) + "/bestaetigen"), new { version = I(a, "version"), entspricht = true }), "preis = 80");
        Assert.Equal((HttpStatusCode.Conflict, "Der Rahmen hat sich gerade geändert"), (status, T(antwort, "title")));
        a = await Get(vertrieb, Pfad(a));
        Assert.Equal("Erfasst", T(a, "status"));
        Assert.Contains("hat sich geändert", Assert.Single(Offen(a)), StringComparison.Ordinal);
    }

    /// <summary>100 sind übrig und 100 bestellt. Bevor der Abruf gesichert ist, wird der Rahmen auf 50 gekürzt: Der angegebene Grund meinte nicht, dass 50 fehlen, und die Freigabe rechnete mit nichts.</summary>
    [DatenbankFact]
    public async Task Rahmen_wird_kleiner_waehrend_der_Abruf_gesichert_wird()
    {
        using var vertrieb = await Vertrieb();
        var r = await Rahmen(vertrieb, "RB-7", 100);
        var (antwort, _) = await Zwischendurch(r, () => vertrieb.PostAsJsonAsync(U(A), Abrufeingabe(r, 100, "1", "Kunde wartet")), "menge = 50");
        Assert.StartsWith("50 Stk mehr, als im Rahmen übrig sind (noch 50 von 50). Der Rahmen hat sich gerade geändert.", Feldfehler(antwort, "abrufgrund"), StringComparison.Ordinal);
    }

    /// <summary>Lässt <paramref name="tun"/> an der Sperre des Rahmens warten und ändert ihn in diesem Augenblick.</summary>
    private async Task<(JsonNode Antwort, HttpStatusCode Status)> Zwischendurch(JsonNode rahmen, Func<Task<HttpResponseMessage>> tun, string setze)
    {
        var schema = db.Praefix + "auftrag";
        await using var verbindung = new NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        await using var halten = await verbindung.BeginTransactionAsync();
        async Task Sql(string sql)
        {
            await using var befehl = new NpgsqlCommand(sql, verbindung, halten);
            await befehl.ExecuteNonQueryAsync();
        }
        var schluessel = $"hashtextextended('{schema}|900|rahmen|{T(rahmen, "nummer")}', 0)";
        await Sql($"select pg_advisory_xact_lock({schluessel})");
        var lauf = tun();
        var wartet = $"select count(*) from pg_locks where locktype = 'advisory' and not granted and ((classid::bigint << 32) | objid::bigint) = {schluessel}";
        for (var i = 0; i < 300 && await db.ZaehleAsync(wartet) == 0; i++)
        {
            Assert.False(lauf.IsCompleted, "Niemand hat auf die Sperre des Rahmens gewartet.");
            await Task.Delay(100);
        }
        await Sql($"update \"{schema}\".position set {setze} where auftrag_id = (select id from \"{schema}\".auftrag where nummer = '{T(rahmen, "nummer")}')");
        await halten.CommitAsync();
        using var antwort = await lauf;
        return (JsonNode.Parse(await antwort.Content.ReadAsStringAsync())!, antwort.StatusCode);
    }

    /// <summary>Im Rahmen gilt ein neuer Index. Ein erfasster Abruf sagt es und übernimmt ihn mit dem Sichern; ein bestätigter bleibt, wie er bestätigt ist.</summary>
    [DatenbankFact]
    public async Task Neuer_Index_im_Rahmen_kommt_in_den_erfassten_Abruf()
    {
        using var admin = db.Client();
        // 50 × 35,22 ÷ 10 = 176,10.
        var angebot = await Angenommen("RB-5", 50, "RB-5", lieferzeit: 10);
        var r = await Bestaetigen(admin, await Post(admin, A, new { angebot, art = "Rahmen" }, HttpStatusCode.Created));
        var fest = await Abruf(admin, r, 5, "1");
        var a = await Abruf(admin, r, 5, "2");
        var artikel = T(Position(r), "artikel")!;
        await ArtikelFreigeben(artikel);
        using (var av = Av())
        {
            await Zusagen(av, await Get(av, Pfad(fest)));
        }
        fest = await Bestaetigen(admin, await Get(admin, Pfad(fest)));
        var stamm = $"{M}/{T(Liste(await Get(admin, $"{M}?nummer={artikel}"), "zeilen").Single(), "id")}";
        var neu = await Post(admin, stamm + "/indizes", new { version = I(await Get(admin, stamm), "version"), index = "B", aenderungsgrund = "Fase größer" });
        await Post(admin, $"{stamm}/indizes/{T(Liste(neu, "indizes").Single(i => T(i, "index") == "B"), "id")}/freigeben", new { version = I(neu, "version") });

        r = await Beantragen(admin, r, new { id = Id(r), index = "B", preisBleibt = true });
        r = await Aenderungsschritt(admin, r, "bestaetigen");
        Assert.Equal("B", T(Position(r), "index"));
        a = await Get(admin, Pfad(a));
        Assert.Contains(Offen(a), t => t.Contains($"Im Rahmen {T(r, "nummer")} gilt jetzt Index B", StringComparison.Ordinal));
        a = await Put(admin, Pfad(a), Eingabe(a, _ => { }));
        Assert.Equal("B", T(Position(a), "index"));
        Assert.DoesNotContain(Offen(a), t => t.Contains("gilt jetzt Index", StringComparison.Ordinal));
        Assert.Equal("A", T(Position(await Get(admin, Pfad(fest))), "index"));
    }

    /// <summary>Wer den Text aus dem Rahmen im neuen Abruf ausdrücklich leert, bekommt ihn nicht zurück; ohne Angabe kommt er mit.</summary>
    [DatenbankFact]
    public async Task Geleerter_Text_des_Rahmens_bleibt_leer()
    {
        using var vertrieb = await Vertrieb();
        var ware = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(Zuschnitt(100)))!;
        (ware["text"], ware["zeugnis"], ware["bestellposition"]) = ("Einzeln verpackt", "3.1", "20");
        var r = await Rahmenaus(vertrieb, "RB-6", ware);
        var a = await Abruf(vertrieb, r, 10, "1");
        Assert.Equal(("Einzeln verpackt", "3.1", "20"), (T(Position(a), "text"), T(Position(a), "zeugnis"), T(Position(a), "bestellposition")));
        a = await Post(vertrieb, A, new { rahmen = T(r, "nummer"), abrufnummer = "2", positionen = new[] { new { menge = 10, text = "", zeugnis = "", bestellposition = "" } } }, HttpStatusCode.Created);
        Assert.Equal((null, null, null), (T(Position(a), "text"), T(Position(a), "zeugnis"), T(Position(a), "bestellposition")));
    }
}

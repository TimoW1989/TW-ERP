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

        // Gesperrter Index: In der Prüfliste steht nur, woraus noch geliefert wird, also der bestätigte Abruf und nicht der Rahmen.
        await db.AusfuehrenAsync($$"""update "{p}material".artikel_index set status = 'Gesperrt' where artikel_id = (select id from "{p}material".artikel where nummer = '{{artikel}}')""");
        Assert.Equal([T(fest, "nummer")], (await Get(admin, "/api/auftrag/pruefliste")).AsArray().Where(z => T(z, "artikel") == artikel).Select(z => T(z, "auftrag")));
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

    /// <summary>
    /// 1.000 vereinbart. Abruf 600, davon 200 geliefert, der Rest storniert: bleiben 200 abgerufen. Abruf 300, auf 250 gekürzt. 1.000 − 200 − 250 = 550. Ein Abruf über genau 550 schöpft den Rahmen aus; sein Storno öffnet ihn wieder.
    /// </summary>
    [DatenbankFact]
    public async Task Rest_nach_Teillieferung_Teilstorno_und_Kuerzung()
    {
        using var admin = db.Client();
        using var av = Av();
        async Task<JsonNode> Aendern(JsonNode x, object position)
        {
            x = await Beantragen(admin, x, position);
            x = x["aenderung"]!["brauchtStand"]!.GetValue<bool>() ? await Post(av, Pfad(x) + "/aenderung/stand", new { version = I(x, "version") }) : x;
            return await Aenderungsschritt(admin, x, "bestaetigen");
        }
        var r = await Rahmen(admin, "RB-R", 1000);
        var a = await Bestaetigen(admin, await Abruf(admin, r, 600, "1"));
        a = await Liefern(admin, a, "RB-R1", 200);
        r = await Get(admin, Pfad(r));
        var ware = Assert.Single(Liste(r["rahmen"]!, "positionen"));
        Assert.Equal((600m, 200m, 400m), (D(ware, "abgerufen"), D(ware, "geliefert"), D(ware, "rest")));
        a = await Aendern(a, new { id = Id(a), storno = "BedarfEntfallen" });
        Assert.Equal((200m, 15112.00m, 800m), (D(Position(a), "menge"), D(a, "netto"), await Rest(admin, r)));
        var b = await Bestaetigen(admin, await Abruf(admin, r, 300, "2"));
        await Aendern(b, new { id = Id(b), menge = 250 });
        Assert.Equal(550m, await Rest(admin, r));

        var c = await Bestaetigen(admin, await Abruf(admin, r, 550, "3"));
        Assert.Equal("Ausgeschoepft", T((await Get(admin, Pfad(r)))["rahmen"], "status"));
        Assert.DoesNotContain((await Get(admin, "/api/auftrag/rahmen")).AsArray(), z => T(z, "rahmen") == T(r, "nummer"));
        await Aendern(c, new { id = Id(c), storno = "BedarfEntfallen" });
        Assert.Equal(("Bestaetigt", 550m), (T((await Get(admin, Pfad(r)))["rahmen"], "status"), await Rest(admin, r)));
        Assert.Contains((await Get(admin, "/api/auftrag/rahmen")).AsArray(), z => T(z, "rahmen") == T(r, "nummer"));
    }

    /// <summary>500 vereinbart, 300 abgerufen. Zugleich kürzt jemand den Rahmen auf 300, und ein anderer ruft 100 ab: Eines von beiden gelingt, nie beides.</summary>
    [DatenbankFact]
    public async Task Rahmen_kuerzen_und_zugleich_abrufen()
    {
        using var admin = db.Client();
        for (var i = 0; i < 4; i++)
        {
            var r = await Rahmen(admin, $"RB-K{i}", 500);
            await Abruf(admin, r, 300, "1");
            r = await Beantragen(admin, r, new { id = Id(r), menge = 300 });
            var rennen = await Task.WhenAll(admin.PostAsJsonAsync(U($"{Pfad(r)}/aenderung/bestaetigen"), new { version = I(r, "version") }), admin.PostAsJsonAsync(U(A), Abrufeingabe(r, 100, "2")));
            Assert.Single(rennen, x => x.IsSuccessStatusCode);
            Assert.Equal(rennen[0].IsSuccessStatusCode ? 0m : 100m, await Rest(admin, r));
        }
    }

    /// <summary>
    /// Rahmen über 100 × 75,56 = 7.556,00 €, davon 40 abgerufen: 3.022,40 €. Im Bestand, in den Versandterminen, im Rückstand und beim Kunden steht nur der Abruf, und er steht dort einmal.
    /// </summary>
    [DatenbankFact]
    public async Task Nur_der_Abruf_zaehlt_als_Auftrag()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var partner = T(await NeuerKunde(admin, "Muster Bestand"), "nummer")!;
        async Task<(int Auftraege, int Offen, int Unbestaetigt, decimal Wert, int Termine)> Stand()
        {
            var k = await Get(vertrieb, $"/api/auftrag/kunden/{partner}");
            return (I(k, "auftraege"), I(k, "offen"), I(k, "unbestaetigtGesamt"), Liste(k, "umsatz").Sum(u => D(u, "offen")), I(await Get(vertrieb, $"{VT}?zeitraum=Alle&kunde={partner}"), "treffer"));
        }
        var ware = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(Zuschnitt(100)))!;
        (ware["vonHand"], ware["preis"], ware["preisgrund"]) = (true, 75.56m, "Jahresmenge");
        var r = await Post(vertrieb, A, new { art = "Rahmen", partner, bestellnummer = "RB-Z", positionen = new[] { ware } }, HttpStatusCode.Created);
        Assert.Equal((0, 0, 0, 0m, 0), await Stand());
        r = await Bestaetigen(vertrieb, r);
        async Task<List<string?>> Zuletzt() => [.. (await Get(vertrieb, $"/api/auftrag/kunden/{partner}/zuletzt")).AsArray().Select(z => T(z, "auftrag"))];
        Assert.Empty(await Zuletzt());
        Assert.Equal((0, 0, 0, 0m, 0), await Stand());
        var a = await Abruf(vertrieb, r, 40, "1");
        Assert.Equal((1, 0, 1, 0m, 0), await Stand());
        a = await Bestaetigen(vertrieb, a);
        Assert.Equal((1, 1, 0, 3022.40m, 1), await Stand());
        Assert.Equal([T(a, "nummer")], await Zuletzt());
        // Überfällig wird nur der Abruf.
        var vorher = I(await Get(vertrieb, VT + "/rueckstand"), "lieferungen");
        await Verlegen(a, await Versandtag(3));
        Assert.Equal(vorher + 1, I(await Get(vertrieb, VT + "/rueckstand"), "lieferungen"));
        await Liefern(admin, a, "RB-Z1", 40);
        Assert.Equal((1, 0, 0, 0m, 0), await Stand());
        Assert.Equal(60m, await Rest(vertrieb, r));
        // „1 von …“ in der Liste der Rahmen zählt nur Rahmen.
        async Task<int> Gesamt(string art) => I(await Get(vertrieb, $"{A}?art={art}&kunde={partner}"), "gesamt");
        Assert.Equal(I(await Get(vertrieb, A), "gesamt"), await Gesamt("Rahmen") + await Gesamt("Abruf") + await Gesamt("Auftrag"));
    }

    /// <summary>Wer keine Preise sehen darf, bekommt sie in keiner Antwort zu Rahmen und Abruf: weder Preis und Wert noch den Grund, der eine Absprache über Geld enthalten kann.</summary>
    [DatenbankFact]
    public async Task Ohne_Preisrecht_nennt_keine_Antwort_einen_Preis()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var r = await Rahmenaus(vertrieb, "RB-P", VonHandZuschnitt(10, 72.54m));
        var a = await Abruf(vertrieb, r, 400, "1", "Zu 72,54 mit Erika abgesprochen");
        a = await Post(admin, Pfad(a) + "/freigeben", new { version = I(a, "version") });
        a = await Bestaetigen(vertrieb, a);
        r = await Beantragen(admin, await Get(admin, Pfad(r)), new { id = Id(r), vonHand = true, preis = 71.11m });
        string[] verraeter = ["72.54", "72,54", "71.11", "71,11", "75.56", "75,56", "29016", "29.016", "725.4", "725,4", "abgesprochen", "unter dem", "Nachl", "\"preis\":", "\"netto\":", "\"wert\":"];
        string[] pfade = [Pfad(r), Pfad(a), Pfad(r) + "/aenderungen", Pfad(a) + "/aenderungen", $"{A}?suche=RB-P", $"{A}?suche=RB-P&art=Rahmen", "/api/auftrag/rahmen", "/api/auftrag/rahmen?partner=100001", "/api/auftrag/kunden/100001", $"{VT}?zeitraum=Alle"];
        foreach (var rolle in new[] { TwErp.Kernel.Sicherheit.Systemrollen.Arbeitsvorbereitung, TwErp.Kernel.Sicherheit.Systemrollen.NurLesen, TwErp.Kernel.Sicherheit.Systemrollen.Meister })
        {
            using var c = db.Factory.Als(rolle);
            foreach (var pfad in pfade)
            {
                using var antwort = await c.GetAsync(U(pfad));
                var text = (await antwort.Content.ReadAsStringAsync()).Replace("\\u00A0", " ", StringComparison.OrdinalIgnoreCase);
                Assert.True(antwort.IsSuccessStatusCode || antwort.StatusCode == HttpStatusCode.Forbidden, $"{rolle} {pfad}: {antwort.StatusCode}");
                Assert.All(verraeter, w => Assert.False(Zeitstempel().Replace(text, "ZEIT").Contains(w, StringComparison.OrdinalIgnoreCase), $"{rolle} {pfad} nennt {w}: {text}"));
            }
            // Und nichts davon lässt sich auslösen.
            var v = new { version = I(r, "version") };
            await Post(c, A, new { rahmen = T(r, "nummer"), positionen = new[] { new { menge = 1 } } }, HttpStatusCode.Forbidden);
            await Post(c, A + "/rechnen", new { rahmen = T(r, "nummer"), positionen = new[] { new { menge = 1 } } }, HttpStatusCode.Forbidden);
            await Post(c, Pfad(r) + "/verlaengern", new { version = I(r, "version"), bis = Tag(Heute.AddYears(2)) }, HttpStatusCode.Forbidden);
            await Post(c, Pfad(r) + "/aenderung/bestaetigen", v, HttpStatusCode.Forbidden);
            await Get(c, Pfad(a) + "/vorschau", HttpStatusCode.Forbidden);
        }
    }

    /// <summary>Kunde gesperrt: kein neuer Abruf, und ein erfasster wird nicht bestätigt. Artikel archiviert: Der Abruf sagt es, bevor etwas bestätigt ist.</summary>
    [DatenbankFact]
    public async Task Sperren_gelten_auch_fuer_Abrufe()
    {
        using var vertrieb = await Vertrieb();
        using var admin = db.Client();
        var kunde = await NeuerKunde(admin, "Muster Sperre");
        var r = await Bestaetigen(vertrieb, await Post(vertrieb, A, new { art = "Rahmen", partner = T(kunde, "nummer"), bestellnummer = "RB-S", positionen = new[] { Zuschnitt(100) } }, HttpStatusCode.Created));
        var a = await Abruf(vertrieb, r, 10, "1");
        await Post(admin, $"{P}/{T(kunde, "id")}/sperren", new { art = "Auftragssperre", sperrgrund = "Sonstiges", sperrtext = "vertraulicher Grund" });
        await Abruf(vertrieb, r, 10, "2", erwartet: HttpStatusCode.Conflict);
        await Bestaetigen(vertrieb, a, HttpStatusCode.Conflict);
        // Verlängern wäre eine neue Zusage. Es bleibt keine halbe Änderung liegen.
        await Post(vertrieb, Pfad(r) + "/verlaengern", new { version = I(r, "version"), bis = Tag(Heute.AddYears(2)) }, HttpStatusCode.Conflict);
        r = await Get(vertrieb, Pfad(r));
        Assert.Equal((null, 1), (r["aenderung"], Liste(r, "bestaetigungen").Count));
        r = await Put(vertrieb, Pfad(r) + "/aenderung", new { version = I(r, "version"), laufzeitBis = Tag(Heute.AddYears(2)) });
        await Aenderungsschritt(vertrieb, r, "bestaetigen", HttpStatusCode.BadRequest);

        // 50 × 35,22 ÷ 10 = 176,10.
        var angebot = await Angenommen("RB-SA", 50, "RB-SA", lieferzeit: 10);
        r = await Bestaetigen(admin, await Post(admin, A, new { angebot, art = "Rahmen" }, HttpStatusCode.Created));
        var artikel = T(Position(r), "artikel")!;
        await ArtikelFreigeben(artikel);
        // „Zuletzt …“ nennt Aufträge; ein Rahmen ist noch keiner.
        var neu = await Post(vertrieb, A + "/rechnen", new { partner = T(r, "partner"), positionen = new[] { new { art = "Artikel", artikel, menge = 5 } } });
        Assert.DoesNotContain($"(Auftrag {T(r, "nummer")}", neu.ToJsonString(), StringComparison.Ordinal);
        a = await Abruf(vertrieb, r, 5, "1");
        Assert.DoesNotContain(Offen(a), t => t.Contains("archiviert", StringComparison.Ordinal));
        await db.AusfuehrenAsync($$"""update "{p}material".artikel set status = 'Archiviert' where nummer = '{{artikel}}'""");
        Assert.Contains(Offen(await Get(vertrieb, Pfad(a))), t => t.Contains("ist archiviert", StringComparison.Ordinal));
        Assert.Contains(Offen(await Abruf(vertrieb, r, 5, "2")), t => t.Contains("ist archiviert", StringComparison.Ordinal));
    }

    /// <summary>Die Ware des Abrufs fällt weg, die Vorrichtung bleibt berechnet: Der Abruf ist nicht storniert, seine 40 Stück sind trotzdem wieder frei. Die vollen 100 gehen ohne Rückfrage.</summary>
    [DatenbankFact]
    public async Task Stornierte_Ware_ist_wieder_frei_auch_wenn_Einmalkosten_bleiben()
    {
        using var admin = db.Client();
        var r = await Rahmen(admin, "RB-EK", 100);
        var a = await Post(admin, A, new
        {
            rahmen = T(r, "nummer"),
            abrufnummer = "1",
            positionen = new object[] { new { menge = 40 }, new { art = "Einmalkosten", bezeichnung = "Vorrichtung", menge = 1, einheit = "STK", vonHand = true, preis = 80m, preisgrund = "Nach Aufwand" } }
        }, HttpStatusCode.Created);
        a = await Bestaetigen(admin, a);
        Assert.Equal(60m, await Rest(admin, r));
        a = await Beantragen(admin, a, new { id = Id(a), storno = "BedarfEntfallen" });
        using (var av = Av())
        {
            a = await Post(av, Pfad(a) + "/aenderung/stand", new { version = I(a, "version"), stand = "Noch nicht begonnen" });
        }
        a = await Aenderungsschritt(admin, a, "bestaetigen");
        Assert.NotEqual("Storniert", T(a, "status"));
        Assert.Equal(100m, await Rest(admin, r));
        await Abruf(admin, r, 100, "2");
        Assert.Equal(0m, await Rest(admin, r));
    }

    /// <summary>Zwei Mandanten zählen beide ab derselben Nummer. Jeder Abruf nimmt Preis und Rest aus dem eigenen Rahmen: 5 × 10,00 = 50,00 und 95 Rest, 5 × 20,00 = 100,00 und 195 Rest.</summary>
    [DatenbankFact]
    public async Task Gleiche_Nummer_in_zwei_Mandanten_bleibt_getrennt()
    {
        await db.MandantAnlegenAsync("982");
        await db.MandantAnlegenAsync("983");
        using var eins = db.Client("982");
        using var zwei = db.Client("983");
        async Task<JsonNode> Anlegen(HttpClient c, int menge, decimal preis) => await Post(c, A, new
        {
            art = "Rahmen",
            partner = T(await NeuerKunde(c, "Muster Mandant"), "nummer"),
            bestellnummer = "RB-MT",
            positionen = new[] { new { art = "Frei", bezeichnung = "Montage", menge, einheit = "STK", vonHand = true, preis, preisgrund = "Jahresmenge" } }
        }, HttpStatusCode.Created);
        var r1 = await Anlegen(eins, 100, 10m);
        var r2 = await Anlegen(zwei, 200, 20m);
        Assert.Equal(T(r1, "nummer"), T(r2, "nummer"));
        // Ohne Firmenangaben bestätigt hier niemand; darum geht es nicht.
        await db.AusfuehrenAsync("""update "{p}auftrag".auftrag set status = 'Bestaetigt' where mandant_nummer in ('982', '983')""");
        var a1 = await Abruf(eins, r1, 5, "1");
        var a2 = await Abruf(zwei, r2, 5, "1");
        Assert.Equal((50m, 95m), (D(a1, "netto"), await Rest(eins, r1)));
        Assert.Equal((100m, 195m), (D(a2, "netto"), await Rest(zwei, r2)));
        // Andere Tests suchen in der Datenbank nur nach der Nummer.
        await db.AusfuehrenAsync("""update "{p}auftrag".auftrag set nummer = '39' || right(nummer, 5) where mandant_nummer in ('982', '983')""");
    }

    /// <summary>Energiezuschlag 0,40 € je kg, eine Platte 1.000 × 625 × 20 mm wiegt 11,625 kg. Abruf von 5 aus 10: 58,125 kg, also 23,25 €, nicht 46,50 € für den ganzen Rahmen. Der Preis bleibt der für 10 Stück: 116,25 kg ab 100 kg zu 6,20 €, 72,08 €; 5 × 72,08 € + 23,25 € = 383,65 €.</summary>
    [DatenbankFact]
    public async Task Zuschlag_je_Kilogramm_richtet_sich_nach_der_abgerufenen_Menge()
    {
        using var admin = db.Client();
        var partner = T(await NeuerKunde(admin, "Muster Energie"), "nummer")!;
        await Post(admin, "/api/preise/regeln", new { art = "Energie", bezug = "JeKg", wert = 0.40m, kunde = partner, gueltigAb = Heute }, HttpStatusCode.Created);
        var r = await Bestaetigen(admin, await Post(admin, A, new { art = "Rahmen", partner, bestellnummer = "RB-E", positionen = new[] { Zuschnitt(10) } }, HttpStatusCode.Created));
        var a = await Abruf(admin, r, 5, "1");
        Assert.Equal((23.25m, 383.65m), (D(Assert.Single(Liste(a, "zuschlaege")), "betrag"), D(a, "netto")));
    }

    /// <summary>„Noch einmal bestellen“ rechnet wie eine neue Bestellung: 10 Stück zum Preis von heute, 75,56 €, nicht zum vereinbarten von 72,54 €.</summary>
    [DatenbankFact]
    public async Task Der_Preis_des_Rahmens_kommt_nicht_ueber_eine_Wiederholung_in_einen_Auftrag()
    {
        using var vertrieb = await Vertrieb();
        var r = await Rahmenaus(vertrieb, "RB-W", VonHandZuschnitt(20, 72.54m));
        var a = await Bestaetigen(vertrieb, await Abruf(vertrieb, r, 10, "1"));
        foreach (var vorlage in new[] { a, r })
        {
            var neu = (await Get(vertrieb, Pfad(vorlage) + "/vorlage"))["neu"]!;
            Assert.Equal(("Auftrag", 75.56m, "Preisliste", null, null), (T(neu, "art"), D(Position(neu), "preis"), T(Position(neu), "preisquelle"), neu["rahmen"], neu["abruf"]));
        }
    }

    /// <summary>Seit 200 Tagen abgelaufen: Der Vorschlag ist ein Jahr ab heute, und ein Klick nimmt ihn an. Läuft der Rahmen danach fünf Jahre, schlägt das Programm keinen Tag vor, den es selbst ablehnt.</summary>
    [DatenbankFact]
    public async Task Verlaengern_nach_dem_Ablauf_und_am_Ende_der_fuenf_Jahre()
    {
        using var vertrieb = await Vertrieb();
        // 5 × 75,56 = 377,80 €. Der Preis steht von Hand da: Vor über einem Jahr gab es noch keine Preisliste.
        async Task<JsonNode> Alt(string nummer, int seit, int bis) => await Bestaetigen(vertrieb, await Post(vertrieb, A, new
        {
            art = "Rahmen",
            partner = "100001",
            bestellnummer = nummer,
            eingang = Tag(Heute.AddDays(-seit)),
            laufzeitVon = Tag(Heute.AddDays(-seit)),
            laufzeitBis = Tag(Heute.AddDays(bis)),
            positionen = new[] { VonHandZuschnitt(5, 75.56m) },
        }, HttpStatusCode.Created));
        var r = await Alt("RB-V", 400, -200);
        Assert.Equal(("Abgelaufen", Tag(Heute.AddDays(-1).AddYears(1))), (T(r["rahmen"], "status"), T(r["rahmen"], "verlaengern")));
        r = await Post(vertrieb, Pfad(r) + "/verlaengern", new { version = I(r, "version"), bis = T(r["rahmen"], "verlaengern") });
        Assert.Equal("Bestaetigt", T(r["rahmen"], "status"));
        await Abruf(vertrieb, r, 2, "1");

        r = await Alt("RB-V5", 1700, 5);
        r = await Post(vertrieb, Pfad(r) + "/verlaengern", new { version = I(r, "version"), bis = T(r["rahmen"], "verlaengern") });
        Assert.Equal("Bestaetigt", T(r["rahmen"], "status"));
    }
}

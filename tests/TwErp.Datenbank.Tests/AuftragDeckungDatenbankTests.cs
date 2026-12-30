using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace TwErp.Datenbank.Tests;

/// <summary>Mehr oder weniger eingeplant als bestellt: Es steht in CO01, CO02 und CO05, und über von Hand Angelegtes fragt das Programm. Bestellt sind anfangs 100 Stück.</summary>
public sealed partial class AuftragDatenbankTests
{
    private static async Task<JsonNode?> Abweichend(HttpClient c, JsonNode a) => Liste(await Get(c, $"{OF}?suche={T(a, "nummer")}&abweichend=true"), "zeilen").SingleOrDefault();

    /// <summary>Alle drei Stellen nennen dieselbe Zahl; steht der Rest schon als fehlend in CO05, dort nicht noch einmal.</summary>
    private async Task Eingeplant(HttpClient av, JsonNode a, int abweichung, string schritte = "")
    {
        var alle = await Fertigungsauftraege(a);
        Assert.True(abweichung == I(await Vorschlag(av, a), "abweichung"), $"{schritte}\nerwartet {abweichung}, CO01 nennt {I(await Vorschlag(av, a), "abweichung")}");
        Assert.All(alle.Where(f => T(f, "status") != "Abgebrochen"), f => Assert.Equal(abweichung, I(f["bestellung"]!, "abweichung")));
        var zeile = await Abweichend(av, a);
        Assert.True(await Fehlend(av, a) is not null || (zeile is null ? 0 : I(zeile, "abweichung")) == abweichung, $"{schritte}\nCO05 nennt {zeile?.ToJsonString()}");
    }

    /// <summary>60 → 45 → 60 von Hand: Der Rest wächst auf 55 und geht auf 40 zurück. Freigegeben fragt er nach 40. Bei 110 ist er weg, und 10 sind zu viel.</summary>
    [DatenbankFact]
    public async Task Waechst_der_von_Hand_angelegte_weicht_der_Rest()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("UE-60")))[0];
        var hand = await VonHand(av, a, 60);
        await Nachholen(av, a);
        hand = await PlanAendern(av, hand, 45, Tag(Heute.AddDays(5)));
        Assert.Equal([45, 55], Mengen(await Fertigungsauftraege(a)));
        hand = await PlanAendern(av, hand, 60, Tag(Heute.AddDays(5)));
        Assert.Equal([40, 60], Mengen(await Anstossen(admin, a)));
        await Eingeplant(av, a, 0);

        hand = await PlanAendern(av, hand, 45, Tag(Heute.AddDays(5)));
        await Freigabe(av, Rest(await Fertigungsauftraege(a)));
        hand = await PlanAendern(av, hand, 60, Tag(Heute.AddDays(5)));
        var rest = Rest(await Fertigungsauftraege(a));
        Assert.Equal((55, 40, 100m), (I(rest, "menge"), I(rest["wunsch"]!, "menge"), D(rest["wunsch"]!, "bestellt")));
        await Eingeplant(av, a, 15);
        await Entscheide(av, rest, uebernehmen: true);
        Assert.Equal([40, 60], Mengen(await Anstossen(admin, a)));

        await PlanAendern(av, hand, 110, Tag(Heute.AddDays(5)));
        rest = Rest(await Fertigungsauftraege(a));
        Assert.Equal(0, I(rest["wunsch"]!, "menge"));
        await Entscheide(av, rest, uebernehmen: true);
        Assert.Equal([110], Mengen(await Anstossen(admin, a)));
        Assert.Null((await Handauftrag(a))["wunsch"]);
        await Eingeplant(av, a, 10);
    }

    /// <summary>100 von Hand, der Kunde will 80: Es fragt, auch vor der Freigabe. Abgelehnt bleiben 100 und 20 zu viel, ohne neue Frage; bei 70 fragt es wieder, übernommen sind es 70.</summary>
    [DatenbankFact]
    public async Task Will_der_Kunde_weniger_als_von_Hand_fragt_der_von_Hand_angelegte()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("UE-61")))[0];
        await VonHand(av, a, 100);
        await Mit(admin, av, a, 80);
        var f = await Handauftrag(a);
        Assert.Equal((100, 80, 80m), (I(f, "menge"), I(f["wunsch"]!, "menge"), D(f["wunsch"]!, "bestellt")));
        await Eingeplant(av, a, 20);
        Assert.Null((await Entscheide(av, f, uebernehmen: false))["wunsch"]);
        await Anstossen(admin, a);
        f = await Handauftrag(a);
        Assert.Equal((100, null), (I(f, "menge"), f["wunsch"]));
        await Eingeplant(av, a, 20);
        await Mit(admin, av, a, 70);
        f = await Handauftrag(a);
        Assert.Equal(70, I(f["wunsch"]!, "menge"));
        await Entscheide(av, f, uebernehmen: true);
        Assert.Equal([70], Mengen(await Anstossen(admin, a)));
        await Eingeplant(av, a, 0);
    }

    /// <summary>60 von Hand und geliefert, 40 als Rest freigegeben. Wird der von Hand angelegte danach abgebrochen, bleibt es bei den 40; will der Kunde 130, sind es 70 und nicht 130.</summary>
    [DatenbankFact]
    public async Task Freigegebener_Rest_ersetzt_Geliefertes_nicht()
    {
        using var admin = db.Client();
        using var av = Av();
        foreach (var vorher in new[] { true, false })
        {
            var a = (await Altauftraege(admin, () => Bestaetigt(vorher ? "UE-62" : "UE-63")))[0];
            await Freigabe(av, await VonHand(av, a, 60));
            await Nachholen(av, a);
            if (vorher)
            {
                await Liefern(av, a, "LS-UE62", 60);
            }
            await Freigabe(av, Rest(await Fertigungsauftraege(a)));
            if (!vorher)
            {
                await Liefern(av, a, "LS-UE63", 60);
            }
            await Brich(av, await Handauftrag(a));
            var f = Rest(await Anstossen(admin, a));
            Assert.Equal((40, null), (I(f, "menge"), f["wunsch"]?.ToJsonString()));
            await Eingeplant(av, a, 0);
            await Mit(admin, av, a, 130);
            Assert.Equal(70, I(Rest(await Fertigungsauftraege(a))["wunsch"]!, "menge"));
        }
    }

    /// <summary>CO01 stand mit 100 offen, der Kunde will inzwischen 130: Es entsteht nichts, und die Antwort nennt die neue Menge und was fehlt.</summary>
    [DatenbankFact]
    public async Task Inzwischen_geaenderte_Bestellung_haelt_das_Anlegen_an()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("UE-64")))[0];
        await VonHand(av, a, 60);
        await Nachholen(av, a);
        await Freigabe(av, Rest(await Fertigungsauftraege(a)));
        await Mit(admin, av, a, 130);
        await Entscheide(av, Rest(await Fertigungsauftraege(a)), uebernehmen: false);
        object Eingabe(int bestellt) => new { art = "Kunde", auftrag = T(a, "nummer"), position = 10, menge = 30, bestellt };
        var nein = T(await Post(av, FA, Eingabe(100), HttpStatusCode.Conflict), "detail");
        Assert.Contains("130 statt 100 Stück", nein, StringComparison.Ordinal);
        await Post(av, FA, Eingabe(130), HttpStatusCode.Created);
        Assert.Equal([30, 40, 60], Mengen(await Fertigungsauftraege(a)));
        await Eingeplant(av, a, 0);
    }

    /// <summary>
    /// 60 von 100 kommen aus dem Lager, bevor etwas freigegeben ist. Alle drei Stellen nennen 60 zu viel. Wer trotzdem freigibt, bekommt keine Karte über 100: Der selbsttätige geht auf 40 zurück, am von Hand angelegten fragt es nach 40.
    /// Ist alles aus dem Lager geliefert, wird nichts mehr gefertigt.
    /// </summary>
    [DatenbankFact]
    public async Task Freigabe_nach_einer_Lieferung_aus_dem_Lager_fertigt_nur_den_Rest()
    {
        using var admin = db.Client();
        using var av = Av();
        static string Abgelehnt(JsonNode antwort) => T(Assert.Single(Liste(antwort, "abgelehnt")), "text")!;
        static string Frei(JsonNode antwort) => Assert.Single(Liste(antwort, "freigegeben")).GetValue<string>();

        var a = await Bestaetigt("UE-65");
        var vorher = Assert.Single(await Fertigungsauftraege(a));
        await Liefern(av, a, "LS-UE65", 60);
        await Eingeplant(av, a, 60);
        Assert.Contains("40 Stück", Abgelehnt(await Freigabe(av, vorher)), StringComparison.Ordinal);
        var f = Assert.Single(await Fertigungsauftraege(a));
        Assert.Equal((40, "Angelegt", null), (I(f, "menge"), T(f, "status"), f["wunsch"]));
        await Eingeplant(av, a, 0);
        Assert.Equal(T(f, "nummer"), Frei(await Freigabe(av, f)));

        a = (await Altauftraege(admin, () => Bestaetigt("UE-66")))[0];
        var hand = await VonHand(av, a, 100);
        await Liefern(av, a, "LS-UE66", 60);
        await Eingeplant(av, a, 60);
        Assert.Contains("davon hier 40", Abgelehnt(await Freigabe(av, hand)), StringComparison.Ordinal);
        hand = await Handauftrag(a);
        Assert.Equal((100, 40), (I(hand, "menge"), I(hand["wunsch"]!, "menge")));
        hand = await Entscheide(av, hand, uebernehmen: true);
        Assert.Equal(T(hand, "nummer"), Frei(await Freigabe(av, hand)));
        Assert.Equal([40], Mengen(await Fertigungsauftraege(a)));
        await Eingeplant(av, a, 0);

        a = await Bestaetigt("UE-67");
        vorher = Assert.Single(await Fertigungsauftraege(a));
        await Liefern(av, a, "LS-UE67", 100);
        Assert.Contains("schon geliefert", Abgelehnt(await Freigabe(av, vorher)), StringComparison.Ordinal);
        Assert.Equal("Abgebrochen", T(Assert.Single(await Fertigungsauftraege(a)), "status"));
    }

    /// <summary>
    /// Zwei halten zugleich fest, was versandt ist: Wer 30 gelesen hat und warten muss, schreibt sie nicht über die 60, die der andere inzwischen eingetragen hat. Sonst fehlten nach einem Abbruch 30 Stück, die längst beim Kunden sind.
    /// </summary>
    [DatenbankFact]
    public async Task Aelterer_Lieferstand_ueberschreibt_keinen_neueren()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("UE-68")))[0];
        var hand = T(await VonHand(av, a, 60), "nummer");
        await Freigabe(av, await Handauftrag(a));
        await Nachholen(av, a);
        await Liefern(av, a, "LS-UE68", 30);
        await using var verbindung = new Npgsql.NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        await using var transaktion = await verbindung.BeginTransactionAsync();
        async Task<object?> Sql(string sql)
        {
            await using var befehl = new Npgsql.NpgsqlCommand(sql.Replace("{p}", db.Praefix, StringComparison.Ordinal), verbindung, transaktion);
            return await befehl.ExecuteScalarAsync();
        }
        var sperre = $"hashtextextended((select '{{p}}fertigung|' || mandant_nummer || '|ohne-auftrag|{T(a, "nummer")}' from \"{{p}}fertigung\".fertigungsauftrag where nummer = '{hand}'), 0)";
        await Sql($"select pg_advisory_xact_lock({sperre})");
        var freigabe = Freigabe(av, Rest(await Fertigungsauftraege(a)));
        while (!freigabe.IsCompleted && (long)(await Sql($"select count(*) from pg_locks where locktype = 'advisory' and not granted and (classid::bigint << 32 | objid::bigint) = {sperre}"))! == 0)
        {
            await Task.Delay(50);
        }
        await Sql($$"""
            update "{p}auftrag".einteilung e set geliefert = 60 from "{p}auftrag".auftrag a where a.id = e.auftrag_id and a.nummer = '{{T(a, "nummer")}}';
            update "{p}fertigung".fertigungsauftrag set kundenstand = kundenstand || '{"ausgeliefert": 60, "versandt": [{"teillieferung": 1, "menge": 60}]}' where nummer = '{{hand}}';
            """);
        await transaktion.CommitAsync();
        await freigabe;
        Assert.Equal(1, await db.ZaehleAsync($"select count(*) from \"{{p}}fertigung\".fertigungsauftrag where nummer = '{hand}' and (kundenstand->>'ausgeliefert')::numeric = 60"));
    }

    /// <summary>
    /// Fertigungsaufträge aus der Version davor kennen nur, was bei ihrem Anlegen geliefert war. 60 von Hand und 40 Rest, 60 geliefert: Es bleibt dabei, und bei 130 werden es 70. Und 60 als Rest nach 40 gelieferten: Weitere 30 stammen aus ihm, es fragt nichts.
    /// </summary>
    [DatenbankFact]
    public async Task Auftraege_aus_der_Version_davor_rechnen_richtig_weiter()
    {
        using var admin = db.Client();
        using var av = Av();
        Task WieDavor(JsonNode a, int geliefert) => db.AusfuehrenAsync($$"""update "{p}fertigung".fertigungsauftrag set kundenstand = (kundenstand - 'versandt' - 'ausgeliefert') || '{"geliefert": {{geliefert}}}' where auftrag = '{{T(a, "nummer")}}'""");

        var a = (await Altauftraege(admin, () => Bestaetigt("UE-69")))[0];
        await Freigabe(av, await VonHand(av, a, 60));
        await Nachholen(av, a);
        await WieDavor(a, 0);
        await Liefern(av, a, "LS-UE69", 60);
        await Eingeplant(av, a, 0);
        Assert.Equal([40, 60], Mengen(await Anstossen(admin, a)));
        await Mit(admin, av, a, 130);
        Assert.Equal([60, 70], Mengen(await Fertigungsauftraege(a)));
        await Eingeplant(av, a, 0);

        a = (await Altauftraege(admin, () => Bestaetigt("UE-70")))[0];
        await Liefern(av, a, "LS-UE70A", 40);
        await Nachholen(av, a);
        await Freigabe(av, Assert.Single(await Fertigungsauftraege(a)));
        await WieDavor(a, 40);
        await Liefern(av, a, "LS-UE70B", 30);
        await Eingeplant(av, a, 0);
        var f = Assert.Single(await Anstossen(admin, a));
        Assert.Equal((60, null), (I(f, "menge"), f["wunsch"]));
    }

    /// <summary>
    /// 60 von Hand, freigegeben, und 40 Rest. Zugleich geben zwei den Rest frei, einer bricht den von Hand angelegten ab, und 60 gehen hinaus. Gleich in welcher Reihenfolge: Niemand sieht einen Serverfehler, höchstens einer gibt frei,
    /// und danach stimmt die Menge, oder es fragt.
    /// </summary>
    [DatenbankFact]
    public async Task Zugleich_freigeben_liefern_und_abbrechen_verliert_kein_Stueck()
    {
        using var admin = db.Client();
        using var av = Av();
        foreach (var runde in new[] { "UE-81", "UE-82", "UE-83", "UE-84" })
        {
            var a = (await Altauftraege(admin, () => Bestaetigt(runde)))[0];
            await Freigabe(av, await VonHand(av, a, 60));
            await Nachholen(av, a);
            var (hand, rest) = (await Handauftrag(a), Rest(await Fertigungsauftraege(a)));
            Task<HttpResponseMessage> Frei() => av.PostAsJsonAsync(U($"{FA}/freigeben"), new { auftraege = new[] { new { nummer = T(rest, "nummer"), version = I(rest, "version") } } });
            var liefern = Liefern(av, a, $"LS-{runde}", 60);
            var abbrechen = av.PostAsJsonAsync(U($"{FA}/{T(hand, "nummer")}/abbrechen"), new { version = I(hand, "version"), grund = "Doppelt" });
            var antworten = await Task.WhenAll(Frei(), Frei(), abbrechen);
            await liefern;
            Assert.All(antworten, x => Assert.True(x.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, $"{runde}: {x.StatusCode}"));
            Assert.Equal(HttpStatusCode.OK, antworten[2].StatusCode);
            var danach = await Anstossen(admin, a);
            Assert.Equal("Abgebrochen", T(danach.Single(f => T(f, "nummer") == T(hand, "nummer")), "status"));
            Assert.True(I(await Vorschlag(av, a), "abweichung") == 0 || danach.Exists(f => f["wunsch"] is not null), $"{runde}: {string.Join(", ", danach.Select(f => f.ToJsonString()))}");
            var karten = danach.Single(f => T(f, "nummer") == T(rest, "nummer"))["karten"]!.AsArray();
            Assert.InRange(karten.Count, 0, 1);
        }
    }

    /// <summary>
    /// Wenige zufällige Folgen durch die ganze Anwendung; die vielen laufen in den Regeltests. Gerechnet wird hier nur mit den Mengen: Was aus einem Auftrag versandt ist, bucht der Test beim Liefern selbst.
    /// </summary>
    [DatenbankFact]
    public async Task Zufaellige_Folgen_nennen_jede_Abweichung()
    {
        using var admin = db.Client();
        using var av = Av();
        for (var startwert = 1; startwert <= 4; startwert++)
        {
            await Folge(admin, av, startwert);
        }
    }

    private async Task Folge(HttpClient admin, HttpClient av, int startwert)
    {
#pragma warning disable CA5394 // Kein Geheimnis: Der Zufall muss sich wiederholen lassen.
        var zufall = new Random(startwert);
        int Wuerfeln(int von, int bis) => zufall.Next(von, bis + 1);
#pragma warning restore CA5394
        var a = await Bestaetigt($"UE-7{startwert}");
        var (bestellt, geliefert) = (100, 0);
        Dictionary<string, int> hinaus = [];
        List<string> schritte = [$"Startwert {startwert}: bestellt 100"];
        for (var i = 0; i < 9; i++)
        {
            var alle = await Fertigungsauftraege(a);
            var offen = alle.FindAll(f => T(f, "status") is "Angelegt" or "Freigegeben");
            var frage = offen.Find(f => f["wunsch"] is not null);
            var eines = offen.Count == 0 ? null : offen[Wuerfeln(0, offen.Count - 1)];
            switch (Wuerfeln(1, 8))
            {
                case 1 or 2:
                    bestellt = Math.Max(geliefert + 10, Wuerfeln(5, 15) * 10);
                    schritte.Add($"Kunde ändert auf {bestellt}");
                    if (D(await Vorschlag(av, a), "menge") != bestellt)
                    {
                        await Mit(admin, av, a, bestellt);
                    }
                    break;
                case 3 when bestellt - geliefert > 10:
                    var menge = Math.Min(bestellt - geliefert - 10, Wuerfeln(1, 5) * 10);
                    schritte.Add($"{menge} geliefert");
                    await Liefern(av, a, $"LS-{startwert}-{i}", menge);
                    geliefert += menge;
                    foreach (var f in alle.Where(f => T(f, "status") is not ("Abgebrochen" or "Angelegt")).OrderBy(f => T(f, "nummer"), StringComparer.Ordinal))
                    {
                        var schon = hinaus.GetValueOrDefault(T(f, "nummer")!);
                        var stueck = Math.Min(menge, Math.Max(0, I(f, "menge") - schon));
                        hinaus[T(f, "nummer")!] = schon + stueck;
                        menge -= stueck;
                    }
                    break;
                case 4:
                    var hand = Wuerfeln(1, 6) * 10;
                    schritte.Add($"{hand} von Hand");
                    await VonHand(av, a, hand);
                    break;
                case 5 when eines is not null:
                    var neu = Math.Max(5, I(eines, "menge") + (Wuerfeln(-3, 3) * 5));
                    schritte.Add($"{T(eines, "nummer")}: {I(eines, "menge")} auf {neu}");
                    await PlanAendern(av, eines, neu, Tag(Heute.AddDays(5)));
                    break;
                case 6 when eines is not null && Wuerfeln(0, 1) == 0:
                    schritte.Add($"{T(eines, "nummer")} abbrechen");
                    await Brich(av, eines);
                    break;
                case 7 when frage is not null:
                    var ja = Wuerfeln(0, 2) > 0;
                    schritte.Add($"{T(frage, "nummer")}: Frage nach {I(frage["wunsch"]!, "menge")} {(ja ? "übernommen" : "abgelehnt")}");
                    await Entscheide(av, frage, ja);
                    break;
                default:
                    if (eines is not null && T(eines, "status") == "Angelegt")
                    {
                        schritte.Add($"{T(eines, "nummer")} freigeben");
                        await Freigabe(av, eines);
                    }
                    break;
            }
            var jetzt = await Fertigungsauftraege(a);
            var gilt = jetzt.FindAll(f => T(f, "status") != "Abgebrochen");
            schritte.Add($"  {string.Join(", ", jetzt.Select(f => $"{T(f, "nummer")} {(f["einteilung"] is null ? "Hand" : "Rest")} {I(f, "menge")} {T(f, "status")} {f["wunsch"]?.ToJsonString()}"))}");
            await Eingeplant(av, a, gilt.Count == 0 ? 0 : gilt.Sum(f => Math.Max(0, I(f, "menge") - hinaus.GetValueOrDefault(T(f, "nummer")!))) - (bestellt - geliefert), string.Join("\n", schritte));
        }
        if (geliefert == 0)
        {
            await Aendere(admin, av, a, new { id = Id(a), storno = "BedarfEntfallen" });
            Assert.All(await Fertigungsauftraege(a), f => Assert.True(T(f, "status") == "Abgebrochen" || f["wunsch"]?["storno"]?.GetValue<bool>() == true, $"{string.Join("\n", schritte)}\nstorniert, ohne Frage offen: {T(f, "nummer")}"));
        }
    }
}

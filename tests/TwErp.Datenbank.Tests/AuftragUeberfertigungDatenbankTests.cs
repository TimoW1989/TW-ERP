using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace TwErp.Datenbank.Tests;

/// <summary>Von Hand angelegte Fertigungsaufträge und die Automatik ergeben zusammen genau die bestellte Menge. Bestellt sind immer 100 Stück.</summary>
public sealed partial class AuftragDatenbankTests
{
    private static Task<JsonNode> VonHand(HttpClient av, JsonNode a, int menge) => Post(av, FA, new { art = "Kunde", auftrag = T(a, "nummer"), position = 10, menge }, HttpStatusCode.Created);

    private static Task<JsonNode> Brich(HttpClient av, JsonNode f) => Post(av, $"{FA}/{T(f, "nummer")}/abbrechen", new { version = I(f, "version"), grund = "Doppelt" });

    /// <summary>Ein Ereignis, mit dem der Kunde an der Menge nichts ändert.</summary>
    private async Task<List<JsonNode>> Anstossen(HttpClient admin, JsonNode a)
    {
        await Halten(admin, a, true);
        await Halten(admin, a, false);
        return await Fertigungsauftraege(a);
    }

    private static List<int> Mengen(IEnumerable<JsonNode> auftraege) => [.. auftraege.Where(x => T(x, "status") != "Abgebrochen").Select(x => I(x, "menge")).Order()];

    private static JsonNode Rest(IEnumerable<JsonNode> auftraege) => auftraege.Single(x => T(x, "status") != "Abgebrochen" && x["einteilung"] is not null);

    private Task InZweiTeillieferungen(JsonNode a) => db.AusfuehrenAsync($$"""
        insert into "{p}auftrag".einteilung select (jsonb_populate_record(e, jsonb_build_object('id', gen_random_uuid(), 'nummer', 2, 'menge', 40, 'bestaetigter_termin', e.bestaetigter_termin + 14))).* from "{p}auftrag".einteilung e join "{p}auftrag".auftrag a on a.id = e.auftrag_id where a.nummer = '{{T(a, "nummer")}}';
        update "{p}auftrag".einteilung e set menge = 60 from "{p}auftrag".auftrag a where a.id = e.auftrag_id and a.nummer = '{{T(a, "nummer")}}' and e.nummer = 1;
        """);

    /// <summary>60 sind von Hand angelegt: Automatik, „Fehlende anlegen“ und die Auswahl in CO05 legen je nur die übrigen 40 an, und das nur einmal.</summary>
    [DatenbankFact]
    public async Task Teilmenge_von_Hand_laesst_nur_den_Rest_entstehen()
    {
        using var admin = db.Client();
        using var av = Av();
        var alle = await Altauftraege(admin, () => Bestaetigt("UE-1"), () => Bestaetigt("UE-2"), () => Bestaetigt("UE-3"));
        foreach (var a in alle)
        {
            Assert.Equal(100m, D(Position(a), "menge"));
            await VonHand(av, a, 60);
            Assert.Equal(40m, D((await Fehlend(av, a))!, "rest"));
        }
        await Anstossen(admin, alle[0]);
        Assert.Single(Liste(await Post(av, $"{FA}/aus-auftrag", new { auftrag = T(alle[1], "nummer") }), "angelegt"));
        var e = Ergebnis(await Nachholen(av, alle[2]), alle[2]);
        Assert.Single(Liste(e, "angelegt"));
        foreach (var a in alle)
        {
            var da = await Anstossen(admin, a);
            Assert.Equal([40, 60], Mengen(da));
            Assert.Equal(60m, D(Assert.Single(Liste(Rest(da), "angerechnet")), "menge"));
            Assert.Null(await Fehlend(av, a));
            Assert.Empty(Liste(await Post(av, $"{FA}/aus-auftrag", new { auftrag = T(a, "nummer") }), "angelegt"));
        }
        Assert.Equal(60m, D(Assert.Single(Liste(e, "angerechnet")), "menge"));
    }

    private static async Task<JsonNode> Vorschlag(HttpClient av, JsonNode a) => Liste(await Get(av, $"/api/fertigung/kundenauftraege/{T(a, "nummer")}"), "positionen").Single();

    /// <summary>CO01 schlägt vor, was noch fehlt: ohne Geliefertes, ohne von Hand Angelegtes, null bei gedeckter Position.</summary>
    [DatenbankFact]
    public async Task Vorschlag_fuer_einen_weiteren_ist_der_offene_Rest()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("UE-30")))[0];
        Assert.Equal(100m, D(await Vorschlag(av, a), "rest"));
        await Liefern(av, a, "LS-UE30", 30);
        Assert.Equal(70m, D(await Vorschlag(av, a), "rest"));
        await VonHand(av, a, 45);
        Assert.Equal(25m, D(await Vorschlag(av, a), "rest"));
        await VonHand(av, a, 25);
        var p = await Vorschlag(av, a);
        Assert.Equal(0m, D(p, "rest"));
        Assert.Equal(2, Liste(p, "fertigungsauftraege").Count);
    }

    /// <summary>100 → 130 → 70 → 50 bei 60 von Hand: Der Rest folgt mit 70, 10 und gar nicht mehr. Nach der Freigabe steht die Änderung als Frage da, ebenfalls nur über den Rest.</summary>
    [DatenbankFact]
    public async Task Kundenaenderung_trifft_nur_den_Rest()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("UE-4")))[0];
        await VonHand(av, a, 60);
        await Nachholen(av, a);
        await Aendere(admin, av, a, new { id = Id(a), menge = 130, preisBleibt = true });
        Assert.Equal([60, 70], Mengen(await Fertigungsauftraege(a)));
        await Aendere(admin, av, a, new { id = Id(a), menge = 70, preisBleibt = true });
        Assert.Equal([10, 60], Mengen(await Fertigungsauftraege(a)));
        await Aendere(admin, av, a, new { id = Id(a), menge = 50, preisBleibt = true });
        Assert.Equal([60], Mengen(await Fertigungsauftraege(a)));

        var b = (await Altauftraege(admin, () => Bestaetigt("UE-5")))[0];
        await VonHand(av, b, 60);
        await Nachholen(av, b);
        await Freigabe(av, Rest(await Fertigungsauftraege(b)));
        await Aendere(admin, av, b, new { id = Id(b), menge = 130, preisBleibt = true });
        var f = Rest(await Fertigungsauftraege(b));
        Assert.Equal((40, 70), (I(f, "menge"), I(f["wunsch"]!, "menge")));
        await Entscheide(av, f, uebernehmen: true);
        Assert.Equal([60, 70], Mengen(await Anstossen(admin, b)));
    }

    /// <summary>Neben den selbsttätigen 100 sind 25 ein Zusatz und bleiben es. Will der Kunde 120, zählen sie zuerst: Es werden nicht 145.</summary>
    [DatenbankFact]
    public async Task Zusatz_von_Hand_zaehlt_bei_der_naechsten_Mehrmenge()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = await Bestaetigt("UE-6");
        Assert.Equal([100], Mengen(await Fertigungsauftraege(a)));
        await VonHand(av, a, 25);
        Assert.Equal([25, 100], Mengen(await Anstossen(admin, a)));
        await Aendere(admin, av, a, new { id = Id(a), menge = 120, preisBleibt = true });
        Assert.Equal([25, 100], Mengen(await Fertigungsauftraege(a)));
        await Aendere(admin, av, a, new { id = Id(a), menge = 130, preisBleibt = true });
        Assert.Equal([25, 105], Mengen(await Fertigungsauftraege(a)));
    }

    /// <summary>Wird der von Hand angelegte kleiner oder abgebrochen, wächst der Rest mit; es fehlt nie still etwas.</summary>
    [DatenbankFact]
    public async Task Faellt_der_von_Hand_angelegte_weg_waechst_der_Rest()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("UE-7")))[0];
        var hand = await VonHand(av, a, 60);
        await Nachholen(av, a);
        hand = await PlanAendern(av, hand, 45, Tag(Heute.AddDays(5)));
        Assert.Equal([45, 55], Mengen(await Fertigungsauftraege(a)));
        await Brich(av, hand);
        var f = Rest(await Fertigungsauftraege(a));
        Assert.Equal((100, 0), (I(f, "menge"), f["angerechnet"]?.AsArray().Count ?? 0));
        Assert.Null(await Fehlend(av, a));
    }

    /// <summary>Teillieferungen 60 und 40. 70 von Hand decken die erste ganz und 10 der zweiten. Ist die erste geliefert, werden daraus nicht wieder 60 freie.</summary>
    [DatenbankFact]
    public async Task Teilmenge_von_Hand_verteilt_sich_auf_die_Teillieferungen()
    {
        using var admin = db.Client();
        using var av = Av();
        var alle = await Altauftraege(admin, () => Bestaetigt("UE-8"), () => Bestaetigt("UE-9"));
        foreach (var a in alle)
        {
            await InZweiTeillieferungen(a);
        }
        await VonHand(av, alle[0], 70);
        Assert.Equal(30m, D((await Fehlend(av, alle[0]))!, "rest"));
        var da = await Anstossen(admin, alle[0]);
        Assert.Equal([30, 70], Mengen(da));
        Assert.Equal(2, I(Rest(da), "einteilung"));

        await Freigabe(av, await VonHand(av, alle[1], 60));
        await Liefern(av, alle[1], "LS-UE9", 60);
        Assert.Equal(40m, D((await Fehlend(av, alle[1]))!, "rest"));
        Assert.Single(Liste(await Post(av, $"{FA}/aus-auftrag", new { auftrag = T(alle[1], "nummer") }), "angelegt"));
        Assert.Equal([40, 60], Mengen(await Anstossen(admin, alle[1])));
    }

    /// <summary>
    /// Zugleich von Hand 60 und „Fehlende anlegen“, beide in Kenntnis einer leeren Position: Es werden 100. Kommt die Automatik zuvor, erfährt es, wer von Hand anlegt, und nichts entsteht doppelt.
    /// </summary>
    [DatenbankFact]
    public async Task Zugleich_von_Hand_und_selbsttaetig_ergibt_die_bestellte_Menge()
    {
        using var admin = db.Client();
        using var av = Av();
        var alle = new List<JsonNode>();
        foreach (var i in Enumerable.Range(0, 8))
        {
            alle.Add((await Altauftraege(admin, () => Bestaetigt($"UE-2{i}")))[0]);
        }
        foreach (var a in alle)
        {
            var hand = new { art = "Kunde", auftrag = T(a, "nummer"), position = 10, menge = 60, bekannt = Array.Empty<string>() };
            var antworten = await Task.WhenAll(av.PostAsJsonAsync(U(FA), hand), av.PostAsJsonAsync(U($"{FA}/aus-auftrag"), new { auftrag = T(a, "nummer") }), av.PostAsJsonAsync(U(OF + "/anlegen"), Wahl(a)));
            Assert.Contains(antworten[0].StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict });
            Assert.All(antworten[1..], x => Assert.Equal(HttpStatusCode.OK, x.StatusCode));
            Assert.Equal(antworten[0].StatusCode == HttpStatusCode.Created ? [40, 60] : [100], Mengen(await Fertigungsauftraege(a)));
        }
        // Dieselbe Eingabe, wenn es ihn schon gibt: abgelehnt mit seiner Nummer; bewusst zusätzlich geht.
        var da = T((await Fertigungsauftraege(alle[0]))[0], "nummer");
        var nein = await Post(av, FA, new { art = "Kunde", auftrag = T(alle[0], "nummer"), position = 10, menge = 60, bekannt = Array.Empty<string>() }, HttpStatusCode.Conflict);
        Assert.Contains(da!, T(nein, "detail"), StringComparison.Ordinal);
    }

    private static Task<JsonNode> Mit(HttpClient admin, HttpClient av, JsonNode a, int menge) => Aendere(admin, av, a, new { id = Id(a), menge, preisBleibt = true });

    private async Task<JsonNode> Handauftrag(JsonNode a) => (await Fertigungsauftraege(a)).Single(x => T(x, "status") != "Abgebrochen" && x["einteilung"] is null);

    /// <summary>60 von Hand, 40 Rest. Bei 50 fällt der Rest weg, das hat kein Mensch entschieden: Will der Kunde danach 120, entstehen von selbst wieder 60.</summary>
    [DatenbankFact]
    public async Task Weggefallener_Rest_kommt_mit_der_naechsten_Mehrmenge_wieder()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("UE-40")))[0];
        await VonHand(av, a, 60);
        await Nachholen(av, a);
        await Mit(admin, av, a, 50);
        Assert.Equal([60], Mengen(await Fertigungsauftraege(a)));
        await Mit(admin, av, a, 120);
        Assert.Equal([60, 60], Mengen(await Fertigungsauftraege(a)));
        Assert.Null(await Fehlend(av, a));
    }

    /// <summary>Nach der Freigabe heißt „nichts mehr nötig“ auch so, nicht „1 Stück“: Übernommen bleibt nur, was von Hand angelegt ist. Weiter wie bisher gilt, bis der Kunde wieder etwas ändert.</summary>
    [DatenbankFact]
    public async Task Freigegebener_Rest_ohne_Bedarf_fragt_nach_dem_Abbruch()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("UE-41")))[0];
        await VonHand(av, a, 60);
        await Nachholen(av, a);
        await Freigabe(av, Rest(await Fertigungsauftraege(a)));
        await Mit(admin, av, a, 50);
        var f = Rest(await Fertigungsauftraege(a));
        Assert.Equal((40, 0), (I(f, "menge"), I(f["wunsch"]!, "menge")));
        await Entscheide(av, f, uebernehmen: false);
        Assert.Null(Rest(await Anstossen(admin, a))["wunsch"]);
        await Mit(admin, av, a, 55);
        Assert.Null(Rest(await Fertigungsauftraege(a))["wunsch"]);
        await Mit(admin, av, a, 70);
        Assert.Equal(10, I(Rest(await Fertigungsauftraege(a))["wunsch"]!, "menge"));
        await Mit(admin, av, a, 50);
        await Mit(admin, av, a, 70);
        await Mit(admin, av, a, 50);
        Assert.Null(Rest(await Fertigungsauftraege(a))["wunsch"]);

        var b = (await Altauftraege(admin, () => Bestaetigt("UE-42")))[0];
        await VonHand(av, b, 60);
        await Nachholen(av, b);
        await Freigabe(av, Rest(await Fertigungsauftraege(b)));
        await Mit(admin, av, b, 50);
        Assert.Equal("Abgebrochen", T(await Entscheide(av, Rest(await Fertigungsauftraege(b)), uebernehmen: true), "status"));
        Assert.Equal([60], Mengen(await Anstossen(admin, b)));
        await Mit(admin, av, b, 120);
        Assert.Equal([60, 60], Mengen(await Fertigungsauftraege(b)));
    }

    /// <summary>
    /// Die Arbeitsvorbereitung kürzt den selbsttätigen von 100 auf 75 und legt 25 von Hand an. Will der Kunde 120, sind es 95 + 25 und nicht 120 + 25; bei 90 sind es 65 + 25.
    /// Ist nur ein Teil der Kürzung gedeckt (10 von 25), bleiben die übrigen 15 ihre Entscheidung und werden nicht zur Kundenänderung.
    /// </summary>
    [DatenbankFact]
    public async Task Gekuerzt_und_von_Hand_ersetzt_zaehlt_bei_der_Kundenaenderung()
    {
        using var admin = db.Client();
        using var av = Av();
        foreach (var (zeichnung, hand, menge, erwartet) in new[] { ("UE-43", 25, 120, 95), ("UE-44", 25, 90, 65) })
        {
            var a = await Bestaetigt(zeichnung);
            await PlanAendern(av, Rest(await Fertigungsauftraege(a)), 75, Tag(Heute.AddDays(5)));
            await VonHand(av, a, hand);
            Assert.Equal([25, 75], Mengen(await Anstossen(admin, a)));
            await Mit(admin, av, a, menge);
            Assert.Equal([25, erwartet], Mengen(await Fertigungsauftraege(a)));
        }

        var b = await Bestaetigt("UE-45");
        await PlanAendern(av, Rest(await Fertigungsauftraege(b)), 75, Tag(Heute.AddDays(5)));
        await VonHand(av, b, 10);
        var f = Rest(await Anstossen(admin, b));
        Assert.Equal((75, null), (I(f, "menge"), f["wunsch"]));

        // 130 abgelehnt, dafür 30 von Hand: 60 + 40 + 30 = 130. Bei 140 fehlen dem Rest 10, nicht 40.
        var c = (await Altauftraege(admin, () => Bestaetigt("UE-46")))[0];
        await VonHand(av, c, 60);
        await Nachholen(av, c);
        await Freigabe(av, Rest(await Fertigungsauftraege(c)));
        await Mit(admin, av, c, 130);
        await Entscheide(av, Rest(await Fertigungsauftraege(c)), uebernehmen: false);
        await VonHand(av, c, 30);
        await Mit(admin, av, c, 140);
        Assert.Equal(50, I(Rest(await Fertigungsauftraege(c))["wunsch"]!, "menge"));
    }

    /// <summary>
    /// Was schon beim Kunden ist, wird nicht noch einmal gefertigt, auch wenn der von Hand angelegte danach abgebrochen wird. 60 von 100 geliefert: Es bleiben 40; 80 von 100 geliefert: Es bleiben 20.
    /// </summary>
    [DatenbankFact]
    public async Task Abbruch_nach_der_Lieferung_fertigt_Geliefertes_nicht_noch_einmal()
    {
        using var admin = db.Client();
        using var av = Av();
        var alle = await Altauftraege(admin, () => Bestaetigt("UE-47"), () => Bestaetigt("UE-48"));
        await Freigabe(av, await VonHand(av, alle[0], 60));
        await Nachholen(av, alle[0]);
        await Liefern(av, alle[0], "LS-UE47", 60);
        await Freigabe(av, await VonHand(av, alle[1], 60));
        await Liefern(av, alle[1], "LS-UE48", 80);
        await Nachholen(av, alle[1]);
        foreach (var (a, erwartet) in new[] { (alle[0], 40), (alle[1], 20) })
        {
            await Brich(av, await Handauftrag(a));
            Assert.Equal([erwartet], Mengen(await Fertigungsauftraege(a)));
            Assert.Equal([erwartet], Mengen(await Anstossen(admin, a)));
        }
        await Mit(admin, av, alle[0], 130);
        Assert.Equal([70], Mengen(await Fertigungsauftraege(alle[0])));
    }

    /// <summary>60 von 100 sind geliefert, 40 angelegt. Genügen dem Kunden die 60, entfällt der Rest ganz; es bleibt kein Auftrag über 1 Stück.</summary>
    [DatenbankFact]
    public async Task Genuegt_dem_Kunden_das_Gelieferte_entfaellt_der_Rest()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = (await Altauftraege(admin, () => Bestaetigt("UE-50")))[0];
        await Liefern(av, a, "LS-UE50", 60);
        await Nachholen(av, a);
        Assert.Equal([40], Mengen(await Fertigungsauftraege(a)));
        await Mit(admin, av, a, 60);
        var f = Assert.Single(await Fertigungsauftraege(a));
        Assert.Equal(("Abgebrochen", "Die Menge ist schon geliefert."), (T(f, "status"), T(f, "abbruchgrund")));
    }

    /// <summary>
    /// Eine ältere Kundenmenge überschreibt keine neuere: Während „Fehlende anlegen“ auf die Tabelle wartet, ändert der Kunde auf 130 und das Ereignis zieht den Fertigungsauftrag nach.
    /// </summary>
    [DatenbankFact]
    public async Task Veraltete_Kundenmenge_ueberschreibt_keine_neuere()
    {
        using var admin = db.Client();
        using var av = Av();
        var a = await Bestaetigt("UE-49");
        var f = T(Assert.Single(await Fertigungsauftraege(a)), "nummer");
        await using var verbindung = new Npgsql.NpgsqlConnection(TestDatenbank.Verbindung);
        await verbindung.OpenAsync();
        await using var transaktion = await verbindung.BeginTransactionAsync();
        async Task<object?> Sql(string sql)
        {
            await using var befehl = new Npgsql.NpgsqlCommand(sql.Replace("{p}", db.Praefix, StringComparison.Ordinal), verbindung, transaktion);
            return await befehl.ExecuteScalarAsync();
        }
        await Sql("lock table \"{p}fertigung\".fertigungsauftrag in access exclusive mode");
        var anlegen = av.PostAsJsonAsync(U($"{FA}/aus-auftrag"), new { auftrag = T(a, "nummer") });
        while ((long)(await Sql("select count(*) from pg_locks where not granted and relation = '\"{p}fertigung\".fertigungsauftrag'::regclass"))! == 0)
        {
            await Task.Delay(50);
        }
        await Sql($$"""
            update "{p}auftrag".einteilung e set menge = 130 from "{p}auftrag".auftrag a where a.id = e.auftrag_id and a.nummer = '{{T(a, "nummer")}}';
            update "{p}fertigung".fertigungsauftrag set menge = 130, fertigungsmenge = 130, kundenstand = jsonb_set(kundenstand, '{menge}', '130') where nummer = '{{f}}';
            """);
        await transaktion.CommitAsync();
        Assert.Equal(HttpStatusCode.OK, (await anlegen).StatusCode);
        Assert.Equal(130, I(await Get(av, $"{FA}/{f}"), "menge"));
    }
}

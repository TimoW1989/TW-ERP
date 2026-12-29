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

        await VonHand(av, alle[1], 60);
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
}

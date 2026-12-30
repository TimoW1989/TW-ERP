using System.Net;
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
            await VonHand(av, a, 60);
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
                    foreach (var f in alle.Where(f => T(f, "status") != "Abgebrochen" && (f["einteilung"] is null || T(f, "status") != "Angelegt")).OrderBy(f => T(f, "nummer"), StringComparer.Ordinal))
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

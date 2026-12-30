using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;

namespace TwErp.Fertigung.Tests;

/// <summary>Welche Teillieferung noch einen Fertigungsauftrag braucht und über wie viel. Alle Erwartungen sind von Hand aufgestellt.</summary>
public sealed class DeckungsregelTests
{
    private static readonly Teilbedarf[] SechzigVierzig = [new(1, 60m, 0m), new(2, 40m, 0m)];

    private static readonly Teilbedarf[] Hundert = [new(1, 100m, 0m)];

    private static Deckung Selbst(string nummer, int teil, int menge, Fertigungsstatus status = Fertigungsstatus.Angelegt, int geliefert = 0) =>
        new(nummer, true, teil, status, menge, menge, geliefert);

    private static Deckung VonHand(string nummer, int menge, Fertigungsstatus status = Fertigungsstatus.Angelegt, int geliefert = 0) => new(nummer, false, null, status, menge, menge, geliefert);

    private static (int, decimal)[] Fehlt(Teilbedarf[] teile, params Deckung[] auftraege) => [.. new Deckungsrechnung(teile, auftraege).Fehlend.Select(f => (f.Nummer, f.Rest))];

    [Fact]
    public void Ohne_Auftrag_fehlt_jede_Teillieferung() => Assert.Equal([(1, 60m), (2, 40m)], Fehlt(SechzigVierzig));

    [Fact]
    public void Abgebrochene_Teillieferung_fehlt_neben_der_laufenden() =>
        Assert.Equal([(2, 40m)], Fehlt(SechzigVierzig, Selbst("4000001", 1, 60, Fertigungsstatus.InArbeit), Selbst("4000002", 2, 40, Fertigungsstatus.Abgebrochen)));

    /// <summary>60 von 100 sind von Hand angelegt: Es fehlen 40, gleich ob in einer oder zwei Teillieferungen.</summary>
    [Fact]
    public void Von_Hand_angelegtes_zaehlt_mit_und_nur_der_Rest_fehlt()
    {
        var f = Assert.Single(new Deckungsrechnung(Hundert, [VonHand("4000001", 60)]).Fehlend);
        Assert.Equal((1, 40m), (f.Nummer, f.Rest));
        Assert.Equal([new Anrechnung("4000001", 60m)], f.Angerechnet);
        Assert.Equal([(2, 40m)], Fehlt(SechzigVierzig, VonHand("4000001", 60)));
        Assert.Equal([(2, 30m)], Fehlt(SechzigVierzig, VonHand("4000001", 50), VonHand("4000002", 20)));
        Assert.Empty(Fehlt(SechzigVierzig, VonHand("4000001", 100)));
        Assert.Empty(Fehlt(Hundert, VonHand("4000001", 130)));
        Assert.Equal([(1, 100m)], Fehlt(Hundert, VonHand("4000001", 60, Fertigungsstatus.Abgebrochen)));
        Assert.Equal([(1, 40m)], Fehlt(Hundert, VonHand("4000001", 60, Fertigungsstatus.Abgeschlossen)));
    }

    /// <summary>Nach dem Abbruch von 40 deckt sie jeder von Hand angelegte, der nicht schon woanders angerechnet ist.</summary>
    [Fact]
    public void Ersatz_nach_dem_Abbruch_zaehlt_einmal()
    {
        Deckung[] da = [Selbst("4000002", 1, 60), Selbst("4000003", 2, 40, Fertigungsstatus.Abgebrochen)];
        Assert.Empty(Fehlt(SechzigVierzig, [.. da, VonHand("4000004", 40)]));
        Assert.Equal([(2, 10m)], Fehlt(SechzigVierzig, [.. da, VonHand("4000004", 30)]));
        Assert.Equal([(2, 40m)], Fehlt(SechzigVierzig, [.. da, VonHand("4000004", 40, Fertigungsstatus.Abgebrochen)]));
        // 30 davon stecken schon in der ersten Teillieferung.
        Assert.Equal([(2, 30m)], Fehlt(SechzigVierzig, Selbst("4000002", 1, 30), da[1], VonHand("4000001", 40)));
    }

    /// <summary>Der Kunde wollte 100, abgeschlossen sind 100; jetzt will er 130. Und 40 von 100 sind geliefert.</summary>
    [Fact]
    public void Geliefertes_und_Abgeschlossenes_zaehlt_mit()
    {
        Assert.Equal([(1, 30m)], Fehlt([new(1, 130m, 0m)], Selbst("4000001", 1, 100, Fertigungsstatus.Abgeschlossen)));
        Assert.Empty(Fehlt(Hundert, Selbst("4000001", 1, 100, Fertigungsstatus.Abgeschlossen)));
        // 60 von Hand, 40 selbsttätig und abgeschlossen: Für 130 fehlen 30.
        Assert.Equal([(1, 30m)], Fehlt([new(1, 130m, 0m)], VonHand("4000001", 60), Selbst("4000002", 1, 40, Fertigungsstatus.Abgeschlossen)));
        Assert.Equal([(1, 60m)], Fehlt([new(1, 100m, 40m)]));
        Assert.Empty(Fehlt([new(1, 100m, 100m)]));
    }

    /// <summary>Was aus einem von Hand angelegten geliefert ist, zählt nicht doppelt; was davor geliefert war, kommt dazu.</summary>
    [Fact]
    public void Lieferung_aus_dem_von_Hand_angelegten_zaehlt_nicht_doppelt()
    {
        Assert.Equal([(1, 40m)], Fehlt([new(1, 100m, 60m)], VonHand("4000001", 60, Fertigungsstatus.Freigegeben)));
        Assert.Empty(Fehlt([new(1, 100m, 40m)], VonHand("4000001", 60, Fertigungsstatus.Freigegeben, geliefert: 40)));
        // 60 gefertigt, 80 geliefert: 20 kamen aus dem Lager, es fehlen 20.
        Assert.Equal([(1, 20m)], Fehlt([new(1, 100m, 80m)], VonHand("4000001", 60, Fertigungsstatus.Freigegeben)));
        // Die erste Teillieferung ging mit den 60 hinaus; für die zweite ist davon nichts mehr da.
        Assert.Equal([(2, 40m)], Fehlt([new(1, 60m, 60m, true), new(2, 40m, 0m)], VonHand("4000001", 60, Fertigungsstatus.Freigegeben)));
    }

    /// <summary>
    /// 100 von Hand angelegt, aber nicht freigegeben: Es gibt keine Karte und keine Rückmeldung, also kamen gelieferte 60 aus dem Lager. Nötig sind noch 40, eingeplant 100: 60 zu viel, und es fragt nach 40.
    /// </summary>
    [Fact]
    public void Vor_der_Freigabe_stammt_keine_Lieferung_aus_dem_Auftrag()
    {
        var r = new Deckungsrechnung([new(1, 100m, 60m)], [VonHand("4000001", 100)]);
        Assert.Equal((60, 40, 0m), (r.Abweichung, r.Schritte["4000001"].Frage, r.Schritte["4000001"].Ausgeliefert));
        // Freigegeben stammen die 60 aus ihm: 40 stehen noch aus, genau so viel ist noch eingeplant.
        r = new([new(1, 100m, 60m)], [VonHand("4000001", 100, Fertigungsstatus.Freigegeben)]);
        Assert.Equal((0, null, 60m), (r.Abweichung, r.Schritte["4000001"].Frage, r.Schritte["4000001"].Ausgeliefert));
    }

    private static readonly Teilbedarf[] Hundertzehn = [new(1, 110m, 0m)];

    private static Planschritt Schritt(decimal bedarf, decimal geliefert, string nummer, params Deckung[] auftraege) => new Deckungsrechnung([new(1, bedarf, geliefert)], auftraege).Schritte[nummer];

    /// <summary>Neue Menge des selbsttätigen und was die von Hand angelegten beitragen.</summary>
    private static (int?, decimal) Neu(decimal bedarf, Deckung auftrag, params Deckung[] vonHand)
    {
        var s = Schritt(bedarf, 0m, auftrag.Nummer, [auftrag, .. vonHand]);
        Assert.Null(s.Frage);
        return (s.Menge ?? auftrag.Menge, s.Angerechnet.Sum(x => x.Menge));
    }

    /// <summary>100 sind mit 60 von Hand und 40 selbsttätig gedeckt.</summary>
    [Fact]
    public void Der_Rest_folgt_dem_Kunden_ohne_das_von_Hand_Angelegte_zu_verdoppeln()
    {
        var rest = Selbst("4000002", 1, 40);
        Assert.Equal((40, 60m), Neu(100m, rest, VonHand("4000001", 60)));
        Assert.Equal((70, 60m), Neu(130m, rest, VonHand("4000001", 60)));
        Assert.Equal((10, 60m), Neu(70m, rest, VonHand("4000001", 60)));
        Assert.Equal((0, 50m), Neu(50m, rest, VonHand("4000001", 60)));
        // Der von Hand angelegte ist abgebrochen, kleiner oder größer geworden.
        Assert.Equal((100, 0m), Neu(100m, rest, VonHand("4000001", 60, Fertigungsstatus.Abgebrochen)));
        Assert.Equal((55, 45m), Neu(100m, rest, VonHand("4000001", 45)));
        Assert.Equal((40, 60m), Neu(100m, rest with { Menge = 55, Soll = 55 }, VonHand("4000001", 60)));
        // Nach der Freigabe ist es dieselbe Zahl, aber als Frage.
        var s = Schritt(100m, 0m, "4000002", rest with { Menge = 55, Soll = 55, Status = Fertigungsstatus.Freigegeben }, VonHand("4000001", 60));
        Assert.Equal((null, 40, 55), (s.Menge, s.Frage, s.Soll));
    }

    /// <summary>Neben einem Auftrag über alles sind von Hand angelegte 25 ein Zusatz. Will der Kunde mehr, sind sie es, die zuerst zählen.</summary>
    [Fact]
    public void Zusatz_zaehlt_erst_wenn_der_Kunde_mehr_will()
    {
        var zusatz = VonHand("4000002", 25) with { Soll = 0 };
        var ohne = new Deckungsrechnung(Hundert, [Selbst("4000001", 1, 100)]);
        Assert.Equal(25, Deckungsrechnung.Zusatz(25, ohne, new(Hundert, [Selbst("4000001", 1, 100), VonHand("4000002", 25)])));
        Assert.Equal((100, 0m), Neu(100m, Selbst("4000001", 1, 100), zusatz));
        Assert.Equal((100, 20m), Neu(120m, Selbst("4000001", 1, 100), zusatz));
        Assert.Equal((105, 25m), Neu(130m, Selbst("4000001", 1, 100), zusatz));
        Assert.Equal((90, 0m), Neu(90m, Selbst("4000001", 1, 100), zusatz));
        // Wird der Zusatz von 25 auf 40 größer, weichen dafür 15 am selbsttätigen: 85 + 40 = 125 wie vorher.
        Assert.Equal((85, 15m), Neu(100m, Selbst("4000001", 1, 100), VonHand("4000002", 40) with { Soll = Deckungsrechnung.SollVonHand(25, 0, 40) }));
    }

    /// <summary>Die Arbeitsvorbereitung hat selbst von 100 auf 75 gekürzt und legt 25 von Hand an: Damit ist es entschieden, und 120 sind 95 + 25, 90 sind 65 + 25.</summary>
    [Fact]
    public void Gekuerzt_und_von_Hand_ersetzt_gilt_zusammen()
    {
        foreach (var status in new[] { Fertigungsstatus.Angelegt, Fertigungsstatus.Abgeschlossen })
        {
            var gekuerzt = Selbst("4000001", 1, 100, status) with { Menge = 75 };
            Assert.Empty(Fehlt(Hundert, gekuerzt));
            var danach = gekuerzt with { Soll = new Deckungsrechnung(Hundert, [gekuerzt, VonHand("4000002", 25)], neu: "4000002").Schritte["4000001"].Soll };
            Assert.Equal(75, danach.Soll);
            if (status == Fertigungsstatus.Angelegt)
            {
                Assert.Equal((95, 25m), Neu(120m, danach, VonHand("4000002", 25)));
                Assert.Equal((65, 25m), Neu(90m, danach, VonHand("4000002", 25)));
            }
            else
            {
                Assert.Equal([(1, 30m)], Fehlt([new(1, 130m, 0m)], danach, VonHand("4000002", 25)));
            }
        }
        // Ohne Ersatz bleibt die Kürzung, bis der Kunde etwas ändert; dann fragt es nach der ganzen Menge.
        Assert.Equal(120, Schritt(120m, 0m, "4000001", Selbst("4000001", 1, 100) with { Menge = 75 }).Frage);
    }

    /// <summary>
    /// Bestellt sind 100. Was geliefert ist, muss der Rest nicht ersetzen, wenn der von Hand angelegte danach wegfällt: vor der Freigabe, weil es nicht aus ihm stammen kann, danach, weil festgehalten ist, woher es kam.
    /// </summary>
    [Fact]
    public void Geliefertes_muss_der_Rest_nicht_ersetzen()
    {
        static (int?, int?) Neu(decimal geliefert, Fertigungsstatus status, decimal ausHand = 0m)
        {
            Versandstand[] stand = [new(1, ausHand)];
            var s = Schritt(100m, geliefert, "4000002", Selbst("4000002", 1, 40, status) with { Versandt = stand }, VonHand("4000001", 60, Fertigungsstatus.Abgebrochen) with { Ausgeliefert = ausHand, Versandt = stand });
            return (s.Menge, s.Frage);
        }
        Assert.Equal((null, null), Neu(60m, Fertigungsstatus.Angelegt));
        Assert.Equal((70, null), Neu(30m, Fertigungsstatus.Angelegt));
        // 80 sind schon beim Kunden: Es fehlen nur noch 20.
        Assert.Equal((20, null), Neu(80m, Fertigungsstatus.Angelegt));
        // Freigegeben: Die 60 kamen aus dem von Hand angelegten, es bleiben die 40; von 30 bleiben 70.
        Assert.Equal((null, null), Neu(60m, Fertigungsstatus.InArbeit, 60m));
        Assert.Equal((null, 70), Neu(30m, Fertigungsstatus.InArbeit, 30m));
        // Kamen die 40 aus ihm selbst, braucht es über ihn alle 100.
        Assert.Equal((null, 100), Neu(40m, Fertigungsstatus.InArbeit));
    }

    /// <summary>Für 110 sind 40 abgeschlossen, 60 von Hand und 10 offen. Schrumpft der von Hand angelegte auf 45, wächst der offene um 15.</summary>
    [Fact]
    public void Faellt_neben_einem_Abgeschlossenen_etwas_weg_waechst_der_offene()
    {
        static int? Neu(int menge) => new Deckungsrechnung(Hundertzehn, [VonHand("4000001", 45), Selbst("4000002", 1, 40, Fertigungsstatus.Abgeschlossen), Selbst("4000003", 1, menge)]).Schritte["4000003"].Menge;
        Assert.Equal(25, Neu(10));
        Assert.Null(Neu(25));
    }

    /// <summary>100 von Hand, der Kunde will 80: Es fragt am von Hand angelegten und ändert nichts. Bei zweien fragt es am jüngeren; abgelehnt kommt die Frage nicht wieder.</summary>
    [Fact]
    public void Will_der_Kunde_weniger_als_von_Hand_eingeplant_fragt_es()
    {
        var s = Schritt(80m, 0m, "4000001", VonHand("4000001", 100));
        Assert.Equal((null, 80, 100), (s.Menge, s.Frage, s.Soll));
        Assert.Null(Schritt(80m, 0m, "4000001", VonHand("4000001", 100) with { Soll = 80 }).Frage);
        Deckung[] zwei = [VonHand("4000001", 60), VonHand("4000002", 40)];
        Assert.Equal((null, 20), (Schritt(80m, 0m, "4000001", zwei).Frage, Schritt(80m, 0m, "4000002", zwei).Frage));
        Assert.Equal((50, 0), (Schritt(50m, 0m, "4000001", zwei).Frage, Schritt(50m, 0m, "4000002", zwei).Frage));
    }

    /// <summary>Bestellt sind 100: 60 + 55 sind 15 zu viel, 75 allein 25 zu wenig; 60 mit 55 guten und 40 sind 5 zu wenig.</summary>
    [Fact]
    public void Die_Abweichung_nennt_was_zu_viel_oder_zu_wenig_ist()
    {
        static int Abweichung(decimal geliefert, params Deckung[] auftraege) => new Deckungsrechnung([new(1, 100m, geliefert)], auftraege).Abweichung;
        Assert.Equal(15, Abweichung(0m, VonHand("4000001", 60), Selbst("4000002", 1, 55)));
        Assert.Equal(-25, Abweichung(0m, Selbst("4000001", 1, 75)));
        Assert.Equal(-5, Abweichung(0m, VonHand("4000001", 60, Fertigungsstatus.Abgeschlossen) with { Gut = 55 }, Selbst("4000002", 1, 40)));
        Assert.Equal(0, Abweichung(60m, VonHand("4000001", 60, Fertigungsstatus.Freigegeben), Selbst("4000002", 1, 40)));
    }
}

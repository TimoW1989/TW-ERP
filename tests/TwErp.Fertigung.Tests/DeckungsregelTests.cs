using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;

namespace TwErp.Fertigung.Tests;

/// <summary>Welche Teillieferung noch einen Fertigungsauftrag braucht und über wie viel. Alle Erwartungen sind von Hand aufgestellt.</summary>
public sealed class DeckungsregelTests
{
    private static readonly Teilbedarf[] SechzigVierzig = [new(1, 60m, 0m), new(2, 40m, 0m)];

    private static readonly Teilbedarf[] Hundert = [new(1, 100m, 0m)];

    private static Deckung Selbst(string nummer, int teil, int menge, Fertigungsstatus status = Fertigungsstatus.Angelegt, int geliefert = 0, params Anrechnung[] angerechnet) =>
        new(nummer, true, teil, status, menge, menge, geliefert, angerechnet);

    private static Deckung VonHand(string nummer, int menge, Fertigungsstatus status = Fertigungsstatus.Angelegt, int geliefert = 0) => new(nummer, false, null, status, menge, menge, geliefert, []);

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
        Assert.Equal((1, 0m, 40m), (f.Nummer, f.Gedeckt, f.Rest));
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
        Assert.Equal([(2, 30m)], Fehlt(SechzigVierzig, Selbst("4000002", 1, 30, angerechnet: new Anrechnung("4000001", 30m)), da[1], VonHand("4000001", 40)));
    }

    /// <summary>Der Kunde wollte 100, abgeschlossen sind 100; jetzt will er 130. Und 40 von 100 sind geliefert.</summary>
    [Fact]
    public void Geliefertes_und_Abgeschlossenes_zaehlt_mit()
    {
        Assert.Equal([(1, 30m)], Fehlt([new(1, 130m, 0m)], Selbst("4000001", 1, 100, Fertigungsstatus.Abgeschlossen)));
        Assert.Empty(Fehlt(Hundert, Selbst("4000001", 1, 100, Fertigungsstatus.Abgeschlossen)));
        // 60 von Hand, 40 selbsttätig und abgeschlossen: Für 130 fehlen 30.
        Assert.Equal([(1, 30m)], Fehlt([new(1, 130m, 0m)], VonHand("4000001", 60), Selbst("4000002", 1, 40, Fertigungsstatus.Abgeschlossen, 0, new Anrechnung("4000001", 60m))));
        Assert.Equal([(1, 60m)], Fehlt([new(1, 100m, 40m)]));
        Assert.Empty(Fehlt([new(1, 100m, 100m)]));
    }

    /// <summary>Was aus einem von Hand angelegten geliefert ist, zählt nicht doppelt; was davor geliefert war, kommt dazu.</summary>
    [Fact]
    public void Lieferung_aus_dem_von_Hand_angelegten_zaehlt_nicht_doppelt()
    {
        Assert.Equal([(1, 40m)], Fehlt([new(1, 100m, 60m)], VonHand("4000001", 60)));
        Assert.Empty(Fehlt([new(1, 100m, 40m)], VonHand("4000001", 60, geliefert: 40)));
        // 60 gefertigt, 80 geliefert: 20 kamen aus dem Lager, es fehlen 20.
        Assert.Equal([(1, 20m)], Fehlt([new(1, 100m, 80m)], VonHand("4000001", 60)));
        // Die erste Teillieferung ging mit den 60 hinaus; für die zweite ist davon nichts mehr da.
        Assert.Equal([(2, 40m)], Fehlt([new(1, 60m, 60m, true), new(2, 40m, 0m)], VonHand("4000001", 60)));
    }

    private static (decimal Menge, decimal Angerechnet) Neu(decimal bedarf, Deckung auftrag, params Deckung[] vonHand)
    {
        var neu = new Deckungsrechnung([new(1, bedarf, 0m)], [auftrag, .. vonHand]).Ausgleichen(1, auftrag.Nummer);
        return (neu.Menge, neu.Angerechnet.Sum(x => x.Menge));
    }

    /// <summary>100 sind mit 60 von Hand und 40 selbsttätig gedeckt.</summary>
    [Fact]
    public void Der_Rest_folgt_dem_Kunden_ohne_das_von_Hand_Angelegte_zu_verdoppeln()
    {
        var rest = Selbst("4000002", 1, 40, angerechnet: new Anrechnung("4000001", 60m));
        Assert.Equal((40m, 60m), Neu(100m, rest, VonHand("4000001", 60)));
        Assert.Equal((70m, 60m), Neu(130m, rest, VonHand("4000001", 60)));
        Assert.Equal((10m, 60m), Neu(70m, rest, VonHand("4000001", 60)));
        Assert.Equal((-10m, 60m), Neu(50m, rest, VonHand("4000001", 60)));
        // Der von Hand angelegte ist abgebrochen oder kleiner geworden: Der Rest wächst.
        Assert.Equal((100m, 0m), Neu(100m, rest, VonHand("4000001", 60, Fertigungsstatus.Abgebrochen)));
        Assert.Equal((55m, 45m), Neu(100m, rest, VonHand("4000001", 45)));
    }

    /// <summary>Neben einem Auftrag über alles sind von Hand angelegte 25 ein Zusatz. Will der Kunde mehr, sind sie es, die zuerst zählen.</summary>
    [Fact]
    public void Zusatz_zaehlt_erst_wenn_der_Kunde_mehr_will()
    {
        Assert.Equal((100m, 0m), Neu(100m, Selbst("4000001", 1, 100), VonHand("4000002", 25)));
        Assert.Equal((100m, 20m), Neu(120m, Selbst("4000001", 1, 100), VonHand("4000002", 25)));
        Assert.Equal((105m, 25m), Neu(130m, Selbst("4000001", 1, 100), VonHand("4000002", 25)));
        Assert.Equal((90m, 0m), Neu(90m, Selbst("4000001", 1, 100), VonHand("4000002", 25)));
        // Die Arbeitsvorbereitung hat selbst auf 75 gekürzt und 25 von Hand angelegt: 120 sind 95 + 25, 90 sind 65 + 25.
        Assert.Equal((95m, 25m), Neu(120m, Selbst("4000001", 1, 100) with { Menge = 75 }, VonHand("4000002", 25)));
        Assert.Equal((65m, 25m), Neu(90m, Selbst("4000001", 1, 100) with { Menge = 75 }, VonHand("4000002", 25)));
        // Abgeschlossen mit 75 und 25 daneben: Für 130 fehlen 30.
        Assert.Equal([(1, 30m)], Fehlt([new(1, 130m, 0m)], Selbst("4000001", 1, 100, Fertigungsstatus.Abgeschlossen) with { Menge = 75 }, VonHand("4000002", 25)));
    }

    /// <summary>Bestellt sind 100. Was geliefert ist, muss der Rest nicht ersetzen, wenn der von Hand angelegte danach wegfällt; vor der Freigabe kann es nicht aus ihm selbst stammen.</summary>
    [Fact]
    public void Geliefertes_muss_der_Rest_nicht_ersetzen()
    {
        static (decimal, int) Neu(decimal geliefert, Fertigungsstatus status)
        {
            var neu = new Deckungsrechnung([new(1, 100m, geliefert)], [Selbst("4000002", 1, 40, status, 0, new Anrechnung("4000001", 60m)), VonHand("4000001", 60, Fertigungsstatus.Abgebrochen)]).Ausgleichen(1, "4000002");
            return (neu.Menge, neu.Geliefert);
        }
        Assert.Equal((40m, 60), Neu(60m, Fertigungsstatus.Angelegt));
        Assert.Equal((70m, 30), Neu(30m, Fertigungsstatus.Angelegt));
        // Höchstens, was weggefallen ist.
        Assert.Equal((40m, 60), Neu(80m, Fertigungsstatus.Angelegt));
        // Nach der Freigabe können die 40 seine eigenen sein.
        Assert.Equal((100m, 0), Neu(40m, Fertigungsstatus.InArbeit));
    }

    /// <summary>
    /// Für 110 sind 40 abgeschlossen, 60 von Hand und 10 offen. Schrumpft der von Hand angelegte auf 45, wächst der offene um 15; entstand er erst danach, gilt es nicht zweimal.
    /// </summary>
    [Fact]
    public void Faellt_neben_einem_Abgeschlossenen_etwas_weg_waechst_der_offene()
    {
        static decimal Neu(int geliefert, int menge) => new Deckungsrechnung([new(1, 110m, 0m)], [VonHand("4000001", 45),
            Selbst("4000002", 1, 40, Fertigungsstatus.Abgeschlossen, 0, new Anrechnung("4000001", 60m)), Selbst("4000003", 1, menge, geliefert: geliefert)]).Ausgleichen(1, "4000003").Menge;
        Assert.Equal(25m, Neu(100, 10));
        Assert.Equal(25m, Neu(85, 25));
    }
}

using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;

namespace TwErp.Fertigung.Tests;

/// <summary>Welche Teillieferung noch einen Fertigungsauftrag braucht. Alle Erwartungen sind von Hand aufgestellt.</summary>
public sealed class DeckungsregelTests
{
    private static readonly Teilbedarf[] SechzigVierzig = [new(1, 60m, 0m), new(2, 40m, 0m)];

    private static Deckung Selbst(string nummer, int teil, int menge, Fertigungsstatus status = Fertigungsstatus.Angelegt) => new(nummer, true, teil, status, menge, menge);

    private static Deckung VonHand(string nummer, int menge, Fertigungsstatus status = Fertigungsstatus.Angelegt) => new(nummer, false, null, status, menge, menge);

    private static (int, decimal)[] Fehlt(Teilbedarf[] teile, params Deckung[] auftraege) => [.. Deckungsregel.Fehlend(teile, auftraege).Select(f => (f.Nummer, f.Rest))];

    [Fact]
    public void Ohne_Auftrag_fehlt_jede_Teillieferung() => Assert.Equal([(1, 60m), (2, 40m)], Fehlt(SechzigVierzig));

    [Fact]
    public void Abgebrochene_Teillieferung_fehlt_neben_der_laufenden() =>
        Assert.Equal([(2, 40m)], Fehlt(SechzigVierzig, Selbst("4000001", 1, 60, Fertigungsstatus.InArbeit), Selbst("4000002", 2, 40, Fertigungsstatus.Abgebrochen)));

    /// <summary>Der ältere von Hand war Zusatz, der jüngere ist der Ersatz.</summary>
    [Fact]
    public void Nur_ein_Auftrag_nach_dem_Abbruch_ist_Ersatz()
    {
        Deckung[] da = [Selbst("4000002", 1, 60), Selbst("4000003", 2, 40, Fertigungsstatus.Abgebrochen)];
        Assert.Equal([(2, 40m)], Fehlt(SechzigVierzig, [.. da, VonHand("4000001", 40)]));
        Assert.Empty(Fehlt(SechzigVierzig, [.. da, VonHand("4000004", 40)]));
        Assert.Equal([(2, 40m)], Fehlt(SechzigVierzig, [.. da, VonHand("4000004", 40, Fertigungsstatus.Abgebrochen)]));
    }

    [Fact]
    public void Nur_von_Hand_deckt_der_Reihe_nach()
    {
        Assert.Empty(Fehlt(SechzigVierzig, VonHand("4000001", 100)));
        Assert.Equal([(2, 40m)], Fehlt(SechzigVierzig, VonHand("4000001", 60)));
        // Weniger als bestellt ist eine Entscheidung, keine Lücke.
        Assert.Empty(Fehlt([new(1, 100m, 0m)], VonHand("4000001", 60)));
    }

    /// <summary>Der Kunde wollte 100, abgeschlossen sind 100; jetzt will er 130. Und 40 von 100 sind geliefert.</summary>
    [Fact]
    public void Geliefertes_und_Abgeschlossenes_zaehlt_mit()
    {
        Assert.Equal([(1, 30m)], Fehlt([new(1, 130m, 0m)], Selbst("4000001", 1, 100, Fertigungsstatus.Abgeschlossen)));
        Assert.Empty(Fehlt([new(1, 100m, 0m)], Selbst("4000001", 1, 100, Fertigungsstatus.Abgeschlossen)));
        Assert.Equal([(1, 60m)], Fehlt([new(1, 100m, 40m)]));
        Assert.Empty(Fehlt([new(1, 100m, 100m)]));
    }
}

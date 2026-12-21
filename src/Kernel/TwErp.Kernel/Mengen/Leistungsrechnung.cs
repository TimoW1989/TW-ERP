namespace TwErp.Kernel.Mengen;

/// <summary>
/// Energie aus Leistung und Dauer (Kern-Datenmodell, Energie): <c>E [Wh] = P [W] × t [s] ÷ 3 600</c>, als ein Bruch
/// gerechnet (erst multiplizieren, dann teilen), daher exakt für kW × h und ohne Rundungsdrift. Die einzige Rechnung über
/// zwei Dimensionen im Kern; Module rechnen Energie nie selbst um (Leitplanke F7).
/// </summary>
public static class Leistungsrechnung
{
    private const long SekundenJeStunde = 3_600;

    /// <summary>Energie in Wh (<c>WH</c>); Leistung in einer Einheit der Dimension Leistung, Dauer in einer Einheit der Dimension Zeit.</summary>
    public static Ergebnis<Menge> Energie(Menge leistung, Menge dauer)
    {
        var p = Einheiten.Finde(leistung.Einheit);
        var t = Einheiten.Finde(dauer.Einheit);
        if (p?.Dimension != Dimension.Leistung)
        {
            return Ergebnis.Schlecht<Menge>($"„{leistung.Einheit}“ ist keine Einheit der Leistung (W, kW).");
        }
        if (t?.Dimension != Dimension.Zeit)
        {
            return Ergebnis.Schlecht<Menge>($"„{dauer.Einheit}“ ist keine Einheit der Zeit (s, min, h).");
        }
        return Rechnen.Sicher(() => new Menge(Rechnen.Bruch(leistung.Wert, [dauer.Wert, p.Faktor, t.Faktor], [SekundenJeStunde]), "WH"));
    }
}

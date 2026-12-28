using TwErp.Preise.Contracts;

namespace TwErp.Angebot.Domain;

/// <summary>Größere Mengen, die insgesamt weniger kosten, mit dem Nachlass der Zeile. Nur für den Vertrieb, nie im Beleg.</summary>
public static class Mengenhinweis
{
    /// <param name="wert">Positionswert der Zeile im Angebot.</param>
    /// <param name="nachlass">In %; null = keiner. Zu einem Preis von Hand gibt es keinen Hinweis: Was die größere Menge dann kostet, weiß niemand.</param>
    public static IReadOnlyList<Mengenvorteil> Umrechnen(IReadOnlyList<Mengenvorteil> groessere, decimal wert, int preiseinheit, decimal? nachlass)
    {
        ArgumentNullException.ThrowIfNull(groessere);
        List<Mengenvorteil> neu = [];
        foreach (var g in groessere)
        {
            var ausgang = Preisrechnung.Ausgang(g.Gesamtpreis / g.Menge, preiseinheit);
            var gesamt = Preisrechnung.Positionswert(nachlass is { } n ? Preisrechnung.MitNachlass(ausgang, n) : ausgang, g.Menge, preiseinheit);
            if (gesamt < wert)
            {
                neu.Add(g with { Gesamtpreis = gesamt, Ersparnis = wert - gesamt });
            }
        }
        return neu;
    }

    /// <summary>
    /// Bestellmenge zwischen zwei Staffeln: 180 Stück zum Preis ab 50 kosten mehr als 200 zum Preis ab 200. Die kleinste angebotene Menge, die insgesamt weniger kostet; null = keine. Die Menge ändert nur ein Mensch.
    /// </summary>
    /// <param name="wert">Positionswert der bestellten Menge.</param>
    public static Mengenvorteil? Naechste(IReadOnlyList<Annahmestufe> stufen, decimal menge, decimal wert, int preiseinheit, string waehrung)
    {
        ArgumentNullException.ThrowIfNull(stufen);
        List<Mengenvorteil> groessere = [];
        foreach (var s in stufen.Where(s => s.Menge > menge).OrderBy(s => s.Menge))
        {
            var gesamt = Preisrechnung.Positionswert(s.Preis, s.Menge, s.Preiseinheit);
            groessere.Add(new(0, s.Menge, s.Einheit, gesamt, wert - gesamt, waehrung, null, 0m));
        }
        return groessere.Find(g => g.Ersparnis > 0m);
    }

    /// <summary>„200 Stk wären 197,60 € günstiger“.</summary>
    public static string Text(Mengenvorteil vorteil)
    {
        ArgumentNullException.ThrowIfNull(vorteil);
        return $"{Angebotstext.Zahl(vorteil.Menge)} {Kernel.Mengen.Einheiten.Anzeige(vorteil.Einheit)} wären {Angebotstext.Betrag(vorteil.Ersparnis)}\u00a0{(vorteil.Waehrung == "EUR" ? "€" : vorteil.Waehrung)} günstiger";
    }
}

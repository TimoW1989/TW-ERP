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
}

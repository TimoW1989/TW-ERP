using TwErp.Kernel.Mengen;

namespace TwErp.Angebot.Domain;

/// <summary>
/// Preise einer Mengenzeile. Gerechnet wird aus dem ungerundeten Preis je Einheit; gerundet wird genau einmal, beim Preis je Preiseinheit. Der
/// Positionswert entsteht aus dem gerundeten Preis, damit der Empfänger ihn nachrechnen kann.
/// </summary>
public static class Preisrechnung
{
    public static IReadOnlyList<int> Preiseinheiten { get; } = [1, 10, 100, 1000];

    /// <summary>So viel darf die Rundung des Preises vom Positionswert ausmachen, sonst ist die nächste Preiseinheit dran: 0,05 %.</summary>
    public const decimal MaxRundungsanteil = 0.0005m;

    /// <summary>Ausgangspreis je Preiseinheit auf Cent.</summary>
    public static decimal Ausgang(decimal jeEinheit, int preiseinheit) => Geldrundung.Cent(jeEinheit * preiseinheit);

    /// <summary>Nachlass auf den Preis je Preiseinheit, danach gerundet: 18,32 × 0,97 = 17,7704 → 17,77. Ein negativer Nachlass ist ein Aufschlag.</summary>
    public static decimal MitNachlass(decimal ausgang, decimal prozent) => Geldrundung.Cent(ausgang * (100m - prozent) / 100m);

    /// <summary>Abweichung vom Ausgangspreis in %, ungerundet: (18,32 − 17,00) ÷ 18,32 = 7,2 %. Negativ, wenn der Preis darüber liegt; null ohne Ausgangspreis.</summary>
    public static decimal? Abweichung(decimal? ausgang, decimal preis) => ausgang is { } a and > 0 ? (a - preis) / a * 100m : null;

    /// <summary>Gerundeter Preis × Menge ÷ Preiseinheit, auf Cent.</summary>
    public static decimal Positionswert(decimal preis, decimal menge, int preiseinheit) => Geldrundung.Positionswert(preis, menge, preiseinheit);

    /// <summary>
    /// Preis je Preiseinheit, mit dem die Position den Mindestpreis der Preisliste erreicht, auf Cent aufgerundet: 50 € bei 7 Stk → 7,15 €. So bleibt die Zeile nachrechenbar.
    /// </summary>
    public static decimal FuerMindestpreis(decimal mindestpreis, decimal menge, int preiseinheit) => Math.Ceiling(mindestpreis * preiseinheit / menge * 100m) / 100m;

    /// <summary>
    /// Eine Preiseinheit für alle Mengen einer Position, damit sich ihre Preise vergleichen lassen: die kleinste, bei der die Rundung in jeder Zeile unter
    /// <see cref="MaxRundungsanteil"/> bleibt; nie größer als die größte Menge. Reicht keine, die größte mögliche. Zeilen ohne Preis zählen nicht mit.
    /// </summary>
    public static int Preiseinheit(IEnumerable<(decimal? JeEinheit, decimal Menge)> zeilen)
    {
        var mitPreis = zeilen.Where(z => z.JeEinheit > 0).Select(z => (Je: z.JeEinheit!.Value, z.Menge)).ToList();
        if (mitPreis.Count == 0)
        {
            return 1;
        }
        var groesste = mitPreis.Max(z => z.Menge);
        var moeglich = Preiseinheiten.Where(p => p == 1 || p <= groesste).ToList();
        return moeglich.Find(p => mitPreis.TrueForAll(z => Rundungsanteil(z.Je, p) < MaxRundungsanteil)) is var p and > 0 ? p : moeglich[^1];
    }

    /// <summary>Anteil der Rundung am Preis (0,0009 = 0,09 %); derselbe wie am Positionswert.</summary>
    public static decimal Rundungsanteil(decimal jeEinheit, int preiseinheit) => Math.Abs(Ausgang(jeEinheit, preiseinheit) - (jeEinheit * preiseinheit)) / (jeEinheit * preiseinheit);
}

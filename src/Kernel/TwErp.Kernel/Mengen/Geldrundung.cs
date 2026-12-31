namespace TwErp.Kernel.Mengen;

/// <summary>Kleinster Schritt, auf den ein Preis gerundet wird; der Wert ist die Zahl der Schritte je Währungseinheit.</summary>
public enum Rundungsstufe
{
    /// <summary>1,00</summary>
    Eins = 1,

    /// <summary>0,10</summary>
    ZehnCent = 10,

    /// <summary>0,05</summary>
    FuenfCent = 20,

    /// <summary>0,01</summary>
    Cent = 100,
}

/// <summary>
/// Kaufmännisches Runden von Geld (von null weg), eine Regel für alle Module (Leitplanke F8): Gerundet wird der Preis je Preiseinheit und der
/// Positionswert, nie ein Zwischenwert.
/// </summary>
public static class Geldrundung
{
    /// <summary>
    /// Ab der 16. Nachkommastelle steht nur noch der Rest geteilter Zahlen: Drei Drittel ergeben 0,999…, und aus genau 3,025 € wird 3,0249999999999999999999999999. Ohne ihn zu entfernen, fehlte ein Cent.
    /// </summary>
    private const int StellenOhneRechenrest = 15;

    private static decimal OhneRechenrest(decimal betrag) => Math.Round(betrag, StellenOhneRechenrest);

    /// <summary>Auf Cent: 72,075 → 72,08.</summary>
    public static decimal Cent(decimal betrag) => Math.Round(OhneRechenrest(betrag), 2, MidpointRounding.AwayFromZero);

    /// <summary>Auf die Stufe: 75,5625 → 75,55 bei <see cref="Rundungsstufe.FuenfCent"/>.</summary>
    public static decimal Runden(decimal betrag, Rundungsstufe stufe) => stufe switch
    {
        Rundungsstufe.Cent => Cent(betrag),
        Rundungsstufe.Eins or Rundungsstufe.ZehnCent or Rundungsstufe.FuenfCent => Math.Round(OhneRechenrest(betrag) * (int)stufe, 0, MidpointRounding.AwayFromZero) / (int)stufe,
        _ => throw new ArgumentOutOfRangeException(nameof(stufe), stufe, "Unbekannte Rundungsstufe."),
    };

    /// <summary>Wert einer Position aus dem schon gerundeten Preis: <c>Preis × Menge ÷ Preismenge</c>, auf Cent.</summary>
    /// <param name="menge">In der Einheit der Preismenge.</param>
    public static decimal Positionswert(decimal gerundeterPreis, decimal menge, decimal preismenge)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(preismenge);
        return Cent(Rechnen.Bruch(gerundeterPreis, [menge], [preismenge]));
    }

    /// <summary>
    /// Preis je Preismenge, mit dem die Position einen Mindestpreis erreicht, auf Cent aufgerundet: 50 € bei 7 Stk → 7,15 €. So bleibt die Zeile nachrechenbar.
    /// </summary>
    public static decimal FuerMindestpreis(decimal mindestpreis, decimal menge, decimal preismenge)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(menge);
        return Math.Ceiling(mindestpreis * preismenge / menge * 100m) / 100m;
    }
}

namespace TwErp.Pruefmittel.Domain;

/// <summary>Nach welcher Regel aus Abweichung und Fehlergrenze ein Urteil wird (Konzept Prüfmittel, 6.3).</summary>
public enum Entscheidungsregel
{
    /// <summary>Bestanden bis zur Fehlergrenze, diese eingeschlossen.</summary>
    Einfach,

    /// <summary>Bestanden nur bis zur Fehlergrenze abzüglich der Messunsicherheit.</summary>
    Schutzband,
}

/// <summary>Urteil über einen Messpunkt; die Reihenfolge geht von gut nach schlecht.</summary>
public enum Punkturteil
{
    Bestanden,

    /// <summary>Nur beim Schutzband: Die Messunsicherheit lässt beides zu. Gilt als nicht bestanden, bis der Beauftragte mit Begründung anders entscheidet.</summary>
    NichtEindeutig,
    NichtBestanden,
}

/// <param name="Abweichung">Ist − Soll, mit Vorzeichen und ungerundet.</param>
/// <param name="Auslastung">Anteil an der Fehlergrenze in ganzen Prozent; 100 steht nur da, wenn die Grenze genau erreicht ist.</param>
public sealed record Punktbewertung(decimal Abweichung, int Auslastung, Punkturteil Urteil)
{
    public bool GrenzeErreicht => Auslastung == 100;
}

/// <summary>Rechenregeln der internen Kalibrierung. Alle Werte eines Aufrufs stehen in derselben Einheit; umgerechnet und gerundet wird nie.</summary>
public static class Bewertung
{
    /// <summary>Ab dem Zehnfachen der Grenze ist ein Tippfehler wahrscheinlicher als ein so falsches Messmittel.</summary>
    private const int TippfehlerAb = 1000;

    /// <param name="grenze">Größer als 0.</param>
    /// <param name="unsicherheit">Messunsicherheit der Kalibrierung. Fehlt sie beim Schutzband, ist innerhalb der Grenze nichts eindeutig.</param>
    public static Punktbewertung Punkt(decimal soll, decimal ist, decimal grenze, decimal? unsicherheit, Entscheidungsregel regel)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(grenze, 0m);
        var abweichung = ist - soll;
        var betrag = Math.Abs(abweichung);
        var urteil = betrag > grenze ? Punkturteil.NichtBestanden
            : regel == Entscheidungsregel.Einfach || (unsicherheit is { } u && betrag <= grenze - u) ? Punkturteil.Bestanden
            : Punkturteil.NichtEindeutig;
        return new(abweichung, Prozent(betrag, grenze), urteil);
    }

    /// <summary>Das schlechteste Urteil zählt. Ohne Messpunkt gibt es keines.</summary>
    public static Punkturteil? Gesamt(IEnumerable<Punkturteil> urteile) => urteile.Select(u => (Punkturteil?)u).Max();

    /// <summary>Einfache Akzeptanz setzt voraus, dass die Messunsicherheit höchstens ein Drittel der Fehlergrenze ist.</summary>
    public static bool NormalZuUngenau(decimal unsicherheit, decimal grenze) => unsicherheit * 3m > grenze;

    public static bool WohlVertippt(Punktbewertung p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return p.Auslastung > TippfehlerAb;
    }

    /// <summary>Knapp neben der Grenze darf die gerundete Zahl nicht das Gegenteil des Urteils sagen.</summary>
    private static int Prozent(decimal betrag, decimal grenze)
    {
        if (betrag == grenze)
        {
            return 100;
        }
        // Ein Verhältnis über 99.999 % sagt nicht mehr als „viel zu viel“ und passt sonst nicht in eine ganze Zahl.
        var gerundet = betrag / 999m >= grenze ? 99_999 : (int)Math.Round(betrag * 100m / grenze, MidpointRounding.AwayFromZero);
        return betrag < grenze ? Math.Min(gerundet, 99) : Math.Max(gerundet, 101);
    }
}

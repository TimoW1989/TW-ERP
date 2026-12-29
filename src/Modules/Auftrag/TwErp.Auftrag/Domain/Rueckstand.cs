using TwErp.Kernel.Mengen;

namespace TwErp.Auftrag.Domain;

/// <summary>Wer sich um einen verpassten oder gefährdeten Versandtag kümmert.</summary>
public enum Terminstelle
{
    /// <summary>Niemand: Es ist nichts zu tun, oder eine andere Aufgabe liegt schon dort.</summary>
    Keine,

    /// <summary>Die Arbeitsvorbereitung sagt, ob die Ware hinaus ist.</summary>
    Lieferung,

    /// <summary>Der Betreuer spricht mit dem Kunden und vereinbart einen neuen Termin.</summary>
    Kunde,
}

/// <summary>
/// Rückstand (Konzept Auftrag, 11): Ein Versandtag ist überschritten, sobald danach ein Arbeitstag begonnen hat. Freitag zugesagt und heute Samstag ist noch kein Rückstand, am Montag ist es einer.
/// </summary>
public static class Rueckstandsregel
{
    /// <summary>So viele Arbeitstage vorher warnt ein bekanntes Hindernis.</summary>
    public const int WarntVorher = 3;

    /// <summary>Ab so vielen Arbeitstagen Verzug spricht der Betreuer mit dem Kunden; vorher fragt die Aufgabe nach einer vergessenen Liefermeldung.</summary>
    public const int KundeAb = 2;

    /// <summary>Wert der offenen Menge zum Preis der Position, ohne Zuschläge.</summary>
    public static decimal? Wert(decimal offen, decimal? preis, int preiseinheit) => preis is { } p ? Geldrundung.Positionswert(p, offen, preiseinheit) : null;

    /// <summary>Pünktlich: erledigt (nach Unterlieferung), und die letzte Lieferung ging spätestens am zugesagten Tag hinaus.</summary>
    public static bool Puenktlich(DateOnly termin, bool erledigt, DateOnly? letzteLieferung) => erledigt && letzteLieferung is { } tag && tag <= termin;

    /// <summary>Anteil in Prozent, auf ganze gerundet; null ohne einen Termin im Zeitraum.</summary>
    public static int? Termintreue(int puenktlich, int alle) => alle == 0 ? null : (int)Math.Round(100m * puenktlich / alle, MidpointRounding.AwayFromZero);

    /// <summary>Je Auftrag höchstens eine Aufgabe zur Zeit.</summary>
    /// <param name="verzug">Größter Verzug in Arbeitstagen; 0 = der Tag kommt erst noch.</param>
    /// <param name="hindernis">Halt, Kundensperre oder eine offene Änderung, die beim Vertrieb liegt.</param>
    /// <param name="andereAufgabe">Zur offenen Änderung liegt schon eine Aufgabe bei jemandem.</param>
    public static Terminstelle Stelle(int verzug, bool hindernis, bool andereAufgabe) =>
        andereAufgabe ? Terminstelle.Keine
        : hindernis ? Terminstelle.Kunde
        : verzug <= 0 ? Terminstelle.Keine
        : verzug < KundeAb ? Terminstelle.Lieferung : Terminstelle.Kunde;
}

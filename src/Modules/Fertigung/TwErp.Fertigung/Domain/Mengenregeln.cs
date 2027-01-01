using TwErp.Fertigung.Contracts;
using TwErp.Kernel.Mengen;

namespace TwErp.Fertigung.Domain;

/// <summary>Bedarf an einem Material.</summary>
/// <param name="Menge">Zuschnitte oder die Menge in der Einheit der Position, einschließlich Verschnitt bei fester Menge.</param>
/// <param name="Kg">Gewicht der Zuschnitte einschließlich Verschnitt; null, wenn unbekannt.</param>
public sealed record Materialbedarf(decimal Menge, decimal? Kg);

/// <summary>Mengen am Fertigungsauftrag.</summary>
public static class Mengenregeln
{
    /// <summary>Anteil des Ausschusses an allem, was der Arbeitsgang bearbeitet hat, in Prozent auf zwei Stellen; null, solange nichts gemeldet ist.</summary>
    public static decimal? Ausschussquote(Mengenstand m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return m.Summe <= 0 ? null : Math.Round(m.Ausschuss * 100m / m.Summe, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Gute Stück, die zur Auftragsmenge fehlen; 0, solange der Kunde so wenig noch annimmt.</summary>
    public static int Fehlmenge(int auftragsmenge, int gut, decimal unterlieferungProzent) =>
        gut >= auftragsmenge * (1m - (unterlieferungProzent / 100m)) ? 0 : auftragsmenge - gut;

    /// <summary>Fertigungsmenge, die eine Fehlmenge deckt; 0, wenn nichts fehlt.</summary>
    public static int Nachfertigung(int auftragsmenge, int gut, decimal unterlieferungProzent, int einstellteile, decimal ausschussProzent) =>
        Fehlmenge(auftragsmenge, gut, unterlieferungProzent) is > 0 and var fehlt ? Losrechnung.Fertigungsmenge(fehlt, einstellteile, ausschussProzent) : 0;

    public static Materialbedarf Zuschnitte(int fertigungsmenge, int teileJeZuschnitt, decimal? kgJeZuschnitt, decimal verschnittProzent)
    {
        var zuschnitte = Losrechnung.Aufgerundet(fertigungsmenge, Math.Max(1, teileJeZuschnitt));
        return new(zuschnitte, kgJeZuschnitt is { } kg ? zuschnitte * kg * (1m + (verschnittProzent / 100m)) : null);
    }

    public static Materialbedarf JeTeil(int fertigungsmenge, decimal mengeJeTeil, decimal verschnittProzent) =>
        new(fertigungsmenge * mengeJeTeil * (1m + (verschnittProzent / 100m)), null);

    /// <summary>Stück, die ein Arbeitsgang noch zu bearbeiten hat: was davor gut war, abzüglich dessen, was er schon gemeldet hat.</summary>
    /// <param name="vorher">Gute Stück des Arbeitsgangs davor; null beim ersten oder wenn davor nichts gemeldet wird.</param>
    public static int Offen(int sollmenge, int? vorher, Mengenstand gemeldet)
    {
        ArgumentNullException.ThrowIfNull(gemeldet);
        return Math.Max(0, (vorher ?? sollmenge) - gemeldet.Summe);
    }
}

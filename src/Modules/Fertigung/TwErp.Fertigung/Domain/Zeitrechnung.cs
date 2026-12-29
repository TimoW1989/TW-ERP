using TwErp.Fertigung.Contracts;
using TwErp.Kernel.Mengen;

namespace TwErp.Fertigung.Domain;

/// <summary>Zeitspanne, in der gearbeitet wird, mit ihrer Pause.</summary>
public sealed record Arbeitsfenster(DateTimeOffset Beginn, DateTimeOffset Ende, DateTimeOffset? PauseBeginn = null, DateTimeOffset? PauseEnde = null);

/// <summary>Abweichung der Ist-Zeit vom Soll.</summary>
/// <param name="Prozent">Auf zwei Stellen; null ohne Sollzeit.</param>
public sealed record Zeitabweichung(decimal Minuten, decimal? Prozent);

/// <summary>Soll- und Ist-Zeiten in Minuten, ungerundet; gerundet wird erst die Anzeige.</summary>
public static class Zeitrechnung
{
    /// <summary>Rüstzeit + Stückzeit je Teil, Zuschnitt oder Aufspannung; angefangene zählen ganz. Dieselbe Formel wie im Rechenkern der Kalkulation.</summary>
    public static decimal Soll(decimal ruestenMin, decimal stueckMin, int menge, int teileJeEinheit = 1) =>
        ruestenMin + (Losrechnung.Aufgerundet(menge, Math.Max(1, teileJeEinheit)) * stueckMin);

    public static Zeitabweichung Abweichung(decimal sollMin, decimal istMin) =>
        new(istMin - sollMin, sollMin == 0m ? null : Math.Round((istMin - sollMin) / sollMin * 100m, 2, MidpointRounding.AwayFromZero));

    /// <summary>
    /// Zeit zwischen zwei Meldungen ohne Pausen. Liegt eine Lücke zwischen zwei Schichten ganz darin, zählt sie nicht: Der Vorgang ruhte über das Schichtende. Wer vor der Schicht anfängt oder
    /// länger bleibt, bekommt die Zeit angerechnet. Mannlose Vorgänge laufen durch.
    /// </summary>
    /// <param name="fenster">Der Reihe nach, ohne Überschneidung; leer = kein Schichtmodell.</param>
    public static decimal Ist(DateTimeOffset start, DateTimeOffset ende, IReadOnlyList<Arbeitsfenster> fenster, bool mannlos = false)
    {
        ArgumentNullException.ThrowIfNull(fenster);
        if (ende <= start)
        {
            return 0m;
        }
        var minuten = Minuten(start, ende);
        if (mannlos)
        {
            return minuten;
        }
        for (var i = 0; i < fenster.Count; i++)
        {
            if (fenster[i] is { PauseBeginn: { } von, PauseEnde: { } bis })
            {
                minuten -= Ueberschneidung(start, ende, von, bis);
            }
            if (i > 0 && fenster[i - 1].Ende < fenster[i].Beginn && start < fenster[i - 1].Ende && ende > fenster[i].Beginn)
            {
                minuten -= Minuten(fenster[i - 1].Ende, fenster[i].Beginn);
            }
        }
        return Math.Max(0m, minuten);
    }

    /// <summary>Arbeitszeit von Menschen aus der Belegung des Platzes, nicht je Person gemessen.</summary>
    public static decimal Personenzeit(decimal belegungMin, decimal bedienanteil) => belegungMin * bedienanteil;

    /// <summary>Verteilt die Zeit eines Sammelgangs nach einem Umlagemaß (Fläche, Sollzeit, Stück); die Summe bleibt genau die gemessene.</summary>
    public static IReadOnlyList<decimal> Umlage(decimal istMin, IReadOnlyList<decimal> masse)
    {
        ArgumentNullException.ThrowIfNull(masse);
        var summe = masse.Sum();
        if (summe <= 0m || masse.Any(m => m < 0m))
        {
            throw new ArgumentException("Das Umlagemaß muss je Auftrag mindestens 0 und zusammen größer als 0 sein.", nameof(masse));
        }
        var anteile = masse.Select(m => Math.Round(istMin * m / summe, 10)).ToArray();
        // Was die Division jenseits der zehnten Stelle verliert, trägt der größte Anteil.
        anteile[Array.IndexOf(anteile, anteile.Max())] += istMin - anteile.Sum();
        return anteile;
    }

    private static decimal Ueberschneidung(DateTimeOffset a, DateTimeOffset b, DateTimeOffset von, DateTimeOffset bis)
    {
        var (beginn, ende) = (a > von ? a : von, b < bis ? b : bis);
        return ende <= beginn ? 0m : Minuten(beginn, ende);
    }

    private static decimal Minuten(DateTimeOffset von, DateTimeOffset bis) => (decimal)(bis - von).Ticks / TimeSpan.TicksPerMinute;
}

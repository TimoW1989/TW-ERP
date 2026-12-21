using System.Globalization;

namespace TwErp.Fertigungsplanung.Domain;

/// <summary>Kapazitätsbestimmende Daten eines Arbeitsplatzes.</summary>
/// <param name="Plaetze">Anzahl gleichartiger, parallel nutzbarer Plätze (≥ 1).</param>
/// <param name="NutzungsgradProzent">Anteil der Schichtzeit, der tatsächlich genutzt wird (1 bis 100 %).</param>
public sealed record Kapazitaetsparameter(int Plaetze, decimal NutzungsgradProzent, Schichtmodell Schichtmodell);

/// <summary>Tag ohne Kapazität im Betriebskalender (Feiertag, Betriebsurlaub).</summary>
public sealed record Kalendertag(DateOnly Datum, string Bezeichnung);

/// <summary>Kapazität eines Tages.</summary>
/// <param name="Schichtstunden">Schichtzeit ohne Pausen laut Schichtmodell (ein Platz), gerundet.</param>
/// <param name="Stunden">Kapazität = Schichtstunden × Plätze × Nutzungsgrad, 0 an Kalendertagen, gerundet.</param>
/// <param name="Kalendertag">Bezeichnung des Feiertags bzw. Betriebsurlaubs, sonst null.</param>
public sealed record KapazitaetTag(DateOnly Datum, int Wochentag, decimal Schichtstunden, decimal Stunden, string? Kalendertag);

/// <summary>Summe einer Kalenderwoche (ISO 8601), auf den angefragten Zeitraum beschnitten.</summary>
public sealed record KapazitaetWoche(int Jahr, int Kalenderwoche, DateOnly Von, DateOnly Bis, int Arbeitstage, decimal Stunden);

/// <summary>Kapazität eines Zeitraums: Tage, Wochen und Summe.</summary>
public sealed record Kapazitaet(DateOnly Von, DateOnly Bis, IReadOnlyList<KapazitaetTag> Tage, IReadOnlyList<KapazitaetWoche> Wochen, decimal Summe);

/// <summary>
/// Kapazität in Stunden je Tag und Woche. Persistenzfrei.
/// <para>
/// Rundung: Jeder Tageswert wird kaufmännisch (MidpointRounding.AwayFromZero) auf 2 Nachkommastellen
/// gerundet. Wochen- und Gesamtsummen sind die Summen der gerundeten Tageswerte; so passen die
/// angezeigten Tage immer exakt zur angezeigten Woche.
/// </para>
/// </summary>
public static class Kapazitaetsrechnung
{
    public const int MaxPlaetze = 99;

    /// <summary>Längster Zeitraum einer Abfrage in Tagen.</summary>
    public const int MaxTage = 366;

    /// <summary>Kapazität an einem gewöhnlichen Tag dieses Wochentags (ohne Kalender), gerundet.</summary>
    public static decimal Tagesstunden(Kapazitaetsparameter parameter, DayOfWeek tag)
    {
        Pruefe(parameter);
        return Runde(parameter.Schichtmodell.NettoStunden(tag) * parameter.Plaetze * parameter.NutzungsgradProzent / 100m);
    }

    /// <summary>Kapazität einer Woche ohne Feiertage (Summe der gerundeten Tageswerte Montag bis Sonntag).</summary>
    public static decimal Standardwoche(Kapazitaetsparameter parameter) =>
        Enum.GetValues<DayOfWeek>().Sum(t => Tagesstunden(parameter, t));

    /// <summary>Kapazität je Tag von <paramref name="von"/> bis <paramref name="bis"/> (beide einschließlich).</summary>
    /// <exception cref="ArgumentException">Ungültige Parameter oder Zeitraum (Meldung auf Deutsch).</exception>
    public static Kapazitaet Berechne(Kapazitaetsparameter parameter, IEnumerable<Kalendertag> kalender, DateOnly von, DateOnly bis)
    {
        ArgumentNullException.ThrowIfNull(kalender);
        Pruefe(parameter);
        if (bis < von)
        {
            throw new ArgumentException("Das Ende des Zeitraums liegt vor dem Beginn.", nameof(bis));
        }
        if (bis.DayNumber - von.DayNumber + 1 > MaxTage)
        {
            throw new ArgumentException($"Der Zeitraum darf höchstens {MaxTage} Tage umfassen.", nameof(bis));
        }

        var freieTage = new Dictionary<DateOnly, string>();
        foreach (var k in kalender)
        {
            freieTage.TryAdd(k.Datum, k.Bezeichnung);
        }

        var tage = new List<KapazitaetTag>();
        for (var d = von; d <= bis; d = d.AddDays(1))
        {
            var schicht = Runde(parameter.Schichtmodell.NettoStunden(d.DayOfWeek));
            var frei = freieTage.GetValueOrDefault(d);
            var stunden = frei is null ? Tagesstunden(parameter, d.DayOfWeek) : 0m;
            tage.Add(new KapazitaetTag(d, Wochentage.Iso(d.DayOfWeek), schicht, stunden, frei));
        }

        var wochen = tage
            .GroupBy(t => (Jahr: ISOWeek.GetYear(t.Datum.ToDateTime(TimeOnly.MinValue)), Woche: ISOWeek.GetWeekOfYear(t.Datum.ToDateTime(TimeOnly.MinValue))))
            .Select(g => new KapazitaetWoche(g.Key.Jahr, g.Key.Woche, g.First().Datum, g.Last().Datum, g.Count(t => t.Stunden > 0), g.Sum(t => t.Stunden)))
            .ToList();

        return new Kapazitaet(von, bis, tage, wochen, tage.Sum(t => t.Stunden));
    }

    /// <summary>Montag der ISO-Woche, in der <paramref name="tag"/> liegt.</summary>
    public static DateOnly Wochenbeginn(DateOnly tag) => tag.AddDays(-(Wochentage.Iso(tag.DayOfWeek) - 1));

    private static decimal Runde(decimal wert) => Math.Round(wert, 2, MidpointRounding.AwayFromZero);

    private static void Pruefe(Kapazitaetsparameter parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        if (parameter.Plaetze is < 1 or > MaxPlaetze)
        {
            throw new ArgumentException($"Die Anzahl der Plätze muss zwischen 1 und {MaxPlaetze} liegen.", nameof(parameter));
        }
        if (parameter.NutzungsgradProzent is < 1 or > 100)
        {
            throw new ArgumentException("Der Nutzungsgrad muss zwischen 1 und 100 % liegen.", nameof(parameter));
        }
        if (parameter.Schichtmodell.Pruefe() is { } fehler)
        {
            throw new ArgumentException(fehler, nameof(parameter));
        }
    }
}

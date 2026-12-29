using TwErp.Ressourcen.Contracts;

namespace TwErp.Ressourcen.Domain;

/// <summary>Schichtmodell auf Kalendertage gelegt, nach der Uhr des Betriebs (Europe/Berlin).</summary>
public static class Schichtfolge
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    /// <param name="frei">Feiertage und Betriebsurlaub. An ihnen beginnt keine Schicht; Wochenenden regelt das Modell selbst.</param>
    public static IReadOnlyList<Schichtfenster> Fenster(Schichtmodell modell, DateOnly von, DateOnly bis, IReadOnlySet<DateOnly> frei)
    {
        ArgumentNullException.ThrowIfNull(modell);
        ArgumentNullException.ThrowIfNull(frei);
        List<Schichtfenster> fenster = [];
        for (var tag = von; tag <= bis; tag = tag.AddDays(1))
        {
            if (frei.Contains(tag))
            {
                continue;
            }
            foreach (var s in modell.Schichten.Where(s => s.Wochentag == tag.DayOfWeek).OrderBy(s => s.BeginnMinute))
            {
                var beginn = tag.ToDateTime(s.Beginn);
                DateTimeOffset? pause = s.PauseMinuten > 0 ? Zeitpunkt(beginn.AddMinutes((s.BruttoMinuten - s.PauseMinuten) / 2)) : null;
                fenster.Add(new(Zeitpunkt(beginn), Zeitpunkt(beginn.AddMinutes(s.BruttoMinuten)), pause, s.PauseMinuten));
            }
        }
        return fenster;
    }

    /// <summary>Uhrzeit in Berlin als Zeitpunkt; eine Uhrzeit, die es bei der Umstellung nicht gibt, rückt eine Stunde weiter.</summary>
    private static DateTimeOffset Zeitpunkt(DateTime uhrzeit)
    {
        var gueltig = Berlin.IsInvalidTime(uhrzeit) ? uhrzeit.AddHours(1) : uhrzeit;
        return new(TimeZoneInfo.ConvertTimeToUtc(gueltig, Berlin), TimeSpan.Zero);
    }
}

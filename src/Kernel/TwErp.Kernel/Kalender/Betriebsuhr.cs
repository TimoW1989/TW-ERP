namespace TwErp.Kernel.Kalender;

/// <summary>
/// Der einzige Weg vom Zeitpunkt zum Kalendertag: nach der Uhr des Betriebs, Europe/Berlin, gleich in welcher Zeitzone der Rechner steht. Gespeichert und
/// verglichen werden Zeitpunkte weiter in UTC. Andere Wege lehnt <c>KalendertagTests</c> ab.
/// </summary>
public static class Betriebsuhr
{
    public static TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    /// <summary>Kalendertag eines Zeitpunkts.</summary>
    public static DateOnly Tag(DateTimeOffset zeitpunkt) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(zeitpunkt, Zone).DateTime);

    /// <summary>Der heutige Tag; das laufende Jahr ist sein <see cref="DateOnly.Year"/>.</summary>
    /// <param name="zeit">Uhr des Moduls; ohne Angabe die des Rechners.</param>
    public static DateOnly Heute(TimeProvider? zeit = null) => Tag((zeit ?? TimeProvider.System).GetUtcNow());
}

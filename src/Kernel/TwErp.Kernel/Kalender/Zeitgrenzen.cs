namespace TwErp.Kernel.Kalender;

/// <summary>Fälligkeit als Filter einer Liste. Überfälliges steht nur unter <see cref="Ueberfaellig"/>, der heutige Tag gehört auch zur Woche.</summary>
public enum Faelligkeit
{
    Ueberfaellig,

    /// <summary>Heute noch fällig.</summary>
    Heute,

    /// <summary>Von jetzt bis Sonntag, 24 Uhr.</summary>
    Woche,
}

/// <summary>
/// Heute und diese Woche (Montag bis Sonntag) nach der Uhr des Betriebs, Europe/Berlin, gleich in welcher Zeitzone der Server läuft.
/// Zeitpunkte sind UTC (so vergleicht sie die Datenbank); an den Tagen der Zeitumstellung hat der Tag 23 oder 25 Stunden.
/// </summary>
/// <param name="Jetzt">Zeitpunkt, zu dem gefragt wird.</param>
/// <param name="Heute">Kalendertag in Berlin.</param>
/// <param name="Wochenende">Sonntag dieser Woche.</param>
/// <param name="Morgen">Beginn des nächsten Tages, 0 Uhr.</param>
/// <param name="NaechsteWoche">Beginn des nächsten Montags, 0 Uhr.</param>
public sealed record Zeitgrenzen(DateTimeOffset Jetzt, DateOnly Heute, DateOnly Wochenende, DateTimeOffset Morgen, DateTimeOffset NaechsteWoche)
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static Zeitgrenzen Zu(DateTimeOffset zeitpunkt)
    {
        var heute = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(zeitpunkt, Berlin).DateTime);
        var sonntag = heute.AddDays((7 - (int)heute.DayOfWeek) % 7);
        return new(zeitpunkt.ToUniversalTime(), heute, sonntag, Beginn(heute.AddDays(1)), Beginn(sonntag.AddDays(1)));
    }

    /// <summary>0 Uhr in Berlin als UTC; umgestellt wird dort um 2 bzw. 3 Uhr, Mitternacht gibt es also immer genau einmal.</summary>
    private static DateTimeOffset Beginn(DateOnly tag) => new(TimeZoneInfo.ConvertTimeToUtc(tag.ToDateTime(TimeOnly.MinValue), Berlin), TimeSpan.Zero);
}

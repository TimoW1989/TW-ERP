namespace TwErp.Fertigungsplanung.Domain;

/// <summary>
/// Arbeitstage des Betriebskalenders (rein): Montag bis Freitag ohne die Tage des Kalenders (Feiertage, Betriebsurlaub).
/// Schichtmodelle bleiben außen vor – sie gelten je Arbeitsplatz, der Betriebskalender für den ganzen Mandanten.
/// </summary>
public static class Arbeitstage
{
    /// <summary>Längster Suchweg (Tage), damit ein Kalender ohne Arbeitstage nicht endlos sucht.</summary>
    public const int Suchgrenze = 3660;

    public static bool IstArbeitstag(DateOnly tag, IReadOnlySet<DateOnly> frei)
    {
        ArgumentNullException.ThrowIfNull(frei);
        return tag.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !frei.Contains(tag);
    }

    /// <summary>
    /// <paramref name="anzahl"/> Arbeitstage nach (bzw. vor) <paramref name="ab"/>; 0 = <paramref name="ab"/>, wenn Arbeitstag,
    /// sonst der nächste. Beispiel: Fr 25.12.2026 (Feiertag) + 0 → Mo 28.12.; Do 24.12. + 1 → Mo 28.12.
    /// </summary>
    public static DateOnly Verschieben(DateOnly ab, int anzahl, IReadOnlySet<DateOnly> frei)
    {
        var schritt = anzahl < 0 ? -1 : 1;
        var tag = ab;
        var gesucht = 0;
        while (!IstArbeitstag(tag, frei))
        {
            tag = Weiter(tag, schritt, ref gesucht);
        }
        for (var rest = Math.Abs(anzahl); rest > 0; rest--)
        {
            do
            {
                tag = Weiter(tag, schritt, ref gesucht);
            }
            while (!IstArbeitstag(tag, frei));
        }
        return tag;
    }

    /// <summary>Arbeitstage von <paramref name="von"/> bis <paramref name="bis"/>, beide eingeschlossen; 0, wenn bis vor von.</summary>
    public static int Zaehlen(DateOnly von, DateOnly bis, IReadOnlySet<DateOnly> frei)
    {
        var anzahl = 0;
        for (var tag = von; tag <= bis; tag = tag.AddDays(1))
        {
            if (IstArbeitstag(tag, frei))
            {
                anzahl++;
            }
        }
        return anzahl;
    }

    private static DateOnly Weiter(DateOnly tag, int schritt, ref int gesucht)
    {
        if (++gesucht > Suchgrenze)
        {
            throw new InvalidOperationException($"Im Betriebskalender gibt es innerhalb von {Suchgrenze} Tagen keinen Arbeitstag.");
        }
        return tag.AddDays(schritt);
    }
}

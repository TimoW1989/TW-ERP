namespace TwErp.Vorgang.Domain;

/// <summary>Tägliche Arbeitszeit des Mandanten, in der Fristen laufen (Ortszeit, ohne Pausen).</summary>
public sealed record Arbeitszeitfenster(TimeOnly Beginn, TimeOnly Ende)
{
    public static Arbeitszeitfenster Vorgabe { get; } = new(new TimeOnly(7, 0), new TimeOnly(15, 0));

    public int Minuten => (int)(Ende - Beginn).TotalMinutes;

    /// <summary>Mindestens eine Stunde und nicht über Mitternacht; sonst ein Klartext.</summary>
    public string? Fehler() => Ende <= Beginn || Minuten < 60 ? "Das Arbeitsende liegt mindestens eine Stunde nach dem Beginn." : null;
}

/// <summary>
/// Fristen in Arbeitszeit (Nutzerentscheidung 21.12.2026): gezählt wird nur innerhalb des Fensters an Arbeitstagen des
/// Betriebskalenders. Wanduhr am Ort des Betriebs: bei Zeitumstellung bleibt „Mittwoch 9 Uhr“ Mittwoch 9 Uhr.
/// </summary>
/// <param name="arbeitstag">Wie <c>IBetriebskalender.ArbeitstagAsync</c>: der n-te Arbeitstag nach einem Tag, 0 = er selbst oder der nächste.</param>
public sealed class Arbeitszeit(Arbeitszeitfenster fenster, TimeZoneInfo zone, Func<DateOnly, int, Task<DateOnly>> arbeitstag)
{
    /// <summary>Ohne Modul mit Betriebskalender: Montag bis Freitag.</summary>
    public static Task<DateOnly> MontagBisFreitag(DateOnly ab, int tage)
    {
        static bool Frei(DateOnly t) => t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        while (Frei(ab))
        {
            ab = ab.AddDays(1);
        }
        for (; tage > 0; tage--)
        {
            do
            {
                ab = ab.AddDays(1);
            }
            while (Frei(ab));
        }
        return Task.FromResult(ab);
    }

    /// <summary>
    /// Zeitpunkt nach <paramref name="stunden"/> Arbeitsstunden ab <paramref name="ab"/>. Fällt das Ende genau auf Feierabend, gilt dieser
    /// Tag und nicht der nächste Morgen. Beispiel (7 bis 15 Uhr): Freitag 14 Uhr + 2 h → Montag 8 Uhr.
    /// </summary>
    public async Task<DateTimeOffset> NachAsync(DateTimeOffset ab, int stunden)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stunden);
        var ort = TimeZoneInfo.ConvertTime(ab, zone);
        var tag = DateOnly.FromDateTime(ort.DateTime);
        var uhr = TimeOnly.FromDateTime(ort.DateTime);
        var minuten = 0;
        var start = await arbeitstag(tag, 0);
        if (start == tag && uhr >= fenster.Ende)
        {
            start = await arbeitstag(tag, 1);
        }
        else if (start == tag && uhr > fenster.Beginn)
        {
            minuten = (int)(uhr - fenster.Beginn).TotalMinutes;
        }
        minuten += stunden * 60;
        var (tage, rest) = Math.DivRem(minuten, fenster.Minuten);
        if (rest == 0 && tage > 0)
        {
            (tage, rest) = (tage - 1, fenster.Minuten);
        }
        return Zeitpunkt(tage == 0 ? start : await arbeitstag(start, tage), fenster.Beginn.AddMinutes(rest));
    }

    /// <summary>Arbeitsende an genau diesem Kalendertag, auch wenn er frei ist (fester Termin).</summary>
    public DateTimeOffset Ende(DateOnly tag) => Zeitpunkt(tag, fenster.Ende);

    /// <summary>Arbeitsbeginn am Tag oder, wenn er frei ist, am nächsten Arbeitstag (Wiedervorlage).</summary>
    public async Task<DateTimeOffset> BeginnAsync(DateOnly tag) => Zeitpunkt(await arbeitstag(tag, 0), fenster.Beginn);

    /// <summary>Kalendertag am Ort des Betriebs.</summary>
    public DateOnly Tag(DateTimeOffset zeit) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(zeit, zone).DateTime);

    private DateTimeOffset Zeitpunkt(DateOnly tag, TimeOnly uhr)
    {
        var ort = tag.ToDateTime(uhr);
        // Die ausgelassene Stunde im Frühjahr gibt es nicht: weiter mit der Uhrzeit danach.
        while (zone.IsInvalidTime(ort))
        {
            ort = ort.AddMinutes(1);
        }
        return new DateTimeOffset(ort, zone.GetUtcOffset(ort)).ToUniversalTime();
    }
}

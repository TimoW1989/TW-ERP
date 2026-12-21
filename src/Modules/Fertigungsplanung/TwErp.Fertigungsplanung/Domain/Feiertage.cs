namespace TwErp.Fertigungsplanung.Domain;

/// <summary>Gesetzliche Feiertage, die in ganz Deutschland gelten. Landesfeiertage pflegt der Anwender selbst.</summary>
public static class Feiertage
{
    public const int MinJahr = 1583;
    public const int MaxJahr = 9999;

    /// <summary>Ostersonntag im gregorianischen Kalender (Algorithmus nach Meeus/Jones/Butcher).</summary>
    public static DateOnly Ostersonntag(int jahr)
    {
        if (jahr is < MinJahr or > MaxJahr)
        {
            throw new ArgumentOutOfRangeException(nameof(jahr), jahr, $"Das Jahr muss zwischen {MinJahr} und {MaxJahr} liegen.");
        }

        var a = jahr % 19;
        var b = jahr / 100;
        var c = jahr % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = ((19 * a) + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + (2 * e) + (2 * i) - h - k) % 7;
        var m = (a + (11 * h) + (22 * l)) / 451;
        var monat = (h + l - (7 * m) + 114) / 31;
        var tag = ((h + l - (7 * m) + 114) % 31) + 1;
        return new DateOnly(jahr, monat, tag);
    }

    /// <summary>Die neun bundesweiten gesetzlichen Feiertage eines Jahres, nach Datum sortiert.</summary>
    public static IReadOnlyList<Kalendertag> Bundesweit(int jahr)
    {
        var ostern = Ostersonntag(jahr);
        Kalendertag[] tage =
        [
            new(new DateOnly(jahr, 1, 1), "Neujahr"),
            new(ostern.AddDays(-2), "Karfreitag"),
            new(ostern.AddDays(1), "Ostermontag"),
            new(new DateOnly(jahr, 5, 1), "Tag der Arbeit"),
            new(ostern.AddDays(39), "Christi Himmelfahrt"),
            new(ostern.AddDays(50), "Pfingstmontag"),
            new(new DateOnly(jahr, 10, 3), "Tag der Deutschen Einheit"),
            new(new DateOnly(jahr, 12, 25), "1. Weihnachtstag"),
            new(new DateOnly(jahr, 12, 26), "2. Weihnachtstag"),
        ];
        // Christi Himmelfahrt kann vor dem 1. Mai liegen oder auf ihn fallen (2008); beide Einträge bleiben.
        return [.. tage.OrderBy(t => t.Datum)];
    }
}

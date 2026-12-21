namespace TwErp.Fertigungsplanung.Domain;

/// <summary>Vorgeschlagener Tag ohne Kapazität.</summary>
/// <param name="Art">„Feiertag“ (gesetzlich) oder „Betriebsurlaub“ (betriebsfrei, z. B. Heiligabend).</param>
/// <param name="Hinweis">Einschränkung, z. B. „nur in Gemeinden mit überwiegend katholischer Bevölkerung“, sonst null.</param>
public sealed record Feiertagsvorschlag(DateOnly Datum, string Bezeichnung, string Art, string? Hinweis = null);

/// <summary>
/// Gesetzliche Feiertage: die neun bundesweiten und die Landesfeiertage je Bundesland (Stand 2026).
/// <para>
/// Vereinfachungen: Die Regeln gelten nach heutigem Stand auch für frühere Jahre; nur Frauentag (Berlin ab 2019,
/// Mecklenburg-Vorpommern ab 2023), Weltkindertag (Thüringen ab 2019) und Reformationstag in Bremen, Hamburg,
/// Niedersachsen und Schleswig-Holstein (ab 2018) beachten ihr Einführungsjahr. Mariä Himmelfahrt gilt in Bayern
/// nur in Gemeinden mit überwiegend katholischer Bevölkerung; der Vorschlag enthält ihn für Bayern mit Hinweis.
/// Nicht enthalten: Fronleichnam in einzelnen Gemeinden Sachsens und Thüringens, Augsburger Friedensfest,
/// einmalige Feiertage (z. B. 8. Mai 2025 in Berlin).
/// </para>
/// </summary>
public static class Feiertage
{
    public const string Feiertag = "Feiertag";
    public const string Betriebsfrei = "Betriebsurlaub";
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

    /// <summary>
    /// Vorschlag für den Betriebskalender: bundesweite Feiertage, mit <paramref name="land"/> auch dessen
    /// Landesfeiertage, mit <paramref name="heiligabendSilvester"/> 24.12. und 31.12. als betriebsfreie Tage.
    /// Nach Datum sortiert.
    /// </summary>
    public static IReadOnlyList<Feiertagsvorschlag> Vorschlag(int jahr, Bundesland? land = null, bool heiligabendSilvester = false)
    {
        var tage = Bundesweit(jahr).Select(t => new Feiertagsvorschlag(t.Datum, t.Bezeichnung, Feiertag)).ToList();
        if (land is { } l)
        {
            tage.AddRange(Landesfeiertage(jahr, l));
        }
        if (heiligabendSilvester)
        {
            const string Frei = "kein gesetzlicher Feiertag, betriebsfrei";
            tage.Add(new(new DateOnly(jahr, 12, 24), "Heiligabend", Betriebsfrei, Frei));
            tage.Add(new(new DateOnly(jahr, 12, 31), "Silvester", Betriebsfrei, Frei));
        }
        return [.. tage.OrderBy(t => t.Datum)];
    }

    /// <summary>Buß- und Bettag: Mittwoch vor dem 23. November.</summary>
    public static DateOnly BussUndBettag(int jahr)
    {
        var d = new DateOnly(jahr, 11, 22);
        return d.AddDays(-(((int)d.DayOfWeek - (int)DayOfWeek.Wednesday + 7) % 7));
    }

    /// <summary>Nur die zusätzlichen Feiertage des Landes (ohne die bundesweiten).</summary>
    public static IReadOnlyList<Feiertagsvorschlag> Landesfeiertage(int jahr, Bundesland land)
    {
        var ostern = Ostersonntag(jahr);
        var tage = new List<Feiertagsvorschlag>();
        void Neu(bool gilt, DateOnly datum, string bezeichnung, string? hinweis = null)
        {
            if (gilt)
            {
                tage.Add(new(datum, bezeichnung, Feiertag, hinweis));
            }
        }

        Neu(land is Bundesland.BW or Bundesland.BY or Bundesland.ST, new DateOnly(jahr, 1, 6), "Heilige Drei Könige");
        Neu((land == Bundesland.BE && jahr >= 2019) || (land == Bundesland.MV && jahr >= 2023), new DateOnly(jahr, 3, 8), "Internationaler Frauentag");
        Neu(land is Bundesland.BB or Bundesland.HE, ostern, "Ostersonntag");
        Neu(land is Bundesland.BB or Bundesland.HE, ostern.AddDays(49), "Pfingstsonntag");
        Neu(land is Bundesland.BW or Bundesland.BY or Bundesland.HE or Bundesland.NW or Bundesland.RP or Bundesland.SL, ostern.AddDays(60), "Fronleichnam");
        Neu(land == Bundesland.SL, new DateOnly(jahr, 8, 15), "Mariä Himmelfahrt");
        Neu(land == Bundesland.BY, new DateOnly(jahr, 8, 15), "Mariä Himmelfahrt", "in Bayern nur in Gemeinden mit überwiegend katholischer Bevölkerung");
        Neu(land == Bundesland.TH && jahr >= 2019, new DateOnly(jahr, 9, 20), "Weltkindertag");
        Neu(
            land is Bundesland.BB or Bundesland.MV or Bundesland.SN or Bundesland.ST or Bundesland.TH
                || (land is Bundesland.HB or Bundesland.HH or Bundesland.NI or Bundesland.SH && jahr >= 2018),
            new DateOnly(jahr, 10, 31),
            "Reformationstag");
        Neu(land is Bundesland.BW or Bundesland.BY or Bundesland.NW or Bundesland.RP or Bundesland.SL, new DateOnly(jahr, 11, 1), "Allerheiligen");
        Neu(land == Bundesland.SN, BussUndBettag(jahr), "Buß- und Bettag");
        return tage;
    }
}

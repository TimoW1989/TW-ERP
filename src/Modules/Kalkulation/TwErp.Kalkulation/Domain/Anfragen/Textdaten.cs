using System.Globalization;
using System.Text.RegularExpressions;

namespace TwErp.Kalkulation.Domain.Anfragen;

/// <param name="Tag">null, wenn die Angabe kein Datum ergibt.</param>
/// <param name="Anderer">Zweite Lesart bei „03/04/2027“.</param>
/// <param name="Grund">Warum der Tag nicht als sicher gilt; null = eindeutig.</param>
internal sealed record Textdatum(int Ab, int Laenge, string Zitat, DateOnly? Tag, DateOnly? Anderer = null, string? Grund = null);

/// <summary>Findet Datumsangaben in fließendem Text, deutsch und englisch. Ohne Jahr zählt der nächste solche Tag ab dem Datum der Nachricht.</summary>
internal static partial class Textdaten
{
    private const string Monate = @"(jan(?:uar|uary)?|feb(?:ruar|ruary)?|mär(?:z)?|maerz|mar(?:ch)?|apr(?:il)?|mai|may|jun[ie]?|jul[iy]?|aug(?:ust)?|sep(?:t(?:ember)?)?|o[kc]t(?:ober)?|nov(?:ember)?|de[zc](?:ember)?)";

    [GeneratedRegex(@"(?<![\d.\-/])(?<iso>(?<ij>\d{4})-(?<im>\d{1,2})-(?<it>\d{1,2}))(?![\d\-])" +
        @"|(?<![\d.,])(?<de>(?<dt>\d{1,2})\.\s?(?<dm>\d{1,2})\.(?:\s?(?<dj>\d{4}|\d{2})(?!\d|\.\d))?)(?!\d)" +
        @"|(?<![\d/])(?<sl>(?<s1>\d{1,2})/(?<s2>\d{1,2})/(?<sj>\d{4}|\d{2}))(?![\d/])" +
        @"|(?<!\w)(?<tm>(?<tt>\d{1,2})(?:\.|st|nd|rd|th)?\s?(?:of\s)?" + Monate + @"\b\.?,?(?:\s?(?<tj>\d{4}))?)" +
        @"|\b(?<mt>" + Monate + @"\.?\s(?<mz>\d{1,2})(?:st|nd|rd|th)?\b(?:,?\s(?<mj>\d{4}))?)" +
        @"|\b(?<kw>(?:KW|CW|calendar week|kalenderwoche|week|wk)\s?\.?(?<kz>\d{1,2})(?:\s?[/.\-]\s?(?<kj>\d{4}|\d{2})\b|\s(?<kj>20\d{2})\b)?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Form();

    /// <param name="bezug">Datum der Nachricht; null = unbekannt, dann bleibt eine Angabe ohne Jahr unbestimmt.</param>
    public static List<Textdatum> Finden(string text, DateOnly? bezug)
    {
        var funde = new List<Textdatum>();
        foreach (Match m in Form().Matches(text))
        {
            string G(string n) => m.Groups[n].Value;
            bool Da(string n) => m.Groups[n].Success;
            int Z(string n) => int.Parse(G(n), CultureInfo.InvariantCulture);
            int? Jahr(string n) => Da(n) ? Z(n) is var j && j < 100 ? 2000 + j : j : null;
            Textdatum Fund(int? jahr, int monat, int tag) => jahr is { } j
                ? new(m.Index, m.Length, m.Value, Datum(j, monat, tag))
                : bezug is not { } b || Datum(b.Year, monat, tag) is not { } dieses ? new(m.Index, m.Length, m.Value, null)
                : dieses >= b ? new(m.Index, m.Length, m.Value, dieses)
                // Im Dezember „15.01.“ meint den Januar danach; „12.03.“ in einer Mail vom April ist eher ein Verweis auf Vergangenes.
                : Datum(b.Year + 1, monat, tag) is { } naechstes && naechstes.DayNumber - b.DayNumber <= 200 ? new(m.Index, m.Length, m.Value, naechstes) : new(m.Index, m.Length, m.Value, null);
            if (Da("iso"))
            {
                funde.Add(Fund(Z("ij"), Z("im"), Z("it")));
            }
            else if (Da("de"))
            {
                funde.Add(Fund(Jahr("dj"), Z("dm"), Z("dt")));
            }
            else if (Da("sl"))
            {
                var (a, b, j) = (Z("s1"), Z("s2"), Jahr("sj")!.Value);
                var (tagVorn, monatVorn) = (Datum(j, b, a), Datum(j, a, b));
                funde.Add(tagVorn is not null && monatVorn is not null && a != b
                    ? new(m.Index, m.Length, m.Value, tagVorn, monatVorn, "Tag und Monat sind vertauschbar.")
                    : new(m.Index, m.Length, m.Value, tagVorn ?? monatVorn));
            }
            else if (Da("tm"))
            {
                funde.Add(Fund(Da("tj") ? Z("tj") : null, Monat(G("tm")), Z("tt")));
            }
            else if (Da("mt"))
            {
                funde.Add(Fund(Da("mj") ? Z("mj") : null, Monat(G("mt")), Z("mz")));
            }
            else
            {
                funde.Add(Woche(m, Z("kz"), Jahr("kj"), bezug));
            }
        }
        return funde;
    }

    private static Textdatum Woche(Match m, int woche, int? jahr, DateOnly? bezug)
    {
        DateOnly? Freitag(int j) => j is > 2000 and < 2100 && woche >= 1 && woche <= ISOWeek.GetWeeksInYear(j) ? DateOnly.FromDateTime(ISOWeek.ToDateTime(j, woche, DayOfWeek.Friday)) : null;
        var tag = jahr is { } genannt ? Freitag(genannt) : bezug is not { } b ? null : Freitag(b.Year) is { } dieses && dieses >= b ? dieses : Freitag(b.Year + 1) is { } n && n.DayNumber - b.DayNumber <= 300 ? n : null;
        return new(m.Index, m.Length, m.Value, tag, null, "Gemeint ist eine Kalenderwoche; eingetragen ist ihr Freitag.");
    }

    private static DateOnly? Datum(int j, int m, int t) => j is >= 2000 and <= 2100 && m is >= 1 and <= 12 && t >= 1 && t <= DateTime.DaysInMonth(j, m) ? new(j, m, t) : null;

    private static int Monat(string text)
    {
        var t = new string([.. text.ToLowerInvariant().SkipWhile(z => char.IsDigit(z) || z is '.' or ' ')]);
        t = Vorn().Replace(t, "");
        return t[..Math.Min(3, t.Length)] switch
        {
            "jan" => 1,
            "feb" => 2,
            "mär" or "mae" or "mar" => 3,
            "apr" => 4,
            "mai" or "may" => 5,
            "jun" => 6,
            "jul" => 7,
            "aug" => 8,
            "sep" => 9,
            "okt" or "oct" => 10,
            "nov" => 11,
            _ => 12,
        };
    }

    [GeneratedRegex(@"^(st|nd|rd|th)?\.?\s?(of\s)?", RegexOptions.CultureInvariant)]
    private static partial Regex Vorn();
}

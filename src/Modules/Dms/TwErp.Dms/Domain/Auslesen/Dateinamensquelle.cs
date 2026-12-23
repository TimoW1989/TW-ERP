using System.Globalization;
using System.Text.RegularExpressions;
using TwErp.Dms.Contracts;

namespace TwErp.Dms.Domain.Auslesen;

internal enum Namensbefund
{
    /// <summary>Der Dateiname sagt zu dem Wert nichts.</summary>
    Neutral,
    Bestaetigt,
    Widerspruch,
}

/// <summary>Der Dateiname als zweite, unabhängige Quelle für Nummer und Index.</summary>
internal static partial class Dateinamensquelle
{
    [GeneratedRegex(@"^[\s_.-]*(?<art>rev(?:ision)?|index|ind|aend|änd|r)?[\s_.-]*(?<i>[A-Za-z]{1,2}|\d{1,2})(?![\p{L}\d])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Indexteil();

    [GeneratedRegex(@"^(scan|img|image|bild|doc|dokument|document|zeichnung|drawing|page|seite|unbenannt|untitled|neu|kopie|copy|dsc)[\s_.-]*\d*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Allerweltsname();

    [GeneratedRegex(@"[\s_]+(?:rev(?:ision)?|index|ind)[\s_.-]*[A-Za-z\d]{1,2}$|[\s_]+[A-Z]$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Anhang();

    private static string Stamm(string dateiname) => Path.GetFileNameWithoutExtension(dateiname);

    private static string Kern(string t) => string.Concat(t.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    /// <summary>Nummer im Namen; Trennzeichen dürfen abweichen, weil Dateinamen kein „/“ enthalten können.</summary>
    private static Match? Suche(string stamm, string nummer)
    {
        var kern = Kern(nummer);
        if (kern.Length < 4)
        {
            return null;
        }
        var muster = string.Join(@"[\s_./+#-]*", kern.Select(z => Regex.Escape(z.ToString())));
        var treffer = Regex.Match(stamm, $@"(?<![\p{{L}}\d]){muster}(?![\p{{L}}\d])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return treffer.Success ? treffer : null;
    }

    public static Namensbefund Nummer(string dateiname, string nummer)
    {
        var stamm = Stamm(dateiname);
        if (Suche(stamm, nummer) is not null)
        {
            return Namensbefund.Bestaetigt;
        }
        // Fast dieselbe Nummer: falsch gelesen oder falsch benannt, beides muss jemand ansehen.
        var kern = Kern(nummer);
        var name = Kern(stamm);
        if (kern.Length < 5)
        {
            return Namensbefund.Neutral;
        }
        for (var laenge = kern.Length - 1; laenge <= kern.Length + 1; laenge++)
        {
            for (var ab = 0; ab + laenge <= name.Length; ab++)
            {
                var stueck = name.Substring(ab, laenge);
                if (stueck.Count(char.IsDigit) >= 2 && Textabstand.Zwischen(kern, stueck) <= (kern.Length >= 8 ? 2 : 1))
                {
                    return Namensbefund.Widerspruch;
                }
            }
        }
        return Namensbefund.Neutral;
    }

    /// <summary>
    /// Ob der Name auch die Trennzeichen der Nummer belegt. Ein Scan verwechselt Punkt, Strich und Leerzeichen leicht; für Leerzeichen und
    /// Schrägstrich steht im Dateinamen oft „_“, das belegt sie nur, wenn zwei Lesungen darin übereinstimmen.
    /// </summary>
    public static bool GleicheTrennzeichen(string dateiname, string nummer, bool zweimalGelesen)
    {
        if (Suche(Stamm(dateiname), nummer) is not { } treffer)
        {
            return false;
        }
        static List<string> Trenner(string t) => [.. Regex.Split(t, @"[\p{L}\d]", RegexOptions.CultureInvariant)];
        var (gelesen, name) = (Trenner(nummer), Trenner(treffer.Value));
        return gelesen.Count == name.Count && gelesen.Zip(name).All(p => p.First == p.Second || (p.Second == "_" && p.First is " " or "/" && zweimalGelesen));
    }

    /// <summary>Index hinter der Nummer im Namen, z. B. „MA-4711-01_RevB.pdf“; null, wenn dort keiner steht.</summary>
    public static (string Index, bool Ausdruecklich)? IndexNach(string dateiname, string nummer)
    {
        var stamm = Stamm(dateiname);
        if (Suche(stamm, nummer) is not { } treffer || Indexteil().Match(stamm[(treffer.Index + treffer.Length)..]) is not { Success: true } i)
        {
            return null;
        }
        // Eine bloße Zahl kann auch Blatt oder Kopie sein.
        return (i.Groups["i"].Value, i.Groups["art"].Success || char.IsLetter(i.Groups["i"].Value[0]));
    }

    public static Namensbefund Index(string dateiname, string nummer, string index)
    {
        if (IndexNach(dateiname, nummer) is not { } i)
        {
            return Namensbefund.Neutral;
        }
        return string.Equals(i.Index.TrimStart('0'), index.TrimStart('0'), StringComparison.OrdinalIgnoreCase) ? Namensbefund.Bestaetigt
            : i.Ausdruecklich ? Namensbefund.Widerspruch : Namensbefund.Neutral;
    }

    /// <summary>Nummer allein aus dem Namen, wenn die Zeichnung keine hergibt; null bei nichtssagenden Namen.</summary>
    public static string? NurName(string dateiname)
    {
        var stamm = Anhang().Replace(Stamm(dateiname).Trim(), "").Trim();
        if (Allerweltsname().IsMatch(stamm) || stamm.Count(char.IsDigit) < 3 || IstDatum(stamm))
        {
            return null;
        }
        return Feldregeln.Pruefen(Zeichnungsfeld.Zeichnungsnummer, stamm) is { Guete: Wertguete.Gut } b && !b.Wert.Contains(' ') ? b.Wert : null;
    }

    private static bool IstDatum(string stamm) =>
        DateOnly.TryParseExact(Kern(stamm)[..Math.Min(8, Kern(stamm).Length)], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var tag) && tag.Year is > 1990 and < 2100;
}

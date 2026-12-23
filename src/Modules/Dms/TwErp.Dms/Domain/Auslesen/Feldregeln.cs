using System.Globalization;
using System.Text.RegularExpressions;
using TwErp.Dms.Contracts;

namespace TwErp.Dms.Domain.Auslesen;

internal enum Wertguete
{
    /// <summary>Kann nicht der Wert dieses Feldes sein.</summary>
    Ungueltig,

    /// <summary>Ausdrücklich keine Angabe („-“).</summary>
    Leer,
    Ungewoehnlich,
    Gut,
}

/// <param name="Wert">Bereinigter Wert.</param>
/// <param name="Index">Index, der hinter einer Zeichnungsnummer im selben Feld steht („4711 Rev. B“).</param>
internal sealed record Wertbefund(Wertguete Guete, string Wert = "", string? Index = null);

/// <summary>Welche Texte als Wert eines Feldes infrage kommen.</summary>
internal static partial class Feldregeln
{
    private static readonly HashSet<string> KeineAngabe = new(StringComparer.OrdinalIgnoreCase) { "-", "--", "---", "–", "—", "/", "./.", "keine", "none", "n/a", "ohne", "entfällt" };

    [GeneratedRegex(@"^\d{1,2}\s?[./-]\s?\d{1,2}\s?[./-]\s?(\d{2}|\d{4})$|^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex Datum();

    [GeneratedRegex(@"^[\p{L}\d][\p{L}\d ._/+#-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex Nummernzeichen();

    [GeneratedRegex(@"^\d{1,2}\s?(/|von|of)\s?\d{1,2}$|\d\s*:\s*\d|^(ISO|DIN|EN|ASME)\b|\d\s?(mm|kg|g)$|^A[0-4]$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex KeineNummer();

    [GeneratedRegex(@"^(?<n>.{3,}?)[\s,;/_-]+(?:rev(?:ision)?|index|ind|änd|aend)\.?\s*:?\s*(?<i>[A-Za-z]{1,2}|\d{1,2})$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex MitIndex();

    [GeneratedRegex(@"^(?:[A-Za-z]{1,2}|\d{1,3}|[A-Za-z]\d{1,2}|\d{1,2}[A-Za-z])$", RegexOptions.CultureInvariant)]
    private static partial Regex Indexform();

    [GeneratedRegex(@"^(?:ca\.?|~|≈)?\s*(?<z>\d[\d.,]*)\s*(?<e>kg|g|t|lbs?)?\.?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Gewichtsform();

    [GeneratedRegex(@"^(?:M\s*)?(?<a>\d+(?:[.,]\d+)?)\s*:\s*(?<b>\d+(?:[.,]\d+)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex Massstabform();

    [GeneratedRegex(@"\b(ISO|DIN|EN|ASME)\b.*\d{3,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Norm();

    [GeneratedRegex(@"\b\d\.\d{4}\b|\b[A-Z]{1,5}[ -]?\d{2,}|\d+[A-Z][a-z]|\bAl[A-Z]|\b(Stahl|Steel|Alu|Aluminium|Edelstahl|Messing|Kupfer|Bronze|PEEK|POM|PTFE|PA|PE|PP|PC|PVC|PMMA|ABS)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Werkstoffform();

    [GeneratedRegex(@"(?<=\d) ?um\b", RegexOptions.CultureInvariant)]
    private static partial Regex Mikrometer();

    [GeneratedRegex(@"\b[1IlT|][S5][O0](?=\s?\d{4,5}\b)", RegexOptions.CultureInvariant)]
    private static partial Regex Iso();

    [GeneratedRegex(@"(?<=^|[ (])(\d),(?=\d{4}(?:\D|$))", RegexOptions.CultureInvariant)]
    private static partial Regex Werkstoffnummer();

    [GeneratedRegex(@"(?<=[a-z])l(?=\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Kurzname();

    /// <summary>
    /// Beseitigt, was die Texterkennung aus Schmutz und Linienresten am Rand eines Wertes macht, und Verwechslungen, die in dieser Angabe nur
    /// einen Sinn haben: „1SO 2768“, Werkstoffnummer „1,2379“, „X5CrNil8-10“. Zeichnungsnummern bleiben, wie sie gelesen sind.
    /// </summary>
    public static string OhneLesefehler(Zeichnungsfeld feld, string text)
    {
        var t = Mikrometer().Replace(text.Trim(' ', '|', '_', '‚', '‘', '’', '\'', '"', '„', '“', '”', '~', '°', ';', ':', ',', '.', '[', ']', '{', '}', '*', '\\'), " µm");
        if (t.StartsWith('(') && !t.Contains(')'))
        {
            t = t[1..];
        }
        t = feld switch
        {
            Zeichnungsfeld.Allgemeintoleranz => Iso().Replace(t, "ISO"),
            Zeichnungsfeld.Werkstoff => Kurzname().Replace(Werkstoffnummer().Replace(t, "$1."), "1"),
            _ => t,
        };
        return t.Trim();
    }

    /// <param name="einheit">Einheit aus der Beschriftung.</param>
    public static Wertbefund Pruefen(Zeichnungsfeld feld, string text, string? einheit = null)
    {
        var wert = string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim(':', '|', ';', ',', '=', ' ');
        if (wert.Length == 0)
        {
            return new(Wertguete.Ungueltig);
        }
        if (KeineAngabe.Contains(wert))
        {
            return new(Wertguete.Leer);
        }
        // Zeichen, deren Bedeutung die Datei nicht nennt, und Verweise auf andere Stellen sind nie ein guter Wert.
        var zweifelhaft = wert.Contains('\uFFFD') || wert.Contains("siehe", StringComparison.OrdinalIgnoreCase) || wert.StartsWith("see ", StringComparison.OrdinalIgnoreCase);
        var befund = feld switch
        {
            Zeichnungsfeld.Zeichnungsnummer => Nummer(wert),
            Zeichnungsfeld.Index => Indexwert(wert),
            Zeichnungsfeld.Gewicht => Gewicht(wert, einheit),
            Zeichnungsfeld.Massstab => Massstabform().Match(wert) is { Success: true } m ? new(Wertguete.Gut, $"{m.Groups["a"].Value}:{m.Groups["b"].Value}") : new(Wertguete.Ungueltig),
            Zeichnungsfeld.Allgemeintoleranz => new(Norm().IsMatch(wert) ? Wertguete.Gut : wert.Any(char.IsLetterOrDigit) && wert.Length <= 80 ? Wertguete.Ungewoehnlich : Wertguete.Ungueltig, wert),
            Zeichnungsfeld.Werkstoff => Freitext(wert, 80, Werkstoffform().IsMatch(wert)),
            Zeichnungsfeld.Benennung => Freitext(wert, 120, wert.Count(char.IsLetter) >= 3 && !Datum().IsMatch(wert)),
            _ => Freitext(wert, 120, true),
        };
        return zweifelhaft && befund.Guete == Wertguete.Gut ? befund with { Guete = Wertguete.Ungewoehnlich } : befund;
    }

    private static Wertbefund Freitext(string wert, int laenge, bool gut) =>
        wert.Count(char.IsLetterOrDigit) < 2 || wert.Length > laenge ? new(Wertguete.Ungueltig) : new(gut ? Wertguete.Gut : Wertguete.Ungewoehnlich, wert);

    private static Wertbefund Nummer(string wert)
    {
        string? index = null;
        if (MitIndex().Match(wert) is { Success: true } m)
        {
            (wert, index) = (m.Groups["n"].Value, m.Groups["i"].Value);
        }
        wert = wert.TrimEnd('.', '-', '_', '/');
        var ziffern = wert.Count(char.IsDigit);
        if (wert.Length is < 3 or > 40 || ziffern == 0 || !Nummernzeichen().IsMatch(wert) || Datum().IsMatch(wert) || KeineNummer().IsMatch(wert))
        {
            return new(Wertguete.Ungueltig);
        }
        return new(ziffern >= 3 && wert.Count(z => z == ' ') <= 3 ? Wertguete.Gut : Wertguete.Ungewoehnlich, wert, index);
    }

    private static Wertbefund Indexwert(string wert)
    {
        if (Beschriftungen.Erkennen(wert, unscharf: false) is { Art.Feld: Zeichnungsfeld.Index } b)
        {
            wert = b.Rest;
        }
        // Drei Ziffern oder gemischte Schreibweise („Bl“) kommen vor, sind aber eher ein Maß oder ein Lesefehler.
        var ungewoehnlich = (wert.Length == 3 && wert.All(char.IsDigit)) || (wert.Length == 2 && char.IsUpper(wert[0]) && char.IsLower(wert[1]));
        return Indexform().IsMatch(wert) ? new(ungewoehnlich ? Wertguete.Ungewoehnlich : Wertguete.Gut, wert) : new(Wertguete.Ungueltig);
    }

    private static Wertbefund Gewicht(string wert, string? einheit)
    {
        if (Gewichtsform().Match(wert) is not { Success: true } m)
        {
            return new(Wertguete.Ungueltig);
        }
        if (m.Groups["z"].Value.Count(z => z is '.' or ',') > 1)
        {
            return new(Wertguete.Ungueltig); // Datum oder verlesen
        }
        var hat = m.Groups["e"].Success;
        return new(hat || einheit is not null ? Wertguete.Gut : Wertguete.Ungewoehnlich, hat || einheit is null ? wert : $"{wert} {einheit}");
    }

    /// <summary>
    /// Gewicht in kg; null, wenn Einheit oder Dezimaltrennung nicht eindeutig sind: „1.250 kg“ kann eineinviertel Kilogramm oder
    /// eineinviertel Tonnen heißen. Das Komma gilt unter deutscher Beschriftung als Dezimalkomma, der Punkt unter englischer als Dezimalpunkt.
    /// </summary>
    public static decimal? Kilogramm(string wert, bool deutsch)
    {
        if (Gewichtsform().Match(wert) is not { Success: true } m || !m.Groups["e"].Success)
        {
            return null;
        }
        var zahl = m.Groups["z"].Value;
        var trenner = zahl.Where(z => z is '.' or ',').ToList();
        if (trenner.Count > 1)
        {
            return null;
        }
        if (trenner.Count == 1)
        {
            var (vor, nach) = (zahl[..zahl.IndexOf(trenner[0], StringComparison.Ordinal)], zahl[(zahl.IndexOf(trenner[0], StringComparison.Ordinal) + 1)..]);
            var tausender = nach.Length == 3 && vor.Length <= 3 && vor.TrimStart('0').Length > 0;
            if (nach.Length == 0 || (tausender && (trenner[0] == ',') != deutsch))
            {
                return null;
            }
            zahl = $"{vor}.{nach}";
        }
        if (!decimal.TryParse(zahl, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var ergebnis) || ergebnis <= 0)
        {
            return null;
        }
        return m.Groups["e"].Value.ToLowerInvariant() switch { "kg" => ergebnis, "g" => ergebnis / 1000m, "t" => ergebnis * 1000m, _ => null };
    }
}

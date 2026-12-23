using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TwErp.Material.Domain;

/// <summary>
/// Vergleichsformen freier Texte für die Dublettenprüfung. „Zylinder-Schraube M6 × 20,0 mm“, „ZYLINDERSCHRAUBE M 6x20“ und
/// „M6x20 Zylinderschraube“ sind derselbe Name; „M6x25“ ist ein anderer. Rein.
/// </summary>
public static partial class Namensvergleich
{
    /// <summary>Wörter ohne eigene Aussage; Maße gelten ohnehin in mm.</summary>
    private static readonly HashSet<string> Fuellwoerter = new(StringComparer.Ordinal) { "mm", "und", "mit", "fuer", "der", "die", "das", "ca" };

    /// <summary>Kurze Wörter, die kein Kürzel sind: „rot 20“ ist nicht „rot20“.</summary>
    private static readonly HashSet<string> KeineKuerzel = new(StringComparer.Ordinal) { "rot", "neu", "alt", "bis", "von", "aus", "auf", "bei", "typ" };

    /// <summary>Bis zu dieser Länge gehört ein Wort zur folgenden Zahl: „M 6“ = „M6“, „DIN 933“ = „DIN933“.</summary>
    private const int KuerzelMaxLaenge = 3;

    /// <summary>Klein, Umlaute ausgeschrieben, übrige Akzente ohne Zeichen, Malzeichen als x, Durchmesserzeichen als Leerzeichen.</summary>
    public static string Falten(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }
        // Ein halbes Ersatzzeichenpaar ließe die Normalisierung scheitern; die Umwandlung ersetzt es.
        var heil = text.Any(char.IsSurrogate) ? Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text)) : text;
        var s = new StringBuilder(heil.Length + 4);
        foreach (var z in heil.Normalize(NormalizationForm.FormC).ToLowerInvariant())
        {
            switch (z)
            {
                case 'ä': s.Append("ae"); break;
                case 'ö': s.Append("oe"); break;
                case 'ü': s.Append("ue"); break;
                case 'ß' or 'ẞ': s.Append("ss"); break;
                case '×' or '*' or '✕': s.Append('x'); break;
                case 'ø' or '⌀' or '∅': s.Append(' '); break;
                case '\u00AD': break;
                case >= '\uD800' and <= '\uDFFF': s.Append(z); break;
                default:
                    foreach (var teil in z.ToString().Normalize(NormalizationForm.FormD).Where(t => CharUnicodeInfo.GetUnicodeCategory(t) != UnicodeCategory.NonSpacingMark))
                    {
                        s.Append(teil);
                    }
                    break;
            }
        }
        return s.ToString();
    }

    /// <summary>
    /// Wörter eines Namens: Maßgruppen („6 x 20 mm“ → <c>6x20</c>) und Kürzel mit Zahl („M 6“ → <c>m6</c>) bleiben zusammen, sonst wäre
    /// „M6 DIN 8“ dasselbe wie „M8 DIN 6“.
    /// </summary>
    /// <remarks>„Regenerat“ zählt als „Rezyklat“: So gelten gespeicherte Schlüssel und „Kein Duplikat“ aus der Zeit davor weiter.</remarks>
    /// <param name="bindestrichVerbindet">„Zylinder-Schraube“ als ein Wort statt als zwei.</param>
    public static IReadOnlyList<string> Woerter(string? name, bool bindestrichVerbindet = false)
    {
        var text = Falten(name);
        text = Bindestriche().Replace(text, "-");
        text = Dezimalkomma().Replace(text, ".");
        text = Nachkomma().Replace(text, m => m.Value.TrimEnd('0').TrimEnd('.'));
        text = Malzeichen().Replace(text, "x");
        if (bindestrichVerbindet)
        {
            text = Wortbindestrich().Replace(text, "");
        }
        var teile = Teil().Matches(text).Select(m => m.Value.Replace("regenerat", "rezyklat", StringComparison.Ordinal)).Where(t => !Fuellwoerter.Contains(t)).ToList();
        var worte = new List<string>(teile.Count);
        foreach (var t in teile)
        {
            if (char.IsAsciiDigit(t[0]) && worte.Count > 0 && worte[^1].Length <= KuerzelMaxLaenge && worte[^1].All(char.IsLetter) && !KeineKuerzel.Contains(worte[^1]))
            {
                worte[^1] += t;
            }
            else
            {
                worte.Add(t);
            }
        }
        return worte;
    }

    /// <summary>
    /// Schlüssel eines Namens: zwei Namen gelten als gleich, wenn sie einen teilen. Die Wörter sortiert (Wortfolge egal), einmal mit
    /// Bindestrich als Lücke, einmal als Verbindung, dazu alles aneinander („Spann-Ring“ = „Spannring“ = „Spann Ring“). Leer = kein Name.
    /// </summary>
    public static IReadOnlyList<string> Schluessel(string? name)
    {
        var worte = Woerter(name);
        if (!worte.Any(w => w.Any(char.IsLetter)))
        {
            return [];
        }
        var verbunden = Woerter(name, bindestrichVerbindet: true);
        return [.. new[] { Sortiert(worte), Sortiert(verbunden), "=" + Aneinander(worte) }.Distinct(StringComparer.Ordinal)];

        static string Sortiert(IEnumerable<string> w) => string.Join(' ', w.Order(StringComparer.Ordinal));
    }

    /// <summary>Sagt der Name genug, um allein eine Dublette zu begründen? „Deckel“ oder „Welle“ nicht, „Deckel 80x60“ und „Lagerdeckel links“ schon.</summary>
    public static bool Aussagekraeftig(string? name) => Woerter(name) is { } w && (w.Count > 1 || w.Any(x => x.Any(char.IsAsciiDigit)));

    /// <summary>Freistehende Maße eines Namens in mm, aufsteigend: „Rundstahl Ø 40 × 3000 C45“ → 40, 3000. Werkstoffnummern (1.4301) und Kürzel (C45, M6) zählen nicht.</summary>
    public static IReadOnlyList<decimal> Masse(string? name) =>
        [.. Woerter(name).Where(w => char.IsAsciiDigit(w[0]) && !Werkstoffnummer().IsMatch(w))
            .SelectMany(w => w.Split('x'))
            .Select(z => decimal.TryParse(z, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) ? d : 0m)
            .Where(d => d > 0m).Order()];

    /// <summary>Kommt der Werkstoff im Namen vor („PE 1000“ in „Platte PE1000 natur“)?</summary>
    public static bool Enthaelt(string? name, string? werkstoff)
    {
        var gesucht = Woerter(werkstoff);
        return gesucht.Count > 0 && gesucht.All(Woerter(name).Contains);
    }

    /// <summary>Vergleichsform einer Teilenummer: Großschrift ohne Leerraum; <paramref name="ohneTrenner"/> nur Buchstaben und Ziffern.</summary>
    public static string? Teilenummer(string? nummer, bool ohneTrenner = false) =>
        string.Concat((nummer ?? "").Where(c => ohneTrenner ? char.IsLetterOrDigit(c) : !char.IsWhiteSpace(c)).Select(char.ToUpperInvariant)) is { Length: > 0 } s ? s : null;

    /// <summary>Vergleichsform eines Herstellers: gefaltet, ohne Satzzeichen und Rechtsform am Ende.</summary>
    public static string? Hersteller(string? name)
    {
        var worte = Teil().Matches(Falten(name).Replace(".", "", StringComparison.Ordinal)).Select(m => m.Value).ToList();
        while (worte.Count > 1 && worte[^1] is "gmbh" or "ag" or "kg" or "co" or "se" or "ltd" or "inc" or "mbh" or "ohg")
        {
            worte.RemoveAt(worte.Count - 1);
        }
        return worte.Count == 0 ? null : string.Concat(worte);
    }

    /// <summary>Alles aneinander; zwischen zwei Zahlen bleibt die Lücke stehen („10 1“ ist nicht „1 01“).</summary>
    private static string Aneinander(IReadOnlyList<string> worte)
    {
        var s = new StringBuilder();
        foreach (var w in worte)
        {
            if (s.Length > 0 && char.IsAsciiDigit(s[^1]) && char.IsAsciiDigit(w[0]))
            {
                s.Append(' ');
            }
            s.Append(w);
        }
        return s.ToString();
    }

    [GeneratedRegex(@"[\u2010-\u2015\u2212]")]
    private static partial Regex Bindestriche();

    [GeneratedRegex(@"(?<=[0-9]),(?=[0-9])")]
    private static partial Regex Dezimalkomma();

    /// <summary>„20.0“ → „20“, „2.50“ → „2.5“; Nummern mit mehreren Punkten und Werkstoffnummern (vier Stellen) bleiben.</summary>
    [GeneratedRegex(@"(?<![0-9.])[0-9]+\.[0-9]{1,3}(?![0-9.])")]
    private static partial Regex Nachkomma();

    /// <summary>Leerraum und „mm“ um ein Malzeichen zwischen zwei Zahlen.</summary>
    [GeneratedRegex(@"(?<=[0-9])\s*(?:mm)?\s*x\s*(?=[0-9])")]
    private static partial Regex Malzeichen();

    [GeneratedRegex(@"(?<=\p{L}{2})\s*-\s*(?=\p{L}{2})")]
    private static partial Regex Wortbindestrich();

    /// <summary>Zahl (auch 1.4301), Maßgruppe 6x20x30 oder Wort.</summary>
    [GeneratedRegex(@"[0-9]+(?:\.[0-9]+)*(?:x[0-9]+(?:\.[0-9]+)*)*|\p{L}+")]
    private static partial Regex Teil();

    [GeneratedRegex(@"^[0-9]\.[0-9]{4}$")]
    private static partial Regex Werkstoffnummer();
}

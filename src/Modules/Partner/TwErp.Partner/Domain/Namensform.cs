using System.Globalization;
using System.Text;

namespace TwErp.Partner.Domain;

/// <summary>
/// Vergleichsformen für Suche und Dublettenhinweis. „Müller &amp; Söhne GmbH &amp; Co. KG“, „MUELLER UND SOEHNE“ und „Fa. Müller+Söhne“
/// ergeben dieselbe Form <c>muellerundsoehne</c>.
/// </summary>
internal static class Namensform
{
    /// <summary>Rechtsformen, die am Ende des Namens wegfallen.</summary>
    private static readonly HashSet<string> Rechtsformen = new(StringComparer.Ordinal)
    {
        "gmbh", "mbh", "ggmbh", "ag", "kg", "kgaa", "ohg", "gbr", "ug", "haftungsbeschraenkt", "se", "eg", "ek", "ekfm", "ekfr", "ev", "partg",
        "ltd", "limited", "inc", "corp", "llc", "plc", "bv", "nv", "sa", "sas", "sarl", "srl", "spa", "sro", "spzoo", "oy", "ab", "aps", "kft", "gesmbh",
    };

    /// <summary>Wörter, die nur zwischen zwei Rechtsformen stehen („GmbH &amp; Co. KG“).</summary>
    private static readonly HashSet<string> Bindeglieder = new(StringComparer.Ordinal) { "und", "co", "cie" };

    private static readonly HashSet<string> Anreden = new(StringComparer.Ordinal) { "firma", "fa" };

    /// <summary>Kleinschreibung, Umlaute ausgeschrieben, übrige Akzente ohne Zeichen; sonst unverändert.</summary>
    public static string Falten(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }
        var s = new StringBuilder(text.Length + 4);
        // Ein halbes Ersatzzeichenpaar (abgeschnittenes Emoji) ließe die Normalisierung scheitern; die Umwandlung ersetzt es.
        var heil = text.Any(char.IsSurrogate) ? Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text)) : text;
        foreach (var z in heil.Normalize(NormalizationForm.FormC).ToLowerInvariant())
        {
            switch (z)
            {
                case >= '\uD800' and <= '\uDFFF': s.Append(z); break;
                case 'ä': s.Append("ae"); break;
                case 'ö': s.Append("oe"); break;
                case 'ü': s.Append("ue"); break;
                default:
                    foreach (var teil in z.ToString().Normalize(NormalizationForm.FormD).Where(t => CharUnicodeInfo.GetUnicodeCategory(t) != UnicodeCategory.NonSpacingMark))
                    {
                        s.Append(teil switch { 'ß' => "ss", 'æ' => "ae", 'ø' => "oe", 'œ' => "oe", 'ł' => "l", _ => teil.ToString() });
                    }
                    break;
            }
        }
        return s.ToString();
    }

    /// <summary>Wörter des Namens gefaltet, ohne Satzzeichen, Anrede und Rechtsform; besteht er nur daraus, bleibt das letzte übrige Wort.</summary>
    public static IReadOnlyList<string> Woerter(string? name)
    {
        var worte = Zerlegen(name);
        while (worte.Count > 1 && Anreden.Contains(worte[0]))
        {
            worte.RemoveAt(0);
        }
        while (true)
        {
            if (worte.Count > 1 && Rechtsformen.Contains(worte[^1]))
            {
                worte.RemoveAt(worte.Count - 1);
            }
            else if (worte.Count > 2 && Rechtsformen.Contains(worte[^2] + worte[^1]))
            {
                // „e. K.“, „e. V.“ mit Leerzeichen
                worte.RemoveRange(worte.Count - 2, 2);
            }
            else if (worte.Count > 2 && Bindeglieder.Contains(worte[^1]) && Endet(worte))
            {
                worte.RemoveAt(worte.Count - 1);
            }
            else
            {
                return worte;
            }
        }
    }

    /// <summary>Dublettenschlüssel: <see cref="Woerter"/> ohne Trennung.</summary>
    public static string Schluessel(string? name) => string.Concat(Woerter(name));

    /// <summary>Ist das Suchwort nur eine Rechtsform („GmbH“)? Dann grenzt es nichts ein.</summary>
    public static bool NurRechtsform(string wort) => Rechtsformen.Contains(string.Concat(Zerlegen(wort)));

    /// <summary>Steht vor den Bindegliedern am Ende eine Rechtsform? Sonst gehören sie zum Namen („Beispiel und Co“ bleibt).</summary>
    private static bool Endet(List<string> worte)
    {
        var i = worte.Count - 1;
        while (i > 0 && Bindeglieder.Contains(worte[i]))
        {
            i--;
        }
        return i > 0 && Rechtsformen.Contains(worte[i]);
    }

    private static List<string> Zerlegen(string? text)
    {
        var worte = new List<string>();
        var wort = new StringBuilder();
        void Ende()
        {
            if (wort.Length > 0)
            {
                worte.Add(wort.ToString());
                wort.Clear();
            }
        }
        foreach (var z in Falten(text))
        {
            if (char.IsLetterOrDigit(z))
            {
                wort.Append(z);
            }
            else if (z is '&' or '+')
            {
                Ende();
                worte.Add("und");
            }
            else if (z is not ('.' or '\'' or '’'))
            {
                // Punkt und Apostroph trennen nicht: „G.m.b.H.“ ist ein Wort.
                Ende();
            }
        }
        Ende();
        return worte;
    }
}

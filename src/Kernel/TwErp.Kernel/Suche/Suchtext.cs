using System.Text;
using System.Text.RegularExpressions;

namespace TwErp.Kernel.Suche;

/// <summary>
/// Gemeinsame Suchlogik aller Listen: die Eingabe zerfällt in Wörter, jedes Wort muss in irgendeinem Feld vorkommen (UND).
/// Groß-/Kleinschreibung, Durchmesserzeichen, Leerzeichen, <c>×</c> gegen <c>x</c> und Dezimalkomma gegen -punkt sind
/// egal, Regenerat und Rezyklat dasselbe (<see cref="Fachbegriffe"/>): „rundstahl 40“, „Ø40“ und „Ø 40 rund“ finden „Rundstahl Ø 40 C45“. Dieselben Regeln im Browser:
/// <c>web/src/lib/suche.ts</c>; beide prüfen <c>tests/suchfaelle.json</c>. Datenbank: <c>Suchfilter</c> (Kernel.Data).
/// </summary>
public static partial class Suchtext
{
    /// <summary>Zeichen, die beim Vergleich wegfallen: Durchmesserzeichen (Ø, ø, ⌀, ∅) und Leerzeichen (auch geschützte).</summary>
    public static IReadOnlyList<string> Unbeachtet { get; } = ["Ø", "ø", "\u2300", "\u2205", " ", "\u00A0", "\u202F", "\t"];

    /// <summary>Zeichen, die gleich behandelt werden: Malzeichen wie x, Dezimalkomma wie Punkt.</summary>
    public static IReadOnlyList<(string Alt, string Neu)> Gleichgesetzt { get; } = [("\u00D7", "x"), (",", ".")];

    /// <summary>Vergleichsform eines Textes: klein, ohne <see cref="Unbeachtet"/>, mit <see cref="Gleichgesetzt"/>.</summary>
    public static string Normalisieren(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }
        var s = new StringBuilder(text);
        foreach (var weg in Unbeachtet)
        {
            s.Replace(weg, "");
        }
        foreach (var (alt, neu) in Gleichgesetzt)
        {
            s.Replace(alt, neu);
        }
        return s.ToString().ToLowerInvariant();
    }

    /// <summary>Suchwörter in Vergleichsform, ohne leere und doppelte; „40 × 40“ bleibt ein Wort, „rund, c45“ sind zwei.</summary>
    public static IReadOnlyList<string> Woerter(string? eingabe) => [.. Zerlegt(eingabe).Distinct(StringComparer.Ordinal)];

    /// <summary>Wie <see cref="Woerter"/>, aber doppelte bleiben: In „PA 6 6“ ist die zweite 6 die Dicke.</summary>
    public static IEnumerable<string> Zerlegt(string? eingabe) =>
        Trenner().Split(Mass().Replace(eingabe ?? "", "x")).Select(Normalisieren).Where(w => w.Length > 0);

    /// <summary>Kommt jedes Wort der Eingabe in mindestens einem Feld vor? Eine leere Eingabe trifft alles.</summary>
    public static bool Trifft(string? eingabe, params string?[] felder) => TrifftWoerter(Woerter(eingabe), felder);

    /// <summary>Wie <see cref="Trifft"/> mit schon zerlegter Eingabe.</summary>
    public static bool TrifftWoerter(IReadOnlyList<string> woerter, params string?[] felder)
    {
        ArgumentNullException.ThrowIfNull(woerter);
        ArgumentNullException.ThrowIfNull(felder);
        var norm = felder.Select(Normalisieren).ToList();
        return woerter.All(w => Fachbegriffe.Suchformen(w).Any(form => norm.Any(f => f.Contains(form, StringComparison.Ordinal))));
    }

    /// <summary>Sind zwei Bezeichnungen in Vergleichsform gleich („PE 1000“ = „pe1000“)?</summary>
    public static bool Gleich(string? a, string? b) => Normalisieren(a) is { Length: > 0 } x && x == Normalisieren(b);

    /// <summary>LIKE-Muster „enthält“ für ein Suchwort; <c>%</c>, <c>_</c> und <c>\</c> sind mit <c>\</c> maskiert.</summary>
    public static string Muster(string wort)
    {
        ArgumentNullException.ThrowIfNull(wort);
        return "%" + wort.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
    }

    /// <summary>Leerraum um ein Malzeichen zwischen zwei Zahlen („40 × 40“).</summary>
    [GeneratedRegex(@"(?<=\d)\s*[xX\u00D7]\s*(?=[\d\u00D8\u00F8\u2300\u2205])")]
    private static partial Regex Mass();

    /// <summary>Leerraum, Strichpunkt oder ein Komma, das nicht zwischen Ziffern steht.</summary>
    [GeneratedRegex(@"[\s;]+|,(?!\d)|(?<!\d),")]
    private static partial Regex Trenner();
}

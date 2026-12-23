using System.Text.RegularExpressions;

namespace TwErp.Partner.Domain;

/// <summary>
/// Ähnlichkeit zweier Namensschlüssel über gemeinsame Dreiergruppen, 0 bis 1, wie sie die Datenbank rechnet. Verschiedene Zahlen im Namen
/// („Demokunde 10001“ und „10002“) heißen verschiedene Firmen, so ähnlich der Rest ist.
/// </summary>
internal static partial class Aehnlichkeit
{
    public static double Zwischen(string a, string b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Length == 0 || b.Length == 0)
        {
            return 0;
        }
        if (a == b)
        {
            return 1;
        }
        return Zahlen(a) != Zahlen(b) ? 0 : Zwischen(Gruppen(a), Gruppen(b));
    }

    public static double Zwischen(IReadOnlySet<string> a, IReadOnlySet<string> b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var gemeinsam = a.Count <= b.Count ? a.Count(b.Contains) : b.Count(a.Contains);
        return gemeinsam == 0 ? 0 : (double)gemeinsam / (a.Count + b.Count - gemeinsam);
    }

    public static IReadOnlySet<string> Gruppen(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var t = $"  {s} ";
        return Enumerable.Range(0, t.Length - 2).Select(i => t.Substring(i, 3)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Ziffernfolgen des Schlüssels in ihrer Reihenfolge.</summary>
    public static string Zahlen(string s) => string.Join(' ', Ziffern().Matches(s).Select(m => m.Value));

    [GeneratedRegex("[0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Ziffern();
}

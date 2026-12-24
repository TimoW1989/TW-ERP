using System.Globalization;
using System.Text.RegularExpressions;
using TwErp.Kernel.Suche;

namespace TwErp.Material.Domain;

/// <summary>
/// Maße in der Eingabe einer Artikelsuche: „PE 1000 schwarz 20 mm“ nennt die Dicke 20, „2050x1020“ ein Format. Sie ändern nur die Reihenfolge der Treffer,
/// nie, was gefunden wird.
/// </summary>
public sealed partial record Suchmasse(IReadOnlyList<decimal> Dicken, IReadOnlyList<(decimal Laenge, decimal Breite)> Formate)
{
    public bool Leer => Dicken.Count == 0 && Formate.Count == 0;

    /// <param name="werkstoffe">Nummern und Namen der Werkstoffe: Die Zahl in „PE 1000“ oder „PA 6“ ist keine Dicke.</param>
    public static Suchmasse Lies(string? eingabe, IEnumerable<string?> werkstoffe)
    {
        var namen = werkstoffe.Select(Suchtext.Normalisieren).ToHashSet(StringComparer.Ordinal);
        List<decimal> dicken = [];
        List<(decimal, decimal)> formate = [];
        var vorher = "";
        foreach (var wort in Suchtext.Zerlegt(eingabe))
        {
            if (Mass().Match(wort) is { Success: true } m && Zahl(m.Groups[1].Value) is { } erste)
            {
                if (!m.Groups[2].Success)
                {
                    if (!namen.Contains(vorher + wort))
                    {
                        dicken.Add(erste);
                    }
                }
                else if (Zahl(m.Groups[2].Value) is { } zweite)
                {
                    formate.Add((erste, zweite));
                }
            }
            vorher = wort;
        }
        return new([.. dicken.Distinct()], [.. formate.Distinct()]);
    }

    private static decimal? Zahl(string text) => decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var zahl) ? zahl : null;

    [GeneratedRegex(@"^([0-9]+(?:\.[0-9]+)?)(?:x([0-9]+(?:\.[0-9]+)?))?(?:mm)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Mass();
}

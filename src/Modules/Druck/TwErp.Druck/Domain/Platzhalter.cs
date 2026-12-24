using System.Text.RegularExpressions;
using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

/// <summary>Platzhalter in Textbausteinen: fester Katalog, keine Ausdrücke. Ersetzt wird genau einmal, ein Wert mit Klammern bleibt Text.</summary>
internal static partial class Platzhalter
{
    public const string Ansprechpartner = "Ansprechpartner";
    public const string Kundenreferenz = "Kundenreferenz";
    public const string GueltigBis = "GueltigBis";

    public static IReadOnlyList<string> Alle { get; } = [Ansprechpartner, Kundenreferenz, GueltigBis];

    /// <summary>Meldung bei unbekanntem Platzhalter; sonst stünde die Klammer im Beleg.</summary>
    public static string? Pruefe(string text)
    {
        var unbekannt = Muster().Matches(text).Select(m => m.Groups[1].Value).Where(n => !Alle.Contains(n)).Distinct().ToList();
        return unbekannt.Count == 0 ? null : $"Unbekannter Platzhalter {{{unbekannt[0]}}}. Es gibt {string.Join(", ", Alle.Select(a => $"{{{a}}}"))}.";
    }

    /// <summary>Text mit Werten; Zeilen mit einem fehlenden Wert entfallen und der Platzhalter wird gemeldet.</summary>
    public static (string Text, IReadOnlyList<string> Fehlend) Fuellen(string text, Belegtextwerte werte, Belegsprache sprache)
    {
        string? Wert(string name) => name switch
        {
            Ansprechpartner => Briefkopfregeln.Leer(werte.Ansprechpartner),
            Kundenreferenz => Briefkopfregeln.Leer(werte.Kundenreferenz),
            GueltigBis => werte.GueltigBis is { } d ? Belegsatz.Datum(d, sprache) : null,
            _ => "{" + name + "}",
        };

        var fehlend = new List<string>();
        var zeilen = new List<string>();
        foreach (var zeile in text.Split('\n'))
        {
            var fehlt = Muster().Matches(zeile).Select(m => m.Groups[1].Value).Where(n => Wert(n) is null).ToList();
            fehlend.AddRange(fehlt);
            if (fehlt.Count == 0)
            {
                // Endet der Wert mit einem Punkt („Telefon 24.12.“), bringt er den des Satzes schon mit.
                zeilen.Add(Muster().Replace(zeile, m => Wert(m.Groups[1].Value) is var w && w!.EndsWith('.') && m.Index + m.Length < zeile.Length && zeile[m.Index + m.Length] == '.' ? w[..^1] : w!));
            }
        }
        return (string.Join('\n', zeilen).Trim('\n'), [.. fehlend.Distinct()]);
    }

    [GeneratedRegex(@"\{([^{}\n]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Muster();
}

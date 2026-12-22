using System.Text;

namespace TwErp.Material.Domain;

/// <summary>
/// Werkstoff, wie er auf der Zeichnung steht: „C45 (1.0503)“, „42CrMo4+QT“, „EN AW-6082 T6“, „PE 1000 natur“. Verglichen werden die
/// Bestandteile (Buchstaben und Ziffern, groß) mit den Namen im Stamm; was übrig bleibt, ist der Zustand (QT, T6, natur). Ein
/// Treffer ist ein Vorschlag, keine Zuordnung.
/// </summary>
public static class Werkstofftext
{
    public const int MaxLaenge = 100;

    /// <summary>So viele Vorschläge höchstens.</summary>
    public const int Vorschlagszahl = 3;

    /// <summary>Normzusätze ohne eigene Aussage; sie zählen nicht zum Zustand.</summary>
    private static readonly HashSet<string> Beiwerk = ["EN", "DIN", "ISO", "WNR", "NR", "W"];

    /// <summary>Bestandteile in Großschrift: „42CrMo4+QT“ → 42CRMO4, QT.</summary>
    public static IReadOnlyList<string> Teile(string? text)
    {
        var teile = new List<string>();
        var teil = new StringBuilder();
        foreach (var c in (text ?? "") + " ")
        {
            if (char.IsLetterOrDigit(c))
            {
                teil.Append(char.ToUpperInvariant(c));
            }
            else if (teil.Length > 0)
            {
                teile.Add(teil.ToString());
                teil.Clear();
            }
        }
        return teile;
    }

    /// <summary>Dieselbe Angabe in anderer Schreibweise („PE 1000“ = „pe1000“)?</summary>
    public static bool Gleich(string? a, string? b) => string.Concat(Teile(a)) is { Length: > 0 } x && x == string.Concat(Teile(b));

    /// <summary>
    /// Zustand laut Text („QT“, „T6“), wenn der Text einen der <paramref name="namen"/> vollständig nennt; null, wenn er diesen
    /// Werkstoff nicht nennt.
    /// </summary>
    public static string? Zustand(string? text, IEnumerable<string?> namen) => Abgleich(text, namen) is { Laenge: > 0 } t ? t.Uebrig : null;

    /// <summary>
    /// Passende Werkstoffe, der längste genannte Name zuerst. Nennt der Text keinen vollständig, kommen ähnliche („S235“ → S235JR,
    /// „C45E“ → C45).
    /// </summary>
    public static IReadOnlyList<T> Vorschlagen<T>(string? text, IEnumerable<T> stamm, Func<T, IEnumerable<string?>> namen)
    {
        ArgumentNullException.ThrowIfNull(stamm);
        ArgumentNullException.ThrowIfNull(namen);
        var alle = stamm.ToList();
        var genannt = alle.Select(w => (Werkstoff: w, Abgleich(text, namen(w)).Laenge)).Where(x => x.Laenge > 0).OrderByDescending(x => x.Laenge).Select(x => x.Werkstoff).ToList();
        if (genannt.Count == 0)
        {
            var teile = Teile(text);
            genannt = [.. alle.Where(w => namen(w).Any(n => Aehnlich(teile, string.Concat(Teile(n)))))];
        }
        return [.. genannt.Take(Vorschlagszahl)];
    }

    private static (int Laenge, string Uebrig) Abgleich(string? text, IEnumerable<string?> namen)
    {
        ArgumentNullException.ThrowIfNull(namen);
        var teile = Teile(text);
        var genannt = new bool[teile.Count];
        var laenge = 0;
        foreach (var name in namen.Select(n => string.Concat(Teile(n))).Where(Kennzeichnend))
        {
            for (var von = 0; von < teile.Count; von++)
            {
                var bisher = "";
                for (var bis = von; bis < teile.Count && bisher.Length < name.Length; bis++)
                {
                    bisher += teile[bis];
                    if (bisher == name)
                    {
                        Array.Fill(genannt, true, von, bis - von + 1);
                        laenge = Math.Max(laenge, name.Length);
                    }
                }
            }
        }
        return (laenge, string.Join(' ', teile.Where((t, i) => !genannt[i] && !Beiwerk.Contains(t))));
    }

    /// <summary>Kurzzeichen (PP-H, POM-C) und Namen mit Ziffer; „Baustahl“ steht auf Zeichnungen vieler Sorten und bestimmt keine.</summary>
    private static bool Kennzeichnend(string name) => name.Length >= 2 && (name.Length <= 5 || name.Any(char.IsDigit));

    /// <summary>Nur Bestandteile mit Ziffer zählen, sonst passte „Stahl“ zu allem.</summary>
    private static bool Aehnlich(IReadOnlyList<string> teile, string name) =>
        teile.Any(t => t.Any(char.IsDigit) && ((name.Length >= 3 && name.Any(char.IsDigit) && t.StartsWith(name, StringComparison.Ordinal))
            || (t.Length >= 3 && name.StartsWith(t, StringComparison.Ordinal))
            || (t.Length >= 4 && name.Contains(t, StringComparison.Ordinal))));
}

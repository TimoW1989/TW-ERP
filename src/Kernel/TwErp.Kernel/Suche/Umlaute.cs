using System.Text.RegularExpressions;

namespace TwErp.Kernel.Suche;

/// <summary>
/// Umlaute und ihre Umschrift. In der Suche sind beide Schreibweisen gleich: „fraeser“ findet „Fräser“, „straße“ findet „Strasse“. Aufgefächert wird das Suchwort,
/// nicht der gespeicherte Text; Suchspalten und Indizes bleiben, wie sie sind. Im Browser: <c>web/src/lib/suche.ts</c>.
/// </summary>
public static partial class Umlaute
{
    /// <summary>Bis so viele Fundstellen im Wort jede Mischung, darüber nur noch jede Art einheitlich: höchstens acht Formen.</summary>
    private const int MischenBis = 3;

    /// <summary>Umschrift eines kleinen Umlauts oder des ß; null bei jedem anderen Zeichen.</summary>
    public static string? Umschrift(char zeichen) => zeichen switch { 'ä' => "ae", 'ö' => "oe", 'ü' => "ue", 'ß' => "ss", _ => null };

    /// <summary>Das Suchwort (aus <see cref="Suchtext.Woerter"/>), wie es getippt ist, dahinter seine anderen Schreibweisen.</summary>
    public static IReadOnlyList<string> Schreibweisen(string wort)
    {
        ArgumentNullException.ThrowIfNull(wort);
        var stellen = Stelle().Matches(wort);
        if (stellen.Count == 0)
        {
            return [wort];
        }
        IEnumerable<string> formen;
        if (stellen.Count <= MischenBis)
        {
            formen = Enumerable.Range(0, 1 << stellen.Count).Select(auswahl => Ersetzt(wort, (_, i) => (auswahl & (1 << i)) != 0));
        }
        else
        {
            formen = Enumerable.Range(0, 4).Select(auswahl => Ersetzt(wort, (kurz, _) => (auswahl & (kurz == "ß" ? 1 : 2)) != 0));
        }
        return [.. formen.Prepend(wort).Distinct(StringComparer.Ordinal)];
    }

    private static string Ersetzt(string wort, Func<string, int, bool> umlaut)
    {
        var i = 0;
        return Stelle().Replace(wort, m =>
        {
            var kurz = m.Value switch { "ae" => "ä", "oe" => "ö", "ue" => "ü", "ss" => "ß", var k => k };
            return umlaut(kurz, i++) ? kurz : Umschrift(kurz[0])!;
        });
    }

    /// <summary>„ue“ ist in „bauer“, „neue“ und „quer“ kein ü; ein ß steht nur nach einem Vokal.</summary>
    [GeneratedRegex("[äöüß]|ae|oe|(?<![aeq])ue|(?<=[aeiouyäöü])ss")]
    private static partial Regex Stelle();
}

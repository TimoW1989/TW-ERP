using System.Text.RegularExpressions;

namespace TwErp.Kernel.Suche;

/// <summary>
/// Umlaute und ihre Umschrift. In der Suche sind beide Schreibweisen gleich: „fraeser“ findet „Fräser“, „straße“ findet „Strasse“. Aufgefächert wird das Suchwort,
/// nicht der gespeicherte Text; Suchspalten und Indizes bleiben, wie sie sind. Im Browser: <c>web/src/lib/suche.ts</c>.
/// </summary>
public static partial class Umlaute
{
    /// <summary>Bis so viele Fundstellen im Wort jede Mischung, darüber eine Auswahl (<see cref="Auswahl"/>): höchstens acht Formen.</summary>
    private const int MischenBis = 3;

    private const int HoechstensFormen = 8;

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
        var formen = stellen.Count <= MischenBis
            ? Enumerable.Range(0, 1 << stellen.Count).Select(auswahl => Ersetzt(wort, (_, i) => (auswahl & (1 << i)) != 0))
            : Auswahl(wort, stellen.Count(m => Kurz(m.Value) == "ß"));
        // Ein getippter zusammengesetzter Umlaut (u und Trema, etwa aus einem Dateinamen) ist eine weitere Schreibweise.
        return [.. formen.Prepend(wort).Distinct(StringComparer.Ordinal).Take(wort.Contains(Trema, StringComparison.Ordinal) ? HoechstensFormen + 1 : HoechstensFormen)];
    }

    /// <summary>
    /// Umlaute einheitlich, das ß auch nur an der ersten oder letzten Stelle: „Großflächenschlüssel“, „Schlüsselgröße“. Die wahrscheinlichste Form steht vorn.
    /// </summary>
    private static IEnumerable<string> Auswahl(string wort, int scharfe)
    {
        Func<int, bool>[] mitUmlaut = [i => i == 0, i => i == scharfe - 1, _ => false, _ => true];
        Func<int, bool>[] umschrift = [_ => false, _ => true, i => i == 0, i => i == scharfe - 1];
        return [.. mitUmlaut.Select(ss => Form(true, ss)), .. umschrift.Select(ss => Form(false, ss))];

        string Form(bool umlaut, Func<int, bool> scharf)
        {
            var i = 0;
            return Ersetzt(wort, (kurz, _) => kurz == "ß" ? scharf(i++) : umlaut);
        }
    }

    private static string Ersetzt(string wort, Func<string, int, bool> umlaut)
    {
        var i = 0;
        return Stelle().Replace(wort, m =>
        {
            var kurz = Kurz(m.Value);
            return umlaut(kurz, i++) ? kurz : Umschrift(kurz[0])!;
        });
    }

    private const char Trema = '\u0308';

    private static string Kurz(string stelle) => stelle switch { "ae" or "a\u0308" => "ä", "oe" or "o\u0308" => "ö", "ue" or "u\u0308" => "ü", "ss" => "ß", _ => stelle };

    /// <summary>„ue“ ist in „bauer“, „neue“ und „quer“ kein ü, vor einem b aber doch („geuebt“, „Teileuebersicht“); ein ß steht nur nach einem Vokal.</summary>
    [GeneratedRegex("[äöüß]|[aou]\u0308|ae|oe|(?<![aeq])ue|(?<=[ae])ue(?=b)|(?<=[aeiouyäöü]|\u0308)ss")]
    private static partial Regex Stelle();
}

namespace TwErp.Kernel.Suche;

/// <summary>
/// Fachwörter, die anders heißen als ihr gespeicherter Schlüsselwert, und Wörter, die in der Suche dasselbe bedeuten. Gespeichert bleibt
/// „Rezyklat“ (Datenbank, API, Protokoll), Menschen lesen „Regenerat“. Im Browser: <c>web/src/lib/einordnung.ts</c> und <c>suche.ts</c>.
/// </summary>
public static class Fachbegriffe
{
    /// <summary>So viele Buchstaben muss ein angefangenes Suchwort haben, damit es auch das andere Wort findet.</summary>
    private const int AnfangMinLaenge = 4;

    private const string Schluessel = "Rezyklat";

    private const string Wort = "Regenerat";

    private static readonly (string A, string B)[] Gleichbedeutend = [("rezyklat", "regenerat")];

    /// <summary>Text zum Schlüsselwert „Rezyklat“; andere Werte (Neuware, Mahlgut) heißen, wie sie gespeichert sind.</summary>
    public static string? Anzeige(string? wert) => wert == Schluessel ? Wort : wert;

    /// <summary>Das Suchwort (aus <see cref="Suchtext.Woerter"/>) und alles, was dasselbe bedeutet: „rezyklatanteil“ sucht auch „regeneratanteil“, „rege“ auch „rezyklat“, „fraeser“ auch „fräser“ (<see cref="Umlaute"/>).</summary>
    public static IReadOnlyList<string> Suchformen(string wort) => [.. MitAnderemWort(wort).SelectMany(Umlaute.Schreibweisen)];

    private static IReadOnlyList<string> MitAnderemWort(string wort)
    {
        ArgumentNullException.ThrowIfNull(wort);
        foreach (var (a, b) in Gleichbedeutend)
        {
            if ((Andere(wort, a, b) ?? Andere(wort, b, a)) is { } andere)
            {
                return [wort, andere];
            }
        }
        return [wort];

        static string? Andere(string wort, string von, string nach) =>
            wort.Contains(von, StringComparison.Ordinal) ? wort.Replace(von, nach, StringComparison.Ordinal)
            : wort.Length >= AnfangMinLaenge && von.StartsWith(wort, StringComparison.Ordinal) ? nach : null;
    }
}

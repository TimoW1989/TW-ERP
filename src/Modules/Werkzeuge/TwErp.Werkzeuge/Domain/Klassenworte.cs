using System.Text.RegularExpressions;

namespace TwErp.Werkzeuge.Domain;

/// <param name="Klasse">Eindeutig erkannt, sonst null.</param>
/// <param name="Vorschlaege">Was gemeint sein kann, wenn nicht eindeutig; leer = unbekannt.</param>
public sealed record Klassentreffer(Werkzeugklasse? Klasse, IReadOnlyList<Werkzeugklasse> Vorschlaege);

/// <summary>Übliche Wörter der Werkstatt und der Händler für die mitgelieferten Klassen. Passt ein Wort zu mehreren, entscheidet der Benutzer; geraten wird nie.</summary>
public static partial class Klassenworte
{
    private static readonly (string[] Klassen, string[] Worte)[] Worte =
    [
        (["SCHAFTFRAESER"], ["Fingerfräser", "Kugelfräser", "Radiusfräser", "Torusfräser", "Langlochfräser", "Nutenfräser", "End mill"]),
        (["PLANFRAESER"], ["Planmesserkopf", "Messerkopf", "Face mill"]),
        (["SCHAFTFRAESER", "PLANFRAESER"], ["Fräser", "Schruppfräser", "Schlichtfräser", "Eckfräser", "Walzenstirnfräser", "Milling cutter"]),
        (["PLANFRAESER", "SCHAFTFRAESER", "TRAEGER"], ["Wendeplattenfräser"]),
        (["BOHRER"], ["Spiralbohrer", "Zentrierbohrer", "Anbohrer", "NC-Anbohrer", "Tieflochbohrer", "Stufenbohrer", "Drill", "Twist drill"]),
        (["BOHRER", "TRAEGER"], ["Wendeplattenbohrer"]),
        (["GEWINDEWERKZEUG"], ["Gewindebohrer", "Maschinengewindebohrer", "Gewindefräser", "Gewindeformer", "Gewindefurcher", "Tap"]),
        (["REIBAHLE"], ["Maschinenreibahle", "Reamer"]),
        (["WENDESCHNEIDPLATTE"], ["Wendeplatte", "Schneidplatte", "WSP", "Insert"]),
        (["TRAEGER", "DREHHALTER"], ["Plattenhalter", "Bohrstange"]),
        (["DREHHALTER"], ["Klemmhalter", "Drehmeißel", "Drehstahlhalter"]),
        (["HALTER"], ["Werkzeughalter", "Werkzeugaufnahme", "Aufnahme", "Spannfutter", "Schrumpffutter", "Spannzangenfutter", "Hydrodehnspannfutter", "Bohrfutter", "Aufsteckdorn", "Tool holder"]),
        (["ZWISCHENSTUECK"], ["Reduzierhülse", "Collet"]),
        (["SAEGEBLATT"], ["Kreissägeblatt", "Bandsägeblatt", "Saw blade"]),
        (["MESSER", "WENDESCHNEIDPLATTE"], ["Wendemesser"]),
    ];

    /// <summary>Werkstoff der Schneide: „VHM-Bohrer“ und „Bohrer HSS“ sind Bohrer.</summary>
    private static readonly HashSet<string> Zusatz = ["vhm", "hss", "hsse", "hm", "pkd", "cbn", "hartmetall", "vollhartmetall"];

    private static readonly Dictionary<string, string[]> Nach = Worte.SelectMany(w => w.Worte.Select(t => (Wort: Form(t), w.Klassen))).ToDictionary(x => x.Wort, x => x.Klassen, StringComparer.Ordinal);

    /// <summary>Der ganze Text entscheidet: Schlüssel, Bezeichnung, eines ihrer Wörter oder ein übliches. Ein Wort mitten im Text ist nur ein Vorschlag: „Ersatzteil für Bohrer“ ist keiner.</summary>
    public static Klassentreffer Finden(string? text, IReadOnlyList<Werkzeugklasse> klassen)
    {
        ArgumentNullException.ThrowIfNull(klassen);
        var offen = klassen.Where(k => !k.Gesperrt).ToList();
        var treffer = Ganz(Form(text ?? ""), offen);
        if (treffer.Count == 0)
        {
            treffer = [.. Trenner().Split(text ?? "").SelectMany(t => Ganz(Form(t), offen)).Distinct().Take(5)];
            return new(null, treffer);
        }
        return treffer.Count == 1 ? new(treffer[0], []) : new(null, treffer);
    }

    private static List<Werkzeugklasse> Ganz(string wort, List<Werkzeugklasse> offen)
    {
        if (wort.Length == 0)
        {
            return [];
        }
        if (offen.Find(k => Form(k.Schluessel) == wort || Form(k.Bezeichnung) == wort) is { } genau)
        {
            return [genau];
        }
        // Mehrzahl: „Wendeplatten“, „Reibahlen“.
        var formen = new[] { wort, wort.EndsWith('n') ? wort[..^1] : wort };
        var teile = offen.Where(k => k.Bezeichnung.Split(',').Any(t => formen.Contains(Form(t), StringComparer.Ordinal))).ToList();
        return teile.Count > 0 ? teile : formen.Select(f => Nach.GetValueOrDefault(f)).FirstOrDefault(s => s is not null) is { } schluessel ? [.. schluessel.Select(s => offen.Find(k => k.Schluessel == s)).OfType<Werkzeugklasse>()] : [];
    }

    /// <summary>Klein, ohne Zeichen, Umlaute ausgeschrieben, ohne Zusatz; besteht der Text nur aus Zusätzen, ist er leer.</summary>
    internal static string Form(string text) => string.Concat(Zeichen().Split(text.ToLowerInvariant()).Where(t => !Zusatz.Contains(t)))
        .Replace("ä", "ae", StringComparison.Ordinal).Replace("ö", "oe", StringComparison.Ordinal).Replace("ü", "ue", StringComparison.Ordinal).Replace("ß", "ss", StringComparison.Ordinal);

    [GeneratedRegex(@"[^\p{L}\p{N}]+", RegexOptions.CultureInvariant)]
    private static partial Regex Zeichen();

    [GeneratedRegex(@"[\s,;/()]+", RegexOptions.CultureInvariant)]
    private static partial Regex Trenner();
}

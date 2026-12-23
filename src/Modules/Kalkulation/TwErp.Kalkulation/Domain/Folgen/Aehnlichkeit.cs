using System.Globalization;
using System.Text.RegularExpressions;

namespace TwErp.Kalkulation.Domain.Folgen;

/// <summary>Woran sich zwei Teile vergleichen lassen; was fehlt, zählt weder dafür noch dagegen.</summary>
/// <param name="Werkstoffe">Werkstoffnummern und die Angabe der Zeichnung; eine Übereinstimmung genügt.</param>
/// <param name="Verfahren">Vorlage des Artikels, z. B. <c>drehteil</c>.</param>
/// <param name="Masse">Maße in mm, Reihenfolge gleichgültig.</param>
public sealed record Teilmerkmale(string? Kunde, IReadOnlyList<string> Werkstoffe, string? Zerspanungsgruppe, string? Verfahren, decimal? GewichtKg, IReadOnlyList<decimal> Masse);

/// <param name="Punkte">0 bis 100.</param>
/// <param name="Gruende">Was übereinstimmt oder ähnlich ist, das Gewichtigste zuerst; daraus ergeben sich die Punkte.</param>
public sealed record Aehnlichkeitswert(int Punkte, IReadOnlyList<string> Gruende);

/// <summary>
/// Wie gut die Arbeitsgänge eines kalkulierten Teils zu einem neuen passen: Verfahren und Werkstoff bestimmen die Arbeitsgänge (je 30), Maße und Gewicht die
/// Zeiten (je 15), derselbe Kunde die Gepflogenheiten (10). Feste Regeln, keine Statistik: Jeder Punkt steht als Grund daneben.
/// </summary>
public static partial class Aehnlichkeit
{
    public const int Verfahrenspunkte = 30;
    public const int Werkstoffpunkte = 30;

    /// <summary>Anderer Werkstoff, der sich gleich zerspant.</summary>
    public const int Gruppenpunkte = 15;
    public const int Masspunkte = 15;
    public const int Gewichtspunkte = 15;
    public const int Kundenpunkte = 10;

    /// <summary>Darunter ist ein Teil kein Vorschlag: Verfahren oder Werkstoff allein mit etwas Beiwerk reicht, der Kunde allein nicht.</summary>
    public const int Mindestpunkte = 30;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static Aehnlichkeitswert Vergleiche(Teilmerkmale gesucht, Teilmerkmale anderes)
    {
        ArgumentNullException.ThrowIfNull(gesucht);
        ArgumentNullException.ThrowIfNull(anderes);
        var punkte = 0;
        List<string> gruende = [];
        void Zaehle(int p, string grund)
        {
            if (p > 0)
            {
                punkte += p;
                gruende.Add(grund);
            }
        }
        if (gesucht.Verfahren is { Length: > 0 } v && string.Equals(v, anderes.Verfahren, StringComparison.OrdinalIgnoreCase))
        {
            Zaehle(Verfahrenspunkte, "gleiches Verfahren");
        }
        var stoffe = gesucht.Werkstoffe.SelectMany(Werkstoffnamen).ToHashSet(StringComparer.Ordinal);
        if (anderes.Werkstoffe.FirstOrDefault(w => Werkstoffnamen(w).Any(stoffe.Contains)) is { } werkstoff)
        {
            Zaehle(Werkstoffpunkte, $"Werkstoff {werkstoff}");
        }
        else if (gesucht.Zerspanungsgruppe is { Length: > 0 } g && g == anderes.Zerspanungsgruppe)
        {
            Zaehle(Gruppenpunkte, $"Werkstoffgruppe {g}");
        }
        if (Massverhaeltnis(gesucht.Masse, anderes.Masse) is { } mass)
        {
            Zaehle(Anteil(Masspunkte, mass), mass == 1m ? "gleiche Maße" : $"ähnliche Maße ({string.Join(" × ", anderes.Masse.Select(m => m.ToString("0.##", De)))})");
        }
        if (gesucht.GewichtKg is > 0 and var a && anderes.GewichtKg is > 0 and var b)
        {
            Zaehle(Anteil(Gewichtspunkte, Verhaeltnis(a, b)), a == b ? "gleiches Gewicht" : $"ähnliches Gewicht ({b.ToString("0.###", De)} kg)");
        }
        if (gesucht.Kunde is { Length: > 0 } k && anderes.Kunde is { } ak && Schluessel(k) == Schluessel(ak))
        {
            Zaehle(Kundenpunkte, "gleicher Kunde");
        }
        return new(punkte, gruende);
    }

    /// <summary>Maße aus einer Bezeichnung: „Distanzbuchse Ø40 × 25“ → 40, 25. Zahlen ohne Ø oder × davor oder dahinter („Halter 3“) zählen nicht.</summary>
    public static IReadOnlyList<decimal> MasseAus(string? bezeichnung)
    {
        // Gewinde und Toleranzen sind keine Außenmaße.
        var text = bezeichnung ?? "";
        return [.. Massangabe().Matches(text).SelectMany(m => Zahl().Matches(m.Value))
            .Select(z => decimal.TryParse(Tausender().Replace(z.Value, "$1$2").Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) ? d : 0m).Where(d => d is > 0 and < 100_000).Take(3)];
    }

    /// <summary>Schlechtestes Verhältnis der der Größe nach geordneten Maße; null ohne Maße oder bei verschiedener Anzahl.</summary>
    private static decimal? Massverhaeltnis(IReadOnlyList<decimal> a, IReadOnlyList<decimal> b) =>
        a.Count == 0 || a.Count != b.Count || a.Concat(b).Any(m => m <= 0) ? null : a.OrderDescending().Zip(b.OrderDescending(), Verhaeltnis).Min();

    private static decimal Verhaeltnis(decimal a, decimal b) => Math.Min(a, b) / Math.Max(a, b);

    /// <summary>Volle Punkte bei Gleichheit, keine mehr ab dem Doppelten bzw. der Hälfte.</summary>
    private static int Anteil(int voll, decimal verhaeltnis) => verhaeltnis <= 0.5m ? 0 : (int)Math.Ceiling(voll * ((verhaeltnis * 2m) - 1m));

    /// <summary>
    /// Namen, unter denen ein Werkstoff in der Angabe steht: „C45 (1.0503)“ → C45 und 1.0503, „PE 1000 natur“ → PE1000, „42CrMo4+QT“ → 42CRMO4. Ein Name hat Buchstaben und
    /// Ziffern oder ist eine Werkstoffnummer; Zustand und Farbe allein („T6“, „natur“) zählen nicht.
    /// </summary>
    private static IEnumerable<string> Werkstoffnamen(string angabe)
    {
        var teile = angabe.Split([' ', '(', ')', ',', ';', '/', '+'], StringSplitOptions.RemoveEmptyEntries);
        return teile.Concat(teile.Zip(teile.Skip(1), (a, b) => a + b)).Where(t => Werkstoffnummer().IsMatch(t) || (t.Length > 2 && t.Any(char.IsAsciiDigit) && t.Any(char.IsLetter))).Select(Schluessel);
    }

    private static string Schluessel(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    [GeneratedRegex(@"(?:[Øø⌀]\s*\d+(?:[.,]\d+)?(?:\s*[×xX]\s*\d+(?:[.,]\d+)?){0,2})|(?:(?<![\w.,])\d+(?:[.,]\d+)?(?:\s*[×xX]\s*\d+(?:[.,]\d+)?){1,2})")]
    private static partial Regex Massangabe();

    [GeneratedRegex(@"^\d\.\d{4}$")]
    private static partial Regex Werkstoffnummer();

    /// <summary>„2.000 × 1.000“ sind Meter, keine Millimeter: Der Punkt trennt hier Tausender wie überall.</summary>
    [GeneratedRegex(@"^([1-9]\d{0,2})\.(\d{3})$")]
    private static partial Regex Tausender();

    [GeneratedRegex(@"\d+(?:[.,]\d+)?")]
    private static partial Regex Zahl();
}

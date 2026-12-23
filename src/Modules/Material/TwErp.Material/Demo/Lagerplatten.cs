using TwErp.Material.Domain;
using TwErp.Material.Persistenz;

namespace TwErp.Material.Demo;

/// <summary>
/// Zusatzpaket „Lagerplatten“ für den Demomandanten: marktübliche gehobelte Kunststoffplatten in zwei Formaten, neutral benannt. Statt jeder
/// Platte steht hier je Werkstoff, Sorte und Farbe, welche Dicken es gibt.
/// </summary>
internal static class Lagerplatten
{
    /// <summary>Übliche Dicken in mm; ein Bereich „6 bis 80“ meint alle dieser Reihe dazwischen.</summary>
    private static readonly decimal[] Dickenreihe = [6m, 8m, 10m, 12m, 15m, 20m, 25m, 30m, 35m, 40m, 50m, 60m, 70m, 80m, 100m];

    private const string Rein = "REIN";
    private const string Leitfaehig = "REIN elektrisch leitfähig";
    private const string Gemischt = "PE-GEMISCHT";

    /// <summary>
    /// Regenerat aus PE 1000 und PE 500. ANNAHME, kein gesicherter Wert: Das Mischungsverhältnis ist nicht bekannt, 0,94 g/cm³ ist die Mitte
    /// zwischen PE 1000 (0,93) und PE 500 (0,95). Mehr als rund 1 % daneben kann sie bei keinem Verhältnis liegen. Darum steht es auch im Namen.
    /// </summary>
    public static WerkstoffEingabe Mischwerkstoff { get; } =
        new(Gemischt, "PE 1000 und PE 500 gemischt (Dichte angenommen)", "PE 1000/PE 500 gemischt", Werkstoffart.Kunststoff, 0.94m, "KW", null, null);

    /// <summary>Alle Platten einer Farbe: Dicken im kleinen (2050 × 1020) und im großen Format (3050 × 1250).</summary>
    private sealed record Reihe(string Werkstoff, string Sorte, bool Neuware, string Farbe, decimal[] Klein, decimal[] Gross);

    private static decimal[] Mm(decimal von, decimal bis, params decimal[] ohne) => [.. Dickenreihe.Where(d => d >= von && d <= bis && !ohne.Contains(d))];

    private static readonly Reihe[] Reihen =
    [
        new("PE1000", Rein, true, "natur", Mm(6, 100), Mm(6, 80)),
        new("PE1000", Rein, true, "schwarz", Mm(6, 80), Mm(6, 60)),
        new("PE1000", Rein, true, "grün", Mm(6, 80), Mm(6, 60)),
        new("PE1000", Rein, true, "blau", Mm(10, 60, ohne: [12, 35]), Mm(10, 60, ohne: [12, 35])),
        new("PE1000", Leitfaehig, true, "schwarz", Mm(8, 80), []),
        new("PE1000", "Schwarz", false, "schwarz", Mm(6, 100), Mm(6, 80)),
        new("PE1000", "Grün", false, "grün", Mm(6, 80), Mm(6, 80)),
        new(Gemischt, "Confetti-Bunt", false, "bunt", Mm(10, 80), Mm(10, 80)),
        new("PE500", Rein, true, "natur", Mm(6, 100), Mm(6, 80)),
        new("PE500", Rein, true, "schwarz", Mm(10, 100, ohne: 35), Mm(10, 50, ohne: 35)),
        new("PE500", Rein, true, "grün", Mm(10, 50, ohne: 35), Mm(10, 50, ohne: 35)),
        new("PE500", Rein, true, "blau", Mm(10, 60, ohne: [12, 35]), Mm(10, 60, ohne: [12, 35])),
    ];

    /// <summary>Sorten und Farben, die der Sortenstamm je Werkstoff mindestens braucht.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<SorteEingabe>> Sorten { get; } = Reihen.GroupBy(r => r.Werkstoff).ToDictionary(
        w => w.Key,
        w => (IReadOnlyList<SorteEingabe>)[.. w.GroupBy(r => r.Sorte).Select(s => new SorteEingabe(s.Key, s.First().Neuware, [.. s.Select(r => r.Farbe)]))]);

    /// <summary>
    /// Die Platten ohne Nummer und Bezeichnung: Beides entsteht wie bei der Anlage von Hand, ebenso Gewicht, Chargenpflicht und die
    /// Einordnung aus der Sorte.
    /// </summary>
    public static IReadOnlyList<ArtikelEingabe> Artikel { get; } =
        [.. Reihen.SelectMany(r => r.Klein.Select(d => Platte(r, d, 2050m, 1020m)).Concat(r.Gross.Select(d => Platte(r, d, 3050m, 1250m))))];

    private static ArtikelEingabe Platte(Reihe r, decimal dicke, decimal laenge, decimal breite) =>
        new(null, null, null, r.Werkstoff, Halbzeugform.Platte, Mass1: dicke, Laenge: laenge, Breite: breite, Vorlage: "pressplatte", Oberflaeche: Oberflaeche.Gehobelt,
            Farbe: r.Farbe, Sorte: r.Sorte, Basiseinheit: "KG", Lagereinheit: "STK", Verkaufseinheit: "M2");
}

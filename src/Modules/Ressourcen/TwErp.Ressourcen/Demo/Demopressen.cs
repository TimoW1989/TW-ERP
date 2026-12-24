using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Demo;

/// <summary>
/// Zusatzpaket „Pressen“ des Demomandanten. Die Zeiten sind runde, frei erfundene Zahlen zum Ausprobieren und tragen <see cref="Kennzeichen"/>;
/// sie sagen nichts über echte Presszeiten.
/// </summary>
public static class Demopressen
{
    public const string Gruppe = "PRE";
    public const string Werkstoff = "PE1000";
    public const string Kennzeichen = "Beispiel, kein Richtwert";

    public sealed record Demopresse(string Nummer, string Kurz, int Etagen, decimal DickeVonMm, decimal DickeBisMm, int LaengeMm, int BreiteMm)
    {
        public string Bezeichnung => $"Plattenpresse {Kurz} (Beispiel)";

        public string Form => $"Pressform {Kurz} (Beispiel)";
    }

    /// <summary>Formate vor dem Besäumen: Mit 15 mm Rand je Seite gehen die üblichen Lagerformate auf. Über 100 mm nur auf der 4 × 2: Das steht im Dickenbereich der Pressen, nicht im Programm.</summary>
    public static IReadOnlyList<Demopresse> Pressen { get; } =
    [
        new("5101", "12 × 2", 2, 10m, 100m, 12_250, 2_080),
        new("5201", "6 × 2", 2, 10m, 100m, 6_140, 2_080),
        new("5301", "4 × 2", 1, 10m, 200m, 4_140, 2_080),
    ];

    public static IReadOnlyList<Presszeit> Zeiten { get; } =
    [
        new(null, 10m, 50m, 10m, 20m, 10m, 20m, 10m, Kennzeichen),
        new(null, 50.1m, 100m, 10m, 40m, 20m, 40m, 10m, Kennzeichen),
        new("5301", 100.1m, 200m, 10m, 80m, 40m, 80m, 10m, Kennzeichen),
    ];
}

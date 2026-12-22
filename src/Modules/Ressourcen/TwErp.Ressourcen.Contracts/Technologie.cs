namespace TwErp.Ressourcen.Contracts;

/// <summary>
/// Fertigungstechnologie eines Arbeitsplatzes: fester Katalog mit stabiler Kennung. Die Detailkalkulation hat je Technologie
/// eigene Angaben, Elemente und Rechenregeln; Kennungen der Kalkulation müssen hier stehen (Host-Test).
/// </summary>
/// <param name="Kennung">Stabiler Schlüssel, z. B. „drehen“; wird am Arbeitsplatz und im Detail gespeichert.</param>
/// <param name="Bezeichnung">Anzeige, z. B. „Drehen“.</param>
public sealed record Technologie(string Kennung, string Bezeichnung)
{
    /// <summary>Nur Zeitvorgabe, keine Detailkalkulation; steht am Arbeitsplatz immer allein.</summary>
    public const string Sonstige = "sonstige";

    /// <summary>Alle Technologien in der Reihenfolge der Auswahl.</summary>
    public static IReadOnlyList<Technologie> Alle { get; } =
    [
        new("drehen", "Drehen"),
        new("fraesen", "Fräsen"),
        new("bohren", "Bohren"),
        new("saegen", "Sägen"),
        new("hobeln", "Hobeln"),
        new("lasern", "Lasern"),
        new("kanten", "Kanten"),
        new("schweissen", "Schweißen"),
        new("montieren", "Montieren"),
        new("spritzguss", "Spritzguss"),
        new("pulverbeschichten", "Pulverbeschichten"),
        new("plattenpressen", "Plattenpressen"),
        new(Sonstige, "Sonstige"),
    ];

    /// <summary>Technologie zur Kennung oder null.</summary>
    public static Technologie? Finde(string? kennung) => Alle.FirstOrDefault(t => t.Kennung == kennung);
}

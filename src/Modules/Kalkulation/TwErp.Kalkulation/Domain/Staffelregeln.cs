namespace TwErp.Kalkulation.Domain;

/// <summary>Staffelmengen am Kopf (Annahme A3): höchstens zehn, aufsteigend, ohne Dubletten, die Hauptmenge immer dabei.</summary>
public static class Staffelregeln
{
    public const int Hoechstens = 10;

    /// <summary>Mengen der Staffel mit der Hauptmenge, sortiert und eindeutig.</summary>
    public static IReadOnlyList<int> Mengen(int hauptmenge, IEnumerable<int>? staffel) => [.. (staffel ?? []).Append(hauptmenge).Distinct().Order()];

    /// <summary>Einwand gegen die eingegebenen Mengen oder null.</summary>
    public static string? Pruefe(int hauptmenge, IReadOnlyCollection<int>? staffel) =>
        staffel?.Any(m => m is <= 0 or > Rechenkern.Grenzen.Menge) == true ? "Staffelmengen müssen größer 0 sein."
        : Mengen(hauptmenge, staffel).Count > Hoechstens ? $"Höchstens {Hoechstens} Staffelmengen einschließlich der Losgröße."
        : null;
}

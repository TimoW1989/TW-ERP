using System.Globalization;

namespace TwErp.Kalkulation.Domain;

/// <summary>Staffelmengen am Kopf (Annahme A3): höchstens zehn, aufsteigend, ohne Dubletten, die Hauptmenge immer dabei.</summary>
public static class Staffelregeln
{
    public const int Hoechstens = 10;

    /// <summary>Mengen der Staffel mit der Hauptmenge, sortiert und eindeutig.</summary>
    public static IReadOnlyList<int> Mengen(int hauptmenge, IEnumerable<int>? staffel) => [.. (staffel ?? []).Append(hauptmenge).Distinct().Order()];

    /// <summary>Einwand gegen die eingegebenen Mengen oder null.</summary>
    public static string? Pruefe(int hauptmenge, IReadOnlyCollection<int>? staffel) =>
        staffel?.Any(m => m <= 0) == true ? "Staffelmengen müssen größer 0 sein."
        : staffel?.Any(m => m > Rechenkern.Grenzen.Menge) == true ? string.Create(CultureInfo.GetCultureInfo("de-DE"), $"Staffelmengen dürfen höchstens {Rechenkern.Grenzen.Menge:N0} Stück sein.")
        : Mengen(hauptmenge, staffel).Count > Hoechstens ? $"Höchstens {Hoechstens} Staffelmengen einschließlich der Losgröße."
        : null;

    /// <summary>
    /// Einwand gegen Mengen, die jemand ohne Sicht auf die Kosten zu einer gesicherten Kalkulation ansieht, oder null. Erlaubt ist, wofür Rohteil, Rüsten und Einkauf noch passen:
    /// vom Zehntel der kleinsten bis zum Zehnfachen der größten gesicherten Menge. Außerhalb kalkuliert der Kalkulator.
    /// </summary>
    public static string? PruefeAnsicht(int hauptmenge, IReadOnlyCollection<int>? staffel, IReadOnlyCollection<int> gefragt)
    {
        ArgumentNullException.ThrowIfNull(gefragt);
        var gesichert = Mengen(hauptmenge, staffel);
        var (von, bis) = (Math.Max(1, (gesichert[0] + 9) / 10), Math.Min(Rechenkern.Grenzen.Menge, gesichert[^1] * 10L));
        return gefragt.Distinct().Count() > Hoechstens ? $"Höchstens {Hoechstens} Mengen auf einmal."
            : gefragt.Any(m => m < von || m > bis) ? string.Create(CultureInfo.GetCultureInfo("de-DE"), $"Diese Kalkulation nennt Preise für Mengen zwischen {von:N0} und {bis:N0} Stück; für andere beim Kalkulator anfragen.")
            : null;
    }
}

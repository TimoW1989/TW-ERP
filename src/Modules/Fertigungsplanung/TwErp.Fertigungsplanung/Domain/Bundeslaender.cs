namespace TwErp.Fertigungsplanung.Domain;

/// <summary>Die 16 Bundesländer mit amtlichem Kürzel (ISO 3166-2:DE ohne „DE-“).</summary>
public enum Bundesland
{
    BW,
    BY,
    BE,
    BB,
    HB,
    HH,
    HE,
    MV,
    NI,
    NW,
    RP,
    SL,
    SN,
    ST,
    SH,
    TH,
}

/// <summary>Kürzel und Namen der Bundesländer; Auswahl für den Feiertagsvorschlag.</summary>
public static class Bundeslaender
{
    public sealed record Eintrag(string Kuerzel, string Name);

    private static readonly Dictionary<Bundesland, string> Namen = new()
    {
        [Bundesland.BW] = "Baden-Württemberg",
        [Bundesland.BY] = "Bayern",
        [Bundesland.BE] = "Berlin",
        [Bundesland.BB] = "Brandenburg",
        [Bundesland.HB] = "Bremen",
        [Bundesland.HH] = "Hamburg",
        [Bundesland.HE] = "Hessen",
        [Bundesland.MV] = "Mecklenburg-Vorpommern",
        [Bundesland.NI] = "Niedersachsen",
        [Bundesland.NW] = "Nordrhein-Westfalen",
        [Bundesland.RP] = "Rheinland-Pfalz",
        [Bundesland.SL] = "Saarland",
        [Bundesland.SN] = "Sachsen",
        [Bundesland.ST] = "Sachsen-Anhalt",
        [Bundesland.SH] = "Schleswig-Holstein",
        [Bundesland.TH] = "Thüringen",
    };

    /// <summary>Alle Bundesländer, nach Namen sortiert.</summary>
    public static IReadOnlyList<Eintrag> Alle { get; } = [.. Namen.Select(n => new Eintrag(n.Key.ToString(), n.Value)).OrderBy(e => e.Name, StringComparer.Ordinal)];

    public static string Name(Bundesland land) => Namen[land];

    /// <summary>Kürzel wie „BY“ oder „by“ lesen; unbekannt oder Zahl → false.</summary>
    public static bool TryLesen(string? kuerzel, out Bundesland land)
    {
        land = default;
        var k = kuerzel?.Trim().ToUpperInvariant();
        return k is { Length: 2 } && k.All(char.IsAsciiLetterUpper) && Enum.TryParse(k, out land);
    }
}

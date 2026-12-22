namespace TwErp.Partner.Domain;

/// <param name="Kennung">ISO 3166-1 alpha-2.</param>
/// <param name="Sprache">Vorgabe der Belegsprache.</param>
/// <param name="Vorwahl">Landesvorwahl ohne Plus.</param>
internal sealed record Land(string Kennung, string Name, bool Eu, string Sprache, string Vorwahl);

/// <param name="Kennung">ISO 639-1.</param>
internal sealed record Belegsprache(string Kennung, string Name);

/// <summary>Länder und Belegsprachen; fester Katalog, die häufigen zuerst.</summary>
internal static class Laender
{
    public const string Inland = "DE";

    public static IReadOnlyList<Belegsprache> Sprachen { get; } =
        [new("de", "Deutsch"), new("en", "Englisch"), new("fr", "Französisch"), new("nl", "Niederländisch"), new("it", "Italienisch"), new("pl", "Polnisch"), new("cs", "Tschechisch")];

    public static IReadOnlyList<string> Waehrungen { get; } = ["EUR", "CHF", "GBP", "USD", "PLN", "CZK", "DKK", "SEK", "NOK", "HUF"];

    public static IReadOnlyList<Land> Alle { get; } =
    [
        new("DE", "Deutschland", true, "de", "49"),
        new("AT", "Österreich", true, "de", "43"),
        new("CH", "Schweiz", false, "de", "41"),
        new("BE", "Belgien", true, "nl", "32"),
        new("BG", "Bulgarien", true, "en", "359"),
        new("CN", "China", false, "en", "86"),
        new("DK", "Dänemark", true, "en", "45"),
        new("EE", "Estland", true, "en", "372"),
        new("FI", "Finnland", true, "en", "358"),
        new("FR", "Frankreich", true, "fr", "33"),
        new("GR", "Griechenland", true, "en", "30"),
        new("GB", "Großbritannien", false, "en", "44"),
        new("IE", "Irland", true, "en", "353"),
        new("IT", "Italien", true, "it", "39"),
        new("HR", "Kroatien", true, "en", "385"),
        new("LV", "Lettland", true, "en", "371"),
        new("LI", "Liechtenstein", false, "de", "423"),
        new("LT", "Litauen", true, "en", "370"),
        new("LU", "Luxemburg", true, "de", "352"),
        new("MT", "Malta", true, "en", "356"),
        new("NL", "Niederlande", true, "nl", "31"),
        new("NO", "Norwegen", false, "en", "47"),
        new("PL", "Polen", true, "pl", "48"),
        new("PT", "Portugal", true, "en", "351"),
        new("RO", "Rumänien", true, "en", "40"),
        new("SE", "Schweden", true, "en", "46"),
        new("SK", "Slowakei", true, "en", "421"),
        new("SI", "Slowenien", true, "en", "386"),
        new("ES", "Spanien", true, "en", "34"),
        new("CZ", "Tschechien", true, "cs", "420"),
        new("TR", "Türkei", false, "en", "90"),
        new("HU", "Ungarn", true, "en", "36"),
        new("US", "USA", false, "en", "1"),
        new("CY", "Zypern", true, "en", "357"),
    ];

    private static readonly Dictionary<string, Land> NachKennung = Alle.ToDictionary(l => l.Kennung, StringComparer.Ordinal);

    public static Land? Finde(string? kennung) => kennung is not null && NachKennung.TryGetValue(kennung, out var l) ? l : null;

    /// <summary>Gepflegte Sprache, sonst die des Landes.</summary>
    public static string Sprache(string? gepflegt, string land) => gepflegt ?? Finde(land)?.Sprache ?? "de";
}

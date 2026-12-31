using TwErp.Pruefmittel.Contracts;

namespace TwErp.Pruefmittel.Domain;

/// <summary>Ein Messpunkt des Plans in der Einheit des Prüfmittels.</summary>
/// <param name="Grenze">Eigene Fehlergrenze dieses Punkts; null = die des Prüfmittels, mit ihrem Längenanteil am Soll.</param>
/// <param name="Text">Was gemessen wird, z. B. „Innenmaß“ oder das Stück eines Satzes.</param>
public sealed record Planpunkt(decimal Soll, decimal? Grenze = null, string? Text = null);

/// <summary>Was für das Messprotokoll vorgegeben ist; Weg und Intervall stehen daneben am Prüfmittel.</summary>
/// <param name="Unsicherheit">Messunsicherheit der Kalibrierung im Haus; eingetragen, nie berechnet.</param>
/// <param name="FeuchteBis">Höchste relative Luftfeuchte in Prozent.</param>
/// <param name="Normale">Schlüssel der Typen, von denen je ein Normal verlangt ist.</param>
public sealed record Kalibrierplan(Entscheidungsregel Regel, decimal? Unsicherheit, decimal? TemperaturVon, decimal? TemperaturBis, decimal? FeuchteBis, IReadOnlyList<string> Normale, IReadOnlyList<Planpunkt> Punkte)
{
    public const int PunkteMax = 150;
    public const int NormaleMax = 5;
    public const int PunkttextMaxLaenge = 40;

    /// <summary>Nachkommastellen, die ohne Runden gespeichert werden.</summary>
    public const int Nachkommastellen = 6;

    public static Kalibrierplan Leer { get; } = new(Entscheidungsregel.Einfach, null, null, null, null, [], []);

    /// <summary>Grenze eines Punkts; null, wenn weder er noch das Prüfmittel eine hat.</summary>
    public static decimal? Grenze(Planpunkt punkt, Fehlergrenze? allgemein)
    {
        ArgumentNullException.ThrowIfNull(punkt);
        return punkt.Grenze ?? allgemein?.Bei(punkt.Soll);
    }

    /// <summary>Lässt sich der Wert ohne Runden speichern?</summary>
    public static bool Genau(decimal wert) => decimal.Round(wert, Nachkommastellen) == wert;
}

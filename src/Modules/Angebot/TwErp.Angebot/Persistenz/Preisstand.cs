using System.Text.Json;
using TwErp.Angebot.Domain;
using TwErp.Preise.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>
/// Was die Preisauskunft zu einer Mengenzeile gesagt hat. Der Stand bleibt mit dem Angebot stehen: Eine neue Preisliste ändert den Preis erst, wenn ihn jemand neu holt.
/// </summary>
/// <param name="Stichtag">Tag, für den gefragt wurde.</param>
/// <param name="Herkunft">Klartext wie in VK33; nur intern.</param>
/// <param name="GueltigBis">Ende des Preisblatts.</param>
/// <param name="Mindestpreis">Hat den Preis angehoben.</param>
/// <param name="Position">Gewicht, Material und Zuschnitte für die Belegregeln; null ohne Preis.</param>
/// <param name="KeinPreis">Warum es keinen gibt.</param>
/// <param name="Hinweise">Warnungen der Auskunft, ohne die zum Rezyklat.</param>
/// <param name="Rezyklat">Warnung zur Rezyklatvorgabe des Kunden mit der passenden Neuware.</param>
internal sealed record Preisstand(DateOnly Stichtag, string? Herkunft, DateOnly? GueltigBis, decimal? Mindestpreis, Belegposition? Position, string? KeinPreis, IReadOnlyList<string> Hinweise, string? Rezyklat)
{
    /// <summary>Platte, die „Neuware“ oder „Regenerat“ erfüllt, wenn die übrigen Angaben dem widersprechen; nur ohne Preis.</summary>
    public Plattenvorschlag? Vorschlag { get; init; }

    /// <summary>Bestellte Menge, die nicht angeboten war, mit ihrem Preis; steht an der nächstkleineren, sonst an der kleinsten Mengenzeile, bis das Angebot wieder geöffnet wird.</summary>
    public Teilmenge? Teilmenge { get; init; }

    /// <summary>So lässt sich die Ware nicht liefern, z. B. ein Zuschnitt größer als die Platte. Hält das Ausgeben auch mit einem Preis von Hand an.</summary>
    public string? Sperre { get; init; }

    /// <summary>Der Preis ist mit dem Kunden vereinbart und kommt nicht aus einer Liste.</summary>
    public bool Vereinbart { get; init; }

    /// <summary>Auch für Entwürfe aus der Zeit, als es nur den Hinweis gab.</summary>
    public string? Unlieferbar => Sperre ?? Hinweise.FirstOrDefault(h => h.StartsWith("Der Zuschnitt passt nicht auf die Platte", StringComparison.Ordinal));

    public static Preisstand Kein(DateOnly stichtag, string grund) => new(stichtag, null, null, null, null, grund, [], null);

    public string AlsJson() => Angebotsjson.Schreibe(this);

    public static Preisstand? Aus(string? json) => Angebotsjson.Lies<Preisstand>(json);
}

/// <param name="Preis">Je <paramref name="Preiseinheit"/>, mit demselben Nachlass wie angeboten.</param>
/// <param name="Mindestpreis">Hat den Preis angehoben.</param>
internal sealed record Teilmenge(decimal Menge, string Einheit, decimal Preis, int Preiseinheit, decimal? Mindestpreis = null);

/// <summary>Gespeicherte Abbilder in <c>jsonb</c>.</summary>
internal static class Angebotsjson
{
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    public static string Schreibe<T>(T wert) => JsonSerializer.Serialize(wert, Format);

    public static T? Lies<T>(string? json) where T : class => json is null ? null : JsonSerializer.Deserialize<T>(json, Format);
}

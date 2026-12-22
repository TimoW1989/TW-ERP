using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>
/// Kopf der Detailkalkulation: die Angaben der Technologie als benannte Werte (Zahlen und Auswahlen, Namen laut
/// <see cref="IDetailtechnologie.Kopffelder"/>) und die gemeinsamen Zeitvorgaben. Leere Zeiten (null) nehmen die Vorgabe des
/// Arbeitsplatzes, ohne sie den Standard (<see cref="Zeitvorgabefeld"/>).
/// </summary>
/// <param name="Werte">Zahlen, z. B. „ausgangsdurchmesserMm“; null oder fehlend = leer.</param>
/// <param name="Auswahl">Auswahlwerte, z. B. „werkstoffgruppe“; null, leer oder fehlend = nicht gewählt.</param>
/// <param name="VerteilzeitProzent">Verteilzeitzuschlag zv auf th + tn.</param>
/// <param name="GrundruestzeitMin">Grundrüsten je Los (Programm laden, Spannmittel, Erstteil).</param>
/// <param name="RuestzeitJeWerkzeugMin">Rüsten je verschiedenem Werkzeug.</param>
/// <param name="NebenzeitJeSchnittS">Nebenzeit je Schnitt bzw. Position (Zustellen, Abheben, Eilgang).</param>
[JsonConverter(typeof(DetailkopfJson))]
public sealed record Detailkopf(
    IReadOnlyDictionary<string, decimal?> Werte,
    IReadOnlyDictionary<string, string?> Auswahl,
    decimal? VerteilzeitProzent = null,
    decimal? GrundruestzeitMin = null,
    decimal? RuestzeitJeWerkzeugMin = null,
    decimal? NebenzeitJeSchnittS = null)
{
    /// <summary>Neuer Kopf: nichts vorbelegt.</summary>
    public static Detailkopf Leer { get; } = new(new Dictionary<string, decimal?>(), new Dictionary<string, string?>());

    /// <summary>Eingegebene Zahl oder null.</summary>
    public decimal? Wert(string name) => Werte.TryGetValue(name, out var w) ? w : null;

    /// <summary>Gewählter Wert; leer, wenn nichts gewählt ist.</summary>
    public string Gewaehlt(string name) => Auswahl.TryGetValue(name, out var w) ? w?.Trim() ?? "" : "";

    public Detailkopf MitWert(string name, decimal? wert) => this with { Werte = new Dictionary<string, decimal?>(Werte) { [name] = wert } };

    public Detailkopf MitAuswahl(string name, string? wert) => this with { Auswahl = new Dictionary<string, string?>(Auswahl) { [name] = wert } };
}

/// <summary>
/// Liest das heutige Format (<c>werte</c>, <c>auswahl</c>) und das Altformat bis v2026.12.12, in dem die Drehfelder fest im
/// Kopf standen; geschrieben wird nur noch das heutige.
/// </summary>
internal sealed class DetailkopfJson : JsonConverter<Detailkopf>
{
    public override Detailkopf Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var dokument = JsonDocument.ParseValue(ref reader);
        if (dokument.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Der Kopf der Detailkalkulation muss ein Objekt sein.");
        }
        var werte = new Dictionary<string, decimal?>();
        var auswahl = new Dictionary<string, string?>();
        decimal? zv = null, grund = null, werkzeug = null, schnitt = null;
        foreach (var p in dokument.RootElement.EnumerateObject())
        {
            switch (p.Name.ToUpperInvariant())
            {
                case "WERTE":
                    foreach (var w in Felder(p))
                    {
                        werte[w.Name] = Zahl(w);
                    }
                    break;
                case "AUSWAHL":
                    foreach (var a in Felder(p))
                    {
                        auswahl[a.Name] = Text(a);
                    }
                    break;
                case "VERTEILZEITPROZENT":
                    zv = Zahl(p);
                    break;
                case "GRUNDRUESTZEITMIN":
                    grund = Zahl(p);
                    break;
                case "RUESTZEITJEWERKZEUGMIN":
                    werkzeug = Zahl(p);
                    break;
                case "NEBENZEITJESCHNITTS":
                    schnitt = Zahl(p);
                    break;
                // Altformat: feste Drehfelder.
                case "WERKSTOFFGRUPPE":
                    auswahl.TryAdd(Zerspanungskopf.Werkstoffgruppe, Text(p));
                    break;
                case "SCHNEIDSTOFF":
                    auswahl.TryAdd(Zerspanungskopf.Schneidstoff, Text(p));
                    break;
                case "AUSGANGSDURCHMESSERMM":
                    werte.TryAdd(Zerspanungskopf.Ausgangsdurchmesser, Zahl(p));
                    break;
                default:
                    break;
            }
        }
        return new Detailkopf(werte, auswahl, zv, grund, werkzeug, schnitt);
    }

    public override void Write(Utf8JsonWriter writer, Detailkopf value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteStartObject("werte");
        foreach (var (name, wert) in value.Werte)
        {
            Schreibe(writer, name, wert);
        }
        writer.WriteEndObject();
        writer.WriteStartObject("auswahl");
        foreach (var (name, wert) in value.Auswahl)
        {
            writer.WriteString(name, wert);
        }
        writer.WriteEndObject();
        Schreibe(writer, "verteilzeitProzent", value.VerteilzeitProzent);
        Schreibe(writer, "grundruestzeitMin", value.GrundruestzeitMin);
        Schreibe(writer, "ruestzeitJeWerkzeugMin", value.RuestzeitJeWerkzeugMin);
        Schreibe(writer, "nebenzeitJeSchnittS", value.NebenzeitJeSchnittS);
        writer.WriteEndObject();
    }

    private static void Schreibe(Utf8JsonWriter writer, string name, decimal? wert)
    {
        if (wert is { } w)
        {
            writer.WriteNumber(name, w);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static JsonElement.ObjectEnumerator Felder(JsonProperty p) => p.Value.ValueKind switch
    {
        JsonValueKind.Null => default,
        JsonValueKind.Object => p.Value.EnumerateObject(),
        _ => throw new JsonException($"„{p.Name}“ im Kopf der Detailkalkulation muss ein Objekt sein."),
    };

    private static decimal? Zahl(JsonProperty p) => p.Value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.Number when p.Value.TryGetDecimal(out var w) => w,
        // Wie die übrige API (JsonSerializerDefaults.Web): Zahlen auch als Text.
        JsonValueKind.String when decimal.TryParse(p.Value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var w) => w,
        _ => throw new JsonException($"„{p.Name}“ im Kopf der Detailkalkulation muss eine Zahl sein."),
    };

    private static string? Text(JsonProperty p) => p.Value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.String => p.Value.GetString(),
        _ => throw new JsonException($"„{p.Name}“ im Kopf der Detailkalkulation muss ein Text sein."),
    };
}

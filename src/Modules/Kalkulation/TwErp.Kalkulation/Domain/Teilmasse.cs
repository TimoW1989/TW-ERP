using System.Text.Json.Serialization;

namespace TwErp.Kalkulation.Domain;

/// <summary>Grundform des Fertigteils für die Rechenhilfe Oberfläche.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Teilform>))]
public enum Teilform
{
    Quader,

    /// <summary>Zylinder oder Hülse.</summary>
    Rund,
}

/// <summary>Maße des Fertigteils in mm. Quader: Länge, Breite, Höhe; Rund: Durchmesser, Länge, optional Innendurchmesser.</summary>
public sealed record Teilmasse(Teilform Form, decimal? Laenge, decimal? Breite = null, decimal? Hoehe = null, decimal? Durchmesser = null, decimal? Innendurchmesser = null);

/// <summary>Hüllfläche in m² (auf mm² genau) mit Rechenweg oder eine Meldung.</summary>
public sealed record Oberflaechenergebnis(decimal? OberflaecheM2, string? Rechenweg, string? Fehler);

/// <summary>Oberfläche aus Maßen, für Fremdleistungen je m². Taschen, Bohrungen und Fasen bleiben außen vor.</summary>
public static class Oberflaechenrechnung
{
    private static readonly System.Globalization.CultureInfo De = System.Globalization.CultureInfo.GetCultureInfo("de-DE");

    public static Oberflaechenergebnis Berechne(Teilmasse m)
    {
        ArgumentNullException.ThrowIfNull(m);
        static bool Gut(decimal? w) => w is > 0 and <= Materialrechnung.MassMaxMm;
        static string Z(decimal? w) => w!.Value.ToString("#,##0.###", De);
        if (m.Form == Teilform.Quader)
        {
            if (!Gut(m.Laenge) || !Gut(m.Breite) || !Gut(m.Hoehe))
            {
                return new(null, null, "Länge, Breite und Höhe in mm eingeben (größer 0).");
            }
            var (l, b, h) = (m.Laenge!.Value, m.Breite!.Value, m.Hoehe!.Value);
            return Fertig(2m * ((l * b) + (l * h) + (b * h)), $"2 × ({Z(l)} × {Z(b)} + {Z(l)} × {Z(h)} + {Z(b)} × {Z(h)}) mm²");
        }
        if (!Gut(m.Durchmesser) || !Gut(m.Laenge))
        {
            return new(null, null, "Durchmesser und Länge in mm eingeben (größer 0).");
        }
        var (d, laenge, i) = (m.Durchmesser!.Value, m.Laenge!.Value, m.Innendurchmesser ?? 0m);
        if (i < 0 || i >= d)
        {
            return new(null, null, "Der Innendurchmesser muss kleiner als der Durchmesser sein.");
        }
        // Mantel außen und innen, zwei Kreisringe: π·(d + i)·L + 2·π/4·(d² − i²).
        var flaeche = Detail.Detailrechner.Pi * (((d + i) * laenge) + (((d * d) - (i * i)) / 2m));
        return Fertig(flaeche, i == 0m
            ? $"π × {Z(d)} × {Z(laenge)} + 2 × π/4 × {Z(d)}² mm²"
            : $"π × ({Z(d)} + {Z(i)}) × {Z(laenge)} + 2 × π/4 × ({Z(d)}² − {Z(i)}²) mm²");

        static Oberflaechenergebnis Fertig(decimal mm2, string weg)
        {
            var m2 = Math.Round(mm2 / 1_000_000m, 6, MidpointRounding.AwayFromZero);
            return new(m2, $"{weg} = {m2.ToString("#,##0.######", De)} m²", null);
        }
    }
}

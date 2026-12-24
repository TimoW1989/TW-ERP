using TwErp.Kalkulation.Domain.Detail;
using static TwErp.Kalkulation.Domain.Detail.Elementrechnung;

namespace TwErp.Kalkulation.Domain;

/// <summary>
/// Passt das kalkulierte Material zum Rohteil der Detailkalkulation? Verglichen werden die Zuschnitte der Materialpositionen mit dem
/// Kopf und den Drehlängen jedes Arbeitsgangs. Es sperrt nichts: Geschmiedetes, Verlängertes oder Geschweißtes kennt nur der Kalkulator.
/// Fehlt auf einer Seite ein Maß, gibt es nichts zu vergleichen.
/// </summary>
public static class Materialpassung
{
    /// <summary>Elemente, deren Maß entlang der Drehachse liegt.</summary>
    private static readonly Dictionary<string, string> Achslaengen = new(StringComparer.Ordinal)
    {
        ["laengsdrehen"] = "laenge",
        ["ausdrehen"] = "laenge",
        ["kegel"] = "laenge",
        ["gewindedrehen"] = "laenge",
        ["bohren-zentrisch"] = "tiefe",
    };

    /// <summary>Warnungen in Klartext, je Arbeitsgang höchstens eine; leer, wenn eine der Positionen passt oder nichts vergleichbar ist.</summary>
    public static IReadOnlyList<string> Warnungen(Kalkulationsauftrag auftrag)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        var zuschnitte = (auftrag.Materialpositionen ?? []).Where(p => p is { Art: Materialart.Zuschnitt }).ToList();
        List<string> warnungen = [];
        foreach (var ag in (auftrag.Arbeitsgaenge ?? []).Where(a => a is { Fremd: null, Detail.Kopf: not null }))
        {
            var einwaende = zuschnitte.ConvertAll(p => Einwand(p, ag.Detail!));
            // Baugruppen haben mehrere Zuschnitte: Es genügt, wenn das Rohteil aus einem davon entstehen kann.
            if (einwaende.Count > 0 && einwaende.TrueForAll(e => e is not null))
            {
                warnungen.Add($"Arbeitsgang {ag.Nummer} {ag.Bezeichnung}: {einwaende[0]} Material oder Detailkalkulation prüfen.");
            }
        }
        return warnungen;
    }

    private static string? Einwand(Materialposition p, Detailauftrag detail) =>
        detail.Technologie == Drehtechnologie.Schluessel ? Drehteil(p, detail) : Block(p, detail.Kopf);

    private static string? Drehteil(Materialposition p, Detailauftrag detail)
    {
        var rund = p.Form is "StangeRund" or "Rohr";
        if (detail.Kopf.Wert(Zerspanungskopf.Ausgangsdurchmesser) is { } roh && Querschnitt(p) is { } quer && roh > quer)
        {
            return $"Der Ausgangs-Ø {Z(roh)} mm ist größer als das Material „{p.Bezeichnung}“ ({(rund ? "Ø " : "")}{Z(quer)} mm).";
        }
        // Aus einer Platte kann die Drehachse in jeder Richtung liegen; ein Längenvergleich gilt nur für Stangen und Rohre.
        if (p.IstFlach || p.Laenge is not { } laenge || Bedarfslaenge(detail) is not { } bedarf || bedarf * p.TeileJeZuschnitt <= laenge)
        {
            return null;
        }
        return p.TeileJeZuschnitt == 1
            ? $"Gebraucht werden {Z(bedarf)} mm Länge, der Abschnitt „{p.Bezeichnung}“ hat {Z(laenge)} mm."
            : $"Gebraucht werden {p.TeileJeZuschnitt} × {Z(bedarf)} mm Länge, der Abschnitt „{p.Bezeichnung}“ hat {Z(laenge)} mm.";
    }

    /// <summary>Rohteillänge im Kopf, sonst das längste Maß entlang der Drehachse.</summary>
    private static decimal? Bedarfslaenge(Detailauftrag detail)
    {
        if (detail.Kopf.Wert(Zerspanungskopf.Rohteillaenge) is { } l)
        {
            return l;
        }
        return (detail.Aufspannungen ?? []).SelectMany(a => a?.Elemente ?? []).Where(e => e?.Typ is not null && Achslaengen.ContainsKey(e.Typ))
            .Max(e => e.Werte?.TryGetValue(Achslaengen[e.Typ], out var w) == true ? w : null);
    }

    /// <summary>Größter Ø, der aus dem Querschnitt entstehen kann; null, wenn die Form keinen vergleichbaren hat.</summary>
    private static decimal? Querschnitt(Materialposition p) => p.Form switch
    {
        "StangeRund" or "Rohr" or "StangeSechskant" => p.Mass1,
        "StangeVierkant" or "Flach" => p.Mass1 is { } b ? Math.Min(b, p.Mass2 ?? b) : null,
        "Platte" or "Blech" => p is { Mass1: { } d, Laenge: { } l, Breite: { } b } ? d + l + b - Math.Min(d, Math.Min(l, b)) - Math.Max(d, Math.Max(l, b)) : null,
        _ => null,
    };

    /// <summary>Quader aus dem Kopf (Fräsen, Bohren) gegen den Zuschnitt, in beliebiger Lage.</summary>
    private static string? Block(Materialposition p, Detailkopf kopf)
    {
        decimal?[]? material = p.Form switch
        {
            "Platte" or "Blech" => [p.Laenge, p.Breite, p.Mass1],
            "StangeVierkant" or "Flach" => [p.Laenge, p.Mass1, p.Mass2 ?? p.Mass1],
            "StangeRund" or "StangeSechskant" => [p.Laenge, p.Mass1, p.Mass1],
            _ => null,
        };
        decimal?[] rohteil = [kopf.Wert(Spannkopf.RohteilL), kopf.Wert(Spannkopf.RohteilB), kopf.Wert(Spannkopf.RohteilH)];
        if (material is null || material.Any(m => m is null) || rohteil.Any(m => m is null))
        {
            return null;
        }
        return material.Order().Zip(rohteil.Order()).All(x => x.Second <= x.First)
            ? null
            : $"Das Rohteil {Masse(rohteil)} passt nicht in das Material „{p.Bezeichnung}“ ({Masse(material)}).";
    }

    private static string Masse(decimal?[] m) => $"{string.Join(" × ", m.Select(x => Z(x!.Value)))} mm";
}

using System.Globalization;

namespace TwErp.Material.Domain;

/// <summary>Feste Werte und geläufige Oberflächenworte deutsch und englisch. Anderer freier Text bleibt, wie er gepflegt ist, und wird gemeldet.</summary>
public static class Belegworte
{
    private static readonly Dictionary<string, string> Wortliste = new(StringComparer.OrdinalIgnoreCase)
    {
        ["natur"] = "natural",
        ["schwarz"] = "black",
        ["weiß"] = "white",
        ["grau"] = "grey",
        ["grün"] = "green",
        ["blau"] = "blue",
        ["rot"] = "red",
        ["gelb"] = "yellow",
        ["bunt"] = "multicoloured",
        ["schwarz-bunt"] = "black multicoloured",
        ["farblos"] = "colourless",
        ["matt"] = "matt",
        ["seidenmatt"] = "satin matt",
        ["seidenglänzend"] = "semi-gloss",
        ["glänzend"] = "glossy",
        ["hochglänzend"] = "high gloss",
        ["glatt"] = "smooth",
        ["blank"] = "bright",
        ["roh"] = "untreated",
        ["unbehandelt"] = "untreated",
        ["brüniert"] = "black oxidised",
        ["eloxiert"] = "anodised",
        ["harteloxiert"] = "hard anodised",
        ["pulverbeschichtet"] = "powder-coated",
        ["lackiert"] = "painted",
        ["verzinkt"] = "zinc-coated",
        ["feuerverzinkt"] = "hot-dip galvanised",
        ["galvanisch"] = "electro",
        ["vernickelt"] = "nickel-plated",
        ["verchromt"] = "chrome-plated",
        ["geschliffen"] = "ground",
        ["gebürstet"] = "brushed",
        ["poliert"] = "polished",
        ["gebeizt"] = "pickled",
        ["passiviert"] = "passivated",
        ["gestrahlt"] = "blasted",
        ["entgratet"] = "deburred",
        ["phosphatiert"] = "phosphated",
        ["nitriert"] = "nitrided",
        ["gehärtet"] = "hardened",
        ["vergütet"] = "quenched and tempered",
        ["gezogen"] = "drawn",
        ["geschält"] = "peeled",
        ["gewalzt"] = "rolled",
        ["kaltgewalzt"] = "cold-rolled",
        ["warmgewalzt"] = "hot-rolled",
        ["nahtlos"] = "seamless",
        ["geschweißt"] = "welded",
        ["foliert"] = "film-protected",
        ["einseitig"] = "one side",
        ["beidseitig"] = "both sides",
        ["gehobelt"] = "planed",
        ["beidseitig gehobelt"] = "planed on both sides",
        ["pressblank"] = "as pressed",
        ["gefräst"] = "milled",
        ["gedreht"] = "turned",
        ["sägerau"] = "saw-cut",
        ["gefast"] = "chamfered",
        ["Neuware"] = "virgin grade",
        ["Regenerat"] = "recycled material",
        ["Mahlgut"] = "regrind",
        ["und"] = "and",
        ["nach"] = "to",
        ["Hersteller"] = "Manufacturer",
    };

    /// <summary>
    /// Übersetzt Wort für Wort. Zahlen, Kürzel und Normen (RAL 7016, h9, EN ISO 1461) bleiben. null, wenn ein Wort unbekannt ist: Ein halb übersetzter Text ist
    /// schlechter als der ganze deutsche.
    /// </summary>
    public static string? Englisch(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Wortliste.TryGetValue(text.Trim(), out var ganz))
        {
            return ganz;
        }
        var teile = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < teile.Length; i++)
        {
            var wort = teile[i].Trim(',', ';', '(', ')');
            if (wort.Length == 0 || IstKuerzel(wort))
            {
                continue;
            }
            if (!Wortliste.TryGetValue(wort, out var englisch))
            {
                return null;
            }
            teile[i] = teile[i].Replace(wort, englisch, StringComparison.Ordinal);
        }
        return string.Join(' ', teile);
    }

    /// <summary>Mit Ziffer, ohne Kleinbuchstaben oder ohne Buchstaben: in jeder Sprache gleich.</summary>
    private static bool IstKuerzel(string wort) => wort.Any(char.IsDigit) || !wort.Any(char.IsLower);

    public static string Glanzgrad(Glanzgrad grad, bool englisch)
    {
        var deutsch = grad switch
        {
            Domain.Glanzgrad.Matt => "matt",
            Domain.Glanzgrad.Seidenmatt => "seidenmatt",
            Domain.Glanzgrad.Seidenglaenzend => "seidenglänzend",
            Domain.Glanzgrad.Glaenzend => "glänzend",
            _ => "hochglänzend",
        };
        return englisch ? Wortliste[deutsch] : deutsch;
    }

    /// <summary>Zahl ohne Tausenderpunkte: 2000, 0,5 bzw. 0.5.</summary>
    public static string Zahl(decimal wert, bool englisch, string format = "0.###") => wert.ToString(format, Kultur(englisch));

    /// <summary>Gewicht mit zwei Nachkommastellen, unter 0,1 kg mit vier, damit bei Kleinteilen etwas übrig bleibt.</summary>
    public static string Gewicht(decimal kg, bool englisch, int stellen = 2) => kg.ToString(kg is > 0m and < 0.1m ? "0.0000" : stellen == 3 ? "#,##0.000" : "#,##0.00", Kultur(englisch));

    /// <summary>Nachkommastellen einer Angabe je Stück: zwei, wenn sie mal Anzahl die gedruckte Summe ergibt, sonst drei. Wer nachrechnet, soll auf dieselbe Summe kommen.</summary>
    public static int Stellen(decimal je, decimal? anzahl)
    {
        static decimal Runde(decimal wert) => decimal.Round(wert, 2, MidpointRounding.AwayFromZero);
        return anzahl is not { } n || Runde(Runde(je) * n) == Runde(je * n) ? 2 : 3;
    }

    internal static CultureInfo Kultur(bool englisch) => CultureInfo.GetCultureInfo(englisch ? "en-GB" : "de-DE");
}

/// <summary>Glanzgrad einer Beschichtung oder eines Pulverlacks.</summary>
public enum Glanzgrad
{
    Matt,
    Seidenmatt,
    Seidenglaenzend,
    Glaenzend,
    Hochglaenzend,
}

/// <summary>Vorschläge für die Felder am Artikel aus dem, was auf der Zeichnung steht; zur Bestätigung, nie still übernommen.</summary>
public sealed record Zeichnungsvorschlag(string? Zustand, string? Beschichtung, string? Farbton, Glanzgrad? Glanzgrad);

/// <summary>Liest Zustand, Beschichtung, Farbton und Glanzgrad aus den Texten der Zeichnung.</summary>
public static class Zeichnungstext
{
    private static readonly (string Wort, Glanzgrad Grad)[] Grade =
    [
        ("hochglänzend", Glanzgrad.Hochglaenzend), ("hochglanz", Glanzgrad.Hochglaenzend), ("seidenglänzend", Glanzgrad.Seidenglaenzend), ("seidenglanz", Glanzgrad.Seidenglaenzend),
        ("seidenmatt", Glanzgrad.Seidenmatt), ("glänzend", Glanzgrad.Glaenzend), ("matt", Glanzgrad.Matt),
    ];

    /// <summary>„pulverbeschichtet RAL 7016, seidenglänzend“ → pulverbeschichtet, RAL 7016, Seidenglaenzend.</summary>
    public static Zeichnungsvorschlag Lesen(string? werkstofftext, IEnumerable<string?> werkstoffnamen, string? oberflaechentext)
    {
        var worte = (oberflaechentext ?? "").Split([' ', ',', ';', '/'], StringSplitOptions.RemoveEmptyEntries).ToList();
        string? farbton = null;
        var ral = worte.FindIndex(w => w.StartsWith("RAL", StringComparison.OrdinalIgnoreCase));
        if (ral >= 0 && worte[ral].Length > 3 && worte[ral][3..].TrimStart('-').All(char.IsDigit))
        {
            farbton = $"RAL {worte[ral][3..].TrimStart('-')}";
            worte.RemoveAt(ral);
        }
        else if (ral >= 0 && worte[ral].Length == 3 && ral + 1 < worte.Count && worte[ral + 1].All(char.IsDigit))
        {
            farbton = $"RAL {worte[ral + 1]}";
            worte.RemoveRange(ral, 2);
        }
        Glanzgrad? grad = null;
        foreach (var (wort, wert) in Grade)
        {
            if (worte.FindIndex(w => string.Equals(w, wort, StringComparison.OrdinalIgnoreCase)) is >= 0 and var stelle)
            {
                grad = wert;
                worte.RemoveAt(stelle);
                break;
            }
        }
        // Ohne Farbton und Glanzgrad bleibt der Text, wie er dasteht, samt Satzzeichen.
        var rest = farbton is null && grad is null ? oberflaechentext?.Trim() : string.Join(' ', worte);
        return new(Zustand(werkstofftext, werkstoffnamen), string.IsNullOrEmpty(rest) ? null : rest, farbton, grad);
    }

    /// <summary>„42CrMo4+QT“ → „+QT“, „EN AW-6082 T6“ → „T6“; null, wenn der Text den Werkstoff nicht oder keinen Zustand nennt.</summary>
    public static string? Zustand(string? werkstofftext, IEnumerable<string?> werkstoffnamen) =>
        Werkstofftext.Zustand(werkstofftext, werkstoffnamen) is { Length: > 0 and <= Artikelregeln.ZustandMaxLaenge } z
            ? werkstofftext!.Contains("+" + z.Split(' ')[0], StringComparison.OrdinalIgnoreCase) ? "+" + z.Replace(" ", "+", StringComparison.Ordinal) : z
            : null;
}

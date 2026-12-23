using System.Text.RegularExpressions;

namespace TwErp.Material.Domain;

/// <summary>Wie sich zwei Zeichnungsnummern zueinander verhalten.</summary>
public enum Zeichnungsverhaeltnis
{
    Verschieden,

    /// <summary>Dieselbe Nummer mit angehängtem Index („Z-2041-07 B“ zu „Z-2041-07“): ein neuer Index, kein neuer Artikel.</summary>
    AndererIndex,

    /// <summary>Gleich bis auf Trennzeichen, die <see cref="Vorartikelregeln.Zeichnungsschluessel"/> unterscheidet („/“, „_“).</summary>
    AndereTrennzeichen,

    Gleich,
}

/// <summary>
/// Zerlegt eine Zeichnungsnummer in Stamm und angehängten Index. Eine reine Zahl am Ende („-07“, „-08“) ist eine Blatt- oder
/// Teilenummer; als Index gilt sie nur, wenn der andere Artikel genau diesen Index führt.
/// </summary>
/// <param name="Voll">Ohne Trennzeichen.</param>
/// <param name="Stamm">Ohne den angehängten Index; null = keiner erkennbar.</param>
/// <param name="Zahlstamm">Stamm, falls die letzte Zahl ein Index ist (<paramref name="Zahlindex"/>).</param>
public sealed partial record Zeichnungsteile(string Voll, string? Stamm, string? Index, string? Zahlstamm, string? Zahlindex)
{
    public static Zeichnungsteile? Aus(string? nummer)
    {
        if (Namensvergleich.Teilenummer(nummer, ohneTrenner: true) is not { } voll)
        {
            return null;
        }
        var text = nummer!.Trim().ToUpperInvariant();
        var m = Bezeichnet().Match(text) is { Success: true } b ? b : Buchstabe().Match(text);
        if (m.Success)
        {
            return new(voll, Namensvergleich.Teilenummer(m.Groups[1].Value, ohneTrenner: true), m.Groups[2].Value, null, null);
        }
        var z = Zahl().Match(text);
        return z.Success
            ? new(voll, null, null, Namensvergleich.Teilenummer(z.Groups[1].Value, ohneTrenner: true), z.Groups[2].Value.TrimStart('0') is { Length: > 0 } i ? i : "0")
            : new(voll, null, null, null, null);
    }

    /// <summary>Symmetrischer Vergleich; <paramref name="indizesA"/> und <paramref name="indizesB"/> sind die Indizes der beiden Artikel.</summary>
    public static Zeichnungsverhaeltnis Vergleiche(string? a, IEnumerable<string> indizesA, string? b, IEnumerable<string> indizesB)
    {
        if (Aus(a) is not { } x || Aus(b) is not { } y)
        {
            return Zeichnungsverhaeltnis.Verschieden;
        }
        return Vorartikelregeln.Zeichnungsschluessel(a) == Vorartikelregeln.Zeichnungsschluessel(b) ? Zeichnungsverhaeltnis.Gleich
            : x.Voll == y.Voll ? Zeichnungsverhaeltnis.AndereTrennzeichen
            : (x.Stamm is not null && (x.Stamm == y.Voll || x.Stamm == y.Stamm)) || (y.Stamm is not null && y.Stamm == x.Voll)
                || Zahlindexpasst(x, y, indizesB) || Zahlindexpasst(y, x, indizesA) ? Zeichnungsverhaeltnis.AndererIndex
            : Zeichnungsverhaeltnis.Verschieden;

        static bool Zahlindexpasst(Zeichnungsteile mit, Zeichnungsteile ohne, IEnumerable<string> indizes) =>
            mit.Zahlstamm is not null && mit.Zahlstamm == ohne.Voll && indizes.Any(i => i.Trim().TrimStart('0') is var t && (t.Length == 0 ? "0" : t) == mit.Zahlindex);
    }

    /// <summary>„… Rev. B“, „… Index 02“, „… Ind. C“.</summary>
    [GeneratedRegex(@"^(.*[0-9A-Z])[\s._/\-]*[\s._/\-](?:REVISION|REV|INDEX|IND|IDX)[\s.:_\-]*([A-Z]{1,2}|[0-9]{1,2})$")]
    private static partial Regex Bezeichnet();

    /// <summary>Ein Buchstabe nach einer Ziffer; links und rechts (L, R) sind zwei Teile.</summary>
    [GeneratedRegex(@"^(.*[0-9])[\s._/\-]*([A-KM-QS-Z])$")]
    private static partial Regex Buchstabe();

    [GeneratedRegex(@"^(.*[0-9A-Z])[\s._/\-]+([0-9]{1,2})$")]
    private static partial Regex Zahl();
}

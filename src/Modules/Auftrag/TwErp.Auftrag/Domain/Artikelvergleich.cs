namespace TwErp.Auftrag.Domain;

/// <summary>Ein Unterschied zwischen dem angebotenen Teil und dem Artikel, der ihm zugeordnet werden soll.</summary>
/// <param name="Bestellt">Laut Angebot oder Position; bleibt dort stehen.</param>
public sealed record Artikelunterschied(Abweichungsmerkmal Merkmal, string Bestellt, string? Artikel);

/// <summary>Was die Position über das Teil sagt.</summary>
public sealed record Teilangaben(string? Zeichnungsnummer, string? Index, string? Werkstoff, string Partner);

/// <summary>Was der Artikelstamm über einen Artikel sagt.</summary>
/// <param name="Werkstoffe">Zugeordneter Werkstoff und der laut Zeichnung.</param>
public sealed record Artikelangaben(string? Zeichnungsnummer, IReadOnlyList<string> Indizes, IReadOnlyList<string> Werkstoffe, string? Partner);

/// <summary>Passt ein Artikel zu einem Teil, das ohne Artikel angeboten wurde? Ein falscher Artikel hieße: anderes Teil bestätigt, gefertigt und berechnet.</summary>
public static class Artikelvergleich
{
    /// <summary>Zeichnung und Werkstoff, die sich widersprechen. Fehlt die Angabe an der Position, gibt es nichts zu vergleichen.</summary>
    public static IReadOnlyList<Artikelunterschied> Unterschiede(Teilangaben teil, Artikelangaben artikel)
    {
        ArgumentNullException.ThrowIfNull(teil);
        ArgumentNullException.ThrowIfNull(artikel);
        List<Artikelunterschied> l = [];
        if (Schluessel(teil.Zeichnungsnummer) is { } zeichnung && zeichnung != Schluessel(artikel.Zeichnungsnummer))
        {
            l.Add(new(Abweichungsmerkmal.Zeichnung, teil.Zeichnungsnummer!, artikel.Zeichnungsnummer));
        }
        if (Schluessel(teil.Werkstoff) is not null && artikel.Werkstoffe.Count > 0 && !artikel.Werkstoffe.Any(w => GleicherWerkstoff(teil.Werkstoff, w)))
        {
            l.Add(new(Abweichungsmerkmal.Werkstoff, teil.Werkstoff!, artikel.Werkstoffe[0]));
        }
        return l;
    }

    /// <summary>Reihenfolge der Vorschläge: Zeichnung vor Index vor Werkstoff vor Kunde.</summary>
    public static int Rang(Teilangaben teil, Artikelangaben artikel)
    {
        ArgumentNullException.ThrowIfNull(teil);
        ArgumentNullException.ThrowIfNull(artikel);
        var zeichnung = Schluessel(teil.Zeichnungsnummer) is { } z && z == Schluessel(artikel.Zeichnungsnummer);
        return (zeichnung ? 8 : 0)
            + (zeichnung && teil.Index is { } index && artikel.Indizes.Contains(index, StringComparer.OrdinalIgnoreCase) ? 4 : 0)
            + (artikel.Werkstoffe.Any(w => GleicherWerkstoff(teil.Werkstoff, w)) ? 2 : 0)
            + (artikel.Partner is { } kunde && kunde == teil.Partner ? 1 : 0);
    }

    /// <summary>„EN AW-6082 T6“ und „EN AW-6082“ sind derselbe Werkstoff mit und ohne Zustand; „C45“ ist ein anderer.</summary>
    public static bool GleicherWerkstoff(string? a, string? b)
    {
        if (Schluessel(a) is not { } x || Schluessel(b) is not { } y)
        {
            return false;
        }
        var (kurz, lang) = x.Length <= y.Length ? (x, y) : (y, x);
        return kurz == lang || (kurz.Length >= 3 && lang.Contains(kurz, StringComparison.Ordinal));
    }

    private static string? Schluessel(string? text) => Auftragsregeln.Bestellschluessel(text);
}

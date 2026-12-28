using System.Text.RegularExpressions;

namespace TwErp.Auftrag.Domain;

/// <summary>Ein Unterschied zwischen dem angebotenen Teil und dem Artikel, der ihm zugeordnet werden soll.</summary>
/// <param name="Bestellt">Laut Angebot oder Position; bleibt dort stehen.</param>
public sealed record Artikelunterschied(Abweichungsmerkmal Merkmal, string Bestellt, string? Artikel);

/// <summary>Was die Position über das Teil sagt.</summary>
public sealed record Teilangaben(string? Zeichnungsnummer, string? Index, string? Werkstoff, string Partner);

/// <summary>Was der Artikelstamm über einen Artikel sagt.</summary>
/// <param name="Werkstoffe">Namen des zugeordneten Werkstoffs, der lesbarste zuerst; leer = keiner zugeordnet.</param>
public sealed record Artikelangaben(string? Zeichnungsnummer, IReadOnlyList<string> Indizes, IReadOnlyList<string> Werkstoffe, string? Partner)
{
    /// <summary>Werkstoff laut Zeichnung; zählt allein nur, solange keiner zugeordnet ist.</summary>
    public string? LautZeichnung { get; init; }

    /// <summary>Zustand laut Stamm, z. B. „T6“.</summary>
    public string? Zustand { get; init; }

    /// <summary>Sorte und Farbe laut Stamm: „REIN“, „natur“.</summary>
    public IReadOnlyList<string> Zusaetze { get; init; } = [];

    /// <summary>Der Artikel ist kein Neumaterial.</summary>
    public bool Regenerat { get; init; }
}

/// <summary>Passt ein Artikel zu einem Teil, das ohne Artikel angeboten wurde? Ein falscher Artikel hieße: anderes Teil bestätigt, gefertigt und berechnet.</summary>
public static partial class Artikelvergleich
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
        if (Schluessel(teil.Werkstoff) is not null && Genannt(artikel) is { } name && !GleicherWerkstoff(teil.Werkstoff, artikel))
        {
            l.Add(new(Abweichungsmerkmal.Werkstoff, teil.Werkstoff!, artikel.Regenerat ? $"{name}, Regenerat" : name));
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
            + (GleicherWerkstoff(teil.Werkstoff, artikel) ? 2 : 0)
            + (artikel.Partner is { } kunde && kunde == teil.Partner ? 1 : 0);
    }

    /// <summary>
    /// Derselbe Werkstoff nur bei genau gleicher Bezeichnung oder Nummer, ohne Leer- und Trennzeichen: „PA 6“ ist „PA6“, aber nicht „PA66“. Was der Artikel nicht nennt (Zustand, Sorte, Regenerat), gilt als abweichend;
    /// lieber eine Rückfrage zu viel als das falsche Material.
    /// </summary>
    public static bool GleicherWerkstoff(string? bestellt, Artikelangaben artikel)
    {
        ArgumentNullException.ThrowIfNull(artikel);
        if (Schluessel(bestellt) is not { } ganz)
        {
            return false;
        }
        if (artikel.Werkstoffe.Count == 0)
        {
            return ganz == Schluessel(artikel.LautZeichnung);
        }
        if (Aufbereitung().IsMatch(bestellt!) != artikel.Regenerat || Schluessel(Herkunftswort().Replace(bestellt!, " ")) is not { } gesucht)
        {
            return false;
        }
        var namen = artikel.Werkstoffe.SelectMany(Schreibweisen).Distinct(StringComparer.Ordinal).ToList();
        if (Genau(gesucht, namen, artikel))
        {
            return true;
        }
        // Die Zeichnung nennt denselben Zustand wie die Bestellung, der Stamm nur den Werkstoff.
        return artikel.Zustand is null && ganz == Schluessel(artikel.LautZeichnung) && Zustandsende().Match(bestellt!) is { Success: true } zustand && Schluessel(bestellt![..zustand.Index]) is { } ohne && Genau(ohne, namen, artikel);
    }

    private static bool Genau(string gesucht, List<string> namen, Artikelangaben artikel)
    {
        var zusaetze = artikel.Zusaetze.Prepend(artikel.Zustand).Select(Schluessel).OfType<string>().ToList();
        // Name allein, Name mit Nummer, und beides mit den Zusätzen in ihrer Reihenfolge: „PE1000 REIN natur“.
        return namen.Concat(namen.SelectMany(_ => namen, (a, b) => a + b)).Any(n => gesucht.StartsWith(n, StringComparison.Ordinal) && Folge(gesucht[n.Length..], zusaetze));
    }

    private static bool Folge(string rest, List<string> zusaetze) =>
        rest.Length == 0 || Enumerable.Range(0, zusaetze.Count).Any(i => rest.StartsWith(zusaetze[i], StringComparison.Ordinal) && Folge(rest[zusaetze[i].Length..], zusaetze[(i + 1)..]));

    /// <summary>Name im Stamm ganz, ohne Klammer und nur die Klammer: „PA 6 (Polyamid 6)“.</summary>
    private static IEnumerable<string> Schreibweisen(string name) =>
        new[] { name, Klammer().Replace(name, " ") }.Concat(Klammer().Matches(name).Select(m => m.Groups[1].Value)).Select(Schluessel).OfType<string>();

    /// <summary>Werkstoff eines Artikels in einer Zeile, mit Zustand, Sorte und Farbe; null = keiner genannt.</summary>
    public static string? Werkstoffbild(Artikelangaben artikel)
    {
        ArgumentNullException.ThrowIfNull(artikel);
        return Genannt(artikel) is { } name ? string.Join(' ', artikel.Zusaetze.Prepend(artikel.Zustand).Prepend(name).OfType<string>()) + (artikel.Regenerat ? ", Regenerat" : "") : null;
    }

    private static string? Genannt(Artikelangaben artikel) => artikel.Werkstoffe is [var erster, ..] ? erster : artikel.LautZeichnung;

    [GeneratedRegex(@"\(([^()]*)\)")]
    private static partial Regex Klammer();

    [GeneratedRegex("regenerat|rezyklat|mahlgut|regranulat|recycl|regrind", RegexOptions.IgnoreCase)]
    private static partial Regex Aufbereitung();

    [GeneratedRegex(@"\b(regenerat|rezyklat|mahlgut|regranulat|neuware|recycled|virgin)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Herkunftswort();

    /// <summary>Zustand von Metall am Ende: „T6“, „H111“, „+QT“.</summary>
    [GeneratedRegex(@"(\s+[TH]\d{1,5}|\s*\+\s*[A-Z]{1,3})\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Zustandsende();

    private static string? Schluessel(string? text) => Auftragsregeln.Bestellschluessel(text);
}

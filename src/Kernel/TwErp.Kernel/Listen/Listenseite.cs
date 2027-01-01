namespace TwErp.Kernel.Listen;

/// <summary>
/// Abfrage einer Liste, für alle großen Bestände gleich (<c>[AsParameters]</c>): Seite ab 1, Zeilen je Seite
/// (<see cref="Standardgroesse"/>, höchstens <see cref="Hoechstgroesse"/>), Suche (<see cref="Suche.Suchtext"/>), Sortierung nach einem
/// Feld der Zeile (<c>bezeichnung</c>, absteigend <c>-bezeichnung</c>) und genau genannte Nummern („Zuletzt bearbeitet“).
/// Ungültiges lehnt <see cref="Listenschutz.Seitenweise{TZeile}"/> mit 400 am Feld ab, bevor der Endpunkt läuft.
/// </summary>
public sealed record Listenanfrage(int? Seite = null, int? Groesse = null, string? Suche = null, string? Sortierung = null, string[]? Nummern = null)
{
    public const int Standardgroesse = 100;

    public const int Hoechstgroesse = 200;

    /// <summary>Weiter hinten blättert niemand; hält zugleich die Zahl der übersprungenen Zeilen in <c>int</c>.</summary>
    public const int HoechsteSeite = 1_000_000;

    public const int SucheMaxLaenge = 200;

    private const string UnsichtbaresZeichen = "Der Text enthält ein unsichtbares Zeichen. Bitte neu schreiben.";

    public int Zeilen => Groesse ?? Standardgroesse;

    public int Seitennummer => Seite ?? 1;

    public int Uebersprungen => (Seitennummer - 1) * Zeilen;

    /// <summary>Genannte Nummern ohne leere und doppelte; leer = keine Einschränkung.</summary>
    public IReadOnlyList<string> NurNummern { get; } = [.. (Nummern ?? []).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).Distinct(StringComparer.Ordinal)];

    /// <summary>Verstöße gegen die Grenzen, Feld → Meldung; <paramref name="felder"/> = erlaubte Sortierfelder.</summary>
    public IReadOnlyDictionary<string, string> Fehler(IReadOnlyCollection<string> felder)
    {
        ArgumentNullException.ThrowIfNull(felder);
        var fehler = new Dictionary<string, string>();
        if (Seite is < 1 or > HoechsteSeite)
        {
            fehler["seite"] = $"Die Seite muss zwischen 1 und {HoechsteSeite} liegen.";
        }
        if (Groesse is < 1 or > Hoechstgroesse)
        {
            fehler["groesse"] = $"Eine Seite hat 1 bis {Hoechstgroesse} Zeilen.";
        }
        if (Suche is { Length: > SucheMaxLaenge })
        {
            fehler["suche"] = $"Die Suche darf höchstens {SucheMaxLaenge} Zeichen lang sein.";
        }
        // PostgreSQL nimmt das Zeichen nicht an.
        else if (Suche?.Contains('\0', StringComparison.Ordinal) == true)
        {
            fehler["suche"] = UnsichtbaresZeichen;
        }
        if (Nummern is { Length: > Hoechstgroesse })
        {
            fehler["nummern"] = $"Höchstens {Hoechstgroesse} Nummern auf einmal.";
        }
        else if (Nummern?.Any(n => n?.Contains('\0', StringComparison.Ordinal) == true) == true)
        {
            fehler["nummern"] = UnsichtbaresZeichen;
        }
        if (!string.IsNullOrEmpty(Sortierung) && !felder.Contains(Sortierfeld(Sortierung).Feld, StringComparer.Ordinal))
        {
            fehler["sortierung"] = $"Sortieren geht nach {string.Join(", ", felder)} (absteigend mit „-“ davor).";
        }
        return fehler;
    }

    /// <summary><c>-geaendertAm</c> → (geaendertAm, absteigend).</summary>
    public static (string Feld, bool Absteigend) Sortierfeld(string sortierung)
    {
        ArgumentNullException.ThrowIfNull(sortierung);
        return sortierung.StartsWith('-') ? (sortierung[1..], true) : (sortierung, false);
    }
}

/// <summary>Kennzeichen einer Antwort mit begrenzter Zeilenzahl (geprüft in <see cref="Listenschutz"/>).</summary>
internal interface IListenseite
{
    /// <summary>Zeilen in dieser Antwort.</summary>
    int Anzahl { get; }

    int Groesse { get; }
}

/// <summary>
/// Eine Seite einer Liste. <paramref name="Treffer"/>: Zeilen über alle Seiten, die zu Suche und Filtern passen;
/// <paramref name="Gesamt"/>: Bestand ohne Suche und Filter („16 von 50.000 Artikeln“).
/// </summary>
public record Listenseite<T>(IReadOnlyList<T> Zeilen, int Treffer, int Gesamt, int Seite, int Groesse) : IListenseite
{
    int IListenseite.Anzahl => Zeilen.Count;

    /// <summary>Dieselbe Seite mit den Zeilen der Ausgabe.</summary>
    public Listenseite<TNeu> Mit<TNeu>(IReadOnlyList<TNeu> zeilen) => new(zeilen, Treffer, Gesamt, Seite, Groesse);
}

namespace TwErp.Kernel.Mengen;

/// <summary>Physikalische Dimension einer Einheit; umgerechnet wird fest nur innerhalb derselben Dimension.</summary>
public enum Dimension
{
    Anzahl,
    Masse,
    Laenge,
    Flaeche,
    Volumen,
    Zeit,
    Energie,

    /// <summary>Leistung (W, kW); Leistung × Zeit = Energie (<see cref="Leistungsrechnung"/>).</summary>
    Leistung,
}

/// <summary>
/// Feste Einheit des Katalogs: <paramref name="Faktor"/> ist die ganze Zahl kleinster Einheiten der Dimension
/// (1 kg = 1 000 g). <paramref name="Nachkommastellen"/> gilt nur für die Anzeige.
/// </summary>
public sealed record Einheit(string Kennung, string Anzeige, Dimension Dimension, long Faktor, int Nachkommastellen);

/// <summary>Menge mit Einheitenkennung (<c>KG</c>, <c>M2</c> oder eine mandanteneigene Zähleinheit wie <c>PLATTE</c>).</summary>
public readonly record struct Menge(decimal Wert, string Einheit);

/// <summary>Ergebnis einer Rechnung: Wert oder Klartextfehler, nie eine Ausnahme und nie stillschweigend 0.</summary>
public readonly record struct Ergebnis<T>(T Wert, string? Fehler)
{
    public bool Ok => Fehler is null;
}

/// <summary>Erzeugt <see cref="Ergebnis{T}"/>.</summary>
public static class Ergebnis
{
    public static Ergebnis<T> Gut<T>(T wert) => new(wert, null);

    public static Ergebnis<T> Schlecht<T>(string fehler) => new(default!, fehler);
}

/// <summary>
/// Katalog der festen Einheiten (Konzept Kern-Datenmodell 2.1). Kennungen sind stabil und ASCII; gespeichert wird immer
/// die Kennung. Mandanteneigene Zähleinheiten stehen nicht hier, sondern in <c>kern.mengeneinheit</c>.
/// </summary>
public static class Einheiten
{
    public static IReadOnlyList<Einheit> Alle { get; } =
    [
        new("STK", "Stk", Dimension.Anzahl, 1, 0),
        new("G", "g", Dimension.Masse, 1, 1),
        new("KG", "kg", Dimension.Masse, 1_000, 3),
        new("T", "t", Dimension.Masse, 1_000_000, 3),
        new("MM", "mm", Dimension.Laenge, 1, 2),
        new("CM", "cm", Dimension.Laenge, 10, 1),
        new("M", "m", Dimension.Laenge, 1_000, 3),
        new("MM2", "mm²", Dimension.Flaeche, 1, 1),
        new("CM2", "cm²", Dimension.Flaeche, 100, 2),
        new("M2", "m²", Dimension.Flaeche, 1_000_000, 4),
        new("MM3", "mm³", Dimension.Volumen, 1, 0),
        new("CM3", "cm³", Dimension.Volumen, 1_000, 3),
        new("L", "l", Dimension.Volumen, 1_000_000, 3),
        new("M3", "m³", Dimension.Volumen, 1_000_000_000, 6),
        new("S", "s", Dimension.Zeit, 1, 1),
        new("MIN", "min", Dimension.Zeit, 60, 2),
        new("H", "h", Dimension.Zeit, 3_600, 2),
        new("WH", "Wh", Dimension.Energie, 1, 1),
        new("KWH", "kWh", Dimension.Energie, 1_000, 3),
        new("W", "W", Dimension.Leistung, 1, 0),
        new("KW", "kW", Dimension.Leistung, 1_000, 3),
    ];

    private static readonly Dictionary<string, Einheit> NachKennung = Alle.ToDictionary(e => e.Kennung, StringComparer.OrdinalIgnoreCase);

    /// <summary>Feste Einheit zur Kennung (Groß-/Kleinschreibung egal) oder null.</summary>
    public static Einheit? Finde(string? kennung) => kennung is null ? null : NachKennung.GetValueOrDefault(kennung.Trim());

    /// <summary>Kennung ist eine Katalogkennung (darf von keiner Zähleinheit überdeckt werden).</summary>
    public static bool IstFest(string? kennung) => Finde(kennung) is not null;

    /// <summary>Feste Umrechnung innerhalb einer Dimension: <c>wert × faktorVon ÷ faktorNach</c>, erst multiplizieren, dann teilen.</summary>
    public static Ergebnis<Menge> Umrechnen(Menge menge, string zielKennung)
    {
        var von = Finde(menge.Einheit);
        var nach = Finde(zielKennung);
        if (von is null)
        {
            return Ergebnis.Schlecht<Menge>($"Die Einheit „{menge.Einheit}“ ist keine feste Einheit.");
        }
        if (nach is null)
        {
            return Ergebnis.Schlecht<Menge>($"Die Einheit „{zielKennung}“ ist keine feste Einheit.");
        }
        if (von.Dimension != nach.Dimension)
        {
            return Ergebnis.Schlecht<Menge>($"{von.Anzeige} und {nach.Anzeige} haben verschiedene Dimensionen ({von.Dimension}, {nach.Dimension}); dafür braucht es eine Artikelumrechnung.");
        }
        return Rechnen.Sicher(() => new Menge(Rechnen.Bruch(menge.Wert, [von.Faktor], [nach.Faktor]), nach.Kennung));
    }

    /// <summary>Anzeigewert: kaufmännisch gerundet auf die Nachkommastellen der Einheit (Zähleinheiten: 0).</summary>
    public static decimal Runden(Menge menge) =>
        Math.Round(menge.Wert, Finde(menge.Einheit)?.Nachkommastellen ?? 0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Passt der Wert zur Einheit? Meldung am Feld oder null. Zählbares (Stück und jede Zähleinheit des Mandanten) gibt es nur ganz; die eine Regel für Angebot, Bestellung und Preisauskunft.
    /// </summary>
    public static string? Genauigkeit(Menge menge) => Runden(menge) == menge.Wert ? null
        : Finde(menge.Einheit)?.Nachkommastellen is > 0 and var stellen ? $"Höchstens {stellen} Nachkommastellen." : "Nur ganze Zahlen.";

    /// <summary>Anzeigename (<c>m²</c>) bzw. die Kennung selbst bei Zähleinheiten.</summary>
    public static string Anzeige(string kennung) => Finde(kennung)?.Anzeige ?? kennung;
}

/// <summary>Gemeinsame Rechenhilfen ohne Rundung: Brüche aus mehreren Faktoren mit gekürzten ganzzahligen Anteilen.</summary>
internal static class Rechnen
{
    /// <summary><c>wert × Π zaehler ÷ Π nenner</c>; ganzzahlige Faktoren vorher gekürzt, dann erst multiplizieren, dann teilen.</summary>
    public static decimal Bruch(decimal wert, IReadOnlyList<decimal> zaehler, IReadOnlyList<decimal> nenner)
    {
        var z = zaehler.ToList();
        var n = nenner.ToList();
        Kuerzen(z, n);
        var oben = z.Aggregate(wert, (a, b) => a * b);
        var unten = n.Aggregate(1m, (a, b) => a * b);
        return oben / unten;
    }

    private static void Kuerzen(List<decimal> z, List<decimal> n)
    {
        for (var i = 0; i < z.Count; i++)
        {
            for (var j = 0; j < n.Count; j++)
            {
                if (decimal.Truncate(z[i]) == z[i] && decimal.Truncate(n[j]) == n[j] && z[i] != 0 && n[j] != 0)
                {
                    var g = Ggt(decimal.Abs(z[i]), decimal.Abs(n[j]));
                    z[i] /= g;
                    n[j] /= g;
                }
            }
        }
    }

    private static decimal Ggt(decimal a, decimal b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }
        return a;
    }

    public static Ergebnis<T> Sicher<T>(Func<T> rechnung)
    {
        try
        {
            return Ergebnis.Gut(rechnung());
        }
        catch (OverflowException)
        {
            return Ergebnis.Schlecht<T>("Die Menge ist zu groß zum Umrechnen.");
        }
    }
}

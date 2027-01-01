using System.Numerics;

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

/// <summary>Gemeinsame Rechenhilfe: Brüche aus mehreren Faktoren, genau gerechnet und erst am Ende einmal auf decimal gerundet.</summary>
internal static class Rechnen
{
    private const int StellenMax = 28;
    private static readonly BigInteger Groesster = new(decimal.MaxValue);

    /// <summary>
    /// <c>wert × Π zaehler ÷ Π nenner</c> auf die letzte Stelle genau. Mit decimal gerechnet verlöre jeder Schritt über 28 Stellen etwas, und große Zwischenwerte liefen über, obwohl das Ergebnis passt.
    /// </summary>
    public static decimal Bruch(decimal wert, IReadOnlyList<decimal> zaehler, IReadOnlyList<decimal> nenner)
    {
        var (oben, stellen) = Teile(wert);
        foreach (var z in zaehler)
        {
            var (zahl, s) = Teile(z);
            (oben, stellen) = (oben * zahl, stellen + s);
        }
        var unten = BigInteger.One;
        foreach (var n in nenner)
        {
            var (zahl, s) = Teile(n);
            (unten, stellen) = (unten * zahl, stellen - s);
        }
        return Dezimal(oben * Zehn(-stellen), unten * Zehn(stellen), Math.Clamp(stellen, 0, StellenMax));
    }

    /// <summary>Quotient mit so vielen Nachkommastellen, wie decimal fasst, zur geraden Stelle gerundet wie dort. Geht er auf, bleiben keine Nullen über <paramref name="stellen"/> hinaus stehen.</summary>
    private static decimal Dezimal(BigInteger oben, BigInteger unten, int stellen)
    {
        var ganz = BigInteger.Abs(oben / unten);
        for (var s = Math.Min(StellenMax, StellenMax + 1 - (ganz.IsZero ? 0 : (int)BigInteger.Log10(ganz))); s >= 0; s--)
        {
            var q = BigInteger.DivRem(BigInteger.Abs(oben) * Zehn(s), BigInteger.Abs(unten), out var rest);
            var genau = rest.IsZero;
            var haelfte = (rest * 2).CompareTo(BigInteger.Abs(unten));
            if (haelfte > 0 || (haelfte == 0 && !q.IsEven))
            {
                q++;
            }
            if (q > Groesster)
            {
                continue;
            }
            while (genau && s > stellen && (q % 10).IsZero)
            {
                q /= 10;
                s--;
            }
            var bits = decimal.GetBits((decimal)q);
            return new decimal(bits[0], bits[1], bits[2], oben.Sign * unten.Sign < 0, (byte)s);
        }
        throw new OverflowException();
    }

    private static BigInteger Zehn(int hoch) => hoch <= 0 ? BigInteger.One : BigInteger.Pow(10, hoch);

    /// <summary>Ganze Zahl und Nachkommastellen: 12,50 → 1250 und 2.</summary>
    private static (BigInteger Zahl, int Stellen) Teile(decimal d)
    {
        var bits = decimal.GetBits(d);
        return (new BigInteger(new decimal(bits[0], bits[1], bits[2], d < 0, 0)), d.Scale);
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

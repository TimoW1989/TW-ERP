using TwErp.Material.Contracts;

namespace TwErp.Material.Domain;

/// <summary>Toleranzen, die ohne andere Vereinbarung gelten: Dicke je Oberfläche einer Kunststoffplatte, Länge und Breite eines Zuschnitts nach Norm.</summary>
public sealed record Toleranzvorgaben(Dickentoleranz Gehobelt, Dickentoleranz Pressblank, string LaengeBreite)
{
    public const decimal Hoechstens = 100m;
    public const int NormMaxLaenge = 40;

    /// <summary>Entschieden 23.12.2026.</summary>
    public static Toleranzvorgaben Auslieferung { get; } = new(new(0.2m, 0.2m), new(0m, 4m), "DIN ISO 2768-m");

    public Dickentoleranz Dicke(Oberflaeche o) => o == Oberflaeche.Pressblank ? Pressblank : Gehobelt;

    /// <summary>Meldung oder null.</summary>
    public static string? Pruefe(Dickentoleranz t)
    {
        ArgumentNullException.ThrowIfNull(t);
        return t.MinusMm < 0 || t.PlusMm < 0 || t.MinusMm + t.PlusMm == 0 || t.MinusMm > Hoechstens || t.PlusMm > Hoechstens || decimal.Round(t.MinusMm, 3) != t.MinusMm || decimal.Round(t.PlusMm, 3) != t.PlusMm
            ? "Millimeter ab 0, nicht beide 0, höchstens drei Nachkommastellen." : null;
    }

    /// <summary>„± 0,2“, sonst „−0/+4“.</summary>
    public static string Text(Dickentoleranz t, bool en)
    {
        ArgumentNullException.ThrowIfNull(t);
        return t.MinusMm == t.PlusMm ? $"± {Belegworte.Zahl(t.PlusMm, en)}" : $"−{Belegworte.Zahl(t.MinusMm, en)}/+{Belegworte.Zahl(t.PlusMm, en)}";
    }
}

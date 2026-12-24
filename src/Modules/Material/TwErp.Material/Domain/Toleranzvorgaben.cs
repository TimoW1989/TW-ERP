using TwErp.Material.Contracts;

namespace TwErp.Material.Domain;

/// <summary>Toleranzen, die ohne andere Vereinbarung gelten: Dicke je Oberfläche einer Kunststoffplatte, Länge und Breite eines Zuschnitts nach Norm.</summary>
public sealed record Toleranzvorgaben(Dickentoleranz Gehobelt, Dickentoleranz Pressblank, string LaengeBreite)
{
    public const decimal Hoechstens = 100m;
    public const int NormMaxLaenge = 40;

    /// <summary>Entschieden 23.12.2026.</summary>
    public static Toleranzvorgaben Auslieferung { get; } = new(new(0.2m, 0.2m), new(0m, 4m), "DIN ISO 2768-m");

    /// <summary>Ganze gehobelte Platten; Zuschnitte folgen <see cref="Gehobelt"/>.</summary>
    public Plattentoleranzen Platte { get; init; } = Plattentoleranzen.Auslieferung;

    public Dickentoleranz Dicke(Oberflaeche o) => o == Oberflaeche.Pressblank ? Pressblank : Gehobelt;

    /// <summary>Meldung oder null.</summary>
    public static string? Pruefe(Dickentoleranz t)
    {
        ArgumentNullException.ThrowIfNull(t);
        return t.MinusMm < 0 || t.PlusMm < 0 || t.MinusMm + t.PlusMm == 0 || t.MinusMm > Hoechstens || t.PlusMm > Hoechstens || decimal.Round(t.MinusMm, 3) != t.MinusMm || decimal.Round(t.PlusMm, 3) != t.PlusMm
            ? "Millimeter ab 0, nicht beide 0, höchstens drei Nachkommastellen." : null;
    }

    /// <summary>Hält eine Platte, wie sie aus der Presse kommt, die Toleranz ein? Nur wenn sie die Vorgabe ganz enthält. Meldung oder null.</summary>
    public static string? Pressbar(Dickentoleranz vereinbart, Dickentoleranz vorgabe)
    {
        ArgumentNullException.ThrowIfNull(vereinbart);
        ArgumentNullException.ThrowIfNull(vorgabe);
        return vereinbart.MinusMm >= vorgabe.MinusMm && vereinbart.PlusMm >= vorgabe.PlusMm ? null
            : $"Pressblank gibt es mit {Text(vorgabe, false)} mm. Für {Text(vereinbart, false)} mm muss die Platte gehobelt werden: Oberfläche „gehobelt“ wählen oder die Toleranz leer lassen.";
    }

    /// <summary>„± 0,2“, sonst „−0/+4“.</summary>
    public static string Text(Dickentoleranz t, bool en)
    {
        ArgumentNullException.ThrowIfNull(t);
        return t.MinusMm == t.PlusMm ? $"± {Belegworte.Zahl(t.PlusMm, en)}" : $"−{Belegworte.Zahl(t.MinusMm, en)}/+{Belegworte.Zahl(t.PlusMm, en)}";
    }
}

/// <summary>Dickentoleranz ganzer gehobelter Platten nach ihrer Dicke; jede Grenze zählt noch zur dünneren Stufe.</summary>
public sealed record Plattentoleranzen(Dickentoleranz Duenn, Dickentoleranz Mittel, Dickentoleranz Dick, decimal DuennBisMm, decimal MittelBisMm)
{
    public const decimal GrenzeHoechstens = 1000m;

    /// <summary>Entschieden: bis 30 mm ± 0,2, über 30 bis 120 mm ± 0,3, darüber ± 0,5.</summary>
    public static Plattentoleranzen Auslieferung { get; } = new(new(0.2m, 0.2m), new(0.3m, 0.3m), new(0.5m, 0.5m), 30m, 120m);

    public Dickentoleranz Zu(decimal dickeMm) => dickeMm <= DuennBisMm ? Duenn : dickeMm <= MittelBisMm ? Mittel : Dick;

    /// <summary>Meldungen je Feld; leer, wenn alles stimmt.</summary>
    public IReadOnlyDictionary<string, string> Pruefe()
    {
        var fehler = new Dictionary<string, string>();
        foreach (var (feld, wert) in new[] { ("duenn", Duenn), ("mittel", Mittel), ("dick", Dick) })
        {
            if (wert is null || Toleranzvorgaben.Pruefe(wert) is not null)
            {
                fehler[feld] = wert is null ? "Die Toleranz fehlt." : Toleranzvorgaben.Pruefe(wert)!;
            }
        }
        foreach (var (feld, wert) in new[] { ("duennBisMm", DuennBisMm), ("mittelBisMm", MittelBisMm) })
        {
            if (wert is <= 0 or > GrenzeHoechstens || decimal.Round(wert, 3) != wert)
            {
                fehler[feld] = "Millimeter größer als 0, höchstens 1.000 und drei Nachkommastellen.";
            }
        }
        if (fehler.Count == 0 && MittelBisMm <= DuennBisMm)
        {
            fehler["mittelBisMm"] = "Die zweite Grenze muss über der ersten liegen.";
        }
        return fehler;
    }
}

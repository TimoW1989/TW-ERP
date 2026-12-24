using System.Globalization;

namespace TwErp.Ressourcen.Domain;

/// <summary>Feste Zeiten eines Presszyklus in Minuten für einen Bereich der Rohdicke (beide Grenzen einschließlich).</summary>
/// <param name="Presse">Arbeitsplatznummer; null = alle Pressen.</param>
public sealed record Presszeit(
    string? Presse,
    decimal DickeVonMm,
    decimal DickeBisMm,
    decimal VorbereitungMin,
    decimal HeizenMin,
    decimal HaltenMin,
    decimal KuehlenMin,
    decimal EntnahmeMin,
    string? Bemerkung = null)
{
    public bool Gilt(decimal rohdicke) => DickeVonMm <= rohdicke && rohdicke <= DickeBisMm;

    /// <summary>So lange ist die Presse mit einer Beladung belegt.</summary>
    public decimal BelegungMin => HeizenMin + HaltenMin + KuehlenMin + EntnahmeMin;

    /// <summary>
    /// Abstand zwischen zwei Beladungen. Die nächste Form wird vorbereitet, während die Presse läuft; deshalb zählt die Vorbereitung nur,
    /// wenn sie länger dauert als die Belegung.
    /// </summary>
    public decimal ZyklusMin => Math.Max(BelegungMin, VorbereitungMin);

    public bool VorbereitungBestimmt => VorbereitungMin > BelegungMin;

    /// <summary>Zyklus geteilt durch Etagen, auf 0,1 min gerundet; null ohne Etagen.</summary>
    public decimal? JePlatteMin(int? etagen) => etagen is > 0 and { } n ? decimal.Round(ZyklusMin / n, 1, MidpointRounding.AwayFromZero) : null;
}

/// <summary>Bereich der Rohdicke in mm, beide Grenzen einschließlich.</summary>
public sealed record Dickenbereich(decimal VonMm, decimal BisMm);

/// <summary>Eingabe einer Zeile der Presszeiten, wie der Anwender sie erfasst.</summary>
public sealed record Presszeitwerte(
    string? Werkstoff,
    decimal? DickeVonMm,
    decimal? DickeBisMm,
    decimal? VorbereitungMin,
    decimal? HeizenMin,
    decimal? HaltenMin,
    decimal? KuehlenMin,
    decimal? EntnahmeMin,
    string? Bemerkung);

/// <summary>Regeln der Pflegetabelle „Presszeiten“ (OP4P) und die Rohdicke. Keine Formel über die Dicke: Es gilt, was eingetragen ist.</summary>
public static class Presszeitregeln
{
    public const int WerkstoffMaxLaenge = 40;
    public const int BemerkungMaxLaenge = 200;
    public const decimal MaxDickeMm = ArbeitsplatzRegeln.MaxPressDickeMm;
    public const decimal MaxMinuten = 1_440m;

    /// <summary>Kleinster Schritt der Dicke: 20 und 20,1 grenzen ohne Lücke aneinander.</summary>
    public const decimal SchrittMm = 0.1m;

    /// <summary>Pressblank: so viel darf die Platte dicker sein als bestellt, dünner nie.</summary>
    public const decimal PressblankPlusMm = 4m;

    /// <summary>Beide Seiten gehobelt: mindestens so viel Zugabe insgesamt, auch wenn die Vorgabe (OMB2) kleiner ist.</summary>
    public const decimal MinHobelzugabeMm = 2m;

    /// <summary>Rohdicke, die gepresst werden muss; auf 0,1 mm aufgerundet.</summary>
    public static decimal Rohdicke(decimal fertigdicke, bool gehobelt, decimal? hobelzugabe) =>
        gehobelt ? decimal.Ceiling((fertigdicke + Math.Max(hobelzugabe ?? 0m, MinHobelzugabeMm)) / SchrittMm) * SchrittMm : fertigdicke;

    public static Dictionary<string, string> Pruefe(Presszeitwerte w)
    {
        ArgumentNullException.ThrowIfNull(w);
        var fehler = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(w.Werkstoff) || w.Werkstoff.Length > WerkstoffMaxLaenge)
        {
            fehler["werkstoff"] = "Den Werkstoff wählen.";
        }
        foreach (var (feld, wert, name) in new[] { ("dickeVonMm", w.DickeVonMm, "von"), ("dickeBisMm", w.DickeBisMm, "bis") })
        {
            if (!Dicke(wert))
            {
                fehler[feld] = $"Die Rohdicke „{name}“ fehlt oder liegt nicht zwischen 0,1 und 1.000 mm (höchstens eine Nachkommastelle).";
            }
        }
        if (fehler.Count == 0 && w.DickeVonMm > w.DickeBisMm)
        {
            fehler["dickeBisMm"] = "Die Rohdicke „bis“ darf nicht kleiner sein als „von“.";
        }
        foreach (var (feld, wert, name, min) in new[]
        {
            ("vorbereitungMin", w.VorbereitungMin, "Vorbereitung", 0m),
            ("heizenMin", w.HeizenMin, "Heizen", 0.1m),
            ("haltenMin", w.HaltenMin, "Halten", 0m),
            ("kuehlenMin", w.KuehlenMin, "Kühlen", 0m),
            ("entnahmeMin", w.EntnahmeMin, "Entnahme", 0m),
        })
        {
            if (wert is not { } v || v < min || v > MaxMinuten || decimal.Round(v, 1) != v)
            {
                fehler[feld] = $"{name}: Minuten zwischen {Zahl(min)} und 1.440 eintragen (höchstens eine Nachkommastelle).";
            }
        }
        if (w.Bemerkung?.Length > BemerkungMaxLaenge)
        {
            fehler["bemerkung"] = $"Die Bemerkung hat höchstens {BemerkungMaxLaenge} Zeichen.";
        }
        return fehler;
    }

    /// <summary>Gültige Angabe einer Dicke: 0,1 bis 1.000 mm in Schritten von 0,1.</summary>
    public static bool Dicke(decimal? mm) => mm is >= SchrittMm and <= MaxDickeMm && decimal.Round(mm.Value, 1) == mm.Value;

    /// <summary>
    /// Meldung, wenn sich der Bereich mit einer vorhandenen Zeile desselben Werkstoffs und derselben Presse überschneidet, sonst null. Eine Zeile für
    /// eine einzelne Presse darf neben einer für alle Pressen stehen; sie geht vor.
    /// </summary>
    public static string? Ueberlappung(Dickenbereich neu, IEnumerable<Dickenbereich> vorhandene)
    {
        ArgumentNullException.ThrowIfNull(neu);
        return vorhandene.OrderBy(v => v.VonMm).FirstOrDefault(v => v.VonMm <= neu.BisMm && neu.VonMm <= v.BisMm) is { } v
            ? $"Für {Text(v)} gibt es schon eine Zeile. Beide Grenzen zählen mit: Nach {Zahl(v.BisMm)} mm beginnt der nächste Bereich bei {Zahl(v.BisMm + SchrittMm)} mm."
            : null;
    }

    /// <summary>Teile von <paramref name="gesamt"/>, die keiner der Bereiche abdeckt.</summary>
    public static IReadOnlyList<Dickenbereich> Luecken(Dickenbereich gesamt, IEnumerable<Dickenbereich> bereiche)
    {
        ArgumentNullException.ThrowIfNull(gesamt);
        var (luecken, ab) = (new List<Dickenbereich>(), gesamt.VonMm);
        foreach (var b in bereiche.Where(b => b.BisMm >= gesamt.VonMm && b.VonMm <= gesamt.BisMm).OrderBy(b => b.VonMm))
        {
            if (b.VonMm > ab)
            {
                luecken.Add(new(ab, b.VonMm - SchrittMm));
            }
            ab = Math.Max(ab, b.BisMm + SchrittMm);
        }
        if (ab <= gesamt.BisMm)
        {
            luecken.Add(new(ab, gesamt.BisMm));
        }
        return luecken;
    }

    /// <summary>Zeile für Presse und Rohdicke: die der Presse vor der für alle Pressen; null = nicht gepflegt.</summary>
    public static Presszeit? Finde(IEnumerable<Presszeit> zeiten, string presse, decimal rohdicke) =>
        zeiten.Where(z => z.Gilt(rohdicke) && (z.Presse is null || z.Presse == presse)).OrderBy(z => z.Presse is null).FirstOrDefault();

    public static string Text(Dickenbereich b)
    {
        ArgumentNullException.ThrowIfNull(b);
        return b.VonMm == b.BisMm ? $"{Zahl(b.VonMm)} mm" : $"{Zahl(b.VonMm)} bis {Zahl(b.BisMm)} mm";
    }

    internal static string Zahl(decimal wert) => wert.ToString("#,##0.#", CultureInfo.GetCultureInfo("de-DE"));
}

using System.Globalization;

namespace TwErp.Kalkulation.Domain.Fremdleistungen;

/// <summary>Stufe eines Staffelpreises: ab dieser Bezugsmenge (Stück, kg oder m²) gilt der Preis für die ganze Menge.</summary>
/// <param name="AbMenge">Einschließlich; die erste Stufe beginnt bei 0.</param>
/// <param name="PreisEuro">Preis je Basiseinheit.</param>
public sealed record Preisstufe(decimal AbMenge, decimal PreisEuro);

/// <summary>
/// Staffelpreise einer Fremdleistung. Der Rechenkern kennt nur einen Preis je Fremdarbeitsgang; <see cref="Anwenden"/> setzt vor dem Rechnen den der
/// jeweiligen Menge ein, <see cref="Kalkulationsrechnung"/> ruft es für jede Staffelmenge.
/// </summary>
public static class Fremdstaffel
{
    public const int StufenMax = 10;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Bezugsmenge eines Loses wie im Rechenkern: Fertigungsmenge × Stückwert; pauschal 1. Null, wenn Gewicht oder Oberfläche fehlt.</summary>
    public static decimal? Bezugsmenge(Abrechnungsbasis basis, int fertigungsmenge, decimal? fertiggewichtKg, decimal? oberflaecheM2) => basis switch
    {
        Abrechnungsbasis.Pauschal => 1m,
        Abrechnungsbasis.JeKg => fertiggewichtKg is > 0 and var kg ? fertigungsmenge * kg : null,
        Abrechnungsbasis.JeM2 => oberflaecheM2 is > 0 and var m2 ? fertigungsmenge * m2 : null,
        _ => fertigungsmenge,
    };

    /// <summary>Geltende Stufe: die letzte, deren Grenze erreicht ist. <paramref name="staffel"/> ist geprüft (<see cref="Pruefe"/>).</summary>
    public static Preisstufe Stufe(IReadOnlyList<Preisstufe> staffel, decimal bezugsmenge)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        return staffel.Last(s => s.AbMenge <= bezugsmenge);
    }

    /// <summary>Meldung zur ersten falschen Stufe oder null.</summary>
    public static string? Pruefe(Abrechnungsbasis basis, IReadOnlyList<Preisstufe>? staffel)
    {
        if (staffel is not { Count: > 0 } || staffel.Any(s => s is null))
        {
            return "Der Preis fehlt.";
        }
        if (staffel.Count > StufenMax)
        {
            return $"Höchstens {StufenMax} Staffelstufen.";
        }
        if (staffel[0].AbMenge != 0m)
        {
            return "Die erste Stufe beginnt bei 0.";
        }
        if (basis == Abrechnungsbasis.Pauschal && staffel.Count > 1)
        {
            return "Ein Pauschalpreis hat keine Staffel.";
        }
        for (var i = 0; i < staffel.Count; i++)
        {
            if (staffel[i].PreisEuro is < 0 or > Rechenkern.Grenzen.Betrag)
            {
                return "Ein Preis darf nicht negativ und nicht größer als 1.000.000.000 € sein.";
            }
            if (staffel[i].AbMenge > Rechenkern.Grenzen.Betrag || (i > 0 && staffel[i].AbMenge <= staffel[i - 1].AbMenge))
            {
                return $"Die Staffelmengen müssen ansteigen ({staffel[i].AbMenge.ToString("0.######", De)}).";
            }
        }
        return null;
    }

    /// <summary>Auftrag für eine Staffelmenge: Fremdarbeitsgänge mit Staffel tragen den Preis ihrer Bezugsmenge, alles andere bleibt unverändert.</summary>
    public static Kalkulationsauftrag Anwenden(Kalkulationsauftrag auftrag, int menge)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        // Nicht rechenbare Mengen und fehlende Listen meldet der Rechenkern.
        if (auftrag.Arbeitsgaenge?.Any(a => a?.Fremd?.Staffel is { Count: > 0 }) != true || menge is <= 0 or > Rechenkern.Grenzen.Menge
            || auftrag.Einstellteile is < 0 or > Rechenkern.Grenzen.Einstellteile || auftrag.AusschussProzent is < 0 or >= 100)
        {
            return auftrag;
        }
        var fertigungsmenge = Rechenkern.Fertigungsmenge(menge, auftrag.Einstellteile, auftrag.AusschussProzent);
        return auftrag with
        {
            Arbeitsgaenge = [.. auftrag.Arbeitsgaenge.Select(ag =>
            {
                if (ag?.Fremd is not { Staffel: { Count: > 0 } staffel } f)
                {
                    return ag!;
                }
                if (Pruefe(f.Basis, staffel) is { } fehler)
                {
                    throw new ArgumentException($"Arbeitsgang {ag.Nummer}: {fehler}", nameof(auftrag));
                }
                return Bezugsmenge(f.Basis, fertigungsmenge, auftrag.FertiggewichtKg, auftrag.OberflaecheM2) is { } bezug
                    ? ag with { Fremd = f with { PreisEuro = Stufe(staffel, bezug).PreisEuro } }
                    : ag;
            })],
        };
    }
}

/// <summary>
/// Einziger Weg der Kalkulation zum Rechenkern: je Menge erst den Staffelpreis der Fremdleistungen einsetzen, dann rechnen. Ohne Staffel ist das Ergebnis
/// das des Rechenkerns.
/// </summary>
public static class Kalkulationsrechnung
{
    public static Kalkulationsergebnis Berechne(Kalkulationsauftrag auftrag, Kalkulationsschema? schema = null)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        return MitPreisen(Fremdstaffel.Anwenden(auftrag, auftrag.Losgroesse), a => Rechenkern.Berechne(a, schema));
    }

    /// <summary>Staffelpreise: je Menge ein Los, aufsteigend und ohne Dubletten.</summary>
    public static IReadOnlyList<Staffelstufe> Staffel(Kalkulationsauftrag auftrag, IEnumerable<int> mengen, Kalkulationsschema? schema = null)
    {
        ArgumentNullException.ThrowIfNull(mengen);
        return [.. mengen.Distinct().Order().SelectMany(m => Rechenkern.Staffel(Fremdstaffel.Anwenden(auftrag, m), [m], schema))];
    }

    /// <summary>Der Preis, mit dem gerechnet ist, steht am Arbeitsgang: Bei einer Staffel hängt er an der Menge.</summary>
    private static Kalkulationsergebnis MitPreisen(Kalkulationsauftrag auftrag, Func<Kalkulationsauftrag, Kalkulationsergebnis> rechne)
    {
        var e = rechne(auftrag);
        return auftrag.Arbeitsgaenge.All(a => a.Fremd is null) ? e
            : e with { Arbeitsgaenge = [.. e.Arbeitsgaenge.Zip(auftrag.Arbeitsgaenge, (k, a) => a.Fremd is { } f ? k with { PreisEuro = f.PreisEuro } : k)] };
    }
}

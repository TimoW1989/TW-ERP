using TwErp.Kernel.Mengen;

namespace TwErp.Angebot.Domain;

/// <summary>Ob eine Position in die Summe zählt.</summary>
public enum Zaehlweise
{
    Normal,

    /// <summary>Statt der Hauptposition; zählt nicht.</summary>
    Alternative,

    /// <summary>Auf Wunsch zusätzlich; zählt nicht.</summary>
    Optional,
}

/// <summary>Position für die Summe.</summary>
/// <param name="Werte">Positionswert je Mengenzeile; null = noch ohne Preis. Leer bei einer Textposition.</param>
public sealed record Wertposition(IReadOnlyList<decimal?> Werte, Zaehlweise Zaehlweise = Zaehlweise.Normal);

/// <summary>Summen eines Angebots.</summary>
/// <param name="Netto">Zählende Positionen und Zuschläge; null bei Staffeln, fehlenden Preisen oder ohne Position mit Preis.</param>
/// <param name="Staffel">Eine zählende Position hat mehrere Mengenzeilen: Der Beleg zeigt keine Summe.</param>
/// <param name="Angebotswert">Je zählender Position die größte Mengenzeile, dazu die Zuschläge; Maß für die Freigabegrenze.</param>
/// <param name="Steuer">Umsatzsteuer, wenn der Endbetrag ausgewiesen wird; sonst null.</param>
/// <param name="Endbetrag">Netto + Steuer; sonst null.</param>
public sealed record Angebotssumme(decimal? Netto, bool Staffel, decimal Angebotswert, decimal? Steuer, decimal? Endbetrag);

/// <summary>Position für den Höchstwert.</summary>
/// <param name="Wert">Größte Mengenzeile.</param>
/// <param name="Bezug">Hauptposition einer Alternative, Teil der Einmalkosten.</param>
public sealed record Wertgruppe(Guid Id, decimal Wert, Zaehlweise Zaehlweise, bool Einmalkosten, Guid? Bezug);

public static class Summenregel
{
    /// <summary>
    /// Was eine Bestellung höchstens wert sein kann: je Gruppe die teuerste Wahl mit ihren Einmalkosten, dazu alles auf Wunsch. Danach richtet sich die Freigabe, sonst käme eine teure Alternative ohne sie hinaus.
    /// </summary>
    public static decimal Hoechstwert(IReadOnlyList<Wertgruppe> positionen, decimal zuschlaege = 0m)
    {
        ArgumentNullException.ThrowIfNull(positionen);
        var ids = positionen.Select(p => p.Id).ToHashSet();
        decimal Mit(Wertgruppe p) => p.Wert + positionen.Where(e => e.Einmalkosten && e.Bezug == p.Id && e.Id != p.Id).Sum(e => e.Wert);
        var frei = positionen.Where(p => !p.Einmalkosten || p.Bezug is not { } b || !ids.Contains(b)).ToList();
        var haupt = frei.Where(p => p.Zaehlweise == Zaehlweise.Normal).Sum(p => frei.Where(a => a.Zaehlweise == Zaehlweise.Alternative && a.Bezug == p.Id).Select(Mit).Append(Mit(p)).Max());
        var ohneHaupt = frei.Where(a => a.Zaehlweise == Zaehlweise.Alternative && !frei.Exists(p => p.Zaehlweise == Zaehlweise.Normal && p.Id == a.Bezug)).Sum(Mit);
        return haupt + ohneHaupt + frei.Where(p => p.Zaehlweise == Zaehlweise.Optional).Sum(Mit) + zuschlaege;
    }

    /// <summary>
    /// Was nach einer Teilabsage noch zu bestellen ist, ohne Zuschläge; ohne Absage ist es der Angebotswert. Einmalkosten gehen mit ihrem Teil. Für eine abgesagte Hauptposition zählt die teuerste Alternative,
    /// die der Kunde noch nehmen kann.
    /// </summary>
    public static decimal OffenerWert(IReadOnlyList<Wertgruppe> positionen, IReadOnlySet<Guid> abgesagt)
    {
        ArgumentNullException.ThrowIfNull(positionen);
        ArgumentNullException.ThrowIfNull(abgesagt);
        var teile = positionen.Where(p => !p.Einmalkosten).Select(p => p.Id).ToHashSet();
        bool Folgt(Wertgruppe p) => p is { Einmalkosten: true, Bezug: { } b } && teile.Contains(b);
        var offen = positionen.Where(p => !abgesagt.Contains(p.Id)).ToList();
        decimal Mit(Wertgruppe p) => p.Wert + offen.Where(e => Folgt(e) && e.Bezug == p.Id).Sum(e => e.Wert);
        return positionen.Where(p => p.Zaehlweise == Zaehlweise.Normal && !Folgt(p))
            .Sum(p => !abgesagt.Contains(p.Id) ? Mit(p) : offen.Where(a => a.Zaehlweise == Zaehlweise.Alternative && a.Bezug == p.Id).Select(Mit).DefaultIfEmpty(0m).Max());
    }

    /// <param name="steuersatz">In %; null = nur Nettopreise.</param>
    /// <param name="zuschlaege">Summe der Zuschlagszeilen; zählt nur, wenn es eine Summe gibt.</param>
    public static Angebotssumme Berechne(IEnumerable<Wertposition> positionen, decimal? steuersatz = null, decimal zuschlaege = 0m)
    {
        ArgumentNullException.ThrowIfNull(positionen);
        var zaehlend = positionen.Where(p => p.Zaehlweise == Zaehlweise.Normal && p.Werte.Count > 0).ToList();
        var staffel = zaehlend.Exists(p => p.Werte.Count > 1);
        var angebotswert = zaehlend.Sum(p => p.Werte.Max() ?? 0m);
        if (staffel || zaehlend.Count == 0 || zaehlend.Exists(p => p.Werte[0] is null))
        {
            return new(null, staffel, angebotswert, null, null);
        }
        var netto = zaehlend.Sum(p => p.Werte[0]!.Value) + zuschlaege;
        var steuer = steuersatz is { } s ? Geldrundung.Cent(netto * s / 100m) : (decimal?)null;
        return new(netto, false, angebotswert + zuschlaege, steuer, netto + steuer);
    }
}

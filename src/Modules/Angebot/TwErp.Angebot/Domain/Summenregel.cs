using TwErp.Kernel.Mengen;

namespace TwErp.Angebot.Domain;

/// <summary>Ob eine Position in die Summe zählt. Erfassen lassen sich Alternativen und optionale Positionen mit Paket 2; die Regel gilt schon.</summary>
public enum Zaehlweise
{
    Normal,
    Alternative,
    Optional,
}

/// <summary>Position für die Summe.</summary>
/// <param name="Werte">Positionswert je Mengenzeile; null = noch ohne Preis. Leer bei einer Textposition.</param>
public sealed record Wertposition(IReadOnlyList<decimal?> Werte, Zaehlweise Zaehlweise = Zaehlweise.Normal);

/// <summary>Summen eines Angebots.</summary>
/// <param name="Netto">Summe der zählenden Positionen; null bei Staffeln, fehlenden Preisen oder ohne Position mit Preis.</param>
/// <param name="Staffel">Eine zählende Position hat mehrere Mengenzeilen: Der Beleg zeigt keine Summe.</param>
/// <param name="Angebotswert">Je zählender Position die größte Mengenzeile; Maß für die Freigabegrenze.</param>
/// <param name="Steuer">Umsatzsteuer, wenn der Endbetrag ausgewiesen wird; sonst null.</param>
/// <param name="Endbetrag">Netto + Steuer; sonst null.</param>
public sealed record Angebotssumme(decimal? Netto, bool Staffel, decimal Angebotswert, decimal? Steuer, decimal? Endbetrag);

public static class Summenregel
{
    /// <param name="steuersatz">In %; null = nur Nettopreise.</param>
    public static Angebotssumme Berechne(IEnumerable<Wertposition> positionen, decimal? steuersatz = null)
    {
        ArgumentNullException.ThrowIfNull(positionen);
        var zaehlend = positionen.Where(p => p.Zaehlweise == Zaehlweise.Normal && p.Werte.Count > 0).ToList();
        var staffel = zaehlend.Exists(p => p.Werte.Count > 1);
        var angebotswert = zaehlend.Sum(p => p.Werte.Max() ?? 0m);
        if (staffel || zaehlend.Count == 0 || zaehlend.Exists(p => p.Werte[0] is null))
        {
            return new(null, staffel, angebotswert, null, null);
        }
        var netto = zaehlend.Sum(p => p.Werte[0]!.Value);
        var steuer = steuersatz is { } s ? Geldrundung.Cent(netto * s / 100m) : (decimal?)null;
        return new(netto, false, angebotswert, steuer, netto + steuer);
    }
}

/// <summary>Ab hier braucht ein Angebot die Freigabe einer zweiten Person (entschieden 23.12.2026: 10.000 € und 5 %).</summary>
public sealed record Freigabegrenzen(decimal AngebotswertEuro, decimal NachlassProzent)
{
    public static Freigabegrenzen AbWerk { get; } = new(10_000m, 5m);
}

/// <summary>
/// Prüft die Grenzen und nennt die Gründe. Bis Paket 3 (Freigabe durch eine zweite Person) sperrt das Ergebnis nichts, die Seite zeigt es nur an. Von der
/// Preisgrenze der Kalkulation weiß die Regel nichts: Sie wird dem Vertrieb nie gezeigt, auch nicht als Meldung.
/// </summary>
public static class Freigaberegel
{
    /// <param name="groessterNachlass">Größte Abweichung einer Mengenzeile nach unten in %; null oder negativ = keine.</param>
    public static IReadOnlyList<string> Gruende(decimal angebotswert, decimal? groessterNachlass, Freigabegrenzen grenzen)
    {
        ArgumentNullException.ThrowIfNull(grenzen);
        List<string> gruende = [];
        if (angebotswert > grenzen.AngebotswertEuro)
        {
            gruende.Add($"Angebotswert {Angebotstext.Betrag(angebotswert)}\u00a0€ über {Angebotstext.Betrag(grenzen.AngebotswertEuro)}\u00a0€");
        }
        if (groessterNachlass > grenzen.NachlassProzent)
        {
            gruende.Add($"Nachlass {Angebotstext.Prozent(groessterNachlass.Value)} über {Angebotstext.Prozent(grenzen.NachlassProzent)}");
        }
        return gruende;
    }
}

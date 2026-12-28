using System.Globalization;

namespace TwErp.Auftrag.Domain;

/// <summary>Wer die Änderung nach der Bestätigung auslöst.</summary>
public enum Aenderungsausloeser
{
    Kunde,
    Wir,
}

/// <summary>Fester Katalog der Stornogründe (Konzept Auftrag, 8).</summary>
public enum Stornogrund
{
    BedarfEntfallen,
    Termin,
    Preis,
    Fehlbestellung,
    Sonstiges,
}

/// <summary>Was ein Änderungsantrag an einem bestätigten Auftrag anders macht.</summary>
public enum Aenderungsmerkmal
{
    NeuePosition,
    Storno,
    Artikel,
    Index,
    Menge,
    Termin,
    Preis,
    Zuschlag,
    Netto,
}

/// <summary>Preis einer geänderten Position aus Sicht der Freigabe.</summary>
/// <param name="Gefunden">Preis aus Angebot oder Preisliste zur neuen Menge, je Preiseinheit; null = es gibt keinen.</param>
/// <param name="VereinbartJeStueck">Preis je Einheit aus der Bestätigung, mit der die Position zum ersten Mal vereinbart wurde; null bei neuen Positionen.</param>
/// <param name="WareGeaendert">Menge, Artikel oder Index sind andere als bestätigt.</param>
/// <param name="PreisGeaendert">Der Preis je Einheit ist ein anderer als bestätigt.</param>
public sealed record Aenderungspreis(int Position, decimal Preis, int Preiseinheit, decimal Wert, decimal? Gefunden, decimal? VereinbartJeStueck, bool WareGeaendert, bool PreisGeaendert);

/// <summary>Position des ganzen Auftrags für die Summe der Abweichungen, auch eine, die diese Änderung nicht berührt.</summary>
/// <param name="VereinbartJeStueck">Zuerst vereinbarter Preis je Einheit; bei einer Position dieser Änderung null.</param>
/// <param name="AndereWare">Menge, Artikel oder Index sind andere als bei der ersten Vereinbarung: Dann zählt der Preis, der dafür gefunden wurde.</param>
/// <param name="Nachtraeglich">Kam erst nach der ersten Bestätigung dazu.</param>
public sealed record Auftragspreisstand(int Position, decimal Menge, decimal Preis, int Preiseinheit, decimal Wert, decimal? Gefunden, decimal? VereinbartJeStueck, bool AndereWare, bool Nachtraeglich)
{
    /// <summary>Um so viel liegt die Position unter ihrem Vergleichspreis. Ein höherer Preis gleicht eine andere Position nicht aus; ein nachträglicher Preis ohne Vergleich zählt ganz.</summary>
    public decimal Abweichung
    {
        get
        {
            var gefunden = Gefunden is { } g ? g / Preiseinheit : (decimal?)null;
            var vergleich = AndereWare ? gefunden ?? VereinbartJeStueck : gefunden is { } x && VereinbartJeStueck is { } v ? Math.Max(x, v) : gefunden ?? VereinbartJeStueck;
            var darunter = vergleich is { } soll ? Math.Max(0m, (soll * Menge) - Wert) : 0m;
            return Math.Round(darunter + (Nachtraeglich && Gefunden is null ? Wert : 0m), 2, MidpointRounding.AwayFromZero);
        }
    }
}

/// <summary>
/// Wann ein geänderter Preis eine zweite Person braucht. Gemessen wird nie am zuletzt bestätigten Preis: Sonst käme man mit mehreren kleinen Schritten an der Grenze vorbei.
/// </summary>
public static class Aenderungsfreigabe
{
    public static IReadOnlyList<string> Gruende(IEnumerable<Aenderungspreis> preise, Freigabegrenzen grenzen, string waehrung)
    {
        ArgumentNullException.ThrowIfNull(preise);
        ArgumentNullException.ThrowIfNull(grenzen);
        return [.. preise.Where(p => p.WareGeaendert || p.PreisGeaendert || p.VereinbartJeStueck is null).Select(p => Grund(p, grenzen, waehrung)).OfType<string>()];
    }

    private static string? Grund(Aenderungspreis p, Freigabegrenzen grenzen, string waehrung)
    {
        // Neue Position, oder eine andere Menge mit eigenem Preis: dieselbe Regel wie vor der Bestätigung.
        var ueblich = Freigaberegel.Gruende([new(p.Position, p.Preis, p.Preiseinheit, p.Wert, p.Gefunden)], grenzen, false, waehrung);
        if (p.VereinbartJeStueck is not { } vereinbart || (p.WareGeaendert && p.Gefunden is not null))
        {
            return ueblich is [var grund, ..] ? grund : null;
        }
        var jeStueck = p.Preis / p.Preiseinheit;
        if (Freigaberegel.Abweichung(vereinbart, jeStueck) is { } prozent && prozent > grenzen.Prozent)
        {
            return $"Position {p.Position}: {Math.Round(prozent, 2, MidpointRounding.AwayFromZero).ToString("0.##", Auftragsregeln.De)}\u00a0% unter dem ursprünglich vereinbarten Preis";
        }
        // Dieselbe Ware, nicht billiger als vereinbart: Darüber hat schon die erste Bestätigung entschieden.
        return !p.WareGeaendert && jeStueck >= vereinbart ? null : ueblich is [var weiterer, ..] ? weiterer : null;
    }

    /// <summary>
    /// Die Eurogrenze gilt auch für die Summe aller Abweichungen im Auftrag, über alle Änderungen hinweg. Gefragt wird nur, wenn diese Änderung sie vergrößert.
    /// Umgerechnet wird nicht: In fremder Währung entscheidet bei jeder größeren Abweichung eine zweite Person.
    /// </summary>
    /// <returns>null = keine Freigabe wegen der Summe.</returns>
    public static string? Summengrund(IEnumerable<Auftragspreisstand> vorher, IEnumerable<Auftragspreisstand> nachher, Freigabegrenzen grenzen, string waehrung)
    {
        ArgumentNullException.ThrowIfNull(grenzen);
        var summe = nachher.Sum(p => p.Abweichung);
        if (summe <= vorher.Sum(p => p.Abweichung))
        {
            return null;
        }
        return waehrung != "EUR" ? $"Abweichungen in {waehrung} im ganzen Auftrag: {summe.ToString("N2", Auftragsregeln.De)}\u00a0{waehrung}"
            : summe > grenzen.FreiEuro ? $"Alle Abweichungen im Auftrag zusammen: {summe.ToString("N2", Auftragsregeln.De)}\u00a0€, mehr als {Auftragsregeln.Zahl(grenzen.FreiEuro)}\u00a0€" : null;
    }
}

/// <summary>Einteilungen und Lieferungen einer Position (Konzept Auftrag, 8).</summary>
public static class Lieferregel
{
    public const int EinteilungenMax = 50;

    /// <summary>Summe der Einteilungen = Menge der Position, jede größer als 0.</summary>
    public static string? Einteilungsfehler(decimal menge, IReadOnlyCollection<decimal?> teile, string einheit)
    {
        ArgumentNullException.ThrowIfNull(teile);
        if (teile.Count > EinteilungenMax)
        {
            return $"Höchstens {EinteilungenMax} Teillieferungen.";
        }
        if (teile.Select(t => Auftragsregeln.Mengenfehler(t, einheit)).OfType<string>().FirstOrDefault() is { } fehler)
        {
            return $"Teillieferung: {fehler}";
        }
        var summe = teile.Sum() ?? 0m;
        return summe == menge ? null : $"Die Teillieferungen ergeben {Auftragsregeln.Zahl(summe)}, bestellt sind {Auftragsregeln.Zahl(menge)}.";
    }

    /// <summary>Erledigt ab Menge × (1 − Unterlieferung); ohne Lieferung nie.</summary>
    public static bool Erledigt(decimal menge, decimal geliefert, decimal unterlieferungProzent) => geliefert > 0 && geliefert >= menge * (100m - Math.Clamp(unterlieferungProzent, 0m, 100m)) / 100m;

    /// <summary>So viel darf höchstens geliefert werden.</summary>
    public static decimal Hoechstens(decimal menge, decimal ueberlieferungProzent) => menge * (100m + Math.Max(0m, ueberlieferungProzent)) / 100m;

    public static decimal Offen(decimal menge, decimal geliefert, bool erledigt) => erledigt ? 0m : Math.Max(0m, menge - geliefert);

    /// <summary>Status einer bestätigten Position aus ihren Einteilungen.</summary>
    public static Positionsstatus Position(IReadOnlyCollection<(decimal Geliefert, bool Erledigt)> einteilungen)
    {
        ArgumentNullException.ThrowIfNull(einteilungen);
        return einteilungen.Count > 0 && einteilungen.All(e => e.Erledigt) ? Positionsstatus.Geliefert
            : einteilungen.Any(e => e.Geliefert > 0) ? Positionsstatus.Teilgeliefert : Positionsstatus.Bestaetigt;
    }
}

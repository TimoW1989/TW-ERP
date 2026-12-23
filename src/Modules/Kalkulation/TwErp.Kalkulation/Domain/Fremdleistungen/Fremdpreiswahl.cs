using System.Globalization;
using System.Text.Json.Serialization;

namespace TwErp.Kalkulation.Domain.Fremdleistungen;

/// <summary>Preis einer Fremdleistungsart bei einem Lieferanten (KA12).</summary>
/// <param name="Lieferant">Name als Text; leer = Hausrichtwert ohne Lieferant.</param>
/// <param name="Lieferantennummer">Partnernummer oder null (Freitext).</param>
/// <param name="Stand">Tag, für den der Preis gilt (Angebot, Preisliste).</param>
/// <param name="GueltigBis">Letzter Tag; null = unbefristet.</param>
public sealed record Fremdpreis(
    Guid Id, string? Lieferant, string? Lieferantennummer, Abrechnungsbasis Basis, IReadOnlyList<Preisstufe> Staffel, decimal MindestpreisEuro, decimal TransportEuro,
    int? LieferzeitAt, DateOnly Stand, DateOnly? GueltigAb, DateOnly? GueltigBis);

/// <summary>Wofür ein Preis gesucht wird: Los mit Mehrmenge und die Stückwerte des Teils.</summary>
public sealed record Fremdbedarf(int Losgroesse, int Einstellteile = 0, decimal AusschussProzent = 0m, decimal? FertiggewichtKg = null, decimal? OberflaecheM2 = null)
{
    public int Fertigungsmenge => Rechenkern.Fertigungsmenge(Losgroesse, Einstellteile, AusschussProzent);
}

/// <summary>Warum ein Preis nicht zur Wahl steht.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Ausschluss>))]
public enum Ausschluss
{
    NochNichtGueltig,
    Abgelaufen,

    /// <summary>Der Lieferant ist für Bestellungen gesperrt.</summary>
    Gesperrt,

    /// <summary>Abrechnung je kg, am Teil fehlt das Fertiggewicht.</summary>
    GewichtFehlt,

    /// <summary>Abrechnung je m², am Teil fehlt die Oberfläche.</summary>
    OberflaecheFehlt,
}

/// <summary>Ein Preis, auf den Bedarf gerechnet.</summary>
/// <param name="PreisEuro">Preis je Basiseinheit bei dieser Menge; null, wenn ausgeschlossen.</param>
/// <param name="KostenJeLos">max(Bezugsmenge × Preis, Mindestpreis) + Transport; null, wenn ausgeschlossen.</param>
public sealed record Fremdangebot(Fremdpreis Preis, decimal? PreisEuro, decimal? KostenJeLos, bool MindestpreisGreift, Ausschluss? Ausschluss);

/// <param name="Angebote">Wählbare zuerst, vom günstigsten an; danach die ausgeschlossenen.</param>
/// <param name="Begruendung">Warum das erste Angebot vorgeschlagen wird bzw. warum es keines gibt; nennt Beträge.</param>
public sealed record Fremdpreisvorschlag(IReadOnlyList<Fremdangebot> Angebote, string Begruendung)
{
    public Fremdangebot? Bestes => Angebote.FirstOrDefault(a => a.Ausschluss is null);
}

/// <summary>
/// Günstigster gültiger Preis je Los. Bei gleichen Kosten geht die kürzere Lieferzeit vor (ohne Angabe zuletzt), dann der jüngere Stand. Es ist ein Vorschlag:
/// Qualität, Termin und Zusammenlegen mit anderen Losen entscheidet der Kalkulator (Leitplanke F16).
/// </summary>
public static class Fremdpreiswahl
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <param name="gesperrt">Partnernummern, bei denen nicht bestellt werden darf.</param>
    public static Fremdpreisvorschlag Waehle(IEnumerable<Fremdpreis> preise, Fremdbedarf bedarf, DateOnly heute, IReadOnlySet<string> gesperrt)
    {
        ArgumentNullException.ThrowIfNull(preise);
        ArgumentNullException.ThrowIfNull(bedarf);
        ArgumentNullException.ThrowIfNull(gesperrt);
        List<Fremdangebot> angebote = [.. preise.Select(p => Rechne(p, bedarf, heute, gesperrt))
            .OrderBy(a => a.Ausschluss is null ? 0 : 1).ThenBy(a => a.KostenJeLos).ThenBy(a => a.Preis.LieferzeitAt ?? int.MaxValue).ThenByDescending(a => a.Preis.Stand).ThenBy(a => a.Preis.Id)];
        return new(angebote, Begruende(angebote, bedarf));
    }

    public static Fremdangebot Rechne(Fremdpreis p, Fremdbedarf bedarf, DateOnly heute, IReadOnlySet<string> gesperrt)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(bedarf);
        ArgumentNullException.ThrowIfNull(gesperrt);
        var bezug = Fremdstaffel.Bezugsmenge(p.Basis, bedarf.Fertigungsmenge, bedarf.FertiggewichtKg, bedarf.OberflaecheM2);
        Ausschluss? ausschluss = p.GueltigAb > heute ? Domain.Fremdleistungen.Ausschluss.NochNichtGueltig
            : p.GueltigBis < heute ? Domain.Fremdleistungen.Ausschluss.Abgelaufen
            : p.Lieferantennummer is { } nr && gesperrt.Contains(nr) ? Domain.Fremdleistungen.Ausschluss.Gesperrt
            : bezug is null ? p.Basis == Abrechnungsbasis.JeKg ? Domain.Fremdleistungen.Ausschluss.GewichtFehlt : Domain.Fremdleistungen.Ausschluss.OberflaecheFehlt
            : null;
        if (ausschluss is not null)
        {
            return new(p, null, null, false, ausschluss);
        }
        var preis = Fremdstaffel.Stufe(p.Staffel, bezug!.Value).PreisEuro;
        var wert = bezug.Value * preis;
        return new(p, preis, Math.Max(wert, p.MindestpreisEuro) + p.TransportEuro, wert < p.MindestpreisEuro, null);
    }

    private static string Begruende(List<Fremdangebot> angebote, Fremdbedarf bedarf)
    {
        var wahl = angebote.Where(a => a.Ausschluss is null).ToList();
        var weg = angebote.Where(a => a.Ausschluss is not null).GroupBy(a => a.Ausschluss!.Value).OrderBy(g => g.Key).Select(g => $"{g.Count()} {Text(g.Key)}").ToList();
        var ausgeschlossen = weg.Count > 0 ? $" Nicht berücksichtigt: {string.Join(", ", weg)}." : "";
        if (wahl.Count == 0)
        {
            return angebote.Count == 0 ? "Zu dieser Fremdleistung ist kein Preis gepflegt." : $"Kein gültiger Preis.{ausgeschlossen}";
        }
        var bei = $"bei {bedarf.Losgroesse.ToString("N0", De)} Stk";
        var erster = wahl[0];
        var kosten = $"{Eur(erster.KostenJeLos!.Value)} je Los {bei}{(erster.MindestpreisGreift ? ", Mindestpreis greift" : "")}";
        if (wahl.Count == 1)
        {
            return $"Einziger gültiger Preis: {Name(erster)}, {kosten}.{ausgeschlossen}";
        }
        var zweiter = wahl[1];
        var warum = zweiter.KostenJeLos == erster.KostenJeLos
            ? (erster.Preis.LieferzeitAt ?? int.MaxValue) < (zweiter.Preis.LieferzeitAt ?? int.MaxValue) ? "gleich teuer wie der nächste, aber kürzere Lieferzeit"
                : erster.Preis.Stand > zweiter.Preis.Stand ? "gleich teuer wie der nächste, aber jüngerer Preisstand" : "gleich teuer wie der nächste"
            : $"nächster {Name(zweiter)} mit {Eur(zweiter.KostenJeLos!.Value)}";
        return $"Günstigster von {wahl.Count} gültigen Preisen: {Name(erster)}, {kosten}; {warum}.{ausgeschlossen}";
    }

    public static string Text(Ausschluss a) => a switch
    {
        Domain.Fremdleistungen.Ausschluss.NochNichtGueltig => "noch nicht gültig",
        Domain.Fremdleistungen.Ausschluss.Abgelaufen => "abgelaufen",
        Domain.Fremdleistungen.Ausschluss.Gesperrt => "beim gesperrten Lieferanten",
        Domain.Fremdleistungen.Ausschluss.GewichtFehlt => "je kg ohne Fertiggewicht",
        _ => "je m² ohne Oberfläche",
    };

    private static string Name(Fremdangebot a) => string.IsNullOrWhiteSpace(a.Preis.Lieferant) ? "Richtwert ohne Lieferant" : a.Preis.Lieferant;

    private static string Eur(decimal betrag) => Rechenkern.Cent(betrag).ToString("#,##0.00", De) + "\u00a0€";
}

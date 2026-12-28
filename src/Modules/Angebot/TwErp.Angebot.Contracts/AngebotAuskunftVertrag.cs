using TwErp.Kernel.Modules;

namespace TwErp.Angebot.Contracts;

/// <summary>Was eine angenommene Position ist; danach richtet sich im Auftrag, wer den Termin zusagt.</summary>
public enum Angebotsteilart
{
    /// <summary>Kalkuliertes Teil nach Zeichnung.</summary>
    Fertigteil,

    /// <summary>Position ohne Artikel, von Hand eingetragen.</summary>
    Frei,

    /// <summary>Werkzeug oder Vorrichtung, einmal berechnet.</summary>
    Einmalkosten,
    Zuschnitt,
    Artikel,
}

/// <summary>Material und Maße eines Zuschnitts nach Maß oder die Dickentoleranz einer ganzen Platte, wie vereinbart. Die Werte heißen wie in der Preisanfrage.</summary>
/// <param name="Werkstoff">Nummer im Stamm; null, wenn die Platte vorgegeben ist.</param>
public sealed record Angebotszuschnitt(string? Werkstoff, string? Sorte, string? Farbe, string? Rezyklat, string? Oberflaeche, decimal? LaengeMm, decimal? BreiteMm, decimal? StaerkeMm, decimal? AusgangsdickeMm,
    decimal? DickentoleranzMm, decimal? DickentoleranzMinusMm, decimal? MasstoleranzMm, string? Kante);

/// <summary>Was die Belegregeln der Preise (Zuschläge, Mindestauftragswert) über die bestellte Menge wissen müssen.</summary>
/// <param name="Werkstoff">null = ohne Material, z. B. ein kalkuliertes Teil.</param>
public sealed record Angebotsware(decimal? GewichtKg, string? Werkstoff, string? Sorte, string? Form, string? Farbe, string? Oberflaeche, decimal? DickeMm, decimal Zuschnitte, bool Gehobelt);

/// <summary>Angenommene Position mit allem, was der Auftrag als Stand von damals übernimmt. Kosten und Preisgrenze stehen nie darin.</summary>
/// <param name="Annahme">Menge und Preis nach der Regel der Annahme; der Auftrag rechnet sie nicht noch einmal.</param>
/// <param name="ZuPosition">Einmalkosten: Position, für die sie anfallen.</param>
/// <param name="EigentumKunde">Einmalkosten: Das Bezahlte gehört dem Kunden; null = nicht festgelegt.</param>
/// <param name="Werkstoff">Text laut Anfrage; geht dem Artikel vor. Beim Zuschnitt null.</param>
public sealed record Angebotsposition(Angebotsteilart Art, AngenommenePosition Annahme, string? BezeichnungEn, string? Zeichnungsnummer, string? KundenSachnummer, string? Text, string? Werkstoff, string? Oberflaeche,
    decimal? GewichtKg, bool Beistellung, int? ZuPosition, bool? EigentumKunde, Angebotszuschnitt? Zuschnitt, Angebotsware? Ware)
{
    /// <summary>Kalkulierter Preis oder Listenpreis vor dem Nachlass, zur Preiseinheit der Annahme; null = keiner, oder der Preis gilt für eine nicht angebotene Menge.</summary>
    public decimal? VorNachlass { get; init; }
}

/// <summary>Ein Angebot aus Sicht des Auftrags: das angenommene, sonst das, das der Kunde zuletzt bekommen hat.</summary>
/// <param name="Angenommen">Ohne Annahme sind <paramref name="Positionen"/> und die Angaben zur Bestellung leer; zuerst die Bestellung erfassen (<see cref="IAngebotAnnahme"/>).</param>
/// <param name="Stand">Status in Klartext, z. B. „versendet“.</param>
/// <param name="Partner">Partnernummer; null, solange der Kunde nur als Name dasteht.</param>
/// <param name="Dokument">Abgelegte Bestellung im Modul Dokumente (Leitplanke F2: nur der Verweis).</param>
/// <param name="Bestellung">Bestellung, deren Angaben und <paramref name="Positionen"/> hier stehen; 1 = die erste, 0 = noch keine.</param>
/// <param name="Bestellungen">Alle zu dieser Version, die erste zuerst. Je Bestellung gibt es einen Auftrag.</param>
public sealed record Angebotsauskunft(Guid Id, string Nummer, int Version, bool Angenommen, string Stand, DateOnly Angebotsdatum, DateOnly GueltigBis, string? Partner, string Kunde, string Sprache, string Waehrung,
    string Anschrift, string? Ansprechpartner, string? AnsprechpartnerEMail, string? Zahlungsbedingung, string? Lieferbedingung, string? Steuerfall, bool Telefonisch, string? Bestellnummer, DateOnly? Bestelldatum,
    string? Besteller, Guid? Dokument, int? Dokumentversion, IReadOnlyList<Angebotsposition> Positionen, int Bestellung, IReadOnlyList<Angebotsbestellung> Bestellungen);

/// <param name="Nummer">Zählt je Version des Angebots ab 1.</param>
public sealed record Angebotsbestellung(int Nummer, string? Bestellnummer, DateOnly Bestelldatum);

/// <summary>Bestellung zu einem Angebot in einer Liste, ohne Preise.</summary>
/// <param name="Bestellung">Nummer der Bestellung zu diesem Angebot.</param>
public sealed record Angebotsannahme(string Nummer, int Version, string? Partner, string Kunde, string? Bestellnummer, DateOnly? Bestelldatum, int Bestellung);

/// <summary>Preis, den ein Angebot für diese Menge nennt, oder der Grund, warum es keinen nennt.</summary>
/// <param name="Index">Angebotener Zeichnungsindex; der Aufrufer vergleicht ihn mit dem bestellten.</param>
/// <param name="Preis">Je <paramref name="Preiseinheit"/>, nach derselben Staffelregel wie bei der Annahme; null mit <paramref name="KeinPreis"/>.</param>
/// <param name="AngeboteneMenge">Erreichte Mengenzeile.</param>
/// <param name="Waehrung">Der Kundenstamm kann inzwischen eine andere nennen; der Aufrufer vergleicht.</param>
/// <param name="Offen">Beim Kunden und noch ohne Antwort, auch als offener Rest: Die Bestellung gehört dann zuerst an das Angebot.</param>
/// <param name="Mengenhinweis">Nur intern, nie im Beleg: Eine größere angebotene Menge kostet insgesamt weniger.</param>
public sealed record Angebotspreis(string Nummer, int Version, int Position, DateOnly Angebotsdatum, DateOnly GueltigBis, string? Index, string Einheit, decimal? Preis, int Preiseinheit, decimal? AngeboteneMenge,
    string Waehrung, string? KeinPreis, string? Hinweis, int? LieferzeitAt, int? Kalkulation, int? Kalkulationsversion, bool Offen, string? Mengenhinweis = null)
{
    /// <summary>Wie <see cref="Angebotsposition.VorNachlass"/>, zur <see cref="Preiseinheit"/>.</summary>
    public decimal? VorNachlass { get; init; }
}

/// <summary>
/// Auskunft über Angebote für den Auftrag. Ohne das Recht, Angebote zu sehen, ist jede Antwort leer. Die Angaben enthalten Preise, aber nie Kosten, Zuschläge der Kalkulation oder Preisgrenzen.
/// </summary>
public interface IAngebotAuskunft
{
    /// <summary>null, wenn es zu dieser Nummer kein ausgegebenes Angebot oder diese Bestellung nicht gibt.</summary>
    /// <param name="bestellung">Bestellung, um die es geht; null = die erste.</param>
    Task<Angebotsauskunft?> LesenAsync(string nummer, int? bestellung = null, CancellationToken ct = default);

    /// <summary>Bestellungen zu Angeboten seit diesem Tag, die jüngste zuerst.</summary>
    Task<IReadOnlyList<Angebotsannahme>> AngenommeneAsync(DateOnly seit, int max, CancellationToken ct = default);

    /// <summary>Angebote dieses Kunden über diesen Artikel, das jüngste zuerst, höchstens fünf; auch abgelaufene und solche mit anderem Index. Ob eines gilt, entscheidet der Aufrufer.</summary>
    /// <param name="kunden">Partnernummer und die Nummern, die sie ersetzt.</param>
    Task<IReadOnlyList<Angebotspreis>> PreiseAsync(IReadOnlyCollection<string> kunden, string artikel, decimal menge, string einheit, CancellationToken ct = default);
}

/// <summary>Beleg, der auf der Annahme eines Angebots beruht. Solange es ihn gibt, lässt sich die Annahme nicht zurücknehmen.</summary>
[Erweiterungspunkt]
public interface IAngebotsbindung
{
    /// <param name="bestellung">Nummer der Bestellung zum Angebot.</param>
    /// <returns>Name des Belegs, z. B. „Auftrag 3000001“; null = keiner.</returns>
    Task<string?> BelegAsync(string angebot, int bestellung, CancellationToken ct = default);
}

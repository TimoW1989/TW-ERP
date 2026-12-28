using TwErp.Kernel.Ereignisse;

namespace TwErp.Auftrag.Contracts;

/// <summary>Teillieferung einer Position; ihr Schlüssel ist Auftrag, Position und Einteilung.</summary>
/// <param name="Termin">Bestätigter Versandtag ab Werk; null, solange beigestelltes Material fehlt.</param>
public sealed record Auftragseinteilung(int Nummer, decimal Menge, DateOnly? Termin);

/// <summary>Position in einem Ereignis des Auftrags, ohne Preis.</summary>
/// <param name="Artikel">Beim Zuschnitt die Platte; null bei freien Positionen.</param>
/// <param name="Index">Bestellter Zeichnungsindex; immer zusammen mit dem Artikel (Leitplanke F5).</param>
/// <param name="Kalkulation">Kalkulation hinter dem Angebotspreis, für die spätere Nachkalkulation.</param>
public sealed record Auftragsteil(int Position, string? Artikel, string? Index, decimal Menge, string Einheit, bool Beistellung, int? Kalkulation, int? Kalkulationsversion, IReadOnlyList<Auftragseinteilung> Einteilungen);

/// <summary>Eine Bestellung ist als Auftrag erfasst; bestätigt ist sie noch nicht.</summary>
/// <param name="Kunde">Partnernummer.</param>
/// <param name="Angebot">Nummer des angenommenen Angebots; null ohne Angebot.</param>
[Ereignis("auftrag.auftrag.angelegt", 1)]
public sealed record AuftragAngelegt(string Nummer, string Kunde, string? Angebot, int? Angebotsversion) : IEreignis;

/// <summary>Die erste Auftragsbestätigung ist ausgegeben: Ab jetzt dürfen Folgemodule beschaffen und fertigen.</summary>
/// <param name="Positionen">Nur zu liefernde, ohne Einmalkosten und Texte.</param>
[Ereignis("auftrag.auftrag.freigegeben", 1)]
public sealed record AuftragFreigegeben(string Nummer, string Kunde, IReadOnlyList<Auftragsteil> Positionen) : IEreignis;

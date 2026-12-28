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

/// <summary>Eine geänderte Position, alt und neu nebeneinander und ohne Preis.</summary>
/// <param name="Alt">null = neue Position.</param>
/// <param name="Halt">An der Position wird bis auf Weiteres nicht gearbeitet.</param>
public sealed record Auftragsaenderung(int Position, Auftragsteil? Alt, Auftragsteil Neu, bool Halt);

/// <summary>
/// Der bestätigte Auftrag gilt jetzt anders: Eine Änderung ist bestätigt, ein Halt gesetzt oder aufgehoben oder eine Lieferung zurückgenommen. Bis dahin gilt der alte Stand.
/// </summary>
/// <param name="Bestaetigung">Nummer der Auftragsbestätigung, die jetzt gilt.</param>
/// <param name="Halt">Der ganze Auftrag ruht.</param>
/// <param name="Positionen">Nur die betroffenen.</param>
[Ereignis("auftrag.auftrag.geaendert", 1)]
public sealed record AuftragGeaendert(string Nummer, string Kunde, int Bestaetigung, bool Halt, IReadOnlyList<Auftragsaenderung> Positionen) : IEreignis;

/// <summary>Positionen sind storniert; von ihnen ist nichts geliefert. Ist ein Teil geliefert, meldet <see cref="AuftragGeaendert"/> die kleinere Menge.</summary>
/// <param name="Ganz">Es bleibt nichts zu liefern oder zu berechnen.</param>
/// <param name="Positionen">Mit dem Stand vor dem Storno.</param>
[Ereignis("auftrag.auftrag.storniert", 1)]
public sealed record AuftragStorniert(string Nummer, string Kunde, int Bestaetigung, bool Ganz, IReadOnlyList<Auftragsteil> Positionen) : IEreignis;

/// <summary>
/// Alles ist geliefert oder storniert: Für Beschaffung, Fertigung und Versand gibt es nichts mehr zu tun. Berechnet ist damit noch nichts. Nimmt jemand eine Lieferung zurück, folgt
/// <see cref="AuftragGeaendert"/> und später dieses Ereignis noch einmal.
/// </summary>
[Ereignis("auftrag.auftrag.abgeschlossen", 1)]
public sealed record AuftragAbgeschlossen(string Nummer, string Kunde) : IEreignis;

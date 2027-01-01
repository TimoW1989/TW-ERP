using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Qualitaet.Contracts;

/// <summary>Ein Befund ist angelegt, auch einer, über den schon bei der Meldung entschieden war.</summary>
/// <param name="Fehlerart">Schlüssel aus dem Fehlerkatalog, <paramref name="Bezeichnung"/> sein Text.</param>
/// <param name="Menge">Betroffene Stück; null = noch nicht bekannt.</param>
[Ereignis("qualitaet.befund.gemeldet", 1)]
public sealed record BefundGemeldet(string Nummer, Befundherkunft Herkunft, string Fehlerart, string Bezeichnung, int? Menge, string? Fertigungsauftrag, string? Arbeitsgangnummer, string? Artikel, string? Index, string? Charge) : IEreignis;

/// <summary>Ein Befund hält einen Fertigungsauftrag an oder sperrt eine Charge.</summary>
/// <param name="Objekt">Was gesperrt ist.</param>
[Ereignis("qualitaet.sperre.gesetzt", 1)]
public sealed record SperreGesetzt(string Befund, Objektbezug Objekt, string Grund) : IEreignis;

[Ereignis("qualitaet.sperre.aufgehoben", 1)]
public sealed record SperreAufgehoben(string Befund, Objektbezug Objekt) : IEreignis;

/// <param name="Berechtigt">false: Die Beanstandung traf nicht zu.</param>
[Ereignis("qualitaet.reklamation.abgeschlossen", 1)]
public sealed record ReklamationAbgeschlossen(string Nummer, Reklamationsrichtung Richtung, bool Berechtigt, [property: Feldrecht(QualitaetFeldrechte.PartnerSehen)] string? Partner, string? Artikel, string? Index) : IEreignis;

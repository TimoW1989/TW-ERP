using TwErp.Kernel.Ereignisse;

namespace TwErp.Partner.Contracts;

/// <summary>Ein Kunde wurde gesperrt; Belegmodule zeigen betroffene offene Belege. Der Grund steht nicht im Ereignis (Feldrecht).</summary>
/// <param name="Kunde">Partnernummer.</param>
/// <param name="Sperre">Kennung aus <see cref="Sperrart"/>.</param>
/// <param name="Bis">Letzter Tag der Sperre; null = unbefristet.</param>
[Ereignis("partner.kunde.gesperrt", 1)]
public sealed record KundeGesperrt(string Kunde, string Sperre, DateOnly? Bis) : IEreignis;

/// <summary>Eine Sperre des Kunden wurde aufgehoben. Der Ablauf einer Frist löst nichts aus; die Auskunft rechnet mit dem Tag.</summary>
[Ereignis("partner.kunde.entsperrt", 1)]
public sealed record KundeEntsperrt(string Kunde, string Sperre) : IEreignis;

/// <summary>Eine Kundenvorgabe ist neu, geändert oder entfallen; die wirksame liefert <see cref="IKundenAuskunft.VorgabenAsync"/>.</summary>
/// <param name="Art">Kennung aus <see cref="Vorgabeart"/>.</param>
/// <param name="Lieferadresse">Adresse, für die die Zeile gilt; null = nicht eingeschränkt.</param>
/// <param name="Artikel">Artikel, für den die Zeile gilt; null = nicht eingeschränkt.</param>
[Ereignis("partner.vorgabe.geaendert", 1)]
public sealed record VorgabeGeaendert(string Kunde, string Art, int? Lieferadresse, string? Artikel) : IEreignis;

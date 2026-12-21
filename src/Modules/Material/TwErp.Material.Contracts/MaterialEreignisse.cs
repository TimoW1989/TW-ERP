using TwErp.Kernel.Ereignisse;

namespace TwErp.Material.Contracts;

/// <summary>
/// Ein Zeichnungsindex eines Artikels wurde freigegeben (Leitplanke F3/F4): Belegmodule können offene Vorgänge mit
/// älterem Index prüfen (Änderungsdienst, F6). Mandant und Zeit stehen im Umschlag.
/// </summary>
/// <param name="Artikel">Artikelnummer (fachlicher Schlüssel).</param>
/// <param name="Index">Freigegebener Index.</param>
/// <param name="GueltigAb">Gültig ab (Standard: Tag der Freigabe).</param>
/// <param name="Aktuell">Der Index ist jetzt der aktuelle des Artikels.</param>
[Ereignis("material.artikelindex.freigegeben", 1)]
public sealed record ArtikelindexFreigegeben(string Artikel, string Index, DateOnly? GueltigAb, bool Aktuell) : IEreignis;

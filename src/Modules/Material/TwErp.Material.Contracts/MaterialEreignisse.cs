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

/// <summary>
/// Ein Vorartikel wurde zum Auftrag freigegeben: Auftragspositionen, die auf die Artikelfreigabe warten, werden frei. Artikel,
/// die gleich freigegeben angelegt werden (MM01), lösen es nicht aus.
/// </summary>
/// <param name="Artikel">Artikelnummer (fachlicher Schlüssel), dieselbe wie am Vorartikel.</param>
/// <param name="Index">Freigegebener Zeichnungsindex: der bestellte, ohne Angabe der aktuelle.</param>
[Ereignis("material.artikel.freigegeben", 1)]
public sealed record ArtikelFreigegeben(string Artikel, string Index) : IEreignis;

/// <summary>
/// „Index offen“ an einem Artikel ist ersetzt (<see cref="Zeichnungsindex"/>): Belegmodule tragen den Index in alle Vorgänge ein, die noch das
/// Kennzeichen tragen.
/// </summary>
/// <param name="Artikel">Artikelnummer (fachlicher Schlüssel).</param>
/// <param name="Index">Nachgereichter Index.</param>
[Ereignis("material.artikelindex.nachgereicht", 1)]
/// <param name="Zeichnungsnummer">Nur, wenn das Teil bisher keine Zeichnung hatte: ihre Nummer. Der Index kann dann auch „offen“ sein.</param>
public sealed record ArtikelindexNachgereicht(string Artikel, string Index, string? Zeichnungsnummer = null) : IEreignis;

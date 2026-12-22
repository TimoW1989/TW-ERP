namespace TwErp.Partner.Contracts;

/// <summary>Fester Katalog der Kundenvorgaben: jede Art hat einen Prüfpunkt, frei erfundene gibt es nicht.</summary>
public enum Vorgabeart
{
    Rezyklat,
    Zeugnis,
    Verpackung,
    Ueberlieferung,
    Unterlieferung,
    Teillieferung,
    Erstmuster,
    Begleitpapiere,
}

/// <summary>Geltung einer Vorgabe; der größere Wert ist enger und gewinnt.</summary>
public enum Vorgabegeltung
{
    Kunde,
    Lieferadresse,
    Artikel,
}

/// <summary>Wofür eine Vorgabe gesucht wird.</summary>
/// <param name="Kunde">Partnernummer.</param>
/// <param name="Lieferadresse">Laufende Nummer der Adresse beim Partner.</param>
/// <param name="Artikel">Artikelnummer.</param>
/// <param name="Stichtag">null = heute.</param>
public sealed record Kundenbezug(string Kunde, int? Lieferadresse = null, string? Artikel = null, DateOnly? Stichtag = null);

/// <summary>Wirksame Vorgabe mit Herkunft.</summary>
/// <param name="Wert">Gespeicherter Wert, z. B. <c>Gesperrt</c>, <c>A31Charge</c>, <c>10</c>.</param>
/// <param name="WertText">Klartext, z. B. „kein Rezyklat“.</param>
/// <param name="Herkunft">z. B. „vom Kunden“, „für Lieferadresse 2 Werk Süd“.</param>
public sealed record WirksameVorgabe(Vorgabeart Art, string Wert, string WertText, string? Zusatz, Vorgabegeltung Geltung, string Herkunft, DateOnly GueltigAb, string? Quelle);

/// <summary>Ergebnis der Rezyklatprüfung für einen Kunden.</summary>
/// <param name="Vorgabe">Zeile, die entschieden hat; null = der Kunde hat keine Vorgabe.</param>
/// <param name="Hinweis">z. B. abweichende Vorgabe einer Lieferadresse, wenn keine genannt war.</param>
public sealed record Kundenrezyklatbefund(string Kunde, bool Zulaessig, decimal AnteilProzent, string Begruendung, IReadOnlyList<string> Ursachen, WirksameVorgabe? Vorgabe, string? Hinweis);

/// <summary>
/// Darf eine Charge bzw. ein Artikel an diesen Kunden gehen? Belegmodule fragen hier und nicht selbst bei der Rezyklatprüfung des Materials:
/// so wählt immer dieselbe Regel die Vorgabe (Leitplanke F11). Unbekannte Kunden sind gesperrt. Eine Freigabe trotz Sperre
/// (<c>material.rezyklat.freigeben</c>, mit Grund) ist Sache des Aufrufers.
/// </summary>
public interface IKundenRezyklatpruefung
{
    /// <summary>Prüft eine Charge; fehlt im Bezug der Artikel, zählt der Artikel der Charge.</summary>
    Task<Kundenrezyklatbefund> PruefeChargeAsync(Kundenbezug bezug, string charge, CancellationToken ct = default);

    /// <summary>Prüft <see cref="Kundenbezug.Artikel"/>.</summary>
    Task<Kundenrezyklatbefund> PruefeArtikelAsync(Kundenbezug bezug, CancellationToken ct = default);
}

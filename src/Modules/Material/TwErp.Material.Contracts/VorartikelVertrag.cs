namespace TwErp.Material.Contracts;

/// <summary>Angaben zu einem Zeichnungsteil aus einer Anfrage.</summary>
/// <param name="Kunde">Kunde als Text, bis es das Modul Partner gibt; Teil des Dublettenschlüssels.</param>
/// <param name="Zeichnungsnummer">In beliebiger Schreibweise; verglichen wird ohne Leerzeichen, Punkte, Bindestriche und Groß-/Kleinschreibung.</param>
/// <param name="Vorlage">Vorlage eines Fertigteils oder einer Baugruppe, z. B. <c>drehteil</c>; am Vorartikel noch änderbar.</param>
/// <param name="Werkstoff">Nummer oder Kurzname, solange unbekannt leer.</param>
public sealed record Vorartikelauftrag(string Kunde, string Zeichnungsnummer, string Index, string Bezeichnung, string Vorlage,
    string? Werkstoff = null, string? KundenSachnummer = null);

/// <summary>Was <see cref="IVorartikel.AnlegenOderFindenAsync"/> getan hat.</summary>
public enum Vorartikelbefund
{
    /// <summary>Neuer Vorartikel mit endgültiger Nummer.</summary>
    Angelegt,

    /// <summary>Artikel und Index gab es schon; nichts geändert.</summary>
    Gefunden,

    /// <summary>Artikel gab es schon; der Index kam als „in Arbeit“ dazu.</summary>
    IndexErgaenzt,

    /// <summary>Der Artikel lag im Archiv und ist wieder Vorartikel (der Index kam dazu, falls er fehlte).</summary>
    Reaktiviert,

    /// <summary>Angaben fehlen oder sind falsch; siehe <see cref="Vorartikelergebnis.Fehler"/>.</summary>
    Abgelehnt,
}

/// <summary>Ergebnis: Artikelnummer, Status und Hinweise (z. B. gleiche Zeichnung bei einem anderen Kunden).</summary>
/// <param name="Index">Schreibweise des Index am Artikel.</param>
/// <param name="Status">Status des Artikels danach: Vorartikel oder Freigegeben.</param>
/// <param name="Fehler">Feld → Meldung, nur bei <see cref="Vorartikelbefund.Abgelehnt"/>.</param>
public sealed record Vorartikelergebnis(Vorartikelbefund Befund, string? Artikel, string? Index, string? Status,
    IReadOnlyList<string> Hinweise, IReadOnlyDictionary<string, string> Fehler);

/// <summary>
/// Kommando für Module, die Anfragen erfassen: jedes Zeichnungsteil bekommt sofort einen Artikel (Vorartikel) mit endgültiger
/// Nummer. Idempotent und bei gleichzeitigen Aufrufen sicher: derselbe Kunde mit derselben Zeichnung ergibt immer denselben
/// Artikel. Läuft in eigener Transaktion; Rechte prüft der Aufrufer (<c>material.vorartikel.anlegen</c>).
/// </summary>
public interface IVorartikel
{
    Task<Vorartikelergebnis> AnlegenOderFindenAsync(Vorartikelauftrag auftrag, CancellationToken ct = default);
}

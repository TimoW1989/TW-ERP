namespace TwErp.Material.Contracts;

/// <summary>Angaben zu einem Zeichnungsteil aus einer Anfrage.</summary>
/// <param name="Kunde">Kunde als Text, bis es das Modul Partner gibt; Teil des Dublettenschlüssels.</param>
/// <param name="Zeichnungsnummer">In beliebiger Schreibweise; verglichen wird ohne Leerzeichen, Punkte, Bindestriche und Groß-/Kleinschreibung.</param>
/// <param name="Vorlage">Vorlage eines Fertigteils oder einer Baugruppe, z. B. <c>drehteil</c>; am Vorartikel noch änderbar.</param>
/// <param name="Werkstoff">Wie auf der Zeichnung („C45 (1.0503)“, „42CrMo4+QT“). Der Text bleibt immer erhalten; zugeordnet wird nur, was genau einen
/// Werkstoff des Stamms nennt, sonst bleibt er offen und das Ergebnis macht Vorschläge. Er verhindert das Erfassen nie.</param>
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

/// <summary>
/// Angabe der Anfrage, die vom gefundenen Artikel abweicht. Am Artikel ändert sich dadurch nichts; wer den neuen Wert will,
/// übernimmt ihn ausdrücklich.
/// </summary>
/// <param name="Feld">werkstoff, vorlage, kundenSachnummer oder bezeichnung.</param>
/// <param name="Vorhanden">Klartext am Artikel; null = dort noch leer.</param>
/// <param name="Neu">Klartext aus der Anfrage.</param>
/// <param name="Wert">Wert aus der Anfrage, wie ihn das Feld speichert (z. B. Kennung der Vorlage).</param>
/// <param name="Uebernehmbar">false: freigegebener Artikel, gesperrt oder Verfahren einer anderen Artikelart.</param>
public sealed record Vorartikelabweichung(string Feld, string? Vorhanden, string Neu, string Wert, bool Uebernehmbar);

/// <summary>Werkstoff des Stamms, der zum Text der Zeichnung passen könnte.</summary>
public sealed record Werkstoffvorschlag(string Nummer, string Bezeichnung);

/// <summary>Ergebnis: Artikelnummer, Status und Hinweise (z. B. gleiche Zeichnung bei einem anderen Kunden).</summary>
/// <param name="Index">Schreibweise des Index am Artikel.</param>
/// <param name="Status">Status des Artikels danach: Vorartikel oder Freigegeben.</param>
/// <param name="Fehler">Feld → Meldung, nur bei <see cref="Vorartikelbefund.Abgelehnt"/>.</param>
public sealed record Vorartikelergebnis(Vorartikelbefund Befund, string? Artikel, string? Index, string? Status,
    IReadOnlyList<string> Hinweise, IReadOnlyDictionary<string, string> Fehler)
{
    /// <summary>Der gefundene Artikel ist gesperrt; der Grund steht in <see cref="Sperrgrund"/> (fehlt bei älteren Sperren).</summary>
    public bool Gesperrt { get; init; }

    public string? Sperrgrund { get; init; }

    /// <summary>Was die Anfrage anders angibt als der gefundene Artikel.</summary>
    public IReadOnlyList<Vorartikelabweichung> Abweichungen { get; init; } = [];

    /// <summary>Vorschläge, solange dem Artikel der Werkstoff fehlt und die Zeichnung einen nennt.</summary>
    public IReadOnlyList<Werkstoffvorschlag> Werkstoffvorschlaege { get; init; } = [];
}

/// <summary>
/// Kommando für Module, die Anfragen erfassen: jedes Zeichnungsteil bekommt sofort einen Artikel (Vorartikel) mit endgültiger
/// Nummer. Idempotent und bei gleichzeitigen Aufrufen sicher: derselbe Kunde mit derselben Zeichnung ergibt immer denselben
/// Artikel. Läuft in eigener Transaktion; Rechte prüft der Aufrufer (<c>material.vorartikel.anlegen</c>).
/// </summary>
public interface IVorartikel
{
    Task<Vorartikelergebnis> AnlegenOderFindenAsync(Vorartikelauftrag auftrag, CancellationToken ct = default);
}

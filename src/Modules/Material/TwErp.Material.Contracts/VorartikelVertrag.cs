using TwErp.Kernel.Objekte;

namespace TwErp.Material.Contracts;

/// <summary>
/// „Index offen“: Auf der Zeichnung fehlt der Index. Das Kennzeichen steht als Index „in Arbeit“ am Artikel und in jedem Vorgang; kalkulieren geht
/// damit, freigeben nicht. Der nachgereichte Index ersetzt es (<see cref="IVorartikel.IndexNachreichenAsync"/>), eine zweite Zeile entsteht nicht.
/// </summary>
/// <param name="Wert">Index in der Schreibweise des Artikels oder <see cref="Offen"/>.</param>
public sealed record Zeichnungsindex(string Wert)
{
    public const string Offen = "offen";

    /// <summary>
    /// Es gibt keine Zeichnung (Teil vom Telefon): Als Zeichnungsnummer steht eine Ersatzkennung da, dies ist der Index dazu. Anders als bei <see cref="Offen"/> fehlt
    /// nichts, kalkulieren und freigeben gehen. Kommt eine Zeichnung, ersetzt <see cref="IVorartikel.ZeichnungNachreichenAsync"/> beides.
    /// </summary>
    public const string Ohne = "ohne";

    public static bool IstOffen(string? index) => string.Equals(index?.Trim(), Offen, StringComparison.OrdinalIgnoreCase);

    public static bool IstOhne(string? index) => string.Equals(index?.Trim(), Ohne, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Angaben zu einem Zeichnungsteil aus einer Anfrage.</summary>
/// <param name="Kunde">Kunde als Text; ohne <see cref="Partner"/> Teil des Dublettenschlüssels.</param>
/// <param name="Index">Index der Zeichnung oder <see cref="Zeichnungsindex.Offen"/>, wenn er dort fehlt.</param>
/// <param name="Zeichnungsnummer">In beliebiger Schreibweise; verglichen wird ohne Leerzeichen, Punkte, Bindestriche und Groß-/Kleinschreibung.</param>
/// <param name="Vorlage">Vorlage eines Fertigteils oder einer Baugruppe, z. B. <c>drehteil</c>; am Vorartikel noch änderbar.</param>
/// <param name="Werkstoff">Wie auf der Zeichnung („C45 (1.0503)“, „42CrMo4+QT“). Der Text bleibt immer erhalten; zugeordnet wird nur, was genau einen
/// Werkstoff des Stamms nennt, sonst bleibt er offen und das Ergebnis macht Vorschläge. Er verhindert das Erfassen nie.</param>
public sealed record Vorartikelauftrag(string Kunde, string Zeichnungsnummer, string Index, string Bezeichnung, string Vorlage,
    string? Werkstoff = null, string? KundenSachnummer = null)
{
    /// <summary>Oberfläche wie auf der Zeichnung („brüniert“, „eloxiert E6/EV1“).</summary>
    public string? Oberflaeche { get; init; }

    /// <summary>Gewicht laut Zeichnung in kg; ein Vergleichswert, nicht das Stückgewicht des Artikels.</summary>
    public decimal? GewichtKg { get; init; }

    /// <summary>
    /// Partnernummer des Kunden; der Text ist dann sein Kurzname. null = nicht angegeben: ein eindeutig bekannter Name wird zugeordnet und
    /// steht in den Hinweisen. Leer = bewusst nur Text.
    /// </summary>
    public string? Partner { get; init; }
}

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
/// <param name="Feld">werkstoff, vorlage, kundenSachnummer, bezeichnung, oberflaeche oder gewicht.</param>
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
    /// <summary>Recht, das der Aufrufer vor dem Anlegen prüft.</summary>
    const string Recht = "material.vorartikel.anlegen";

    /// <summary>Recht, mit dem jemand Vorartikel in der geführten Anlage (<c>MM05</c> mit Nummer) freigibt.</summary>
    const string Freigaberecht = "material.artikel.freigeben";

    Task<Vorartikelergebnis> AnlegenOderFindenAsync(Vorartikelauftrag auftrag, CancellationToken ct = default);

    /// <summary>
    /// Alle Teile einer Liste in einer Transaktion: Wird eines abgelehnt, entsteht keines (dann tragen genau die abgelehnten ihre
    /// <see cref="Vorartikelergebnis.Fehler"/>). Ergebnisse in der Reihenfolge der Aufträge.
    /// </summary>
    Task<IReadOnlyList<Vorartikelergebnis>> AlleAnlegenOderFindenAsync(IReadOnlyList<Vorartikelauftrag> auftraege, CancellationToken ct = default);

    /// <summary>Vorschau ohne Änderung: je Zeichnungsnummer der Vergleichsschlüssel und der schon vorhandene Artikel des Kunden, auch ein archivierter.</summary>
    /// <param name="partner">Partnernummer wie <see cref="Vorartikelauftrag.Partner"/>: null = aus dem Namen, leer = nur Text.</param>
    Task<IReadOnlyList<Zeichnungstreffer>> BekannteAsync(string kunde, string? partner, IReadOnlyList<string> zeichnungsnummern, CancellationToken ct = default);

    /// <summary>
    /// Vorschau ohne Änderung: was <see cref="BekannteAsync"/> nicht findet, aber derselbe Artikel sein kann – andere Trennzeichen, angehängter
    /// Index, gleiche Zeichnung bei einem anderen Kunden, gleiche Bezeichnung –, auch unter den Teilen selbst. Je Teil in der Reihenfolge der
    /// Eingabe; nur Warnungen, nichts hält an.
    /// </summary>
    Task<IReadOnlyList<Teileaehnlichkeit>> AehnlicheAsync(string kunde, string? partner, IReadOnlyList<Teileangabe> teile, CancellationToken ct = default);

    /// <summary>
    /// Ersetzt „Index offen“ durch den nachgereichten Index, Dokumente ziehen mit um, Ereignis <see cref="ArtikelindexNachgereicht"/>.
    /// Idempotent: Steht der Index schon am Artikel und ist keiner offen, geschieht nichts.
    /// </summary>
    /// <returns>Meldung, warum es nicht geht, oder null.</returns>
    Task<string?> IndexNachreichenAsync(string artikel, string index, CancellationToken ct = default);

    /// <summary>
    /// Zu einem Teil ohne Zeichnung (<see cref="Zeichnungsindex.Ohne"/>) kam die Zeichnung: Ihre Nummer ersetzt die Ersatzkennung, ihr Index das „ohne“ (leer = „Index offen“),
    /// Dokumente ziehen mit um, Ereignis <see cref="ArtikelindexNachgereicht"/>. Nur am offenen Vorartikel; gibt es die Zeichnung beim Kunden schon, bleibt alles, wie es ist.
    /// Rechte prüft der Aufrufer. Zweimal aufgerufen wirkt es einmal.
    /// </summary>
    /// <returns>Meldung je Feld (<c>zeichnungsnummer</c>, <c>index</c>); leer = eingetragen.</returns>
    Task<IReadOnlyDictionary<string, string>> ZeichnungNachreichenAsync(string artikel, string zeichnungsnummer, string? index, CancellationToken ct = default);

    /// <summary>
    /// Zeichnungsnummer des Vorartikels berichtigen (Tippfehler), mit den Regeln und Rechten von „Berichtigen“ in <c>MM05</c>: nur am offenen, noch nicht
    /// kalkulierten Vorartikel; der Erfasser den eigenen, sonst wer Artikel ändern darf. Gibt es die Nummer beim Kunden schon, bleibt alles, wie es ist.
    /// </summary>
    /// <returns>Meldung, warum es nicht geht, oder null.</returns>
    Task<string?> ZeichnungsnummerBerichtigenAsync(string artikel, string zeichnungsnummer, CancellationToken ct = default);

    /// <summary>Vorschau zu <see cref="VerwerfenAsync"/>: je Auftrag der Grund, warum es bleibt, oder null.</summary>
    Task<IReadOnlyList<string?>> VerwerfenPruefenAsync(IReadOnlyList<Vorartikelverwurf> auftraege, CancellationToken ct = default);

    /// <summary>
    /// Nimmt weg, was eine Anfrageposition angelegt hat und woran nichts hängt: den ganzen Vorartikel oder nur seine Indexzeile. Geprüft wird hier noch einmal; Dokumente
    /// ziehen vorher zu <paramref name="dokumenteNach"/> um. Die Nummer bleibt verbraucht. Rechte prüft der Aufrufer. Zweimal aufgerufen wirkt es einmal.
    /// </summary>
    /// <returns>Je Auftrag der Grund, warum es bleibt, oder null.</returns>
    Task<IReadOnlyList<string?>> VerwerfenAsync(IReadOnlyList<Vorartikelverwurf> auftraege, Objektbezug dokumenteNach, CancellationToken ct = default);

    /// <summary>
    /// Aus der Anfrage wird ein Auftrag: Der Vorartikel bekommt, was Angebot und Kalkulation schon wissen, damit es bei der Freigabe niemand noch einmal tippt. Ergänzt nur leere Angaben,
    /// überschreibt nie etwas und gibt nichts frei. An einem freigegebenen oder gesperrten Artikel ändert sich nur, dass ein fehlender Index „in Arbeit“ dazukommt.
    /// </summary>
    /// <returns>true, wenn etwas dazugekommen ist.</returns>
    Task<bool> FreigabeVorbereitenAsync(Freigabevorschlag vorschlag, CancellationToken ct = default);
}

/// <summary>Was mit einer Anfrageposition wieder entfallen soll.</summary>
/// <param name="NurIndex">Der Artikel ist älter als die Position; sie hat nur diesen Index dazugebracht.</param>
/// <param name="EigeneBelege">Belege des Aufrufers, die mit entfallen und deshalb nicht zählen, z. B. „Anfrage 1000012/3“.</param>
public sealed record Vorartikelverwurf(string Artikel, string Index, bool NurIndex, IReadOnlyCollection<string> EigeneBelege);

/// <summary>Was zu einem bestellten Artikel schon bekannt ist; null = nichts dazu.</summary>
/// <param name="NeuerIndex">Bestellter Index, der am Artikel noch fehlt und angelegt werden soll.</param>
/// <param name="Werkstoff">Wie in Anfrage oder Angebot; zugeordnet wird nur, was genau einen Werkstoff des Stamms nennt.</param>
/// <param name="GewichtKg">Stückgewicht, mit dem kalkuliert wurde.</param>
/// <param name="Anlass">Steht als Änderungsgrund am neuen Index, z. B. „Bestellung“.</param>
public sealed record Freigabevorschlag(string Artikel, string Anlass, string? NeuerIndex = null, string? Werkstoff = null, string? Oberflaeche = null, decimal? GewichtKg = null, string? KundenSachnummer = null);

/// <param name="Schluessel">Vergleichsform der Zeichnungsnummer; gleiche Schlüssel sind dieselbe Zeichnung. Leer = nicht vergleichbar.</param>
public sealed record Zeichnungstreffer(string Zeichnungsnummer, string Schluessel, ArtikelInfo? Artikel);

/// <summary>Teil einer Liste für <see cref="IVorartikel.AehnlicheAsync"/>.</summary>
public sealed record Teileangabe(string Zeichnungsnummer, string? Index, string Bezeichnung, string Vorlage);

/// <summary>Vorhandener Artikel, der dasselbe Teil sein kann.</summary>
/// <param name="Grund">Worin er übereinstimmt; nennt den Kunden nur, wenn der Aufrufer Kunden sehen darf.</param>
/// <param name="Zeichnungsnummer">Mit dieser Schreibweise führt die Zeile zum Artikel; null, wenn sie sich nicht übernehmen lässt (anderer Kunde).</param>
/// <param name="Index">Index, der in der Zeichnungsnummer stand und dort herausgehört.</param>
public sealed record AehnlicherArtikel(string Artikel, string Bezeichnung, string Grund, string? Zeichnungsnummer, string? Index);

/// <param name="Zeilen">Andere Teile derselben Liste (Stelle ab 0) mit Begründung.</param>
public sealed record Teileaehnlichkeit(IReadOnlyList<AehnlicherArtikel> Artikel, IReadOnlyList<AehnlicheZeile> Zeilen);

public sealed record AehnlicheZeile(int Zeile, string Grund);

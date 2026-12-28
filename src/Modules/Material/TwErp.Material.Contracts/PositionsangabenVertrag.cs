namespace TwErp.Material.Contracts;

/// <summary>Wofür ein Beleg die Angaben braucht. Eigene Liste, weil ein Vertrag nur den Kern kennen darf; die ersten beiden gehen an Lieferanten.</summary>
public enum Belegzweck
{
    Lieferantenanfrage,
    Bestellung,
    Angebot,
    Auftragsbestaetigung,
    Lieferschein,
    Rechnung,

    /// <summary>Folgt den Regeln der Rechnung.</summary>
    Gutschrift,
}

/// <summary>Stufe einer Angabe je Vorlage und Belegzweck (Konzept Belegangaben, Abschnitt 2).</summary>
public enum Angabenstufe
{
    /// <summary>Kommt hier nicht vor.</summary>
    Entfaellt,

    /// <summary>Wird nie gedruckt, auch wenn das Feld gefüllt ist.</summary>
    Intern,

    /// <summary>Wird gedruckt, wenn vorhanden; fehlt sie, hält nichts an.</summary>
    Sinnvoll,

    /// <summary>Pflicht unter der Bedingung der Angabe, z. B. nur bei chargenpflichtiger Ware.</summary>
    Bedingt,

    /// <summary>Fehlt sie, gibt es keinen endgültigen Beleg.</summary>
    Pflicht,
}

/// <summary>Maße eines Zuschnitts nach Maß in mm. <paramref name="DickeMm"/> ist immer die Endstärke; null = Dicke der Platte.</summary>
/// <param name="Kanten">Saegerau, Gefast oder Gehobelt; null = sägerau.</param>
/// <param name="Dickentoleranz">null = nichts Eigenes vereinbart; dann gilt die Vorgabe der Oberfläche (<see cref="IToleranzvorgaben"/>).</param>
/// <param name="MasstoleranzMm">± mm für Länge und Breite; null = nach der Norm der Vorgabe.</param>
public sealed record Positionszuschnitt(decimal LaengeMm, decimal BreiteMm, decimal? DickeMm = null, string? Kanten = null, Dickentoleranz? Dickentoleranz = null, decimal? MasstoleranzMm = null);

/// <summary>Charge einer gelieferten Position mit Teilmenge in der Einheit der Position.</summary>
public sealed record Positionscharge(string Nummer, decimal Menge);

/// <summary>
/// Material ohne Artikel, z. B. ein Zuschnitt aus einer Preisgruppe. <paramref name="Werkstoff"/> ist die Nummer im Stamm; die übrigen Werte heißen wie am Artikel.
/// <paramref name="Rezyklat"/> null = nicht bekannt; der Beleg behauptet dann nichts.
/// </summary>
public sealed record Positionsmaterial(string Werkstoff, string? Sorte = null, string? Farbe = null, string? Rezyklat = null, string? Oberflaeche = null, string? Ausfuehrung = null);

/// <summary>
/// Position eines Belegs, zu der Angaben gebraucht werden. Der Artikel liefert, was er weiß; die übrigen Werte hängen am Einzelfall und gehen vor. Ohne Artikel
/// nennt der Aufrufer die <see cref="Vorlage"/>.
/// </summary>
/// <param name="Index">Index des Vorgangs (F5), nicht der aktuelle des Artikels.</param>
public sealed record Positionsanfrage(Belegzweck Zweck, string? Artikel = null, string? Index = null)
{
    public bool Englisch { get; init; }

    public string? Vorlage { get; init; }

    /// <summary>Wie die Position im Beleg heißt; was dort schon steht, wiederholt die Querschnittsangabe nicht.</summary>
    public string? Bezeichnung { get; init; }

    /// <summary>Partnernummer des Empfängers. Die Kunden-Sachnummer des Artikels gibt es nur für seinen eigenen Kunden.</summary>
    public string? Partner { get; init; }

    /// <summary>Menge und Einheit der Position; null bei Staffeln.</summary>
    public decimal? Menge { get; init; }

    public string? Einheit { get; init; }

    /// <summary>Stückzahl neben einer Menge in m², kg oder m.</summary>
    public decimal? Stueckzahl { get; init; }

    /// <summary>Einheit, auf die sich der Preis bezieht; bei M2 ist die Fläche Pflicht, bei KG das Gewicht.</summary>
    public string? Preiseinheit { get; init; }

    public Positionszuschnitt? Zuschnitt { get; init; }

    /// <summary>Vereinbarte Dickentoleranz einer ganzen Platte; beim Zuschnitt steht sie in <see cref="Zuschnitt"/>. null = nichts Eigenes vereinbart.</summary>
    public Dickentoleranz? Dickentoleranz { get; init; }

    public Positionsmaterial? Material { get; init; }

    /// <summary>Werkstoff, Oberfläche und Gewicht laut Zeichnung oder Anfrage; gehen den Texten am Artikel vor.</summary>
    public string? WerkstoffText { get; init; }

    public string? OberflaecheText { get; init; }

    public decimal? GewichtKg { get; init; }

    public string? Zeichnungsnummer { get; init; }

    public string? KundenSachnummer { get; init; }

    /// <summary>„4500012345, Pos. 20“.</summary>
    public string? Kundenbestellung { get; init; }

    /// <summary>Gefordertes oder beiliegendes Zeugnis im Klartext; null = keines gefordert.</summary>
    public string? Zeugnis { get; init; }

    public IReadOnlyList<Positionscharge> Chargen { get; init; } = [];

    /// <summary>Dienstleistung: woran sie erbracht wird, und was sie umfasst.</summary>
    public string? Bezugsteil { get; init; }

    public string? Umfang { get; init; }
}

/// <summary>Eine Angabe im Beleg.</summary>
/// <param name="Kennung">Fester Name im Katalog, z. B. <c>werkstoff</c>.</param>
/// <param name="Beschriftung">Name der Angabe in der Sprache des Belegs.</param>
/// <param name="Text">Fertiger Text, wie er gedruckt wird.</param>
/// <param name="Zeile">1 Was, 2 Stand und Maß, 3 Lieferung; 0 = steht im Mengenfeld, nicht in den Zeilen.</param>
/// <param name="Anschluss">Schließt mit Leerzeichen an die vorige Angabe an („C45 (1.0503) +QT“), sonst trennt „ · “.</param>
public sealed record Artikelangabe(string Kennung, string Beschriftung, string Text, Angabenstufe Stufe, int Zeile, bool Anschluss = false);

/// <summary>Pflichtangabe ohne Wert.</summary>
/// <param name="Klartext">Deutsch, für die Oberfläche.</param>
/// <param name="Sprungziel">Adresse des Felds am Artikel oder Werkstoff; null, wenn die Angabe an der Position oder an der Charge fehlt.</param>
/// <param name="Artikel">Artikel, an dem das Feld fehlt; null, wenn sie an die Position gehört.</param>
public sealed record FehlendePositionsangabe(string Kennung, string Klartext, string? Sprungziel, string? Artikel);

/// <summary>Angaben einer Position. Kosten, Einkaufspreise, Zeiten, Lieferanten und Kunden kommen darin nie vor.</summary>
/// <param name="Zeilen">Höchstens drei, in der Sprache des Belegs.</param>
/// <param name="Unuebersetzt">Freie Texte, die auf einem englischen Beleg deutsch blieben.</param>
/// <param name="Katalogstand">Stand der Regeln, nach denen die Angaben entstanden sind.</param>
public sealed record Positionsangaben(IReadOnlyList<Artikelangabe> Angaben, IReadOnlyList<string> Zeilen, IReadOnlyList<FehlendePositionsangabe> Fehlend,
    IReadOnlyList<string> Unuebersetzt, string Katalogstand)
{
    /// <summary>Dickentoleranz, die ohne Vereinbarung an der Position gilt; null, wenn es für diese Ware keine gibt.</summary>
    public Dickentoleranz? Dickenvorgabe { get; init; }

    /// <summary>Bezeichnung der Anfrage ohne Kürzel, die nur im Haus etwas sagen; null ohne Bezeichnung.</summary>
    public string? Titel { get; init; }
}

/// <summary>Die eine Stelle, die sagt, was eine Belegposition über ihren Artikel nennt und was dafür noch fehlt (Konzept Belegangaben).</summary>
public interface IPositionsangaben
{
    /// <summary>Oberfläche, Zustand oder Farbe auf Englisch, z. B. „beidseitig gehobelt“; null, wenn ein Wort unbekannt ist.</summary>
    string? Englisch(string text) => null;

    /// <summary>Je Anfrage ein Ergebnis in derselben Reihenfolge. Ein unbekannter Artikel zählt als fehlende Artikelnummer.</summary>
    Task<IReadOnlyList<Positionsangaben>> AngabenAsync(IReadOnlyList<Positionsanfrage> anfragen, CancellationToken ct = default);
}

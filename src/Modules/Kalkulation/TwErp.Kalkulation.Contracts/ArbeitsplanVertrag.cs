namespace TwErp.Kalkulation.Contracts;

/// <summary>Worauf sich die Stückzeit eines Arbeitsgangs bezieht.</summary>
public enum Planzeitbezug
{
    JeTeil,
    JeZuschnitt,
    JeAufspannung,
}

/// <summary>Arbeitsgang einer Kalkulationsversion, ohne Sätze und Kosten.</summary>
/// <param name="Zeile">Platz in der Folge ab 1; zusammen mit Nummer und Version der Kalkulation die Herkunft des Arbeitsgangs.</param>
/// <param name="TeileJeEinheit">Teile je Zuschnitt oder Aufspannung, passend zu <paramref name="Zeitbezug"/>; sonst 1.</param>
/// <param name="Bedienanteil">1 = ein Bediener je Maschine, 0 = läuft mannlos.</param>
/// <param name="Fremd">Macht ein Fremdbearbeiter; Arbeitsplatz und Zeiten fehlen dann.</param>
/// <param name="Werkzeuge">Werkzeuge der Detailkalkulation, jedes einmal, in der Reihenfolge ihres Einsatzes.</param>
public sealed record Plangang(int Zeile, string Nummer, string Bezeichnung, string? Arbeitsplatz, decimal RuestzeitMin, decimal StueckzeitMin, Planzeitbezug Zeitbezug, int TeileJeEinheit,
    decimal Bedienanteil, bool Fremd, int? LieferzeitAt, IReadOnlyList<string> Werkzeuge);

/// <summary>Material einer Kalkulationsversion, ohne Preis.</summary>
/// <param name="Masse">Maße in Klartext, z. B. „500 × 300 × 20 mm“; null bei fester Menge je Teil.</param>
/// <param name="TeileJeZuschnitt">Null bei fester Menge je Teil.</param>
/// <param name="KgJeZuschnitt">Ohne Verschnitt; null, wenn unbekannt.</param>
/// <param name="MengeJeTeil">Bedarf je Teil in <paramref name="Einheit"/>, wenn es kein Zuschnitt ist.</param>
public sealed record Planmaterial(int Zeile, string Bezeichnung, string? Artikel, string? Werkstoff, string? Masse, int? TeileJeZuschnitt, decimal? KgJeZuschnitt, decimal MengeJeTeil, string Einheit, decimal VerschnittProzent, bool Beigestellt);

/// <summary>Eigengefertigtes Teil einer Baugruppe mit eigener Kalkulation.</summary>
/// <param name="Menge">Bedarf je Baugruppe.</param>
public sealed record Planunterteil(int Kalkulation, int Version, string Bezeichnung, string? Artikel, string? Index, int Menge);

/// <summary>Mengengerüst einer Kalkulationsversion als Vorlage für einen Fertigungsauftrag.</summary>
/// <param name="AusschussProzent">Auf ganze Stück aufgerundet (<c>Losrechnung</c> im Kern).</param>
public sealed record Arbeitsplan(int Kalkulation, int Version, string Bezeichnung, string? Artikel, string? Index, string? Zeichnungsnummer, int Einstellteile, decimal AusschussProzent,
    IReadOnlyList<Plangang> Arbeitsgaenge, IReadOnlyList<Planmaterial> Material, IReadOnlyList<Planunterteil> Unterteile);

/// <summary>Arbeitspläne freigegebener Kalkulationen des aktiven Mandanten. Sätze, Kosten und Preise kommen hier nie heraus.</summary>
public interface IArbeitsplanAuskunft
{
    /// <summary>Eine freigegebene Version, auch wenn sie inzwischen abgelöst ist; sonst null.</summary>
    Task<Arbeitsplan?> LesenAsync(int kalkulation, int version, CancellationToken ct = default);

    /// <summary>Die zuletzt freigegebene geltende Version zu Artikel und Index; null, wenn es keine gibt.</summary>
    Task<Arbeitsplan?> ZuArtikelAsync(string artikel, string? index, CancellationToken ct = default);
}

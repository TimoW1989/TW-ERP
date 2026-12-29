using TwErp.Kernel.Mengen;

namespace TwErp.Ressourcen.Contracts;

/// <summary>Art eines Betriebsmittels (Kern-Datenmodell Paket B2).</summary>
public enum Betriebsmittelart
{
    Werkzeug,
    Vorrichtung,
    Form,

    /// <summary>Form einer Plattenpresse; trägt das Format der Pressplatte.</summary>
    Pressform,

    /// <summary>Veraltet: Prüfmittel führt das Modul <c>pruefmittel</c>. Nur noch an Sätzen, die dorthin umziehen.</summary>
    Pruefmittel,
    Sonstiges,
}

/// <summary>Stammstatus; Belegung und Einsatz folgen mit der Plantafel.</summary>
public enum Betriebsmittelstatus
{
    Verfuegbar,
    Wartung,
    Extern,
    Gesperrt,
    Ausgemustert,
}

/// <summary>Eigentümer: eigenes Betriebsmittel oder Kundeneigentum (Beistellung des Kunden).</summary>
public enum Eigentum
{
    Eigen,
    Kunde,
}

/// <summary>Stand der Prüf- bzw. Wartungsfrist am Stichtag (heute).</summary>
public enum Fristzustand
{
    /// <summary>Keine Frist eingetragen.</summary>
    Keine,
    InOrdnung,

    /// <summary>Fällig in höchstens 30 Tagen (oder heute).</summary>
    BaldFaellig,
    Ueberfaellig,
}

/// <summary>Betriebsmittel aus Sicht anderer Module (Plantafel, Kalkulation, Instandhaltung, Qualität).</summary>
/// <param name="Nummer">Fachlicher Schlüssel je Mandant, z. B. "BM-00005".</param>
/// <param name="Kunde">Bei <see cref="Eigentum.Kunde"/> der Kunde als Text (Platzhalter bis zum Modul <c>partner</c>, dann Kundennummer).</param>
/// <param name="Kundenkennzeichnung">Nummer des Kunden für sein Betriebsmittel, z. B. Formnummer.</param>
/// <param name="Arbeitsplatz">Nummer des zugeordneten Arbeitsplatzes oder null.</param>
/// <param name="FaelligAm">Nächste Prüfung bzw. Wartung (nur Datum; Pläne kommen mit <c>instandhaltung</c>).</param>
/// <param name="Einsetzbar">Status verfügbar und kein überfälliges Prüfmittel.</param>
/// <param name="Standmenge">Lebensdauer bzw. Standmenge, z. B. 250 000 Stk oder 400 h; null = ohne Angabe.</param>
/// <param name="FormatLaengeMm">Nur Pressform: Innenmaß in mm, entsprechend die Breite.</param>
/// <param name="BesaeumrandMm">Nur Pressform: Pressrand je Seite, der wegfällt; null = Vorgabe in OMB2.</param>
public sealed record BetriebsmittelInfo(
    string Nummer,
    string Bezeichnung,
    Betriebsmittelart Art,
    Betriebsmittelstatus Status,
    Eigentum Eigentum,
    string? Kunde,
    string? Kundenkennzeichnung,
    string? Arbeitsplatz,
    string? Standort,
    DateOnly? FaelligAm,
    Fristzustand Frist,
    bool Einsetzbar,
    Menge? Standmenge,
    int? FormatLaengeMm = null,
    int? FormatBreiteMm = null,
    decimal? BesaeumrandMm = null);

/// <summary>
/// Lesender Zugriff auf die Betriebsmittel des aktuellen Mandanten (Zielmodell: Plantafel belegt Arbeitsplatz und
/// Betriebsmittel). Implementiert das Modul Ressourcen; die Frist rechnet es zum heutigen Tag.
/// </summary>
public interface IBetriebsmittelAuskunft
{
    /// <summary>Alle Betriebsmittel nach Nummer, optional nur einer Art; ausgemusterte eingeschlossen.</summary>
    Task<IReadOnlyList<BetriebsmittelInfo>> AlleAsync(Betriebsmittelart? art = null, CancellationToken ct = default);

    /// <summary>Die Betriebsmittel mit den angegebenen Nummern; unbekannte fehlen im Ergebnis.</summary>
    Task<IReadOnlyDictionary<string, BetriebsmittelInfo>> LesenAsync(IEnumerable<string> nummern, CancellationToken ct = default);

    /// <summary>Die einem Arbeitsplatz zugeordneten Betriebsmittel.</summary>
    Task<IReadOnlyList<BetriebsmittelInfo>> FuerArbeitsplatzAsync(string arbeitsplatznummer, CancellationToken ct = default);
}

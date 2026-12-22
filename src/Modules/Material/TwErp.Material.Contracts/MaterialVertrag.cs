using TwErp.Kernel.Mengen;
using TwErp.Kernel.Modules;

namespace TwErp.Material.Contracts;

/// <summary>Werkstoff aus Sicht anderer Module (z. B. Kalkulation: Dichte, Zerspanungsgruppe).</summary>
/// <param name="Nummer">Fachlicher Schlüssel je Mandant, z. B. „1.0038“ oder „PE1000“.</param>
/// <param name="Art">Stahl, Edelstahl, Aluminium, Buntmetall, Guss, Kunststoff, Sonstiges.</param>
/// <param name="DichteGcm3">Dichte in g/cm³.</param>
/// <param name="Zerspanungsgruppe">Kennung der Schnittwerttabelle (P1 … KT) oder null.</param>
public sealed record WerkstoffInfo(string Nummer, string Bezeichnung, string Art, decimal DichteGcm3, string? Zerspanungsgruppe, bool Gesperrt);

/// <summary>Artikel als Träger von Einheit, Werkstoff, Form und Rezyklat-Merkmal (keine Preise, Bestände, Lieferanten).</summary>
/// <param name="Werkstoff">Werkstoffnummer oder null (Hilfsstoffe).</param>
/// <param name="Form">Halbzeugform (StangeRund, Platte, Teil …).</param>
/// <param name="DichteGcm3">Wirksame Dichte: eigene Dichte des Artikels, sonst die des Werkstoffs (0 = keine).</param>
/// <param name="Rezyklat">Neuware, Rezyklat oder Mahlgut.</param>
/// <param name="Umrechnung">Basiseinheit und Brücken (berechnete und manuelle).</param>
/// <param name="AktuellerIndex">Zeichnungsteil: Vorschlag für neue Vorgänge; Vorgänge speichern immer Artikel + konkreten Index.</param>
/// <param name="FreigegebeneIndizes">Alle fertig- und bestellbaren Indizes (auch ältere), aktueller zuerst.</param>
/// <param name="Status">Vorartikel, Freigegeben oder Archiviert. Nur freigegebene Artikel dürfen in Lager, Einkauf und Fertigung;
/// Kalkulation, Angebot und Auftragserfassung nehmen auch Vorartikel.</param>
/// <param name="Vorlage">Ausprägung innerhalb der Art (z. B. <c>drehteil</c>, <c>pressplatte</c>); null bei älteren Artikeln.</param>
/// <param name="Ausgangsartikel">Standardzuschnitt: Nummer des Plattenartikels.</param>
/// <param name="EndstaerkeMm">Standardzuschnitt: Dicke nach dem Hobeln, null = Dicke der Platte.</param>
/// <param name="Oberflaeche">Platten: Gehobelt oder Pressblank, sonst null.</param>
/// <param name="ErsetztDurch">Nummer des Nachfolgers.</param>
public sealed record ArtikelInfo(string Nummer, string Bezeichnung, string Art, string? Werkstoff, string Form,
    decimal DichteGcm3, string Rezyklat, bool Chargenpflichtig, Artikelumrechnung Umrechnung,
    string Lagereinheit, string? Einkaufseinheit, string? Verkaufseinheit, bool Gesperrt,
    bool Zeichnungsteil = false, string? Zeichnungsnummer = null, string? AktuellerIndex = null, IReadOnlyList<string>? FreigegebeneIndizes = null,
    string Status = "Freigegeben", string? Vorlage = null, string? Kunde = null, string? KundenSachnummer = null, string? Ausgangsartikel = null,
    decimal? EndstaerkeMm = null, string? Oberflaeche = null, string? ErsetztDurch = null);

/// <summary>Werkstoffe des aktiven Mandanten.</summary>
public interface IWerkstoffAuskunft
{
    Task<IReadOnlyList<WerkstoffInfo>> AlleAsync(CancellationToken ct = default);

    Task<IReadOnlyList<WerkstoffInfo>> LesenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct = default);
}

/// <summary>Artikel des aktiven Mandanten (z. B. für die Materialposition der Kalkulation, BL 8).</summary>
public interface IArtikelAuskunft
{
    /// <summary>Artikel zu bekannten Nummern, in jedem Status (<see cref="ArtikelInfo.Status"/> beachten).</summary>
    Task<IReadOnlyList<ArtikelInfo>> LesenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct = default);

    /// <summary>
    /// Suche in Nummer, Bezeichnung, Werkstoff, Sorte, Zeichnung und Kunden-Sachnummer; höchstens <paramref name="max"/> Treffer,
    /// gesperrte zuletzt. Liefert nur freigegebene Artikel, mit <paramref name="mitVorartikeln"/> auch Vorartikel; archivierte nie.
    /// </summary>
    Task<IReadOnlyList<ArtikelInfo>> SucheAsync(string text, int max, bool mitVorartikeln = false, CancellationToken ct = default);
}

/// <summary>
/// Erweiterungspunkt „Wird der Artikel noch gebraucht?“ (Regel R4): Belegmodule (Kalkulation, Angebot, Auftrag …) melden offene
/// Vorgänge zu Artikelnummern. Material fragt alle Implementierungen vor dem Archivieren und Löschen und kennt die Belege nicht.
/// </summary>
[Erweiterungspunkt]
public interface IArtikelverwendung
{
    /// <summary>Artikelnummer → Verwendungen als Klartext (z. B. „Anfrage 1000012“); nicht verwendete fehlen.</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default);
}

/// <summary>
/// Zerspanungsgruppe mit denselben Kennungen wie die Schnittwerttabelle der Kalkulation (nur Kennung + Bezeichnung;
/// kc und Faktoren bleiben in der Kalkulation). Ein Host-Test prüft die Gleichheit der Kennungsmengen.
/// </summary>
public sealed record Zerspanungsgruppe(string Kennung, string Bezeichnung)
{
    public static IReadOnlyList<Zerspanungsgruppe> Alle { get; } =
    [
        new("P1", "Automaten- und Baustahl"),
        new("P2", "C-Stahl, Einsatzstahl"),
        new("P3", "Legierter Stahl, vergütet"),
        new("P4", "Werkzeugstahl"),
        new("M", "Rostfreier Stahl"),
        new("K", "Gusseisen"),
        new("N1", "Aluminium-Knetlegierung"),
        new("N2", "Aluminium-Guss"),
        new("N3", "Kupfer, Messing, Bronze"),
        new("S", "Warmfeste Legierungen, Titan"),
        new("H", "Gehärteter Stahl"),
        new("KW", "Kunststoff weich (thermoplastisch)"),
        new("KT", "Kunststoff technisch"),
    ];
}

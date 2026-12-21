using TwErp.Kernel.Mengen;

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
public sealed record ArtikelInfo(string Nummer, string Bezeichnung, string Art, string? Werkstoff, string Form,
    decimal DichteGcm3, string Rezyklat, bool Chargenpflichtig, Artikelumrechnung Umrechnung,
    string Lagereinheit, string? Einkaufseinheit, string? Verkaufseinheit, bool Gesperrt,
    bool Zeichnungsteil = false, string? Zeichnungsnummer = null, string? AktuellerIndex = null, IReadOnlyList<string>? FreigegebeneIndizes = null);

/// <summary>Werkstoffe des aktiven Mandanten.</summary>
public interface IWerkstoffAuskunft
{
    Task<IReadOnlyList<WerkstoffInfo>> AlleAsync(CancellationToken ct = default);

    Task<IReadOnlyList<WerkstoffInfo>> LesenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct = default);
}

/// <summary>Artikel des aktiven Mandanten (z. B. für die Materialposition der Kalkulation, BL 8).</summary>
public interface IArtikelAuskunft
{
    Task<IReadOnlyList<ArtikelInfo>> LesenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct = default);

    /// <summary>Suche in Nummer, Bezeichnung, Werkstoff und Sorte; höchstens <paramref name="max"/> Treffer, gesperrte zuletzt.</summary>
    Task<IReadOnlyList<ArtikelInfo>> SucheAsync(string text, int max, CancellationToken ct = default);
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

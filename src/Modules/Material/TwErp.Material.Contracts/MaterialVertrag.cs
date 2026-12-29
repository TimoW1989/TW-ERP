using TwErp.Kernel.Mengen;
using TwErp.Kernel.Modules;

namespace TwErp.Material.Contracts;

/// <summary>Werkstoff aus Sicht anderer Module (z. B. Kalkulation: Dichte, Zerspanungsgruppe).</summary>
/// <param name="Nummer">Fachlicher Schlüssel je Mandant, z. B. „1.0038“ oder „PE1000“.</param>
/// <param name="Art">Stahl, Edelstahl, Aluminium, Buntmetall, Guss, Kunststoff, Sonstiges.</param>
/// <param name="DichteGcm3">Dichte in g/cm³.</param>
/// <param name="Zerspanungsgruppe">Kennung der Schnittwerttabelle (P1 … KT) oder null.</param>
public sealed record WerkstoffInfo(string Nummer, string Bezeichnung, string Art, decimal DichteGcm3, string? Zerspanungsgruppe, bool Gesperrt,
    string? Kurzname = null, string? Norm = null, string? Werkstoffnummer = null);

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
/// <param name="Partner">Partnernummer zu <paramref name="Kunde"/>; null, solange er nur als Text dasteht.</param>
/// <param name="Masse">Maße des Halbzeugs in mm, Bedeutung je Form; bei Platten ist <c>Mass1</c> die Nenndicke.</param>
/// <param name="Indizes">Alle Zeichnungsindizes mit Status, der zuletzt angelegte zuerst.</param>
/// <param name="Sorte">Sorte des Werkstoffs, z. B. „REIN“; ein Standardzuschnitt trägt die seiner Platte.</param>
/// <param name="NenndickeMm">Nur Platte und Blech, sonst null. Beim gehobelten Zuschnitt die Dicke der Platte, nicht <paramref name="EndstaerkeMm"/>.</param>
/// <param name="DickentoleranzMm">Standardzuschnitt: zulässige Abweichung nach oben und unten; null = nicht festgelegt.</param>
/// <param name="Kantenausfuehrung">Standardzuschnitt: Saegerau, Gefast oder Gehobelt; null = nicht festgelegt.</param>
/// <param name="Ausfuehrung">Stange, Rohr, Profil, Handelsware; beim Blech die Oberfläche.</param>
/// <param name="Beschichtung">Zeichnungsteil; null = wie auf der Zeichnung (<paramref name="LautZeichnung"/>).</param>
public sealed record ArtikelInfo(string Nummer, string Bezeichnung, string Art, string? Werkstoff, string Form,
    decimal DichteGcm3, string Rezyklat, bool Chargenpflichtig, Artikelumrechnung Umrechnung,
    string Lagereinheit, string? Einkaufseinheit, string? Verkaufseinheit, bool Gesperrt,
    bool Zeichnungsteil = false, string? Zeichnungsnummer = null, string? AktuellerIndex = null, IReadOnlyList<string>? FreigegebeneIndizes = null,
    string Status = "Freigegeben", string? Vorlage = null, string? Kunde = null, string? KundenSachnummer = null, string? Ausgangsartikel = null,
    decimal? EndstaerkeMm = null, string? Oberflaeche = null, string? ErsetztDurch = null, Artikelmasse? Masse = null, IReadOnlyList<Artikelindexstand>? Indizes = null,
    Zeichnungsangaben? LautZeichnung = null, string? Partner = null, string? Sorte = null, string? Farbe = null, decimal? NenndickeMm = null,
    decimal? DickentoleranzMm = null, string? Kantenausfuehrung = null,
    string? Zustand = null, string? Ausfuehrung = null, string? Beschichtung = null, string? Farbton = null, string? Glanzgrad = null, string? Norm = null, string? Hersteller = null);

/// <summary>Was auf der Zeichnung steht, unabhängig davon, was im Stamm zugeordnet ist.</summary>
/// <param name="GewichtKg">Vergleichswert zum gerechneten Gewicht.</param>
public sealed record Zeichnungsangaben(string? Werkstoff, string? Oberflaeche, decimal? GewichtKg);

/// <summary>Maße in mm; die Bedeutung hängt an der Halbzeugform (Rundstange: Mass1 = Ø, Platte: Mass1 = Dicke, Laenge × Breite = Format).</summary>
public sealed record Artikelmasse(decimal? Mass1 = null, decimal? Mass2 = null, decimal? Mass3 = null, decimal? Laenge = null, decimal? Breite = null);

/// <summary>Zeichnungsindex eines Artikels.</summary>
/// <param name="Status">InArbeit, Freigegeben oder Gesperrt; gesperrte sind für neue Vorgänge nicht wählbar (Leitplanke F4).</param>
public sealed record Artikelindexstand(string Index, string Status);

/// <summary>Maßfeld einer Halbzeugform. <paramref name="Feld"/>: mass1, mass2, mass3, laenge oder breite.</summary>
public sealed record Halbzeugmass(string Feld, string Bezeichnung);

/// <summary>Halbzeugform, aus der sich Teile zuschneiden lassen, mit den Maßen eines Abschnitts bzw. Zuschnitts (alle Pflicht).</summary>
public sealed record Zuschnittform(string Form, string Bezeichnung, IReadOnlyList<Halbzeugmass> Masse);

/// <summary>Gewicht eines Zuschnitts mit Rechenweg oder je Maßfeld eine Meldung.</summary>
public sealed record Zuschnittgewicht(decimal Kg, string Rechenweg, IReadOnlyDictionary<string, string> Fehler);

/// <summary>
/// Gewicht aus Maß und Dichte (Leitplanke F9): dieselbe Geometrie wie am Artikel, damit kein anderes Modul eine eigene Formel hat.
/// Reine Rechnung ohne Datenbank.
/// </summary>
public interface IHalbzeugrechner
{
    IReadOnlyList<Zuschnittform> Formen { get; }

    /// <param name="masse">Querschnittsmaße der Form; Laenge (und bei Platte und Blech Breite) ist das Maß des Zuschnitts.</param>
    Zuschnittgewicht Zuschnitt(string form, Artikelmasse masse, decimal dichteGcm3);
}

/// <summary>Werkstoffe des aktiven Mandanten.</summary>
public interface IWerkstoffAuskunft
{
    Task<IReadOnlyList<WerkstoffInfo>> AlleAsync(CancellationToken ct = default);

    Task<IReadOnlyList<WerkstoffInfo>> LesenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct = default);

    /// <summary>Werkstoff, den eine Zeichnungsangabe am ehesten meint („C45E“, „PE 1000 natur“), auch ein gesperrter; null, wenn keiner passt. Ein Vorschlag, keine Zuordnung.</summary>
    Task<WerkstoffInfo?> AusTextAsync(string text, CancellationToken ct = default);

    /// <summary>Ist die Sorte dieses Kunststoffs Neuware? Das Kennzeichen im Sortenstamm gilt, sonst der Name (REIN = Neuware, alles andere Regenerat). null, wenn es den Kunststoff nicht gibt.</summary>
    Task<bool?> SorteIstNeuwareAsync(string werkstoff, string sorte, CancellationToken ct = default);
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

    /// <summary>Freigegebene, nicht gesperrte Platten eines Werkstoffs (ohne Zuschnitte und Zeichnungsteile), die dünnste zuerst: Ausgangsmaterial für Zuschnitte.</summary>
    Task<IReadOnlyList<ArtikelInfo>> PlattenAsync(string werkstoff, CancellationToken ct = default);
}

/// <summary>
/// Erweiterungspunkt „Wird der Artikel noch gebraucht?“ (Regel R4): Belegmodule (Kalkulation, Angebot, Auftrag …) melden offene
/// Vorgänge zu Artikelnummern. Material fragt alle Implementierungen vor dem Archivieren und Löschen und kennt die Belege nicht.
/// </summary>
[Erweiterungspunkt]
public interface IArtikelverwendung
{
    /// <summary>Offene Vorgänge: Artikelnummer → Klartext (z. B. „Anfrage 1000012“); nicht verwendete fehlen. Verhindert das Archivieren.</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default);

    /// <summary>Alle Belege, auch abgeschlossene (z. B. eine freigegebene Kalkulation oder eine verlorene Anfrage). Verhindert das Löschen.</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> BelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default);

    /// <summary>
    /// Belege, die mit den Angaben des Artikels rechnen (Kalkulationen): Sie beenden das Berichtigen durch den Erfasser. Eine Anfrageposition
    /// ohne Kalkulation gehört nicht dazu.
    /// </summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> RechnendeBelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default);
}

/// <summary>
/// Erweiterungspunkt „Wird der Werkstoff noch gebraucht?“ (Leitplanke F13): Module, die Werkstoffnummern ohne Artikel führen (Preisgruppen), melden sie.
/// Material fragt alle Implementierungen vor dem Löschen.
/// </summary>
[Erweiterungspunkt]
public interface IWerkstoffverwendung
{
    /// <summary>Verwendungen in Klartext (z. B. „Preisliste 500000“), auch nicht mehr gültige; leer = keine. Jede verhindert das Löschen.</summary>
    Task<IReadOnlyList<string>> VerwendungAsync(string werkstoff, CancellationToken ct = default);
}

/// <summary>Offener Vorgang eines anderen Moduls zu einem Zeichnungsindex.</summary>
/// <param name="Beleg">Klartext ohne Preise, z. B. „Kalkulation 12/2“.</param>
/// <param name="Index">Index, mit dem der Vorgang arbeitet.</param>
/// <param name="Stand">Status in Klartext, z. B. „in Arbeit“.</param>
/// <param name="Transaktion">Transaktion zum Öffnen, z. B. <c>KA02 12</c>.</param>
public sealed record Indexverwendung(string Beleg, string Index, string Stand, string? Transaktion);

/// <summary>
/// Erweiterungspunkt für den Änderungsdienst (Leitplanke F6): Belegmodule nennen offene Vorgänge eines Artikels mit ihrem Index. Material
/// zeigt daraus, wer nach einem neuen Index noch mit dem alten arbeitet, und kennt die Belege nicht.
/// </summary>
[Erweiterungspunkt]
public interface IIndexverwendung
{
    Task<IReadOnlyList<Indexverwendung>> OffeneAsync(string artikel, CancellationToken ct = default);

    /// <summary>Alle Belege zu diesem Index, auch abgeschlossene, in der Schreibweise von <see cref="IArtikelverwendung.BelegeAsync"/>. Einer genügt, und der Index bleibt.</summary>
    Task<IReadOnlyList<string>> BelegeAsync(string artikel, string index, CancellationToken ct = default);
}

/// <summary>Freigabe, die schon in der Aufgabe eines anderen Moduls steht.</summary>
/// <param name="Index">Bestellter Index; null = keiner genannt.</param>
public sealed record Uebernommenefreigabe(string Artikel, string? Index);

/// <summary>
/// Erweiterungspunkt „Wer verlangt die Freigabe schon?“: Wartet ein Auftrag auf einen Artikel, steht das in seiner Aufgabe an die Arbeitsvorbereitung. Material legt für dieselbe Sache dann keine
/// zweite an.
/// </summary>
[Erweiterungspunkt]
public interface IFreigabeuebernahme
{
    /// <summary>Leer, solange das Modul selbst keine Aufgaben anlegt (Automatik ausgeschaltet).</summary>
    Task<IReadOnlyList<Uebernommenefreigabe>> UebernommenAsync(CancellationToken ct = default);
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

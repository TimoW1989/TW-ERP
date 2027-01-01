using TwErp.Kernel.Data;
using TwErp.Material.Contracts;

namespace TwErp.Material.Persistenz;

/// <summary>Gemeinsame Felder der Stammdaten: Mandant und Optimistic Concurrency.</summary>
internal interface IVersioniert
{
    Guid Id { get; }

    /// <summary>Steigt mit jeder Änderung um 1.</summary>
    int Version { get; set; }
}

/// <summary>Tabelle <c>material.werkstoff</c>.</summary>
[Protokolliert("Werkstoff", Schluessel = nameof(Nummer))]
internal sealed class WerkstoffEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Fachlicher Schlüssel je Mandant (1.0038, PE1000), nach dem Anlegen fest.</summary>
    public string Nummer { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    public string? Kurzname { get; set; }

    /// <summary><see cref="Domain.Werkstoffart"/> als Text.</summary>
    public string Art { get; set; } = "";

    public decimal DichteGcm3 { get; set; }

    /// <summary>Kennung der Schnittwerttabelle (P1 … KT).</summary>
    public string? Zerspanungsgruppe { get; set; }

    public string? Norm { get; set; }

    public string? Werkstoffnummer { get; set; }

    /// <summary>Für neue Artikel nicht wählbar.</summary>
    public bool Gesperrt { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public ICollection<SorteEintrag> Sorten { get; } = [];
}

/// <summary>
/// Tabelle <c>material.sorte</c>: Sorten eines Werkstoffs mit Einordnung und üblichen Farben. Artikel tragen die Sorte als Text;
/// ihr eigenes Kennzeichen Neuware/Rezyklat ändert sich mit der Pflege hier nie.
/// </summary>
[ProtokollTeil("Sorte", Bezeichner = nameof(Bezeichnung))]
internal sealed class SorteEintrag
{
    /// <summary>Vergibt EF beim Hinzufügen.</summary>
    public Guid Id { get; set; }

    public Guid WerkstoffId { get; set; }

    public string Bezeichnung { get; set; } = "";

    /// <summary>Neuware oder Rezyklat; geht der Regel nach dem Namen vor.</summary>
    [AuchBeimAnlegen]
    public bool Neuware { get; set; }

    /// <summary>Übliche Farben, getrennt mit <see cref="Domain.Sortenregeln.Farbtrenner"/>; Vorschläge, keine Einschränkung.</summary>
    public string? Farben { get; set; }

    /// <summary>Für neue Artikel nicht wählbar.</summary>
    public bool Gesperrt { get; set; }
}

/// <summary>Tabelle <c>material.artikel</c>: Träger von Einheit, Werkstoff, Form und Rezyklat-Merkmal.</summary>
[Protokolliert("Artikel", Schluessel = nameof(Nummer))]
internal sealed class ArtikelEintrag : IMandantEigen, IVersioniert, IPartnertraeger
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Fachlicher Schlüssel je Mandant, vom System aus dem Kreis der Art vergeben und danach fest.</summary>
    public string Nummer { get; set; } = "";

    /// <summary>Nummer aus dem Vorsystem bzw. vor der Umnummerierung des Demomandanten; nur zum Suchen.</summary>
    public string? Altnummer { get; set; }

    public string Bezeichnung { get; set; } = "";

    /// <summary><see cref="Domain.Artikelart"/> als Text; nach dem Anlegen fest.</summary>
    public string Art { get; set; } = "";

    /// <summary>Kennung der <see cref="Domain.Artikelvorlage"/>, ab der Freigabe fest; null nur bei Artikeln aus der Zeit davor.</summary>
    public string? Vorlage { get; set; }

    /// <summary><see cref="Domain.Artikelstatus"/> als Text.</summary>
    public string Status { get; set; } = nameof(Domain.Artikelstatus.Freigegeben);

    public Guid? WerkstoffId { get; set; }

    /// <summary>Werkstoff, wie er auf der Zeichnung steht („42CrMo4+QT“); bleibt auch nach der Zuordnung zu <see cref="WerkstoffId"/> stehen.</summary>
    [AuchBeimAnlegen]
    public string? WerkstoffText { get; set; }

    /// <summary>Oberfläche wie auf der Zeichnung („brüniert“); nicht zu verwechseln mit <see cref="Oberflaeche"/> der Platten.</summary>
    [AuchBeimAnlegen]
    public string? OberflaecheText { get; set; }

    /// <summary>Gewicht laut Zeichnung: Vergleichswert, das Stückgewicht des Artikels ist <see cref="StueckgewichtKg"/>.</summary>
    [AuchBeimAnlegen]
    public decimal? GewichtZeichnungKg { get; set; }

    /// <summary><see cref="Domain.Halbzeugform"/> als Text.</summary>
    public string Form { get; set; } = "";

    public decimal? Mass1 { get; set; }

    public decimal? Mass2 { get; set; }

    public decimal? Mass3 { get; set; }

    public decimal? Laenge { get; set; }

    public decimal? Breite { get; set; }

    /// <summary>Standardzuschnitt: Dicke nach dem Hobeln; null = Dicke der Platte (<see cref="Mass1"/>).</summary>
    public decimal? Endstaerke { get; set; }

    /// <summary>Standardzuschnitt: zulässige Abweichung der Dicke (± mm).</summary>
    public decimal? DickentoleranzMm { get; set; }

    /// <summary>Standardzuschnitt: <see cref="Domain.Kantenausfuehrung"/> als Text; null = nicht festgelegt.</summary>
    public string? Kantenausfuehrung { get; set; }

    /// <summary>Nummer beim Hersteller oder Lieferanten (zugekaufte Artikel).</summary>
    public string? HerstellerTeilenummer { get; set; }

    /// <summary>Wer <see cref="HerstellerTeilenummer"/> vergeben hat; leer = unbekannt.</summary>
    public string? Hersteller { get; set; }

    /// <summary>Werkstoffzustand, z. B. „+QT“ oder „T6“. Leer gilt, was der Text der Zeichnung nennt.</summary>
    public string? Zustand { get; set; }

    /// <summary>Ausführung von Stange, Rohr, Profil und Handelsware; beim Blech die Oberfläche („kaltgewalzt 2B“).</summary>
    public string? Ausfuehrung { get; set; }

    /// <summary>Beschichtung des Teils; leer gilt die Oberfläche laut Zeichnung (<see cref="OberflaecheText"/>).</summary>
    public string? Beschichtung { get; set; }

    public string? Farbton { get; set; }

    /// <summary><see cref="Domain.Glanzgrad"/> als Text.</summary>
    public string? Glanzgrad { get; set; }

    /// <summary>Produktnorm; bei Handelsware mit der Festigkeitsklasse („ISO 4762, 8.8“).</summary>
    public string? Norm { get; set; }

    /// <summary>Warum es den Artikel trotz einer sicheren Dublette gibt („Trotz 70000001: …“).</summary>
    [AuchBeimAnlegen]
    public string? Dublettengrund { get; set; }

    /// <summary><see cref="Domain.Artikeldubletten.Speicherschluessel"/>, beim Sichern gesetzt.</summary>
    [NichtProtokolliert]
    public string[] Dublettenschluessel { get; set; } = [];

    /// <summary><see cref="Domain.Artikeldubletten.Abdruck"/>, beim Sichern gesetzt.</summary>
    [NichtProtokolliert]
    public string Dublettenabdruck { get; set; } = "";

    /// <summary>Regelstand der Schlüssel; 0 = Artikel aus der Zeit davor, den der Start nachzieht.</summary>
    [NichtProtokolliert]
    public int Dublettenregel { get; set; }

    /// <summary>Die Paare dieses Artikels sind noch neu zu rechnen (<see cref="Dublettenbestand"/>).</summary>
    [NichtProtokolliert]
    public bool DublettenOffen { get; set; }

    /// <summary>Platten: <see cref="Domain.Oberflaeche"/> als Text, sonst null.</summary>
    public string? Oberflaeche { get; set; }

    /// <summary>Standardzuschnitt: Plattenartikel, aus dem gesägt wird.</summary>
    [NichtProtokolliert]
    public Guid? AusgangsartikelId { get; set; }

    /// <summary>Nummer des Plattenartikels zum Lesen und im Protokoll.</summary>
    public string? Ausgangsartikel { get; set; }

    /// <summary>Fertiggewicht je Stück von Hand; ergibt die Umrechnung Stk ↔ kg.</summary>
    public decimal? StueckgewichtKg { get; set; }

    /// <summary>Übersteuert die Werkstoffdichte (Rezeptur mit Additiv, Mahlgut).</summary>
    public decimal? DichteGcm3 { get; set; }

    public string? Farbe { get; set; }

    /// <summary>Sorte als Text (REIN, Schwarz, Confetti-Bunt); Einordnung im Sortenstamm des Werkstoffs.</summary>
    public string? Sorte { get; set; }

    /// <summary>Zeichnungsnummer (Kunde oder eigen); Dateien je Index hängt später das DMS an (Artikel + Nummer + Index).</summary>
    public string? Zeichnungsnummer { get; set; }

    /// <summary>Vergleichsform der Zeichnungsnummer (<see cref="Domain.Vorartikelregeln.Zeichnungsschluessel"/>).</summary>
    [NichtProtokolliert]
    public string? ZeichnungSchluessel { get; set; }

    /// <summary>Kunde des Zeichnungsteils als Text, wie er beim Erfassen hieß; ohne <see cref="Partner"/> mit der Zeichnung eindeutig je Mandant.</summary>
    public string? Kunde { get; set; }

    /// <summary>Partnernummer des Kunden; mit der Zeichnung eindeutig je Mandant. null = nur Text.</summary>
    public string? Partner { get; set; }

    /// <summary>Lauf der Zuordnungsliste, der die Nummer eingetragen hat; null = von Hand gewählt.</summary>
    [NichtProtokolliert]
    public Guid? PartnerLauf { get; set; }

    [NichtProtokolliert]
    public string? KundeSchluessel { get; set; }

    /// <summary>Nummer des Teils beim Kunden.</summary>
    public string? KundenSachnummer { get; set; }

    /// <summary>Vorartikel: zuletzt angefragt (auch bei einer Wiederholanfrage); Grundlage des Archivvorschlags.</summary>
    [NichtProtokolliert]
    public DateTimeOffset? AngefragtAm { get; set; }

    /// <summary>Wer den Vorartikel erfasst hat; er darf ihn bis zur Freigabe berichtigen (den Namen nennt das Protokoll).</summary>
    [NichtProtokolliert]
    public Guid? ErfasstVon { get; set; }

    /// <summary>Nummer des Nachfolgers, z. B. nach einem Wechsel der Artikelart.</summary>
    public string? ErsetztDurch { get; set; }

    /// <summary>Aktueller Index: genau einer der freigegebenen <see cref="Indizes"/>, Vorschlag für neue Vorgänge.</summary>
    public string? Zeichnungsindex { get; set; }

    /// <summary>Zeichnungsteil: Zeichnungsnummer und ein aktueller (freigegebener) Index sind Pflicht.</summary>
    public bool Zeichnungsteil { get; set; }

    /// <summary><see cref="Domain.Rezyklatart"/> als Text.</summary>
    public string Rezyklat { get; set; } = "";

    public bool Chargenpflichtig { get; set; }

    public string Basiseinheit { get; set; } = "";

    public string Lagereinheit { get; set; } = "";

    public string? Einkaufseinheit { get; set; }

    public string? Verkaufseinheit { get; set; }

    public bool Gesperrt { get; set; }

    /// <summary>Warum der Artikel gesperrt ist; Pflicht beim Sperren, null nur bei Sperren aus der Zeit davor.</summary>
    [AuchBeimAnlegen]
    public string? Sperrgrund { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    /// <summary>Suchspalte (<see cref="Kernel.Data.Suche.Suchspalte"/>), berechnet die Datenbank.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    public ICollection<ArtikelEinheitEintrag> Einheiten { get; } = [];

    public ICollection<ArtikelIndexEintrag> Indizes { get; } = [];
}

/// <summary>
/// Tabelle <c>material.dublettenpaar</c>: gerechnete Paare für die Bestandsliste, jederzeit neu herstellbar. <see cref="ArtikelA"/> ist die
/// kleinere Kennung, damit jedes Paar einmal steht.
/// </summary>
internal sealed class DublettenpaarEintrag : IMandantEigen
{
    public string MandantNummer { get; set; } = "";

    public Guid ArtikelA { get; set; }

    public Guid ArtikelB { get; set; }

    public Domain.Dublettenstufe Stufe { get; set; }

    public string Grund { get; set; } = "";
}

/// <summary>
/// Tabelle <c>material.dublettenentscheid</c>: „kein Duplikat“ mit Grund. Gilt, solange beide Abdrücke zu den Artikeln passen; danach
/// erscheint das Paar wieder.
/// </summary>
[Protokolliert("Artikeldublette", Schluessel = nameof(Paar))]
internal sealed class DublettenentscheidEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Beide Artikelnummern: „70000001 / 70000002“.</summary>
    public string Paar { get; set; } = "";

    [NichtProtokolliert]
    public Guid ArtikelA { get; set; }

    [NichtProtokolliert]
    public Guid ArtikelB { get; set; }

    [NichtProtokolliert]
    public string AbdruckA { get; set; } = "";

    [NichtProtokolliert]
    public string AbdruckB { get; set; } = "";

    [AuchBeimAnlegen]
    public string Grund { get; set; } = "";

    [NichtProtokolliert]
    public string? EntschiedenVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset EntschiedenAm { get; set; }
}

/// <summary>Tabelle <c>material.einstellung</c>: Einstellungen des Moduls, eine Zeile je Mandant (fehlt sie, gelten die Vorgaben).</summary>
[Protokolliert("Materialeinstellung", Schluessel = nameof(MandantNummer))]
internal sealed class EinstellungEintrag : IMandantEigen
{
    public string MandantNummer { get; set; } = "";

    /// <summary>Vorartikel ohne Anfrage und Änderung seit so vielen Monaten stehen in der Vorschlagsliste zum Archivieren.</summary>
    [AuchBeimAnlegen]
    public int ArchivfristMonate { get; set; } = Domain.Vorartikelregeln.ArchivfristMonate;

    /// <summary>Dickentoleranz gehobelter Platten und Zuschnitte; null = Auslieferung (<see cref="Domain.Toleranzvorgaben"/>).</summary>
    public decimal? GehobeltMinusMm { get; set; }

    public decimal? GehobeltPlusMm { get; set; }

    public decimal? PressblankMinusMm { get; set; }

    public decimal? PressblankPlusMm { get; set; }

    /// <summary>Ganze gehobelte Platten nach ihrer Dicke; alle Werte null = Auslieferung (<see cref="Domain.Plattentoleranzen"/>).</summary>
    public decimal? PlatteDuennBisMm { get; set; }

    public decimal? PlatteDuennMinusMm { get; set; }

    public decimal? PlatteDuennPlusMm { get; set; }

    public decimal? PlatteMittelBisMm { get; set; }

    public decimal? PlatteMittelMinusMm { get; set; }

    public decimal? PlatteMittelPlusMm { get; set; }

    public decimal? PlatteDickMinusMm { get; set; }

    public decimal? PlatteDickPlusMm { get; set; }

    /// <summary>Norm für Länge und Breite von Zuschnitten; null = Auslieferung.</summary>
    public string? LaengeBreiteNorm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>material.zuschnittvorgabe</c>: Vorgaben für Zuschnitte, eine Zeile je Mandant (fehlt sie, gilt <see cref="Domain.Zuschnittregeln.Auslieferung"/>).</summary>
[Protokolliert("Zuschnittvorgaben", Schluessel = nameof(MandantNummer))]
internal sealed class ZuschnittvorgabeEintrag : IMandantEigen
{
    public string MandantNummer { get; set; } = "";

    [AuchBeimAnlegen]
    public decimal FugeMm { get; set; }

    [AuchBeimAnlegen]
    public decimal FugeGrenzdickeMm { get; set; }

    [AuchBeimAnlegen]
    public decimal FugeDickMm { get; set; }

    /// <summary>Gilt statt der Staffel; null = Staffel nach Dicke.</summary>
    [AuchBeimAnlegen]
    public decimal? FesteFugeMm { get; set; }

    [AuchBeimAnlegen]
    public decimal RestKurzMm { get; set; }

    [AuchBeimAnlegen]
    public decimal RestLangMm { get; set; }

    [AuchBeimAnlegen]
    public decimal BesaeumrandMm { get; set; }

    /// <summary>Besäumrand der Pressplatten je Seite, solange an der Pressform keiner steht.</summary>
    public decimal PressrandMm { get; set; } = 15m;

    /// <summary>Klemmrand, solange an der Säge keiner steht oder keine gewählt ist.</summary>
    public decimal KlemmrandMm { get; set; } = 150m;

    [AuchBeimAnlegen]
    public decimal HobelzugabeMm { get; set; }

    [AuchBeimAnlegen]
    public decimal? AufmassMm { get; set; }

    [AuchBeimAnlegen]
    public decimal? TeileabstandMm { get; set; }

    [AuchBeimAnlegen]
    public bool Drehen { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>
/// Tabelle <c>material.belegvorlage</c>: Belegangaben einer Vorlage, die der Mandant anders haben will als die Vorgabe im Code. Ohne Zeile und ohne Angaben
/// gilt die Vorgabe; die Zeile bleibt nach dem Zurücksetzen stehen, damit die Version weiterzählt.
/// </summary>
[Protokolliert("Belegangaben", Schluessel = nameof(Vorlage))]
internal sealed class BelegvorlageEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Kennung der <see cref="Domain.Artikelvorlage"/>.</summary>
    public string Vorlage { get; set; } = "";

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public ICollection<BelegangabeEintrag> Angaben { get; init; } = [];
}

/// <summary>Tabelle <c>material.belegangabe</c>: Stufen einer Angabe je Belegart und ihre Stelle im Druck.</summary>
[ProtokollTeil("Angabe", Bezeichner = nameof(Angabe))]
internal sealed class BelegangabeEintrag
{
    public Guid Id { get; set; }

    public Guid BelegvorlageId { get; set; }

    public string Angabe { get; set; } = "";

    public int Reihenfolge { get; set; }

    public Angabenstufe Lieferantenanfrage { get; set; }

    public Angabenstufe Bestellung { get; set; }

    public Angabenstufe Angebot { get; set; }

    public Angabenstufe Auftragsbestaetigung { get; set; }

    public Angabenstufe Lieferschein { get; set; }

    public Angabenstufe Rechnung { get; set; }

    public Domain.Belegregel Regel() => new(Angabe, [Lieferantenanfrage, Bestellung, Angebot, Auftragsbestaetigung, Lieferschein, Rechnung]);

    public void Setzen(Domain.Belegregel regel, int reihenfolge)
    {
        (Angabe, Reihenfolge) = (regel.Angabe, reihenfolge);
        (Lieferantenanfrage, Bestellung, Angebot, Auftragsbestaetigung, Lieferschein, Rechnung) =
            (regel.Stufen[0], regel.Stufen[1], regel.Stufen[2], regel.Stufen[3], regel.Stufen[4], regel.Stufen[5]);
    }
}

/// <summary>Tabelle <c>material.artikel_index</c>: Stand einer Zeichnung; mehrere freigegeben, genau einer aktuell.</summary>
[ProtokollTeil("Index", Bezeichner = nameof(Index))]
internal sealed class ArtikelIndexEintrag : Domain.IIndexzeile
{
    public Guid Id { get; set; }

    public Guid ArtikelId { get; set; }

    public string Index { get; set; } = "";

    public Domain.Indexstatus Status { get; set; }

    /// <summary>Nicht gespeichert: gleich <see cref="ArtikelEintrag.Zeichnungsindex"/> (siehe <c>ArtikelindexEndpunkte.Markieren</c>).</summary>
    public bool Aktuell { get; set; }

    public DateOnly? GueltigAb { get; set; }

    public string Aenderungsgrund { get; set; } = "";

    public string? Aenderungsnotiz { get; set; }

    public string? Sperrgrund { get; set; }

    public DateTimeOffset? FreigegebenAm { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }
}

/// <summary>Tabelle <c>material.artikel_einheit</c>: Brücke <c>Zaehler Einheit = Nenner Basiseinheit</c>.</summary>
[ProtokollTeil("Umrechnung", Bezeichner = nameof(Einheit))]
internal sealed class ArtikelEinheitEintrag
{
    /// <summary>Vergibt EF beim Hinzufügen (nicht selbst setzen: sonst gilt eine neue Zeile am geladenen Artikel als geändert).</summary>
    public Guid Id { get; set; }

    public Guid ArtikelId { get; set; }

    public string Einheit { get; set; } = "";

    public decimal Zaehler { get; set; }

    public decimal Nenner { get; set; }

    /// <summary><see cref="Domain.Einheitherkunft"/> als Text: Berechnet (beim Sichern neu) oder Manuell.</summary>
    public string Herkunft { get; set; } = "";
}

/// <summary>
/// Tabelle <c>material.charge</c>: Knoten der Genealogie (Konzept 4.1). Ursprungsmenge bei Entstehung, keine
/// Bestandsführung; Masse und Rezyklatanteil werden beim Sichern gerechnet und gespeichert.
/// </summary>
[Protokolliert("Charge", Schluessel = nameof(Nummer))]
internal sealed class ChargeEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Eindeutig je Mandant, Vorschlag <c>JJ-NNNNNN</c>, nach dem Anlegen fest.</summary>
    public string Nummer { get; set; } = "";

    [NichtProtokolliert]
    public Guid ArtikelId { get; set; }

    /// <summary>Artikelnummer zum Lesen und im Protokoll (Artikelnummern sind unveränderlich).</summary>
    public string ArtikelNummer { get; set; } = "";

    /// <summary>Zeichnungsindex bei Zeichnungsteilen (Artikel + Index, F5).</summary>
    public string? ArtikelIndex { get; set; }

    /// <summary><see cref="Domain.Chargenstufe"/> als Text.</summary>
    public string Stufe { get; set; } = "";

    public decimal Menge { get; set; }

    public string Einheit { get; set; } = "";

    public decimal? LaengeMm { get; set; }

    public decimal? BreiteMm { get; set; }

    public decimal? DickeMm { get; set; }

    /// <summary>Masse bei Entstehung, Grundlage der Anteilsrechnung.</summary>
    public decimal MasseKg { get; set; }

    /// <summary>Berechnet (Maß × Dichte), Umrechnung (des Artikels) oder Eingegeben (gewogen).</summary>
    public string MasseHerkunft { get; set; } = "";

    /// <summary>Rechenweg der Masse beim Sichern (Stand von damals, auch wenn sich die Dichte später ändert).</summary>
    [NichtProtokolliert]
    public string MasseRechenweg { get; set; } = "";

    /// <summary>Gerechnet aus den Eltern-Bezügen (bzw. Mahlgut 100 %, Eingabe beim Zugang), ungerundet.</summary>
    public decimal RezyklatAnteilProzent { get; set; }

    /// <summary>Eingabe beim Zugang ohne Eltern-Charge; sonst null.</summary>
    public decimal? RezyklatEingabe { get; set; }

    public DateOnly EntstandenAm { get; set; }

    public DateOnly? HaltbarBis { get; set; }

    public string? Lieferant { get; set; }

    public string? LieferantenCharge { get; set; }

    public string? Schmelze { get; set; }

    /// <summary><see cref="Domain.Chargenstatus"/> als Text.</summary>
    public string Status { get; set; } = "";

    public string? Sperrgrund { get; set; }

    /// <summary>Seit wann gesperrt (Sperrkarte); null auch bei Sperren aus der Zeit davor.</summary>
    [NichtProtokolliert]
    public DateTimeOffset? GesperrtAm { get; set; }

    /// <summary>Objekt, das die Sperre gesetzt hat (<see cref="Contracts.IChargensperre"/>); null = von Hand.</summary>
    [NichtProtokolliert]
    public string? Sperrbezug { get; set; }

    /// <summary>Freitext „Art Nummer“ (später Fertigungsauftrag, Wareneingang).</summary>
    public string? Herkunftsbeleg { get; set; }

    /// <summary>Beleg, der diese Charge führt (Fertigungslos, Reststück aus einem Auftrag): Menge, Maße und Eltern kommen von dort. null = von Hand.</summary>
    public string? Fuehrung { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    /// <summary>Suchspalte (<see cref="Kernel.Data.Suche.Suchspalte"/>), berechnet die Datenbank.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    /// <summary>Bezüge zu den Eltern-Chargen (Kanten mit diesem Kind).</summary>
    public ICollection<ChargenbezugEintrag> Eltern { get; } = [];
}

/// <summary>Tabelle <c>material.chargenbezug</c>: Kante Eltern → Kind mit der verwendeten Teilmenge der Eltern-Charge.</summary>
[ProtokollTeil("Eltern", Bezeichner = nameof(ElternNummer))]
internal sealed class ChargenbezugEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid KindId { get; set; }

    [NichtProtokolliert]
    public Guid ElternId { get; set; }

    /// <summary>Chargennummer der Eltern (unveränderlich) zum Lesen und im Protokoll.</summary>
    public string ElternNummer { get; set; } = "";

    /// <summary><see cref="Domain.Bezugsart"/> als Text.</summary>
    public string Art { get; set; } = "";

    /// <summary>Verwendete Teilmenge in <see cref="Einheit"/>.</summary>
    public decimal Menge { get; set; }

    public string Einheit { get; set; } = "";

    /// <summary>Dieselbe Teilmenge in kg (Anteilsrechnung).</summary>
    public decimal MasseKg { get; set; }

    /// <summary>Begründung, wenn die Eltern-Charge mit diesem Bezug überbucht ist (z. B. Messdifferenz); sonst null.</summary>
    [AuchBeimAnlegen]
    public string? Ueberbuchungsgrund { get; set; }
}

/// <summary>Tabelle <c>material.zeugnis</c>: Prüfbescheinigung (EN 10204) oder Konformitätserklärung; Datei später über das DMS.</summary>
[Protokolliert("Zeugnis", Schluessel = nameof(Nummer))]
internal sealed class ZeugnisEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary><see cref="Domain.Zeugnisart"/> als Text.</summary>
    public string Art { get; set; } = "";

    /// <summary>Nummer des Ausstellers; eindeutig je Mandant und Aussteller.</summary>
    public string Nummer { get; set; } = "";

    public string Aussteller { get; set; } = "";

    public DateOnly? Datum { get; set; }

    /// <summary>Platzhalter: Dateiname bzw. Ablageschlüssel, bis das DMS die Datei verwaltet.</summary>
    public string? Dokument { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public ICollection<ZeugnisChargeEintrag> Chargen { get; } = [];
}

/// <summary>Tabelle <c>material.zeugnis_charge</c>: Zuordnung Zeugnis ↔ Charge (n:m).</summary>
[ProtokollTeil("Charge", Bezeichner = nameof(ChargeNummer))]
internal sealed class ZeugnisChargeEintrag
{
    public Guid Id { get; set; }

    public Guid ZeugnisId { get; set; }

    [NichtProtokolliert]
    public Guid ChargeId { get; set; }

    public string ChargeNummer { get; set; } = "";
}

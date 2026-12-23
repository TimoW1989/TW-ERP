using System.Text.Json.Serialization;
using TwErp.Kalkulation.Domain.Baugruppen;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kalkulation.Domain.Fremdleistungen;
using TwErp.Kalkulation.Domain.Kostenbausteine;

namespace TwErp.Kalkulation.Domain;

/// <summary>Abrechnungsbasis einer Fremdleistung (Konzept 3.4).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Abrechnungsbasis>))]
public enum Abrechnungsbasis
{
    /// <summary>Preis je Stück; Bezugsmenge = Fertigungsmenge nF.</summary>
    JeStueck,

    /// <summary>Preis je kg; Bezugsmenge = nF × Fertiggewicht je Stück.</summary>
    JeKg,

    /// <summary>Preis je m²; Bezugsmenge = nF × Oberfläche je Stück.</summary>
    JeM2,

    /// <summary>Pauschal je Los; Bezugsmenge = 1.</summary>
    Pauschal,
}

/// <summary>Fremdleistung eines Fremdarbeitsgangs: abgerechnet nach Basis, Mindestpreis und Transport je Los (Annahme A6).</summary>
/// <param name="Basis">Abrechnungsbasis.</param>
/// <param name="PreisEuro">Preis je Basiseinheit (Stück, kg, m² bzw. je Los bei pauschal).</param>
/// <param name="MindestpreisEuro">Mindestpreis je Los (eine Lieferung zum Fremdbearbeiter).</param>
/// <param name="TransportEuro">Transport je Los.</param>
/// <param name="LieferzeitAt">Lieferzeit in Arbeitstagen (für Arbeitsplan und Termin, nicht für den Preis).</param>
/// <param name="Lieferant">Name des Lieferanten; Freitext ist erlaubt.</param>
/// <param name="Lieferantennummer">Partnernummer, wenn der Lieferant aus dem Stamm gewählt ist (fachlicher Schlüssel, T5).</param>
/// <param name="Art">Fremdleistungsart aus KA12 (Kennung); null = frei eingetragen.</param>
/// <param name="Preisquelle">Preis aus KA12, von dem die Werte stammen („Stand von damals“, B7); null, sobald jemand sie von Hand ändert.</param>
/// <param name="Preisstand">Stand dieses Preises bei der Übernahme.</param>
/// <param name="Staffel">Übernommene Preisstufen; dann ist <paramref name="PreisEuro"/> der Preis der Losgröße (<see cref="Fremdstaffel"/>).</param>
public sealed record Fremdbezug(
    Abrechnungsbasis Basis,
    decimal PreisEuro,
    decimal MindestpreisEuro = 0m,
    decimal TransportEuro = 0m,
    int? LieferzeitAt = null,
    string? Lieferant = null,
    string? Lieferantennummer = null,
    string? Art = null,
    Guid? Preisquelle = null,
    DateOnly? Preisstand = null,
    IReadOnlyList<Preisstufe>? Staffel = null);

/// <summary>Worauf sich die Stückzeit te eines Arbeitsgangs bezieht (Konzept Plattenbearbeitung 7).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Zeitbezug>))]
public enum Zeitbezug
{
    JeTeil,

    /// <summary>Sägen, Hobeln: te je Zuschnitt der führenden Materialposition, je Los auf ganze Zuschnitte aufgerundet.</summary>
    JeZuschnitt,

    /// <summary>te je Aufspannung mit <see cref="Arbeitsgang.TeileJeAufspannung"/> Teilen, je Los aufgerundet.</summary>
    JeAufspannung,
}

/// <summary>
/// Was kalkuliert wird: Zeichnungsteil aus dem Artikelstamm mit Index (Leitplanke F5) oder ausdrücklich ohne Artikel.
/// </summary>
/// <param name="Artikel">Artikelnummer, auch eines Vorartikels.</param>
/// <param name="Index">Zeichnungsindex, für den gerechnet wird.</param>
/// <param name="Zeichnungsnummer">Stand beim Sichern, zum Suchen und Anzeigen.</param>
/// <param name="Kunde">Kunde als Text, bis es das Modul Partner gibt.</param>
/// <param name="OhneArtikel">Bewusst ohne Artikel (Altbestand, Überschlag); so lässt sich die Kalkulation nicht freigeben.</param>
public sealed record Teilbezug(string? Artikel = null, string? Index = null, string? Zeichnungsnummer = null, string? Kunde = null, bool OhneArtikel = false);

/// <summary>
/// Ein Arbeitsgang in der Fertigungsfolge: eigen (Arbeitsplatz, Zeiten nach REFA, getrennte Sätze, Konzept 3.3) oder fremd
/// (<see cref="Fremd"/> gesetzt; Zeiten und Sätze zählen dann nicht).
/// </summary>
/// <param name="Nummer">Arbeitsgangnummer, z. B. "0010".</param>
/// <param name="Bezeichnung">z. B. "Drehen CNC" oder "Verzinken".</param>
/// <param name="RuestzeitMin">Rüstzeit tr je Los in Minuten.</param>
/// <param name="StueckzeitMin">Stückzeit te je Stück in Minuten.</param>
/// <param name="MaschinensatzEuro">Maschinensatz MS in €/h (Rüsten und Laufen).</param>
/// <param name="LohnsatzEuro">Lohnsatz LS in €/h (Laufen, mal Bedienanteil).</param>
/// <param name="RuestlohnsatzEuro">Rüstlohnsatz LR in €/h; leer = Lohnsatz (Einrichter übersteuerbar).</param>
/// <param name="Bedienanteil">Faktor b auf den Lohnsatz beim Laufen: 1 Bediener je Maschine, 0,5 zwei Maschinen, 0 mannlos.</param>
/// <param name="EnergieBetriebEuro">Energie in Betrieb EB in €/h (nur bei „Energie getrennt“ am Arbeitsplatz, sonst 0).</param>
/// <param name="EnergieBereitschaftEuro">Energie in Bereitschaft ES in €/h (wirkt beim Rüsten).</param>
/// <param name="VerbrauchJeStueckEuro">Verbrauchsmaterial je Stück in € (Schweißdraht, Gas, Pulver …).</param>
/// <param name="Arbeitsplatz">Optional: Arbeitsplatznummer aus dem Stamm des Moduls Ressourcen, z. B. "3101".</param>
/// <param name="SatzUebersteuert">Die Sätze wurden bewusst abweichend vom Arbeitsplatzstamm eingegeben.</param>
/// <param name="SatzUngeteilt">Altbestand: der frühere Gesamtsatz steht ungeteilt im Maschinensatz (Migration M1).</param>
/// <param name="Detail">Optional: Detailkalkulation (Bearbeitungselemente), aus der tr und te stammen.</param>
/// <param name="ZeitenUebersteuert">Mit Detail: tr/te wurden danach von Hand geändert (Detail bleibt erhalten).</param>
/// <param name="Fremd">Fremdarbeitsgang: Abrechnung beim Fremdbearbeiter statt eigener Sätze.</param>
/// <param name="Zeitbezug">te je Teil, je Zuschnitt oder je Aufspannung.</param>
/// <param name="TeileJeAufspannung">Nur bei <see cref="Domain.Zeitbezug.JeAufspannung"/>: Teile, die zusammen gespannt sind.</param>
/// <param name="Baustein">Eingaben des Kostenbausteins, aus dem tr, te und Verbrauch übernommen sind.</param>
public sealed record Arbeitsgang(
    string Nummer,
    string Bezeichnung,
    decimal RuestzeitMin,
    decimal StueckzeitMin,
    decimal MaschinensatzEuro,
    decimal LohnsatzEuro = 0m,
    decimal? RuestlohnsatzEuro = null,
    decimal Bedienanteil = 1m,
    decimal EnergieBetriebEuro = 0m,
    decimal EnergieBereitschaftEuro = 0m,
    decimal VerbrauchJeStueckEuro = 0m,
    string? Arbeitsplatz = null,
    bool SatzUebersteuert = false,
    bool SatzUngeteilt = false,
    Detailauftrag? Detail = null,
    bool ZeitenUebersteuert = false,
    Fremdbezug? Fremd = null,
    Zeitbezug Zeitbezug = Zeitbezug.JeTeil,
    int? TeileJeAufspannung = null,
    Bausteineingabe? Baustein = null)
{
    /// <summary>Wirksamer Rüstlohnsatz: übersteuert oder der Lohnsatz.</summary>
    public decimal RuestlohnWirksam() => RuestlohnsatzEuro ?? LohnsatzEuro;
}

/// <summary>Art einer Einmalkostenposition (Konzept 3.1).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Einmalkostenart>))]
public enum Einmalkostenart
{
    Programmierung,
    Vorrichtung,
    Werkzeug,
    Erstmuster,
    Sonstiges,
}

/// <summary>Verrechnung einer Einmalkostenposition (Konzept 3.5).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Verrechnung>))]
public enum Verrechnung
{
    /// <summary>Nicht im Stückpreis; eigene Zeile im Ergebnis mit eigenem Zuschlag.</summary>
    Separat,

    /// <summary>Voll in jeder Staffelmenge (Betrag × m / m).</summary>
    Umlegen,

    /// <summary>Anteilig m / N auf eine feste Amortisationsmenge N; der Rest ist Risiko des Hauses.</summary>
    Amortisation,
}

/// <summary>Eigentum eines Betriebsmittels aus Einmalkosten.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Eigentum>))]
public enum Eigentum
{
    Eigen,
    Kunde,
}

/// <summary>Einmalkosten je Staffelmenge, z. B. Programmierung, Vorrichtung, Werkzeug.</summary>
/// <param name="Art">Art der Position; bestimmt die Vorgabe der Verrechnung (<see cref="Einmalkostenvorgaben"/>).</param>
/// <param name="Bezeichnung">z. B. "Spannbacken weich".</param>
/// <param name="BetragEuro">Betrag in € (Kosten, ohne Zuschlag).</param>
/// <param name="Verrechnung">Separat, umlegen oder amortisieren.</param>
/// <param name="Amortisationsmenge">Menge N bei <see cref="Verrechnung.Amortisation"/>.</param>
/// <param name="JeLos">Altbestand (Migration M3): der Betrag fällt je Fertigungslos an statt einmal je Staffelmenge.</param>
/// <param name="Eigentum">Eigen oder Kunde (später Betriebsmittel im Kundeneigentum).</param>
/// <param name="Betriebsmittel">Optional: Betriebsmittelnummer aus dem Modul Ressourcen.</param>
public sealed record Einmalkosten(
    Einmalkostenart Art,
    string Bezeichnung,
    decimal BetragEuro,
    Verrechnung Verrechnung,
    int? Amortisationsmenge = null,
    bool JeLos = false,
    Eigentum Eigentum = Eigentum.Eigen,
    string? Betriebsmittel = null);

/// <summary>
/// Zuschlagssätze in Prozent des Standardschemas (Zeilen 20, 70, 90, 100, 120, 130, 150): Format bis Paket 1 und Eingabe des
/// eingefrorenen <see cref="Regelwerk1"/>; Kalkulationen tragen seit Paket 2 <see cref="Satzwert"/>e je Schemazeile.
/// </summary>
/// <param name="MaterialgemeinkostenProzent">MGK auf die Materialeinzelkosten.</param>
/// <param name="FremdleistungszuschlagProzent">Zuschlag auf Fremdleistungen (Handling, Risiko).</param>
/// <param name="VerwaltungsgemeinkostenProzent">VwGK auf die Herstellkosten.</param>
/// <param name="VertriebsgemeinkostenProzent">VtGK auf die Herstellkosten.</param>
/// <param name="GewinnProzent">Gewinnzuschlag auf die Selbstkosten.</param>
/// <param name="SkontoProzent">Skonto, im Hundert aufgeschlagen.</param>
/// <param name="EinmalkostenSeparatProzent">Zuschlag auf separat ausgewiesene Einmalkosten.</param>
public sealed record Zuschlagssaetze(
    decimal MaterialgemeinkostenProzent,
    decimal FremdleistungszuschlagProzent,
    decimal VerwaltungsgemeinkostenProzent,
    decimal VertriebsgemeinkostenProzent,
    decimal GewinnProzent,
    decimal SkontoProzent,
    decimal EinmalkostenSeparatProzent = 0m);

/// <summary>Alles, was für eine Kalkulation eines Teils nötig ist (Paket 1: eine Staffelmenge = ein Fertigungslos).</summary>
/// <param name="Bezeichnung">Teil, z. B. "Konsole 3 mm".</param>
/// <param name="Losgroesse">Menge m in Stück (zugleich Fertigungslos), größer 0.</param>
/// <param name="MaterialeinzelkostenJeStueck">Material pauschal je Stück inklusive Verschnitt, ungerundet; kommt zu den Materialpositionen hinzu.</param>
/// <param name="MaterialHinweis">Rechenweg zum Material, z. B. "S235JR 3 mm, 0,59 kg inkl. Verschnitt".</param>
/// <param name="Arbeitsgaenge">Fertigungsfolge aus eigenen und Fremdarbeitsgängen.</param>
/// <param name="Einmalkosten">Einmalkosten mit Verrechnung.</param>
/// <param name="Saetze">Satzübersteuerungen je Schemazeile; fehlt eine Zeile, gilt die Satzvorgabe des Schemas.</param>
/// <param name="Preiseinheit">Preiseinheit PE in Stück: 1, 10, 100 oder 1000 (R3).</param>
/// <param name="FertiggewichtKg">Fertiggewicht je Stück in kg (Bezug für Fremdleistung je kg).</param>
/// <param name="OberflaecheM2">Oberfläche je Stück in m² (Bezug für Fremdleistung je m²).</param>
/// <param name="Einstellteile">Mehrmenge je Los: Einstellteile in Stück.</param>
/// <param name="AusschussProzent">Mehrmenge je Los: Ausschuss in % (aufgerundet auf ganze Stück).</param>
/// <param name="Schema">Verwendetes Kalkulationsschema (Kennung, Version); leer = Vorgabe des Mandanten bzw. STANDARD 1.</param>
/// <param name="Materialpositionen">Strukturiertes Material: Zuschnitte und feste Mengen je Teil.</param>
/// <param name="Teil">Artikel mit Index und Kunde.</param>
/// <param name="Staffelmengen">Mengen der Staffel; die Losgröße ist die Hauptmenge und gehört immer dazu (<see cref="Staffelregeln"/>).</param>
/// <param name="Unterteile">Teile einer Baugruppe mit eigener Kalkulation; Kaufteile sind Materialpositionen.</param>
public sealed record Kalkulationsauftrag(
    string Bezeichnung,
    int Losgroesse,
    decimal MaterialeinzelkostenJeStueck,
    string? MaterialHinweis,
    IReadOnlyList<Arbeitsgang> Arbeitsgaenge,
    IReadOnlyList<Einmalkosten> Einmalkosten,
    IReadOnlyList<Satzwert> Saetze,
    int Preiseinheit = 1,
    decimal? FertiggewichtKg = null,
    decimal? OberflaecheM2 = null,
    int Einstellteile = 0,
    decimal AusschussProzent = 0m,
    Schemabezug? Schema = null,
    IReadOnlyList<Materialposition>? Materialpositionen = null,
    Teilbezug? Teil = null,
    IReadOnlyList<int>? Staffelmengen = null,
    IReadOnlyList<Unterteil>? Unterteile = null);

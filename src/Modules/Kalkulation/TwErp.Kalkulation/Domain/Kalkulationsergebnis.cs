using TwErp.Kalkulation.Domain.Baugruppen;

namespace TwErp.Kalkulation.Domain;

public enum ZeilenArt
{
    Position,
    Zwischensumme,
    Ergebnis,
}

/// <summary>Eine Zeile des Kalkulationsschemas für eine Staffelmenge, exakt und wie angezeigt (R2, R5).</summary>
/// <param name="Zeile">Zeilennummer im Schema ("10" bis "140").</param>
/// <param name="Bezeichnung">z. B. "Herstellkosten".</param>
/// <param name="Art">Position, Zwischensumme oder Ergebnis.</param>
/// <param name="Betrag">Betrag je Staffelmenge, kaufmännisch auf Cent gerundet (Anzeige).</param>
/// <param name="Exakt">Betrag je Staffelmenge, ungerundet (Grundlage aller weiteren Zeilen).</param>
/// <param name="JePreiseinheit">Betrag je Preiseinheit, ungerundet (Exakt / m × PE).</param>
/// <param name="Basis">Zuschlagsbasis (ungerundet), falls die Zeile ein Zuschlag ist.</param>
/// <param name="SatzProzent">Zuschlagssatz in Prozent, falls die Zeile ein Zuschlag ist.</param>
/// <param name="Rechenweg">Herleitung, z. B. "8 % von Zeile 10".</param>
/// <param name="Rundungsdifferenz">Bei Zwischensummen: gerundete exakte Summe minus Summe der gerundeten Zeilen, wenn ungleich 0 (R5).</param>
/// <param name="Herkunft">Bei Zeilen mit Satz: Satzvorgabe des Schemas oder in der Kalkulation übersteuert (B6).</param>
public sealed record Schemazeile(
    string Zeile,
    string Bezeichnung,
    ZeilenArt Art,
    decimal Betrag,
    decimal Exakt,
    decimal JePreiseinheit,
    decimal? Basis = null,
    decimal? SatzProzent = null,
    string? Rechenweg = null,
    decimal? Rundungsdifferenz = null,
    Satzherkunft? Herkunft = null);

/// <summary>Kosten eines Arbeitsgangs je Staffelmenge, ungerundet.</summary>
/// <param name="Fremd">Fremdarbeitsgang.</param>
/// <param name="ZeitJeStueckMin">Belegungszeit je verkauftes Stück: (tr × Lose + te × nF) / m.</param>
/// <param name="Ruestkosten">tr / 60 × (MS + ES + LR) je Los, über alle Lose.</param>
/// <param name="Laufkosten">nF × te / 60 × (MS + EB + LS × b).</param>
/// <param name="Verbrauchskosten">nF × Verbrauchsmaterial je Stück.</param>
/// <param name="Fremdkosten">max(Bezugsmenge × Preis, Mindestpreis) + Transport je Los.</param>
/// <param name="KostenJeLos">Summe der Kosten des Arbeitsgangs je Staffelmenge.</param>
/// <param name="KostenJeStueck">KostenJeLos / m.</param>
/// <param name="MindestpreisGreift">Bei Fremdleistung: in mindestens einem Los gilt der Mindestpreis.</param>
/// <param name="Kostenweg">Rechenweg der Kosten (nennt Sätze und Preise).</param>
/// <param name="PreisEuro">Fremdarbeitsgang: Preis je Basiseinheit, mit dem gerechnet ist (bei einer Staffel der dieser Menge).</param>
public sealed record Arbeitsgangkosten(
    string Nummer,
    string Bezeichnung,
    bool Fremd,
    decimal ZeitJeStueckMin,
    decimal Ruestkosten,
    decimal Laufkosten,
    decimal Verbrauchskosten,
    decimal Fremdkosten,
    decimal KostenJeLos,
    decimal KostenJeStueck,
    bool MindestpreisGreift,
    string Kostenweg,
    decimal? PreisEuro = null);

/// <summary>Separat ausgewiesene Einmalkosten: Kosten, Zuschlag und Angebotswert (auf Cent, Belegwert).</summary>
/// <param name="BetragEuro">Kosten (sensibel).</param>
/// <param name="ZuschlagProzent">Satz der Schemazeile „Einmalkosten separat“ (sensibel).</param>
/// <param name="ZuschlagEuro">Zuschlag in € (sensibel).</param>
/// <param name="Angebotswert">Kosten + Zuschlag, auf Cent gerundet; sichtbar auch ohne Feldrecht.</param>
/// <param name="Teil">Unterteil, dessen Kalkulation die Position enthält; null = Baugruppe selbst.</param>
public sealed record EinmalkostenAusweis(
    Einmalkostenart Art,
    string Bezeichnung,
    Eigentum Eigentum,
    decimal BetragEuro,
    decimal ZuschlagProzent,
    decimal ZuschlagEuro,
    decimal Angebotswert,
    string? Teil = null);

/// <summary>Mengengerüst einer Staffelmenge (Konzept 3.2).</summary>
/// <param name="Menge">Verkaufte Stück m.</param>
/// <param name="Fertigungslos">Fertigungslos n.</param>
/// <param name="Lose">Anzahl Lose L = ⌈m / n⌉.</param>
/// <param name="Fertigungsmenge">Summe der Fertigungsmengen nF aller Lose (mit Einstellteilen und Ausschuss).</param>
public sealed record Mengenangabe(int Menge, int Fertigungslos, int Lose, int Fertigungsmenge);

/// <summary>Ergebnis einer Kalkulation für eine Staffelmenge (Regelwerk 2: ungerundet, gerundet nur Anzeige und Belegwert).</summary>
/// <param name="Regelwerk">Version der Rechenregeln (<see cref="Rechenkern.Regelwerk"/>).</param>
/// <param name="SchemaKennung">Kennung und Version des Schemas, z. B. "STANDARD 1".</param>
/// <param name="Schema">Zeilen des Schemas (sensibel).</param>
/// <param name="Herstellkosten">Herstellkosten je Staffelmenge, ungerundet.</param>
/// <param name="HerstellkostenJeStueck">Herstellkosten je Stück, ungerundet.</param>
/// <param name="Selbstkosten">Selbstkosten je Staffelmenge, ungerundet.</param>
/// <param name="VerkaufspreisExakt">Verkaufspreis je Staffelmenge, ungerundet.</param>
/// <param name="PreisJePreiseinheit">Belegwert P = Runden(VK / m × PE, 2) (R3).</param>
/// <param name="Positionswert">Runden(P × m / PE, 2) (R4).</param>
/// <param name="RundungPreiseinheit">Positionswert − VK exakt (R4).</param>
/// <param name="PreiseinheitVorschlag">Vorschlag nach R7, wenn er von der gewählten Preiseinheit abweicht.</param>
/// <param name="EinmalkostenSeparat">Separat ausgewiesene Einmalkosten (nicht im Preis).</param>
/// <param name="Hinweise">Hinweise ohne Beträge (Mindestpreis, Amortisation, Preiseinheit).</param>
/// <param name="SchemaBezeichnung">Bezeichnung des verwendeten Schemas.</param>
/// <param name="Material">Bedarf und Kosten je Materialposition; null in Schnappschüssen aus der Zeit davor.</param>
/// <param name="Unterteile">Kosten je Unterteil einer Baugruppe, in den Herstellkosten enthalten; null ohne Unterteile.</param>
/// <param name="Materialwarnungen">Material passt nicht zum Rohteil der Detailkalkulation (<see cref="Materialpassung"/>); null, wenn nichts auffällt.</param>
public sealed record Kalkulationsergebnis(
    int Regelwerk,
    string Bezeichnung,
    int Losgroesse,
    Mengenangabe Mengen,
    int Preiseinheit,
    string SchemaKennung,
    IReadOnlyList<Schemazeile> Schema,
    IReadOnlyList<Arbeitsgangkosten> Arbeitsgaenge,
    decimal Materialkosten,
    decimal Fertigungskosten,
    decimal Herstellkosten,
    decimal HerstellkostenJeStueck,
    decimal Selbstkosten,
    decimal VerkaufspreisExakt,
    decimal PreisJePreiseinheit,
    decimal Positionswert,
    decimal RundungPreiseinheit,
    int? PreiseinheitVorschlag,
    IReadOnlyList<EinmalkostenAusweis> EinmalkostenSeparat,
    IReadOnlyList<string> Hinweise,
    string? SchemaBezeichnung = null,
    IReadOnlyList<Materialbedarf>? Material = null,
    IReadOnlyList<Unterteilkosten>? Unterteile = null,
    IReadOnlyList<string>? Materialwarnungen = null)
{
    /// <summary>Summe der Angebotswerte separat ausgewiesener Einmalkosten.</summary>
    public decimal EinmalkostenSeparatSumme => EinmalkostenSeparat.Sum(e => e.Angebotswert);
}

/// <summary>Eine Stufe der Staffelpreise (Menge = ein Fertigungslos).</summary>
/// <param name="Herstellkosten">Herstellkosten je Staffelmenge, ungerundet (sensibel).</param>
/// <param name="Fremdkosten">Fremdleistungen je Staffelmenge, ungerundet (sensibel).</param>
/// <param name="Preisgrenze">Selbstkosten je Preiseinheit auf Cent: Untergrenze der Verhandlung, eigenes Feldrecht (Frage 6).</param>
public sealed record Staffelstufe(
    int Losgroesse,
    decimal Herstellkosten,
    decimal Fremdkosten,
    int Preiseinheit,
    decimal PreisJePreiseinheit,
    decimal Positionswert,
    decimal VerkaufspreisExakt,
    decimal? Preisgrenze = null);

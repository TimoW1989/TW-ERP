using System.Text.Json.Serialization;
using TwErp.Kernel.Listen;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

// Ein- und Ausgaben der API unter /api/auftrag. Kein record trägt Kosten oder Preisgrenzen. Felder aus Preisfelder.Alle entfernt der Feldfilter ohne auftrag.preis.sehen.

/// <summary>Position in der Eingabe. Aus dem Angebot übernommene halten Artikel und Menge fest.</summary>
/// <param name="Id">null = neu.</param>
/// <param name="VonHand">true: <paramref name="Preis"/> gilt; sonst der gefundene.</param>
/// <param name="Artikelgrund">Pflicht, wenn der zugeordnete Artikel eine andere Zeichnung oder einen anderen Werkstoff nennt.</param>
/// <param name="Preiseinheit">Zählt nur ohne gefundenen Preis; sonst gilt dessen Einheit.</param>
internal sealed record PositionEingabe(Guid? Id = null, Auftragspositionsart? Art = null, string? Artikel = null, string? Index = null, string? Bezeichnung = null, string? BezeichnungEn = null, string? Zeichnungsnummer = null,
    string? KundenSachnummer = null, string? Bestellposition = null, string? Text = null, decimal? Menge = null, string? Einheit = null, bool VonHand = false, decimal? Preis = null, int? Preiseinheit = null, string? Preisgrund = null,
    string? Werkstoff = null, string? Oberflaeche = null, decimal? GewichtKg = null, string? Sorte = null, string? Farbe = null, string? Rezyklat = null, decimal? LaengeMm = null, decimal? BreiteMm = null, decimal? StaerkeMm = null,
    decimal? AusgangsdickeMm = null, decimal? DickentoleranzMm = null, decimal? DickentoleranzMinusMm = null, decimal? MasstoleranzMm = null, string? Kante = null, int? LieferzeitAt = null, bool Beistellung = false,
    string? Zeugnis = null, DateOnly? Wunschtermin = null, string? Artikelgrund = null, IReadOnlyList<EinteilungEingabe>? Einteilungen = null, decimal? Mindestabruf = null);

/// <summary>Eine Teillieferung. Eine Position ohne Teillieferungen nennt keine; ihre Menge und ihr Wunschtermin stehen an der Position.</summary>
/// <param name="Nummer">null = neu.</param>
internal sealed record EinteilungEingabe(int? Nummer = null, decimal? Menge = null, DateOnly? Wunschtermin = null);

/// <param name="Angebot">Nur beim Anlegen: Nummer des angenommenen Angebots; dann genügt sie.</param>
/// <param name="Angebotsbestellung">Welche Bestellung dazu; ohne Angabe die erste ohne Auftrag.</param>
/// <param name="Eingang">Stichtag der Preise; ohne Angabe heute.</param>
/// <param name="Doppelgrund">Pflicht, wenn es die Bestellnummer beim Kunden schon gibt.</param>
/// <param name="Eingangsgrund">Pflicht, wenn nur ein Eingang vor dem Erfassungstag ein abgelaufenes Angebot wieder gelten lässt.</param>
/// <param name="Rechnungsanschrift">null = aus dem Kundenstamm; ebenso Ansprechpartner und Bedingungen beim Anlegen.</param>
/// <param name="Kopftext">null = Textbaustein.</param>
/// <param name="Vorlage">Früherer Auftrag, aus dem Positionen übernommen sind; steht danach im Protokoll.</param>
/// <param name="Art">Nur beim Anlegen: Auftrag oder Rahmen. Ein Abruf entsteht aus <paramref name="Rahmen"/>.</param>
/// <param name="LaufzeitVon">Nur beim Rahmen; ohne Angabe beim Anlegen ein Jahr ab dem Eingang.</param>
/// <param name="Rahmen">Nur beim Anlegen: Abruf aus diesem Rahmen; Kunde, Ware, Preis und Bedingungen kommen von dort.</param>
/// <param name="Rahmenposition">Nötig, wenn der Rahmen mehrere Waren hat.</param>
/// <param name="Abrufgrund">Pflicht, wenn der Abruf nicht in den Rahmen passt.</param>
internal sealed record AuftragEingabe(int Version = 0, string? Angebot = null, string? Partner = null, Bestellart Bestellart = Bestellart.Schriftlich, string? Bestellnummer = null, DateOnly? Bestelldatum = null, DateOnly? Eingang = null,
    string? Besteller = null, string? Doppelgrund = null, string? Rechnungsanschrift = null, string? Lieferanschrift = null, string? Ansprechpartner = null, string? AnsprechpartnerEMail = null, string? Zahlungsbedingung = null,
    string? Lieferbedingung = null, string? Kopftext = null, string? Fusstext = null, IReadOnlyList<PositionEingabe>? Positionen = null, int? Angebotsbestellung = null, string? Eingangsgrund = null, string? Vorlage = null,
    Auftragsart Art = Auftragsart.Auftrag, DateOnly? LaufzeitVon = null, DateOnly? LaufzeitBis = null, bool MindermengeJeAbruf = false, string? Rahmen = null, int? Rahmenposition = null, string? Abrufnummer = null, string? Abrufgrund = null);

internal sealed record Versionseingabe(int Version);

/// <param name="Termine">Stand der Einteilungen, die auf dem Bildschirm standen; die Zusage eines anderen ändert die Version des Auftrags nicht. null = nicht prüfen.</param>
/// <param name="Entspricht">Die Bestellung ist mit dem Auftrag verglichen und entspricht ihm, bis auf die festgehaltenen Abweichungen. Bei einer schriftlichen Bestellung nötig, außer es ist schon festgehalten.</param>
internal sealed record BestaetigungEingabe(int Version, IReadOnlyList<Terminstand>? Termine = null, bool Entspricht = false);

/// <param name="Position">null = am ganzen Auftrag.</param>
/// <param name="Laut">Text laut Bestellung; ohne Angabe bleibt der gespeicherte. Preis und Menge stehen in <paramref name="Zahl"/>.</param>
/// <param name="Je">Nur beim Preis: Preiseinheit laut Bestellung; ohne Angabe die eigene.</param>
internal sealed record AbweichungEingabe(int Version, int? Position = null, Abweichungsmerkmal? Merkmal = null, string? Laut = null, decimal? Zahl = null, int? Je = null, Abweichungsentscheidung? Entscheidung = null, string? Grund = null);

/// <param name="Version">Stand des Punkts, nicht des Auftrags; 0 = es gibt ihn noch nicht.</param>
/// <param name="Tag">Beistellung: erwarteter Eingang.</param>
/// <param name="Tage">Fremdleistung: Arbeitstage zusätzlich zur Lieferzeit; 0 nimmt sie zurück.</param>
/// <param name="Antwort">Antwort des Vertriebs auf eine Rückfrage; sie schließt sie.</param>
internal sealed record KlaerungEingabe(int Position, int Version = 0, Klaerungsart? Art = null, bool Erledigt = false, DateOnly? Tag = null, decimal? Menge = null, int? Tage = null, string? Vermerk = null, string? Antwort = null);

/// <param name="Grund">Pflicht, wenn Zeichnung oder Werkstoff des Artikels andere sind.</param>
internal sealed record ArtikelEingabe(int Version, int Position, string? Artikel = null, string? Grund = null);

internal sealed record RueckgabeEingabe(int Version, string? Grund = null);

/// <param name="Version">Stand der Einteilung.</param>
/// <param name="Einteilung">Nummer der Teillieferung; 0 = die erste.</param>
internal sealed record Terminstand(int Position, int Version, int Einteilung = 0);

internal sealed record VersandEingabe(int Version, Versandweg? Weg = null, string? Empfaenger = null);

/// <param name="Version">Stand der Einteilung, nicht des Auftrags.</param>
/// <param name="Materialeingang">Beigestelltes Material ist da; null lässt den gespeicherten Tag stehen.</param>
internal sealed record Terminzusage(int Position, int Version, DateOnly? Termin = null, DateOnly? Materialeingang = null, string? Grund = null, int Einteilung = 0);

/// <param name="Rueckfrage">Der Termin kommt aus der Zusage in dieser Rückfrage (<see cref="TerminvorschlagEintrag"/>).</param>
internal sealed record TerminEingabe(IReadOnlyList<Terminzusage>? Zusagen = null, string? Rueckfrage = null);

/// <param name="Aehnlich">Das Gesuchte gibt es so nicht; die Zeilen sind ähnlich geschrieben.</param>
internal sealed record Auftragsseite(IReadOnlyList<AuftragZeile> Zeilen, int Treffer, int Gesamt, int Seite, int Groesse, bool Aehnlich) : Listenseite<AuftragZeile>(Zeilen, Treffer, Gesamt, Seite, Groesse);

/// <param name="WartetAuf">null = liegt bei niemandem.</param>
/// <param name="Termin">Frühester zugesagter Versandtag.</param>
/// <param name="Offen">Positionen ohne zugesagten Termin.</param>
/// <param name="TerminBis">Spätester zugesagter Versandtag; <paramref name="Termine"/> zählt die verschiedenen.</param>
internal sealed record AuftragZeile(string Nummer, string Kunde, string Partner, string? Bestellnummer, DateOnly Eingang, Auftragsstatus Status, Wartestelle? WartetAuf, DateOnly? Termin, DateOnly? Wunschtermin, int Positionen, int Offen,
    decimal? Netto, string Waehrung, string? Betreuer, string? Angebot, DateTimeOffset GeaendertAm, DateOnly? TerminBis, int Termine, DateOnly? WunschterminBis, int Wunschtermine, bool Halt, bool Aenderung)
{
    /// <summary>Termine je Position, wenn der Auftrag mehr als einen hat.</summary>
    public IReadOnlyList<Einzeltermin> Einzeltermine { get; init; } = [];

    public Auftragsart Art { get; init; }

    /// <summary>Beim Abruf die Nummer des Rahmens.</summary>
    public string? Rahmen { get; init; }

    public DateOnly? LaufzeitBis { get; init; }

    /// <summary>Beim Rahmen; der Status des Auftrags allein sagt nicht, ob noch etwas übrig ist.</summary>
    public Rahmenstatus? Rahmenstatus { get; init; }

    /// <summary>Restmengen des Rahmens je Ware.</summary>
    public IReadOnlyList<Restmenge> Reste { get; init; } = [];

    [JsonIgnore]
    public bool Verschieden => Termine > 1 || Wunschtermine > 1 || (Termine > 0 && Offen > 0);
}

internal sealed record Restmenge(int Position, string Bezeichnung, decimal Menge, decimal Rest, string EinheitText);

/// <summary>Ein Abruf in der Übersicht seines Rahmens.</summary>
/// <param name="Position">Position im Rahmen.</param>
/// <param name="Termin">Frühester zugesagter Versandtag, der noch offen ist.</param>
internal sealed record Abrufzeile(string Auftrag, int Position, string? Abrufnummer, DateOnly Eingang, Auftragsstatus Status, decimal Menge, decimal Geliefert, string EinheitText, DateOnly? Wunschtermin, DateOnly? Termin, [property: Feldrecht(AuftragBerechtigungen.PreisSehen)] string? Abrufgrund);

/// <summary>Eine Ware, die sich aus einem laufenden Rahmen abrufen lässt.</summary>
internal sealed record Rahmenzeile(string Rahmen, int Position, string Partner, string Kunde, string? Bestellnummer, string? Artikel, string? Index, string? Zeichnungsnummer, string Bezeichnung, decimal Menge, decimal Rest, string EinheitText, DateOnly LaufzeitBis,
    Rahmenstatus Status, bool Halt);

/// <param name="Verlaengern">Vorschlag für das neue Ende.</param>
/// <param name="LaeuftAus">Bald oder gerade vorbei, und es ist noch etwas übrig.</param>
/// <param name="Sperre">Warum sich gerade nichts abrufen lässt; null = es geht.</param>
internal sealed record RahmenAusgabe(Rahmenstatus Status, DateOnly Von, DateOnly Bis, DateOnly Verlaengern, bool LaeuftAus, bool MindermengeJeAbruf, string? Sperre, IReadOnlyList<Rahmenpositionsstand> Positionen, IReadOnlyList<Abrufzeile> Abrufe);

/// <param name="Andere">Von anderen abgerufen.</param>
/// <param name="Rest">Was ohne diesen Abruf übrig ist; negativ, wenn schon mehr abgerufen ist als vereinbart.</param>
/// <param name="Fragen">Warum der Abruf einen Grund braucht; leer = er passt oder ist so schon gesichert.</param>
internal sealed record AbrufAusgabe(string Rahmen, int Position, string? Abrufnummer, [property: Feldrecht(AuftragBerechtigungen.PreisSehen)] string? Abrufgrund, decimal Menge, decimal Andere, decimal Rest, string EinheitText, decimal? Mindestabruf, DateOnly Von, DateOnly Bis, IReadOnlyList<string> Fragen);

/// <param name="Menge">Nur bei mehreren Teillieferungen der Position.</param>
internal sealed record Einzeltermin(int Position, string Bezeichnung, DateOnly? Termin, DateOnly? Wunschtermin, decimal? Menge = null);

/// <param name="Fruehester">Vorschlag aus Starttag und Lieferzeit; null, wenn sich keiner rechnen lässt.</param>
/// <param name="Vorschlag">Was die Zusage vorbelegt: der Wunschtermin, aber nie früher als möglich.</param>
/// <param name="Hinweis">Wunschtermin und Möglichkeit passen nicht zusammen, oder warum es keinen Vorschlag gibt.</param>
/// <param name="Selbst">Sagt der Vertrieb mit der Bestätigung zu.</param>
/// <param name="Vermerk">Hinweis der Arbeitsvorbereitung zum Termin; steht nicht im Beleg.</param>
/// <param name="Hinfaellig">Frühere Zusage, die nicht mehr gilt.</param>
internal sealed record EinteilungAusgabe(int Nummer, decimal Menge, DateOnly? Wunschtermin, DateOnly? BestaetigterTermin, DateOnly? Fruehester, DateOnly? Vorschlag, string? Hinweis, bool Selbst, string? Vermerk, DateOnly? Hinfaellig, string? ZugesagtVon, DateTimeOffset? ZugesagtAm, int Version, decimal Geliefert, bool Erledigt);

/// <param name="AbweichungProzent">Unter dem gefundenen Preis; negativ darüber.</param>
/// <param name="Angaben">Zeilen, wie sie im Beleg stehen.</param>
/// <param name="Artikelunterschiede">Zeichnung oder Werkstoff, in denen der zugeordnete Artikel vom angebotenen Teil abweicht.</param>
/// <param name="Nachfolger">Der Artikel ist durch diesen ersetzt; die Position lässt sich umstellen.</param>
/// <param name="Einteilung">Die erste; mehr als eine gibt es nur bei Teillieferungen.</param>
/// <param name="OhneArtikel">Teil nach Zeichnung, dem sich hier ein Artikel zuordnen lässt.</param>
internal sealed record PositionAusgabe(Guid Id, int Nummer, Auftragspositionsart Art, Positionsstatus Status, int? Angebotsposition, string? Artikel, string? Index, string? Zeichnungsnummer, string? KundenSachnummer, string? Bestellposition,
    string Bezeichnung, string? BezeichnungEn, string? Text, decimal Menge, string Einheit, string EinheitText, decimal? Preis, int Preiseinheit, decimal? Wert, decimal? Fundpreis, decimal? AbweichungProzent, Auftragspreisquelle Preisquelle, bool VonHand,
    string? Preisgrund, string? Herkunft, string? KeinPreis, IReadOnlyList<string> Preishinweise, int? Kalkulation, int? Kalkulationsversion, string? Werkstoff, string? Oberflaeche, decimal? GewichtKg, string? Sorte, string? Farbe,
    string? Rezyklat, decimal? LaengeMm, decimal? BreiteMm, decimal? StaerkeMm, decimal? AusgangsdickeMm, decimal? DickentoleranzMm, decimal? DickentoleranzMinusMm, decimal? MasstoleranzMm, string? Kante, int? LieferzeitAt,
    int? LieferzeitVorgabe, bool Beistellung, DateOnly? Materialeingang, string? Zeugnis, int? ZuPosition, bool? EigentumKunde, IReadOnlyList<string> Angaben, EinteilungAusgabe? Einteilung, IReadOnlyList<EinteilungAusgabe> Einteilungen, bool OhneArtikel, string? Artikelgrund, IReadOnlyList<Artikelunterschied> Artikelunterschiede,
    string? Nachfolger, IReadOnlyList<KlaerungAusgabe> Klaerung, bool Halt, string? Haltgrund, string? Stornogrund, decimal? Mindestabruf = null);

/// <param name="Bei">Wer den Punkt erledigt.</param>
/// <param name="Version">0 = noch nicht bearbeitet.</param>
internal sealed record KlaerungAusgabe(Klaerungsart Art, Wartestelle Bei, bool Erledigt, DateOnly? Tag, decimal? Menge, int? Tage, string? Vermerk, string? Antwort, string? Von, DateTimeOffset? Am, string? AntwortVon, DateTimeOffset? AntwortAm, int Version);

/// <param name="Unterschiede">Zeichnung oder Werkstoff, die nicht passen; leer = passt.</param>
internal sealed record Artikelvorschlag(string Nummer, string Bezeichnung, string? Zeichnungsnummer, string? Index, string? Werkstoff, string Status, IReadOnlyList<Artikelunterschied> Unterschiede);

internal sealed record Zuschlagausgabe(string Text, decimal Betrag, int? Position);

/// <summary>Was vor der Bestätigung noch fehlt.</summary>
/// <param name="Bei">Wer es erledigt.</param>
/// <param name="Position">null = am ganzen Auftrag.</param>
/// <param name="Feld">Feld in der Position oder im Kopf, wenn es dort einzutragen ist.</param>
/// <param name="Sprungziel">Adresse in der Oberfläche (<c>#/…</c>).</param>
internal sealed record OffenerPunkt(Wartestelle Bei, string Text, int? Position = null, string? Feld = null, string? Sprungziel = null);

internal sealed record Belegverweis(Guid Dokument, int Version, bool Demobeleg);

internal sealed record BestaetigungAusgabe(int Nummer, Bestaetigungsart Art, DateOnly Datum, string AusgegebenVon, DateTimeOffset AusgegebenAm, string? FreigabeVon, Versandweg? Versandweg,
    [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? Versandempfaenger, string? VersendetVon, DateTimeOffset? VersendetAm, Belegverweis? Beleg, IReadOnlyList<Aenderungszeile> Aenderungen);

/// <param name="ZuschlaegeVerdeckt">In der Summe steckt ein Mindermengenzuschlag, den der Benutzer nicht sehen darf.</param>
/// <param name="Bestellung">Bestellung, die schon am Angebot liegt.</param>
internal sealed record AuftragAusgabe(string Nummer, Auftragsstatus Status, Wartestelle? WartetAuf, string Partner, string Kunde, string? Angebot, int? Angebotsversion, Bestellart Bestellart, string? Bestellnummer, string? Doppelgrund,
    DateOnly Bestelldatum, DateOnly Eingang, [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? Besteller, Belegverweis? Bestellung, string? Betreuer, string Sprache, string Waehrung, string Rechnungsanschrift,
    string? Lieferanschrift, [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? Ansprechpartner, [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? AnsprechpartnerEMail, string? Zahlungsbedingung,
    string? Zahlungsvorgabe, string? Lieferbedingung, string? Kopftext, bool KopftextEigen, string? Fusstext, bool FusstextEigen, IReadOnlyList<PositionAusgabe> Positionen, IReadOnlyList<Zuschlagausgabe> Zuschlaege,
    bool ZuschlaegeVerdeckt, decimal? Warenwert, decimal? Netto, decimal? Steuersatz, decimal? Steuer, decimal? Endbetrag, bool Freigabepflichtig, IReadOnlyList<string> Freigabegruende, bool DarfFreigeben, string? FreigabeVon,
    DateTimeOffset? FreigabeAm, string? RueckgabeVon, DateTimeOffset? RueckgabeAm, string? Rueckgabegrund, IReadOnlyList<Abweichungszeile> Abweichungen, string? AbgleichVon, DateTimeOffset? AbgleichAm, IReadOnlyList<OffenerPunkt> Offen, IReadOnlyList<string> Hinweise, IReadOnlyList<BestaetigungAusgabe> Bestaetigungen, bool Belegfaehig, string ErstelltVon, DateTimeOffset GeaendertAm, int Version)
{
    public Auftragsart Art { get; init; }

    /// <summary>Nur beim Rahmen: Laufzeit, Rest und Abrufe.</summary>
    public RahmenAusgabe? Rahmen { get; init; }

    /// <summary>Nur beim Abruf: woraus er abruft und ob er passt.</summary>
    public AbrufAusgabe? Abruf { get; init; }

    public bool Halt { get; init; }

    public string? Haltgrund { get; init; }

    /// <summary>Der offene Änderungsantrag; null = keiner.</summary>
    public AenderungAusgabe? Aenderung { get; init; }

    public IReadOnlyList<LieferungAusgabe> Lieferungen { get; init; } = [];

    /// <summary>Jeder Wechsel eines zugesagten oder gewünschten Tages nach der ersten Zusage, der jüngste zuerst.</summary>
    public IReadOnlyList<TerminwechselAusgabe> Terminhistorie { get; init; } = [];

    /// <summary>In Rückfragen zugesagte Termine, über die am Auftrag noch niemand entschieden hat.</summary>
    public IReadOnlyList<TerminvorschlagAusgabe> Terminvorschlaege { get; init; } = [];

    /// <summary>Positionen, die eine Sperre oder geänderte Vorgabe trifft und über die noch niemand entschieden hat.</summary>
    public IReadOnlyList<PruefzeileAusgabe> Pruefung { get; init; } = [];

    /// <summary>Kundenvorgabe „keine Teillieferung“.</summary>
    public bool KeineTeillieferung { get; init; }

    /// <summary>Vereinbarte Lieferbedingung zum Vergleich; eine andere braucht eine Freigabe.</summary>
    public string? Lieferungsvorgabe { get; init; }

    public string? Eingangsgrund { get; init; }

    /// <summary>Der Eingang vor dem Erfassungstag lässt ein abgelaufenes Angebot gelten: Dann gehört ein Grund dazu.</summary>
    public string? Altangebot { get; init; }

    /// <summary>Wer die Freigabegrenzen zuletzt geändert hat; nur für den, der freigeben darf.</summary>
    public Grenzenstand? Grenzenstand { get; init; }
}

/// <param name="Von">Anmeldename.</param>
internal sealed record Grenzenstand(string Von, DateTimeOffset Am);

/// <summary>Angebot vor dem Anlegen: angenommen, schon ein Auftrag, oder zuerst die Bestellung erfassen.</summary>
/// <param name="Auftrag">Auftrag zur jüngsten Bestellung; null, solange eine Bestellung noch keinen hat.</param>
/// <param name="Bestellungen">Je Bestellung ein Auftrag.</param>
internal sealed record Angebotsstandort(string Nummer, int Version, Guid Id, bool Angenommen, string Stand, string Kunde, string? Auftrag, IReadOnlyList<Bestellstandort> Bestellungen);

internal sealed record Bestellstandort(int Nummer, string? Bestellnummer, DateOnly Bestelldatum, string? Auftrag);

/// <param name="Gleich">Worin ein anderer Abruf desselben Rahmens gleich ist; null = ein anderer Auftrag mit derselben Bestellnummer.</param>
internal sealed record Bestellnummertreffer(string Auftrag, DateOnly Bestelldatum, Auftragsstatus Status, Abrufgleich? Gleich);

internal enum Abrufgleich
{
    Abrufnummer,
    MengeUndTermin,
}

/// <param name="Montag">Erster Tag der Kalenderwoche.</param>
/// <param name="Termine">Zugesagte, noch nicht erledigte Lieferungen.</param>
internal sealed record Wochenlast(int Woche, DateOnly Montag, int Termine);

internal sealed record EinstellungAusgabe(int? LieferzeitZuschnitt, int? LieferzeitArtikel, int? LieferzeitFertigteil, bool SelbstZuschnitt, bool SelbstArtikel, bool EndbetragAusweisen, decimal Steuersatz, decimal FreigabeProzent, decimal FreigabeFreiEuro, int Version);

/// <param name="FreigabeProzent">Ohne Angabe bleibt die Grenze; wer keine Preise sieht, sieht auch die Grenzen nicht.</param>
internal sealed record EinstellungEingabe(int Version = 0, int? LieferzeitZuschnitt = null, int? LieferzeitArtikel = null, int? LieferzeitFertigteil = null, bool? SelbstZuschnitt = null, bool? SelbstArtikel = null,
    bool? EndbetragAusweisen = null, decimal? Steuersatz = null, decimal? FreigabeProzent = null, decimal? FreigabeFreiEuro = null);

// ---- Nach der Bestätigung ----

/// <summary>Ein Wert im Vergleich alt und neu; die Oberfläche und der Beleg schreiben ihn in ihrer Sprache.</summary>
/// <param name="Teile">Termin bei mehreren Teillieferungen.</param>
internal sealed record Aenderungswert(string? Text = null, decimal? Betrag = null, int Je = 1, decimal? Menge = null, string? Einheit = null, DateOnly? Tag = null, IReadOnlyList<Teiltermin>? Teile = null);

internal sealed record Teiltermin(decimal Menge, DateOnly? Tag);

/// <param name="Position">null = der ganze Auftrag.</param>
/// <param name="Alt">null = gab es nicht.</param>
/// <param name="Neu">null = entfällt.</param>
/// <param name="Mindermenge">Nennt den Mindestauftragswert des Kunden.</param>
internal sealed record Aenderungszeile(int? Position, Aenderungsmerkmal Merkmal, string? Bezeichnung, Aenderungswert? Alt, Aenderungswert? Neu, bool Mindermenge = false);

/// <summary>Neue Werte einer bestätigten Position; was fehlt, bleibt.</summary>
/// <param name="VonHand">true: <paramref name="Preis"/> gilt je bisheriger Preiseinheit.</param>
/// <param name="PreisBleibt">Antwort auf die Frage, die eine andere Menge stellt: true = der vereinbarte Preis bleibt, false = der gefundene gilt, null = noch nicht entschieden.</param>
/// <param name="Einteilungen">Teillieferungen; null = Aufteilung bleibt.</param>
/// <param name="Storno">Die Position wird storniert; ist ein Teil geliefert, nur der Rest.</param>
/// <param name="Neu">Zusätzliche Position; dann zählt nur sie.</param>
internal sealed record AenderungPositionEingabe(Guid? Id = null, decimal? Menge = null, string? Artikel = null, string? Index = null, bool VonHand = false, decimal? Preis = null, string? Preisgrund = null, bool? PreisBleibt = null,
    DateOnly? Wunschtermin = null, IReadOnlyList<EinteilungEingabe>? Einteilungen = null, Stornogrund? Storno = null, PositionEingabe? Neu = null);

/// <param name="Version">Stand des Auftrags.</param>
/// <param name="Positionen">Nur die geänderten.</param>
/// <param name="Rueckfrage">Der neue Termin kommt aus der Zusage in dieser Rückfrage.</param>
internal sealed record AenderungEingabe(int Version = 0, Aenderungsausloeser Ausloeser = Aenderungsausloeser.Kunde, string? Grund = null, IReadOnlyList<AenderungPositionEingabe>? Positionen = null, DateOnly? LaufzeitBis = null, string? Rueckfrage = null);

/// <param name="Bis">Neues Ende der Laufzeit.</param>
internal sealed record VerlaengerungEingabe(int Version, DateOnly? Bis = null, string? Grund = null);

/// <param name="Position">Position mit den neuen Werten.</param>
/// <param name="VonHand">Der Preis ist mit dieser Änderung eingetragen.</param>
/// <param name="Preisfrage">Zur neuen Menge gehört ein anderer Preis; ein Mensch entscheidet.</param>
internal sealed record AenderungPositionAusgabe(PositionAusgabe Position, bool Neu, bool? PreisBleibt, bool Preisfrage, bool VonHand, Stornogrund? Storno);

/// <param name="Nummer">0 = noch nicht gesichert.</param>
/// <param name="BrauchtStand">Die Arbeitsvorbereitung wird gefragt.</param>
/// <param name="Netto">Neue Nettosumme.</param>
/// <param name="DarfBestaetigen">Der Benutzer darf den Antrag bestätigen, sobald nichts mehr offen ist.</param>
internal sealed record AenderungAusgabe(int Nummer, Aenderungsausloeser Ausloeser, [property: Feldrecht(AuftragBerechtigungen.PreisSehen)] string? Grund, string Von, DateTimeOffset? Am, Wartestelle? WartetAuf, bool BrauchtStand, string? Fertigungsstand, string? StandVon, DateTimeOffset? StandAm, bool Storno,
    IReadOnlyList<AenderungPositionAusgabe> Positionen, IReadOnlyList<Aenderungszeile> Vergleich, decimal? Netto, bool Freigabepflichtig, IReadOnlyList<string> Freigabegruende, bool DarfFreigeben, string? FreigabeVon, DateTimeOffset? FreigabeAm,
    IReadOnlyList<OffenerPunkt> Offen, IReadOnlyList<string> Hinweise, bool DarfBestaetigen, DateOnly? LaufzeitBis = null);

/// <param name="Stand">Was schon gefertigt oder beschafft ist.</param>
/// <param name="Termine">Je Teillieferung ein Tag; was fehlt, bleibt wie vorgeschlagen.</param>
internal sealed record StandEingabe(int Version = 0, string? Stand = null, IReadOnlyList<Standtermin>? Termine = null);

internal sealed record Standtermin(int Position, DateOnly? Termin = null, int Einteilung = 0, string? Grund = null);

internal sealed record HaltEingabe(int Version = 0, bool Halt = true, string? Grund = null, int? Position = null);

/// <param name="Lieferschein">Seine Nummer; der Lieferschein selbst entsteht noch außerhalb.</param>
/// <param name="Vermerk">Pflicht, wenn der Kunde keine Teillieferung will und trotzdem ein Teil hinausgeht.</param>
internal sealed record LiefermeldungEingabe(DateOnly? Datum = null, string? Lieferschein = null, IReadOnlyList<Lieferzeile>? Zeilen = null, string? Vermerk = null);

internal sealed record Lieferzeile(int Position, decimal? Menge = null, int Einteilung = 0);

internal sealed record RuecknahmeEingabe(string? Grund = null);

internal sealed record LieferungAusgabe(Guid Id, int Position, int Einteilung, decimal Menge, DateOnly Datum, string Lieferschein, string? Vermerk, string Von, DateTimeOffset Am, bool Zurueckgenommen, string? Ruecknahmegrund, bool Ruecknehmbar);

internal sealed record TerminwechselAusgabe(int Position, int Einteilung, Terminart Art, DateOnly? Alt, DateOnly? Neu, string? Grund, string Von, DateTimeOffset Am);

/// <param name="Merkmal">Kennung der Sperre, der Vorgabe oder des Index; geht mit der Entscheidung zurück.</param>
/// <param name="Text">Was sich geändert hat, ohne Sperrgrund.</param>
internal sealed record PruefzeileAusgabe(string Auftrag, string Kunde, string Partner, int Position, string Bezeichnung, string? Artikel, string? Index, DateOnly? Termin, Pruefanlass Anlass, string Merkmal, string Text, DateTimeOffset? Seit);

internal sealed record PruefEingabe(string? Auftrag = null, int Position = 0, Pruefanlass? Anlass = null, string? Merkmal = null, Pruefentscheidung? Entscheidung = null, string? Vermerk = null);

/// <summary>Was die Kundenvorgaben zur Menge sagen.</summary>
/// <param name="Ueber">Erlaubte Überlieferung in Prozent.</param>
/// <param name="Unter">Ab so viel Prozent weniger gilt die Lieferung noch als vollständig.</param>
internal sealed record Liefervorgabe(decimal Ueber, decimal Unter, bool KeineTeillieferung);

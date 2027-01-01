// Anzeige des Änderungsprotokolls: fachliche Bezeichnungen statt Eigenschaftsnamen, Werte deutsch mit Einheit.
import type { AenderungFeld, Schemazeilenvorgabe } from './api'
import { STATUS_TEXT as AUFGABENSTATUS } from './aufgaben'
import { ANGEBOTSSTATUS, VERSANDWEG, ZAEHLWEISE } from './angebot'
import { AUFTRAGSSTATUS, ENTSCHEIDUNG } from './auftrag'
import { STORNOGRUND } from './auftragAenderung'
import { BELEGANGABENFELDER } from './belegangaben'
import { formatDate } from './datum'
import { DRUCKFELDER } from './druck'
import { EINORDNUNG } from './einordnung'
import { formatNumber, preiswert } from './format'
import { BASIS_TEXT, ZEITBEZUG_TEXT } from './kalkulationFormular'
import { VERSIONSSTATUS } from './kalkulationsteil'
import { ARTIKELSTATUS, GLANZGRAD, KANTENAUSFUEHRUNG, OBERFLAECHE } from './material'
import { ABLAUF_TEXT, BEZUG_TEXT as ZUSCHLAGSBEZUG_TEXT, MINDERMENGE_TEXT, RUNDUNG_TEXT, staffelAusJson } from './preise'
import { VORGABENNAMEN } from './zuschnittvorgaben'
import { BEZUG_TEXT, KOSTENART_TEXT, ROLLE_TEXT, STATUS_TEXT, ZEILENTYP_TEXT } from './schema'
import { LAGERORTART, WERKZEUGART } from './werkzeuge'

const ZEIT = new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short', timeZone: 'Europe/Berlin' })

/** ISO-Zeitpunkt als „21.12.26, 14:05“ (Europe/Berlin). */
export function zeitpunkt(iso: string): string {
  const d = new Date(iso)
  return Number.isNaN(d.getTime()) ? iso : ZEIT.format(d)
}

/** Wer gehandelt hat: Anmeldename, bei Automatiken „System: Offene Freigaben melden“ (Leitplanke F16: sichtbar, dass es das System war). */
export const wer = (z: { benutzer: string; vomSystem?: boolean; automatik?: string | null; automatikBezeichnung?: string | null }): string =>
  !z.vomSystem ? z.benutzer : z.automatik ? `System: ${z.automatikBezeichnung ?? z.automatik}` : 'System'

interface Feldtext { text: string; einheit?: string; werte?: Readonly<Record<string, string>> }
const f = (text: string, einheit?: string, werte?: Readonly<Record<string, string>>): Feldtext => ({ text, einheit, werte })

/** Fachliche Bezeichnung und Einheit je Eigenschaft (Kalkulation, Kalkulationsschema, Arbeitsplatz), wie sie im Formular heißt. */
const FELDER: Readonly<Record<string, Feldtext>> = {
  // Anfrage und Position
  Kundenreferenz: f('Kundenreferenz'),
  Angebotsfrist: f('Angebotsfrist'),
  Wunschtermin: f('Wunschtermin'),
  Hauptmenge: f('Preis in der Liste bei', 'Stk'),
  LieferzeitAt: f('Lieferzeit', 'Arbeitstage'),
  GewichtKg: f('Gewicht laut Zeichnung', 'kg'),
  GewichtZeichnungKg: f('Gewicht laut Zeichnung', 'kg'),
  OberflaecheText: f('Oberfläche laut Zeichnung'),
  RueckfrageOffen: f('Rückfrage offen'),
  Rueckfragegrund: f('Grund der Rückfrage'),
  Rueckfrage: f('Rückfrage'),
  Abschlussgrund: f('Grund des Abschlusses'),
  Abschlusstext: f('Erläuterung'),
  Ablehnungsgrund: f('Grund „nicht machbar“'),
  Ablehnungstext: f('Erläuterung „nicht machbar“'),
  // Kalkulation
  Losgroesse: f('Losgröße', 'Stk'),
  Preiseinheit: f('Preis je'),
  FertiggewichtKg: f('Fertiggewicht je Stück', 'kg'),
  OberflaecheM2: f('Oberfläche je Stück', 'm²'),
  Einstellteile: f('Einstellteile je Los', 'Stk'),
  AusschussProzent: f('Ausschuss', '%'),
  Schnappschuss: f('Ergebnis'),
  SchemaKennung: f('Kalkulationsschema'),
  SchemaVersion: f('Schemaversion'),
  'Material.EinzelkostenJeStueck': f('Material je Stück', '€'),
  'Material.Hinweis': f('Material (Rechenweg)'),
  Versionsnummer: f('Version'),
  Aenderungsgrund: f('Änderungsgrund'),
  Verwerfungsgrund: f('Verworfen, Grund'),
  Zeichnungsindex: f('Index'),
  OhneArtikel: f('Ohne Artikel'),
  Staffelmengen: f('Staffelmengen', 'Stk'),
  Zeitbezug: f('te gilt', undefined, ZEITBEZUG_TEXT),
  TeileJeAufspannung: f('Teile je Aufspannung', 'Stk'),
  // Materialposition, Richtpreis, Materialpreis
  Mass1: f('Dicke, Ø', 'mm'),
  Mass2: f('Maß 2', 'mm'),
  Mass3: f('Maß 3', 'mm'),
  TeileJeZuschnitt: f('Teile je Zuschnitt', 'Stk'),
  MengeJeTeil: f('Menge je Teil'),
  VerschnittProzent: f('Verschnitt', '%'),
  Verschnittnachweis: f('Rohmaß aus Verschnittplan'),
  KgJeZuschnitt: f('Gewicht je Zuschnitt', 'kg'),
  PreisEuro: f('Preis', '€'),
  Preisherkunft: f('Preis aus', undefined, { Manuell: 'Eingabe von Hand' }),
  Preisstand: f('Preisstand'),
  Preisnachweis: f('Preisnachweis'),
  Preisstichtag: f('Preis gefragt für'),
  Beigestellt: f('beigestellt'),
  Stand: f('Stand', undefined, { Offen: 'offen', InArbeit: 'in Arbeit', Kalkuliert: 'kalkuliert', Freigegeben: 'freigegeben', NichtMachbar: 'nicht machbar' }),
  // Arbeitsgang
  RuestzeitMin: f('Rüstzeit tr', 'min'),
  StueckzeitMin: f('Stückzeit te', 'min'),
  StundensatzEuro: f('Stundensatz', '€/h'),
  MaschinensatzEuro: f('Maschinensatz', '€/h'),
  LohnsatzEuro: f('Lohnsatz', '€/h'),
  RuestlohnsatzEuro: f('Rüstlohn', '€/h'),
  EnergieBetriebEuro: f('Energie Betrieb', '€/h'),
  EnergieBereitschaftEuro: f('Energie Bereitschaft', '€/h'),
  VerbrauchJeStueckEuro: f('Verbrauch', '€ je Stk'),
  SatzUebersteuert: f('Sätze übersteuert'),
  SatzUngeteilt: f('Satz ungeteilt (Altbestand)'),
  Detail: f('Detailkalkulation'),
  ZeitenUebersteuert: f('tr/te von Hand statt aus dem Detail'),
  FremdBasis: f('Abrechnung', undefined, BASIS_TEXT),
  FremdPreisEuro: f('Preis', '€'),
  FremdMindestpreisEuro: f('Mindestpreis', '€ je Los'),
  FremdTransportEuro: f('Transport', '€ je Los'),
  FremdLieferzeitAt: f('Lieferzeit', 'AT'),
  FremdLieferant: f('Lieferant'),
  FremdLieferantennummer: f('Lieferant, Partnernummer'),
  FremdArt: f('Fremdleistung'),
  FremdPreisstand: f('Preisstand Fremdleistung'),
  FremdStaffel: f('Staffelpreise Fremdleistung'),
  // Unterteil, Kostenbaustein
  Teilnummer: f('Kalkulation'),
  Teilversion: f('Version des Teils'),
  Teilstatus: f('Status bei Übernahme', undefined, VERSIONSSTATUS),
  Auftrag: f('übernommener Stand'),
  Teilschema: f('Schema des Teils'),
  Baustein: f('Kostenbaustein'),
  // Fremdleistungen, Arbeitsgangfolgen
  Suchbegriffe: f('Erkennen an'),
  Lieferant: f('Lieferant'),
  Lieferantennummer: f('Partnernummer'),
  MindestpreisEuro: f('Mindestpreis', '€ je Los'),
  TransportEuro: f('Transport', '€ je Los'),
  GueltigBis: f('Gültig bis'),
  Bedienanteil: f('Bedienanteil'),
  // Einmalkosten
  BetragEuro: f('Betrag', '€'),
  Verrechnung: f('Verrechnung', undefined, { Separat: 'separat ausweisen', Umlegen: 'umlegen', Amortisation: 'amortisieren' }),
  Amortisationsmenge: f('Amortisationsmenge', 'Stk'),
  JeLos: f('fällt je Los an'),
  Eigentum: f('Eigentum', undefined, { Eigen: 'eigen' }),
  // Kalkulationsschema
  Status: f('Status', undefined, { Versendet: ANGEBOTSSTATUS.Versendet.text, ...VERSIONSSTATUS, ...AUFGABENSTATUS, ...STATUS_TEXT, ...ARTIKELSTATUS }),
  GueltigAb: f('Gültig ab'),
  Vorgabe: f('Vorgabe für neue Kalkulationen'),
  Typ: f('Art', undefined, ZEILENTYP_TEXT),
  Kostenarten: f('Kostenarten', undefined, KOSTENART_TEXT),
  SatzProzent: f('Satz', '%'),
  Bezug: f('Bezug', undefined, { ...ZUSCHLAGSBEZUG_TEXT, ...BEZUG_TEXT }),
  Rolle: f('Rolle', undefined, { ...ROLLE_TEXT, Keine: 'keine' }),
  Uebersteuerbar: f('in Kalkulation übersteuerbar'),
  ImAngebotAusweisen: f('im Angebot ausweisen'),
  // Geschäftspartner
  Name2: f('Namenszusatz'),
  Kurzname: f('Kurzname'),
  Waehrung: f('Währung'),
  EMail: f('E-Mail'),
  Paar: f('Artikel'),
  Hersteller: f('Hersteller'),
  UstIdNr: f('USt-IdNr.'),
  Dublettengrund: f('Grund trotz Dublette'),
  Regelspediteur: f('Regelspediteur'),
  MindestbestellwertEuro: f('Mindestbestellwert', '€'),
  MindestauftragswertEuro: f('Mindestauftragswert', '€'),
  RegelLieferzeitTage: f('Regel-Lieferzeit', 'AT'),
  NichtMehrVerwenden: f('nicht mehr verwenden'),
  Empfaenger: f('Empfänger'),
  Strasse: f('Straße'),
  Plz: f('PLZ'),
  RechnungsEMail: f('E-Mail für Rechnungen'),
  ERechnungKennung: f('Kennung E-Rechnung'),
  VorgabeFuer: f('Empfänger für'),
  Sperrtext: f('Text zur Sperre'),
  AufgehobenAm: f('Aufgehoben am'),
  Aufhebungsgrund: f('Grund der Aufhebung'),
  // Preislisten
  Rueckzugsgrund: f('Grund des Rückzugs'),
  ArtikelIndex: f('Index'),
  DickeVon: f('Dicke von', 'mm'),
  DickeBis: f('Dicke bis', 'mm'),
  Preismenge: f('Preis je'),
  Staffel: f('Preis'),
  AbgelaufenesKundenblatt: f('Abgelaufenes Kundenblatt', undefined, ABLAUF_TEXT),
  VorwarnzeitTage: f('Erinnern vor Ablauf', 'Tage'),
  Beleg: f('Vereinbart in'),
  MaterialgewichtKg: f('Materialgewicht je Stück', 'kg'),
  Materialbasispreis: f('Materialpreis zugrunde', '€ je kg'),
  Zurueckgezogen: f('Zurückgezogen'),
  Endegrund: f('Grund des Endes'),
  FreigabeDurchAndere: f('Freigabe durch zweite Person'),
  FreigabeProzent: f('Ohne Freigabe unter dem Standardpreis bis', '%'),
  Basisvorgabe: f('Vorgabe Preiseinheit'),
  Mindestpreis: f('Mindestpreis je Position'),
  Rundung: f('Rundung der Preise', undefined, RUNDUNG_TEXT),
  Mindermenge: f('Unter dem Mindestauftragswert', undefined, MINDERMENGE_TEXT),
  Mindermengenpauschale: f('Pauschale Mindermenge', '€'),
  ImBeleg: f('Eigene Zeile im Beleg'),
  // Angebot
  Anfrage: f('Anfrage'),
  Herkunft: f('Kopiert aus Angebot'),
  Angebotsdatum: f('Angebotsdatum'),
  Anschrift: f('Anschrift'),
  Ansprechpartner: f('Zu Händen'),
  AnsprechpartnerEMail: f('E-Mail des Ansprechpartners'),
  Zahlungsbedingung: f('Zahlung'),
  Lieferbedingung: f('Lieferung'),
  Kopftext: f('Text vor den Positionen'),
  Fusstext: f('Text nach den Positionen'),
  Netto: f('Summe netto', '€'),
  Pruefsumme: f('Prüfsumme des PDF'),
  Versandweg: f('Versandweg', undefined, VERSANDWEG),
  Versandempfaenger: f('Versendet an'),
  Ausgangspreis: f('kalkulierter Preis', '€'),
  Nachlass: f('Nachlass', '%'),
  Wert: f('Wert', '€'),
  Preisgrund: f('Preis kommt aus'),
  Kalkulationsversion: f('Version der Kalkulation'),
  Zaehlweise: f('Zählt', undefined, ZAEHLWEISE),
  LaengeMm: f('Länge', 'mm'),
  BreiteMm: f('Breite', 'mm'),
  StaerkeMm: f('Dicke', 'mm'),
  AusgangsdickeMm: f('Dicke der Platte', 'mm'),
  MasstoleranzMm: f('Toleranz Länge und Breite ±', 'mm'),
  Kante: f('Kanten', undefined, KANTENAUSFUEHRUNG),
  Rezyklat: f('Neuware oder Regenerat', undefined, EINORDNUNG),
  GueltigkeitTage: f('Gültigkeit', 'Tage'),
  EndbetragAusweisen: f('Endbetrag ausweisen'),
  FreigabeAbWert: f('Freigabe ab Angebotswert', '€'),
  FreigabeAbNachlass: f('Freigabe ab Nachlass', '%'),
  // Artikel, Nummernkreis
  Vorlage: f('Vorlage'),
  Altnummer: f('Altnummer'),
  KundenSachnummer: f('Kunden-Sachnummer'),
  StueckgewichtKg: f('Stückgewicht', 'kg'),
  Endstaerke: f('Endstärke', 'mm'),
  Oberflaeche: f('Oberfläche', undefined, OBERFLAECHE),
  Zustand: f('Zustand'),
  Ausfuehrung: f('Ausführung'),
  Beschichtung: f('Beschichtung'),
  Farbton: f('Farbton'),
  Glanzgrad: f('Glanzgrad', undefined, GLANZGRAD),
  Norm: f('Norm'),
  Ausgangsartikel: f('Ausgangsartikel (Platte)'),
  DickentoleranzMm: f('Dickentoleranz + (ohne − auch nach unten)', 'mm'),
  DickentoleranzMinusMm: f('Dickentoleranz −', 'mm'),
  GehobeltMinusMm: f('Vorgabe gehobelt −', 'mm'),
  GehobeltPlusMm: f('Vorgabe gehobelt +', 'mm'),
  PressblankMinusMm: f('Vorgabe pressblank −', 'mm'),
  PressblankPlusMm: f('Vorgabe pressblank +', 'mm'),
  PlatteDuennBisMm: f('Ganze Platten: erste Stufe bis', 'mm'),
  PlatteDuennMinusMm: f('Ganze Platten, erste Stufe −', 'mm'),
  PlatteDuennPlusMm: f('Ganze Platten, erste Stufe +', 'mm'),
  PlatteMittelBisMm: f('Ganze Platten: zweite Stufe bis', 'mm'),
  PlatteMittelMinusMm: f('Ganze Platten, zweite Stufe −', 'mm'),
  PlatteMittelPlusMm: f('Ganze Platten, zweite Stufe +', 'mm'),
  PlatteDickMinusMm: f('Ganze Platten, darüber −', 'mm'),
  PlatteDickPlusMm: f('Ganze Platten, darüber +', 'mm'),
  LaengeBreiteNorm: f('Länge und Breite nach'),
  Kantenausfuehrung: f('Kantenausführung', undefined, KANTENAUSFUEHRUNG),
  HerstellerTeilenummer: f('Hersteller-Teilenummer'),
  Neuware: f('Neuware'),
  Farben: f('Farben'),
  ErsetztDurch: f('Ersetzt durch'),
  Sperrgrund: f('Sperrgrund'),
  WerkstoffText: f('Werkstoff laut Zeichnung'),
  Laenge: f('Länge', 'mm'),
  Breite: f('Breite', 'mm'),
  DichteGcm3: f('Dichte', 'g/cm³'),
  WarnschwelleProzent: f('Warnschwelle', '%'),
  ArchivfristMonate: f('Archivfrist', 'Monate'),
  // Aufgabe, Automatik
  Aktiv: f('Eingeschaltet'),
  Frist: f('Frist'),
  Zustaendig: f('Zuständig'),
  WiedervorlageAm: f('Wiedervorlage'),
  Eskalationsstufe: f('Eskalationsstufe'),
  EskalationsRolle: f('Eskaliert an'),
  Arbeitsbeginn: f('Arbeitsbeginn'),
  Arbeitsende: f('Arbeitsende'),
  FristStunden: f('Frist', 'Arbeitsstunden'),
  EskalationStunden: f('Eskalation nach', 'Arbeitsstunden'),
  NaechsteRolle: f('Nächste Rolle'),
  // Auftrag, Bestellung
  Bestellnummer: f('Bestellnummer'),
  RestOffen: f('Rest noch offen'),
  BestellteMenge: f('Bestellte Menge'),
  Entscheidung: f('Trotz Warnung angenommen, weil'),
  NachfassenAm: f('Nachfassen am'),
  FreigabeBitte: f('Bitte zur Freigabe'),
  FreigabeText: f('Text zur Freigabe'),
  NachfassenNachVersand: f('Nachfassen nach dem Versand', 'Arbeitstage'),
  NachfassenVorAblauf: f('Nachfassen vor dem Ablauf', 'Arbeitstage'),
  BestaetigterTermin: f('Versandtermin'),
  GeplanterTermin: f('Geplanter Termin'),
  ZugesagtVon: f('Zugesagt von'),
  EigentumKunde: f('Gehört dem Kunden'),
  LaufzeitVon: f('Laufzeit von'),
  LaufzeitBis: f('Laufzeit bis'),
  Abrufnummer: f('Abrufnummer'),
  Abrufgrund: f('Grund für den Abruf'),
  Mindestabruf: f('Mindestabrufmenge'),
  MindermengeJeAbruf: f('Mindermengenzuschlag je Abruf'),
  LieferzeitZuschnitt: f('Lieferzeit Zuschnitt', 'Arbeitstage'),
  LieferzeitArtikel: f('Lieferzeit Lagerartikel', 'Arbeitstage'),
  LieferzeitFertigteil: f('Lieferzeit Teil nach Zeichnung', 'Arbeitstage'),
  SelbstZuschnitt: f('Vertrieb sagt Termine für Zuschnitte selbst zu'),
  SelbstArtikel: f('Vertrieb sagt Termine für Lagerartikel selbst zu'),
  NachkalkulationBis: f('Nachkalkulation bis'),
  NachkalkulationVersion: f('Version der Nachkalkulation'),
  BezeichnungEn: f('Bezeichnung, englisch'),
  BelegtextEn: f('Belegtext, englisch'),
  // Partner und Preise
  UnsereKundennummer: f('Unsere Kundennummer'),
  AnonymisiertAm: f('Anonymisiert am'),
  ErsteNummer: f('Erste Nummer'),
  LetzteNummer: f('Letzte Nummer'),
  SkontoProzent: f('Skonto', '%'),
  SkontoTage: f('Skonto innerhalb', 'Tage'),
  TageNetto: f('Zahlbar innerhalb', 'Tage'),
  VierAugen: f('Freigabe durch zweite Person'),
  FreigabeAbFreiemPreis: f('Freigabe ab Preis von Hand', '€'),
  FreigabeAbTagen: f('Freigabe ab Gültigkeit', 'Tage'),
  ErstelltVon: f('Erstellt von'),
  FreigegebenAm: f('Freigegeben am'),
  ZurueckgenommenAm: f('Zurückgenommen am'),
  Schluessel: f('Schlüssel'),
  Schluessel1: f('Schlüssel 1'),
  Schluessel2: f('Schlüssel 2'),
  Schluessel3: f('Schlüssel 3'),
  Schluessel4: f('Schlüssel 4'),
  // Charge, Dokument, Aufgabe
  LieferantenCharge: f('Charge des Lieferanten'),
  ChargeNummer: f('Charge'),
  ElternNummer: f('Entstanden aus Charge'),
  MasseKg: f('Masse', 'kg'),
  MasseHerkunft: f('Masse aus'),
  RezyklatAnteilProzent: f('Anteil Regenerat', '%'),
  RezyklatEingabe: f('Neuware oder Regenerat, wie eingegeben'),
  EntstandenAm: f('Entstanden am'),
  HaltbarBis: f('Haltbar bis'),
  EntferntAm: f('Entfernt am'),
  EntferntVon: f('Entfernt von'),
  Objektschluessel: f('Gehört zu'),
  FaelligAm: f('Fällig am'),
  Zaehler: f('Zähler'),
  // Benutzer, Einstellungen
  UserName: f('Anmeldename'),
  PasswordHash: f('Passwort'),
  PinHash: f('PIN'),
  AusweisHash: f('Ausweis'),
  PasswortWechselNoetig: f('Passwort beim nächsten Anmelden ändern'),
  StandardMandant: f('Mandant beim Anmelden'),
  IstDemo: f('Demomandant'),
  TaeglichPruefen: f('Täglich nach Updates suchen'),
  VorlaufMinuten: f('Vorwarnung', 'min'),
  PauseMinuten: f('Pause', 'min'),
  // Schnittwerte, Betriebsmittel
  AnschaffungswertEuro: f('Anschaffungswert', '€'),
  EnergiepreisEuro: f('Energiepreis', '€'),
  ArbeitsplatzNummer: f('Arbeitsplatz'),
  ArtikelNummer: f('Artikel'),
  DickeMm: f('Dicke', 'mm'),
  HobelSpanMm: f('Größter Span beim Hobeln', 'mm'),
  StandmengeWert: f('Standmenge'),
  StandmengeEinheit: f('Einheit der Standmenge'),
  ApMm: f('Schnitttiefe ap', 'mm'),
  FMmU: f('Vorschub f', 'mm/U'),
  AeProzent: f('Schnittbreite', '%'),
  FzMm: f('Vorschub je Zahn fz', 'mm'),
  VcMMin: f('Schnittgeschwindigkeit vc', 'm/min'),
  Zaehne: f('Zähne'),
  Quelle: f('Quelle'),
  Komplementaerin: f('Komplementärin'),
  // Arbeitsplatz
  GruppeId: f('Gruppe'),
  SchichtmodellId: f('Schichtmodell'),
  MaschinenstundensatzEuro: f('Maschinenstundensatz', '€/h'),
  LohnstundensatzEuro: f('Lohnstundensatz', '€/h'),
  Plaetze: f('Anzahl Plätze'),
  NutzungsgradProzent: f('Nutzungsgrad', '%'),
  DrehzahlMax: f('Höchstdrehzahl', '1/min'),
  AntriebsleistungKw: f('Antriebsleistung', 'kW'),
  WerkzeugwechselS: f('Werkzeugwechsel', 's'),
  VorschubMaxMmMin: f('Größter Vorschub', 'mm/min'),
  VerfahrwegXMm: f('Verfahrweg X', 'mm'),
  VerfahrwegYMm: f('Verfahrweg Y', 'mm'),
  VerfahrwegZMm: f('Verfahrweg Z', 'mm'),
  VakuumLaengeMm: f('Vakuumplatte Länge', 'mm'),
  VakuumBreiteMm: f('Vakuumplatte Breite', 'mm'),
  SaegeSchnittlaengeMm: f('Längster Schnitt', 'mm'),
  SaegeSchnitthoeheMm: f('Dickste Platte', 'mm'),
  SaegeAnschlagMm: f('Größtes Anschlagmaß', 'mm'),
  SaegeTeilMinMm: f('Schmalstes Teil', 'mm'),
  SaegeSchnittstufen: f('Schnittstufen'),
  SaegePlattenmasseKg: f('Schwerste Platte', 'kg'),
  SaegeKlemmrandMm: f('Klemmrand', 'mm'),
  PressEtagen: f('Etagen'),
  PressDickeVonMm: f('Rohdicke von', 'mm'),
  PressDickeBisMm: f('Rohdicke bis', 'mm'),
  // Pressform und Presszeiten
  FormatLaengeMm: f('Format Länge', 'mm'),
  FormatBreiteMm: f('Format Breite', 'mm'),
  BesaeumrandMm: f('Besäumrand', 'mm'),
  DickeVonMm: f('Rohdicke von', 'mm'),
  DickeBisMm: f('Rohdicke bis', 'mm'),
  VorbereitungMin: f('Vorbereitung', 'min'),
  HeizenMin: f('Heizen', 'min'),
  HaltenMin: f('Halten', 'min'),
  KuehlenMin: f('Kühlen', 'min'),
  EntnahmeMin: f('Entnahme', 'min'),
  VerteilzeitProzent: f('Verteilzeit zv', '%'),
  GrundruestzeitMin: f('Grundrüsten je Los', 'min'),
  RuestzeitJeWerkzeugMin: f('Rüsten je Werkzeug', 'min'),
  WerkstueckwechselS: f('Werkstückwechsel', 's'),
  NebenzeitJeSchnittS: f('Nebenzeit je Schnitt', 's'),
  Kalibrierfaktor: f('Kalibrierfaktor'),
  EnergieGetrennt: f('Energie getrennt rechnen'),
  LeistungBetrieb: f('Leistung Betrieb'),
  LeistungBereitschaft: f('Leistung Bereitschaft'),
}

/** Kennwörter, die in mehreren Modulen dasselbe heißen und kein eigenes Verzeichnis haben. */
const WERTE: Readonly<Record<string, string>> = {
  Auftragsbestaetigung: 'Auftragsbestätigung', Bestaetigung: 'Bestätigung', Aenderung: 'Änderung', Bestaetigt: 'bestätigt', Entfaellt: 'nein', EigentumKunde: 'Eigentum des Kunden', EigentumLieferant: 'Eigentum bei uns', Fuss: 'Fuß',
  EMail: 'E-Mail', GmbHCoKG: 'GmbH & Co. KG', Geschaeftsfuehrung: 'Geschäftsführung', PersoenlichHaftend: 'persönlich haftend', De: 'Deutsch', En: 'Englisch', de: 'Deutsch', en: 'Englisch', Mensch: 'von Hand',
}

// Übrige Eigenschaften: Namen schreiben Umlaute aus; die häufigen Wörter zurück in Deutsch.
const WOERTER: Readonly<Record<string, string>> = {
  Zuschlaege: 'Zuschläge', Saetze: 'Sätze', Ruestzeit: 'Rüstzeit', Stueckzeit: 'Stückzeit', Stueck: 'Stück', Losgroesse: 'Losgröße',
  Uebersteuert: 'übersteuert', Je: 'je', Prozent: '%', Euro: '€', Fuer: 'für', Gesperrt: 'gesperrt',
  Ueberbuchungsgrund: 'Grund Überverbrauch', Fuehrung: 'Geführt von',
}

/** Namen, die nur die Seite kennt: Zeilen des Kalkulationsschemas und Bezeichnungen zu technischen Ids. */
export interface Protokollnamen {
  zeilen?: Readonly<Record<string, { text: string; einheit: string }>>
  ids?: Readonly<Record<string, string>>
  /** Feldnamen, die auf dieser Seite anders heißen als sonst. */
  felder?: Readonly<Record<string, string>>
  /** Kennwörter, die auf dieser Seite etwas anderes heißen: „Freigegeben“ ist beim Angebot „ausgegeben“. */
  werte?: Readonly<Record<string, Readonly<Record<string, string>>>>
}

/** Wie das Angebot seine Stände am Bildschirm nennt. */
export const ANGEBOTSPROTOKOLL: Protokollnamen = {
  werte: {
    Status: Object.fromEntries(Object.entries(ANGEBOTSSTATUS).map(([k, v]) => [k, v.text])),
    Freigabe: { Keine: 'keine', Angefordert: 'angefordert', Erteilt: 'erteilt', Abgelehnt: 'zurückgegeben' },
    Antwort: { Bestellt: 'bestellt', Abgesagt: 'abgesagt' },
    Bestellart: { Schriftlich: 'schriftlich', Telefonisch: 'am Telefon' },
  },
}

export const AUFTRAGSPROTOKOLL: Protokollnamen = {
  felder: {
    Eingang: 'Eingang bei uns', Doppelgrund: 'Grund für die zweite Bestellung', Eingangsgrund: 'Grund für den früheren Eingang', Betreuer: 'Bearbeitung', Angebotsversion: 'Version des Angebots', FreigabeVon: 'Freigegeben von',
    AnsprechpartnerEMail: 'E-Mail des Ansprechpartners', Lieferanschrift: 'Lieferung an', Rechnungsanschrift: 'Rechnung an', ArtikelIndex: 'Index', Materialeingang: 'Material des Kunden da seit',
    HinfaelligerTermin: 'Frühere Zusage, nicht mehr gültig', Hinweis: 'Hinweis der Arbeitsvorbereitung', AbgleichVon: 'Bestellung verglichen von', RueckgabeVon: 'Freigabe zurückgegeben von', Rueckgabegrund: 'Grund der Rückgabe', Artikelgrund: 'Grund für den abweichenden Artikel',
    FreigabeProzent: 'Freigabe ab Abweichung', FreigabeFreiEuro: 'Freigabe ab Preis ohne Vergleich',
    LautBestellung: 'Laut Bestellung', LautZahl: 'Laut Bestellung', Tage: 'Zusätzliche Arbeitstage',
    Halt: 'Halt', Haltgrund: 'Grund für den Halt', Stornogrund: 'Grund für den Storno', Geliefert: 'Geliefert', Beleg: 'Lieferschein', Ruecknahmegrund: 'Grund der Rücknahme', Vermerk: 'Vermerk',
    Ausloeser: 'Gewünscht von', Fertigungsstand: 'Stand der Fertigung', Grund: 'Grund', Storno: 'Storno', Verwerfgrund: 'Grund für das Verwerfen',
  },
  werte: {
    Quelle: { Mensch: 'von Hand' },
    Ausloeser: { Kunde: 'Kunde', Wir: 'uns' },
    Stornogrund: STORNOGRUND,
    Status: { Offen: 'offen', Berechnet: 'berechnet', Verworfen: 'verworfen', ...Object.fromEntries(Object.entries(AUFTRAGSSTATUS).map(([k, v]) => [k, v.text])) },
    Bestellart: { Schriftlich: 'schriftlich', Telefonisch: 'am Telefon' },
    Entscheidung: { ...ENTSCHEIDUNG, Weiter: 'weiter wie bestätigt', Halt: 'anhalten' },
    Art: { Fertigteil: 'Teil nach Zeichnung', Artikel: 'Lagerartikel', Zuschnitt: 'Zuschnitt', Frei: 'freie Position', Einmalkosten: 'Einmalkosten', Text: 'Text' },
  },
}

const FERTIGUNGSPROTOKOLL: Protokollnamen = {
  felder: {
    Auftrag: 'Kundenauftrag', Auftragsposition: 'Position im Kundenauftrag', ArtikelIndex: 'Index', Bedienanteil: 'Bedienanteil', PersonErfassen: 'Name der Person erfassen', TeileJeEinheit: 'Teile je Aufspannung', Pruefmitteltyp: 'Prüfmittel', Werkzeuglistenversion: 'Version der Werkzeugliste',
    Fremd: 'Außer Haus', Beigestellt: 'Vom Kunden beigestellt', Beistellung: 'Material des Kunden', Fertigungsmenge: 'Zu fertigen', FreigegebenAm: 'Freigegeben am', FreigegebenVon: 'Freigegeben von', Forderungen: 'Forderungen des Kunden', ErsetztAm: 'Ungültig seit',
    KgJeZuschnitt: 'Gewicht je Zuschnitt', TeileJeZuschnitt: 'Teile je Zuschnitt', VerschnittProzent: 'Verschnitt in Prozent', Masse: 'Maße', Oberflaeche: 'Oberfläche', RuestzeitMin: 'Rüstzeit in Minuten', StueckzeitMin: 'Stückzeit in Minuten', Zeugnis: 'Zeugnis',
    Grund: 'Grund', Abbruchgrund: 'Grund für den Abbruch', Einteilung: 'Teillieferung', Endtermin: 'Endtermin', Erstmuster: 'Erstmuster', NeuerIndex: 'Neuer Zeichnungsindex',
    MitPerson: 'Name der Person erfassen', NurFertig: 'Nur „Fertig“ melden', OhneChargeBis: 'Melden ohne Charge erlaubt bis',
  },
  werte: { Art: { Kunde: 'Kundenauftrag', Lager: 'Lager', Muster: 'Muster', Ausschuss: 'Ausschuss', Nacharbeit: 'Nacharbeit', Klaerung: 'Klärung', Unterbrechung: 'Unterbrechung', Stoerung: 'Störung' } },
}

const PRUEFMITTELWEG = { Intern: 'im Haus', Extern: 'Hersteller oder Labor', ExternAkkreditiert: 'akkreditiertes Labor', NurZwischenpruefung: 'nur Zwischenprüfung', Keiner: 'keine Kalibrierung' }
const PRUEFMITTELURTEIL = { Bestanden: 'bestanden', NichtBestanden: 'nicht bestanden' }
const PRUEFMITTELPROTOKOLL: Protokollnamen = {
  felder: {
    Regel: 'Regel für das Urteil', Messunsicherheit: 'Messunsicherheit', Temperatur: 'Temperatur', TemperaturVon: 'Temperatur von', TemperaturBis: 'Temperatur bis', Feuchte: 'Luftfeuchte', FeuchteBis: 'Luftfeuchte bis', GeforderteNormale: 'Normale', Justiert: 'Justiert',
    Entscheidungsgrund: 'Trotzdem bestanden, weil', Soll: 'Soll', Grenze: 'Erlaubte Abweichung', Text: 'Stück oder Stelle', Bezeichnung: 'Bezeichnung', GueltigBis: 'gültig bis', KalibriertAm: 'kalibriert am', Kalibrierung: 'Vorgang der Kalibrierung',
    AngeschafftAm: 'Angeschafft am', Aufloesung: 'Ablesbar auf', Einschraenkung: 'Einschränkung', FaelligAm: 'Fällig am', FehlergrenzeFest: 'Erlaubte Abweichung', FehlergrenzeJeLaenge: 'Erlaubte Abweichung je Einheit der Länge', Fehlergrenze: 'Erlaubte Abweichung',
    Fremdkennzeichnung: 'Kennzeichnung des Eigentümers', Hersteller: 'Hersteller', IntervallMonate: 'Intervall in Monaten', Klasse: 'Wofür', Labor: 'Labor', MessbereichBis: 'Messbereich bis', MessbereichVon: 'Messbereich von', Mitarbeiter: 'Mitarbeiter', Modell: 'Modell',
    Seriennummer: 'Seriennummer', Sperrtext: 'Grund der Sperre', Standort: 'Lagerort', UebersteuertBis: 'Frist übersteuert bis', UebersteuertGrund: 'Grund für das Übersteuern', Weg: 'Kalibrierung', Typ: 'Typ', Kunde: 'Kunde', Eigentum: 'Gehört',
    Art: 'Anlass', Datum: 'Kalibriert am', GroessteAbweichung: 'Größte Abweichung', Vorgefunden: 'Vorgefunden', Hinterlassen: 'Hinterlassen', KostenEuro: 'Kosten', NaechsteFaelligkeit: 'Nächste Fälligkeit', Pruefer: 'Geprüft von', Rueckwirkung: 'Teile seit der letzten guten Kalibrierung',
    Stornogrund: 'Grund für den Storno', Zeugnisnummer: 'Nummer des Zeugnisses', UebersteuernTage: 'Übersteuern höchstens (Tage)', VorlaufTage: 'Erinnern (Tage vorher)', Messgroesse: 'Was es misst', Richtlinie: 'Richtlinie', VorEinsatz: 'Vor jedem Benutzen prüfen', Gesperrt: 'Gesperrt',
    Anschrift: 'Anschrift', Justieren: 'Darf justieren', Ruecktermin: 'Zurück bis', Stand: 'Stand', Versandtag: 'Versendet am',
  },
  werte: {
    Stand: { Vorgesehen: 'noch im Haus', Unterwegs: 'unterwegs', Zurueck: 'zurück', NichtZurueck: 'kommt nicht zurück', Storniert: 'storniert' },
    Klasse: { Ueberwacht: 'überwacht', Hilfsmittel: 'Hilfsmittel', Normal: 'Normal zum Kalibrieren' }, Weg: PRUEFMITTELWEG, Vorgefunden: PRUEFMITTELURTEIL, Hinterlassen: PRUEFMITTELURTEIL,
    Status: { Ungeprueft: 'ungeprüft', Frei: 'frei', Gesperrt: 'gesperrt', AusserHaus: 'außer Haus', Verloren: 'verloren', Ausgemustert: 'ausgemustert', InArbeit: 'angefangen', Erfasst: 'zu bewerten', Abgeschlossen: 'abgeschlossen', Storniert: 'storniert' },
    Art: { Erstpruefung: 'Erstprüfung', Regel: 'regelmäßig', Ausserplanmaessig: 'außer der Reihe', Zwischenpruefung: 'Zwischenprüfung' }, Regel: { Einfach: 'bis zur Grenze bestanden', Schutzband: 'Grenze minus Messunsicherheit' }, Eigentum: { Eigen: 'eigen', Kunde: 'Kunde', Mitarbeiter: 'Mitarbeiter' },
  },
}

const WERKZEUGPROTOKOLL: Protokollnamen = {
  felder: {
    Arbeitsplatz: 'Maschine', Artikel: 'Artikel', ArtikelIndex: 'Index', Aufnahme: 'Aufnahme', AuskraglaengeMm: 'Auskraglänge', AuskraglaengeToleranzMm: 'Auskraglänge ±', Bestellmenge: 'Bestellmenge', Bestellnummer: 'Bestellnummer', Betriebsmittel: 'Betriebsmittel',
    DurchmesserMm: 'Durchmesser', DurchmesserToleranzMm: 'Durchmesser ±', EingriffJeTeil: 'Im Schnitt je Teil', Gesperrt: 'Nicht mehr verwenden', Hersteller: 'Hersteller', Hoechstbestand: 'Auffüllen bis', HoechsteNachschliffe: 'Nachschleifen höchstens', Klasse: 'Klasse', Komplettwerkzeug: 'Komplettwerkzeug',
    LaengeMm: 'Länge', LaengeToleranzMm: 'Länge ±', Lieferant: 'Lieferant', LieferzeitTage: 'Lieferzeit in Arbeitstagen', Meldebestand: 'Meldebestand', Merkmale: 'Gefragt werden', Packung: 'Stück je Packung', Pfad: 'Liegt in', Plaetze: 'Plätze', Platz: 'Platz', PreisEuro: 'Preis je Stück', Programm: 'Programm',
    Reihenfolge: 'Reihenfolge', Schneiden: 'Schneiden', Schneidstoff: 'Schneidstoff', SicherheitTage: 'Sicherheit in Arbeitstagen', Standgroesse: 'Hält', StandgroesseNachSchliff: 'Hält nach dem Schleifen', Standgroessenart: 'Abnutzung gezählt in', Vc: 'Schnittgeschwindigkeit', VerbrauchTage: 'Verbrauch aus Arbeitstagen', Vorschub: 'Vorschub',
  },
  werte: {
    Status: { InArbeit: 'in Arbeit', Freigegeben: 'freigegeben' }, Standgroessenart: { Zeit: 'Minuten im Schnitt', Weg: 'Meter Weg', Stueck: 'Teile oder Schnitte' },
    Art: { ...WERKZEUGART, ...LAGERORTART },
  },
}

const QUALITAETSPROTOKOLL: Protokollnamen = {
  felder: {
    Abschluss: 'Antwort zum Abschluss', Allein: 'Ohne zweite Person', AlleinFreigeben: 'Sonderfreigabe durch eine Person allein', Art: 'Art', Artikel: 'Artikel', ArtikelIndex: 'Index', Auflage: 'Abweichung und Auflage', Auftrag: 'Kundenauftrag', AuftragGesperrt: 'Auftrag angehalten',
    Bemerkung: 'Begründung', Berechtigt: 'Berechtigt', BerichtAm: '8D-Bericht ausgegeben am', Beschreibung: 'Beschreibung', Bezeichnung: 'Bezeichnung', Charge: 'Materialcharge', ChargeGesperrt: 'Charge gesperrt', Eingang: 'Erfasst am', Entfallen: 'Entfallen', ErledigtAm: 'Erledigt am',
    Fehlerart: 'Fehler', Fremdreferenz: 'Nummer der anderen Seite', Frist: 'Frist', FristTage: 'Antwort auf eine Reklamation (Tage)', Gesperrt: 'Gesperrt', Grund: 'Grund', KostenEuro: 'Kosten', Menge: 'Stück', MitBefund: 'Legt einen Befund an', Partner: 'Partner', Partnername: 'Name des Partners',
    Person: 'Verantwortlich', PruefenAm: 'Wirkung prüfen ab', Pruefergebnis: 'Wirkung', Stand: 'Stand', Team: 'Beteiligt', Text: 'Was zu tun ist', Ursache: 'Ursache', Verursacher: 'Verursacht durch', Wirksam: 'Hat gewirkt', WirksamkeitTage: 'Wirkung prüfen nach (Tage)',
  },
  werte: {
    Status: { Offen: 'offen', Beantragt: 'Freigabe beantragt', Entschieden: 'entschieden', Zurueckgenommen: 'zurückgenommen', Abgeschlossen: 'abgeschlossen' },
    Stand: { Beantragt: 'beantragt', Vorgemerkt: 'noch nicht gebucht', Gebucht: 'gilt', Abgelehnt: 'abgelehnt', Zurueckgenommen: 'zurückgenommen' },
    Verursacher: { Eigen: 'eigene Fertigung', Lieferant: 'Lieferant', Kunde: 'Kunde' },
    Art: { InOrdnung: 'in Ordnung', Sonderfreigabe: 'Sonderfreigabe', Nacharbeit: 'Nacharbeit', Ausschuss: 'Ausschuss', Klaerung: 'Klärung', Unterbrechung: 'Unterbrechung', Stoerung: 'Störung', Sofort: 'Sofortmaßnahme', Abstellen: 'Abstellmaßnahme', Vorbeugen: 'Vorbeugung' },
  },
}

const JE_OBJEKT: Readonly<Record<string, Protokollnamen>> = {
  Rückfrage: {
    felder: { Text: 'Frage', Typ: 'Art der Rückfrage', Datum: 'Gewünschter Tag', Entscheidungsdatum: 'Zugesagter Tag', Objektschluessel: 'Gehört zu' },
    werte: { Status: { Offen: 'offen', Nachgefragt: 'Nachfrage offen', Beantwortet: 'beantwortet', Zurueckgezogen: 'zurückgezogen', Hinfaellig: 'hat sich erledigt' } },
  },
  Preisvereinbarung: {
    felder: { FreigabeVon: 'Entschieden von', Rueckgabegrund: 'Grund der Rückgabe' },
    werte: { Freigabe: { Bestand: 'schon vor der Freigaberegel vereinbart', Frei: 'nicht nötig', OhneStandardpreis: 'kein Standardpreis zum Vergleichen', ImBeleg: 'mit dem Beleg erteilt', Wartet: 'wartet', Erteilt: 'erteilt', Zurueckgegeben: 'zurückgegeben' } },
  },
  Pruefmittel: PRUEFMITTELPROTOKOLL, Kalibriervorgang: PRUEFMITTELPROTOKOLL, Pruefmitteltyp: PRUEFMITTELPROTOKOLL, Pruefmitteleinstellung: PRUEFMITTELPROTOKOLL, Pruefmittelsendung: PRUEFMITTELPROTOKOLL,
  Werkzeugmagazin: WERKZEUGPROTOKOLL, Komponente: WERKZEUGPROTOKOLL, Komplettwerkzeug: WERKZEUGPROTOKOLL, Lagerort: WERKZEUGPROTOKOLL, Werkzeugeinstellung: WERKZEUGPROTOKOLL, Werkzeugklasse: WERKZEUGPROTOKOLL, Werkzeugliste: WERKZEUGPROTOKOLL, Werkzeuglistenversion: WERKZEUGPROTOKOLL,
  Befund: QUALITAETSPROTOKOLL, Reklamation: QUALITAETSPROTOKOLL, Fehlerart: QUALITAETSPROTOKOLL, Qualitaetseinstellung: QUALITAETSPROTOKOLL,
  Fertigungsauftrag: FERTIGUNGSPROTOKOLL, Einstellung: FERTIGUNGSPROTOKOLL, Grund: FERTIGUNGSPROTOKOLL,
  Angebot: ANGEBOTSPROTOKOLL, Auftrag: AUFTRAGSPROTOKOLL, Auftragseinstellung: AUFTRAGSPROTOKOLL, Briefkopf: DRUCKFELDER, Firmendaten: DRUCKFELDER, Bankverbindung: DRUCKFELDER, Logo: DRUCKFELDER, Textbaustein: DRUCKFELDER, Belegangaben: BELEGANGABENFELDER, Zuschnittvorgaben: VORGABENNAMEN,
}

/** Wörter der Objektart, ergänzt um die der Seite. */
export const namenZu = (objektart: string, seite: Protokollnamen = {}): Protokollnamen => {
  const eigen = JE_OBJEKT[objektart] ?? {}
  return { ...eigen, ...seite, felder: { ...eigen.felder, ...seite.felder }, werte: { ...eigen.werte, ...seite.werte } }
}

/** Zeilennamen aus einem Schema: „120“ → Gewinn, % (Festbetrag: €). */
export const protokollnamen = (schema: { zeilen: readonly Schemazeilenvorgabe[] } | undefined): Protokollnamen => ({
  zeilen: Object.fromEntries((schema?.zeilen ?? []).map((z) => [z.nummer, { text: z.bezeichnung, einheit: z.typ === 'Festbetrag' ? '€' : '%' }])),
})

/** „Einmalkosten Fräser 3.5 mm.BetragEuro“ → Zeile und Eigenschaft; die Bezeichnung der Zeile darf Punkte enthalten. */
function zerlege(feld: string): { teil: string | null; eigenschaft: string } {
  const i = feld.lastIndexOf('.')
  return i < 0 ? { teil: null, eigenschaft: feld } : { teil: feld.slice(0, i), eigenschaft: feld.slice(i + 1) }
}

const worte = (name: string) => name.replace(/([a-zäöü0-9])([A-ZÄÖÜ])/g, '$1 $2').split(' ').map((w) => WOERTER[w] ?? w).join(' ')

/** Für das Feld gibt es ein eigenes Wort; sonst steht sein Name aus dem Programm da. */
export function hatText(feld: string, namen: Protokollnamen = {}): boolean {
  const { eigenschaft } = zerlege(feld)
  return [feld, eigenschaft].some((k) => namen.felder?.[k] !== undefined || FELDER[k] !== undefined)
}

/** „Arbeitsgang 0010.RuestzeitMin“ → „Arbeitsgang 0010 · Rüstzeit tr“, „Zeile 120.SatzProzent“ → „Zeile 120 Gewinn · Satz“. */
export function feldname(feld: string, namen: Protokollnamen = {}): string {
  const eigen = namen.felder?.[feld]
  if (eigen) return eigen
  const ganz = FELDER[feld]
  if (ganz) return ganz.text
  const { teil, eigenschaft } = zerlege(feld)
  const text = namen.felder?.[eigenschaft] ?? FELDER[eigenschaft]?.text ?? worte(eigenschaft)
  if (teil === null) return text
  const zeile = /^Zeile (\S+)$/.exec(teil)?.[1]
  const name = zeile ? namen.zeilen?.[zeile]?.text : undefined
  // Kindzeilen („Arbeitsgang 0010“, „Einmalkosten Fräser 3.5 mm“) stehen wörtlich da, eigene Typen („Zuschlaege“) sind Eigenschaftsnamen.
  const vorn = name ? `${teil} ${name}` : teil.includes(' ') ? teil.replace(/^Terminhistorie /, 'Terminzusage ') : teil.split('.').map(worte).join(' · ')
  return `${vorn} · ${text}`
}

const ZAHL = /^-?\d+(\.\d+)?$/
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
const zahl = (wert: string) => formatNumber(Number(wert), 10).replace(/,?0+$/, '')

/** Wert einer Feldänderung: Zahlen mit Komma und Einheit, Kennwörter im Klartext, ohne Wert (Details, Passwort) „geändert“, leer „–“. */
export function protokollwert(a: AenderungFeld, seite: 'alt' | 'neu', namen: Protokollnamen = {}): string {
  const { eigenschaft } = zerlege(a.feld)
  if (a.alt === null && a.neu === null) return seite === 'alt' ? '' : eigenschaft === 'Schnappschuss' ? 'neu gerechnet' : 'geändert'
  const wert = a[seite]
  if (wert === null || wert === '') return '–'
  const info = FELDER[a.feld] ?? FELDER[eigenschaft]
  const eigen = namen.werte?.[eigenschaft]?.[wert]
  if (eigen) return eigen
  if (info?.werte) return wert.split(',').map((w) => info.werte?.[w.trim()] ?? w.trim()).join(', ')
  if (eigenschaft === 'Staffel') return staffelAusJson(wert) ?? wert
  if (eigenschaft === 'Basis') return BASIS_TEXT[wert as keyof typeof BASIS_TEXT] ?? wert.split(',').join(' + ')
  if (/^\d{4}-\d{2}-\d{2}$/.test(wert)) return formatDate(wert)
  if (/^\d{4}-\d{2}-\d{2}T\d{2}:/.test(wert)) return zeitpunkt(wert)
  if (ZAHL.test(wert) && info?.einheit === '€') return `${preiswert(Number(wert))}\u00A0€`
  if (ZAHL.test(wert)) return info?.einheit ? `${zahl(wert)}\u00A0${info.einheit}` : wert.replace('.', ',')
  // Eine interne ID sagt niemandem etwas: Eintrag gelöscht oder für diesen Benutzer nicht lesbar.
  return namen.ids?.[wert] ?? (UUID.test(wert) ? 'ohne Namen' : (WERTE[wert] ?? wert))
}

export interface Protokollzeile { feld: string; alt: string; neu: string }

/**
 * Anzeigezeilen einer Feldänderung. Übersteuerte Sätze werden je Schemazeile eine Zeile („Zeile 120 Gewinn: 12 % → 13,5 %“); leere
 * Felder neuer Kindzeilen aus älteren Einträgen entfallen (der Server schreibt sie nicht mehr).
 */
export function protokollzeilen(a: AenderungFeld, namen: Protokollnamen = {}): Protokollzeile[] {
  if (a.feld === 'Saetze') return satzzeilen(a, namen)
  const { teil, eigenschaft } = zerlege(a.feld)
  if (a.alt === null && a.neu === null && teil !== null && eigenschaft !== 'Detail') return []
  // Verweis auf eine interne Id, für die es keinen Namen gibt („Einteilung Id“): sagt niemandem etwas. Wer und wann steht vorn in der Zeile.
  if ((!hatText(a.feld, namen) && /Id$/.test(eigenschaft)) || (teil?.startsWith('Terminhistorie ') && ['Von', 'Am'].includes(eigenschaft))) return []
  return [{ feld: feldname(a.feld, namen), alt: protokollwert(a, 'alt', namen), neu: protokollwert(a, 'neu', namen) }]
}

const AUS_SCHEMA = 'aus dem Schema'

function satzzeilen(a: AenderungFeld, namen: Protokollnamen): Protokollzeile[] {
  const alt = lies(a.alt)
  const neu = lies(a.neu)
  if (!alt || !neu) return [{ feld: 'Sätze', alt: a.alt ?? '–', neu: a.neu ?? '–' }]
  return [...new Set([...alt.keys(), ...neu.keys()])]
    .filter((z) => alt.get(z) !== neu.get(z))
    .sort((x, y) => Number(x) - Number(y) || x.localeCompare(y))
    .map((z) => {
      const name = namen.zeilen?.[z]
      const text = (wert: string | undefined) => (wert === undefined ? AUS_SCHEMA : `${zahl(wert)}\u00A0${name?.einheit ?? '%'}`)
      return { feld: `Zeile ${z}${name ? ` ${name.text}` : ''}`, alt: text(alt.get(z)), neu: text(neu.get(z)) }
    })
}

/** Übersteuerte Sätze (JSON) je Zeile; null, wenn der Eintrag anders aufgebaut ist. */
function lies(json: string | null): Map<string, string> | null {
  if (json === null) return new Map()
  try {
    const liste = JSON.parse(json) as unknown
    if (!Array.isArray(liste)) return null
    const paare = liste.map((x): [string, string] | null => (x && typeof x === 'object' && 'zeile' in x && 'wert' in x ? [String(x.zeile), String(x.wert)] : null))
    return paare.every((p) => p !== null) ? new Map(paare) : null
  } catch {
    return null
  }
}

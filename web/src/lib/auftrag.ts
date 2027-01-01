// Aufträge (VA01–VA05): Typen, Aufrufe und reine Formularfunktionen. Preise, Termine und Summe rechnet nur der Server; die Seite schickt den Stand
// des Formulars an „rechnen“ und zeigt die Antwort. Ohne auftrag.preis.sehen fehlen die Preisfelder in jeder Antwort.
import { mitPosition, type Feldfehler, type Versandweg, type Zuschnittformular, type Zuschnittmasse } from './angebot'
import { anfrage, type Aenderung } from './api'
import { formatDate, formatTag, isoDate } from './datum'
import { feldwert, formatNumber, parseNumber, preiswert, zahlmeldung } from './format'
import { listenUrl, type Listenseite } from './listenseite'
import { alsFelder, ausFeldern, liesToleranz, TOLERANZ_HINWEIS, toleranzText } from './toleranz'

const A = '/api/auftrag/auftraege'
const get = <T,>(url: string, signal?: AbortSignal) => anfrage<T>('GET', url, undefined, signal)

export type Auftragsstatus = 'Erfasst' | 'Bestaetigt' | 'Teilgeliefert' | 'Geliefert' | 'Abgeschlossen' | 'Storniert'
export const AUFTRAGSSTATUS: Readonly<Record<Auftragsstatus, { text: string; tone: 'neutral' | 'information' | 'positive' | 'warning' | 'negative' }>> = {
  Erfasst: { text: 'erfasst', tone: 'information' },
  Bestaetigt: { text: 'bestätigt', tone: 'positive' },
  Teilgeliefert: { text: 'teilweise geliefert', tone: 'positive' },
  Geliefert: { text: 'geliefert', tone: 'positive' },
  Abgeschlossen: { text: 'abgeschlossen', tone: 'neutral' },
  Storniert: { text: 'storniert', tone: 'neutral' },
}
export type Wartestelle = 'Vertrieb' | 'Arbeitsvorbereitung' | 'Freigabe'
export const WARTESTELLE: Readonly<Record<Wartestelle, string>> = { Vertrieb: 'Vertrieb', Arbeitsvorbereitung: 'Arbeitsvorbereitung', Freigabe: 'Freigabe' }
/** Fertigteil: Artikel mit Zeichnung; ob ein Artikel eine hat, weiß der Server. */
export type Auftragsteilart = 'Fertigteil' | 'Artikel' | 'Zuschnitt' | 'Frei' | 'Einmalkosten' | 'Text'
export type Bestellart = 'Schriftlich' | 'Telefonisch'
export const BESTELLART: Readonly<Record<Bestellart, string>> = { Schriftlich: 'schriftlich', Telefonisch: 'am Telefon' }

/** Rahmen: vereinbarte Gesamtmenge ohne Termin; Abruf: Auftrag über einen Teil davon. */
export type Auftragsart = 'Auftrag' | 'Rahmen' | 'Abruf'
export type Rahmenstatus = 'Erfasst' | 'Bestaetigt' | 'Ausgeschoepft' | 'Abgelaufen' | 'Storniert'
export const RAHMENSTATUS: Readonly<Record<Rahmenstatus, { text: string; tone: 'neutral' | 'information' | 'positive' | 'warning' | 'negative' }>> = {
  Erfasst: { text: 'erfasst', tone: 'information' },
  Bestaetigt: { text: 'bestätigt', tone: 'positive' },
  Ausgeschoepft: { text: 'ausgeschöpft', tone: 'neutral' },
  Abgelaufen: { text: 'abgelaufen', tone: 'warning' },
  Storniert: { text: 'storniert', tone: 'neutral' },
}
export interface Restmenge { position: number; bezeichnung: string; menge: number; rest: number; einheitText: string }
export interface Rahmenposition { position: number; artikel: string | null; index: string | null; zeichnungsnummer: string | null; bezeichnung: string; menge: number; abgerufen: number; geliefert: number; rest: number; einheitText: string; mindestabruf: number | null; storniert: boolean }
export interface Abrufzeile { auftrag: string; position: number; abrufnummer: string | null; eingang: string; status: Auftragsstatus; menge: number; geliefert: number; einheitText: string; wunschtermin: string | null; termin: string | null; /** Warum er galt, obwohl er nicht passte; fehlt ohne das Recht auf Preise. */ abrufgrund?: string | null }
export interface Rahmenangaben {
  status: Rahmenstatus
  von: string
  bis: string
  /** Vorschlag für das neue Ende. */
  verlaengern: string
  laeuftAus: boolean
  mindermengeJeAbruf: boolean
  /** Warum gerade nichts abzurufen ist. */
  sperre: string | null
  positionen: Rahmenposition[]
  abrufe: Abrufzeile[]
}
export interface Abrufangaben {
  rahmen: string
  position: number
  abrufnummer: string | null
  abrufgrund?: string | null
  /** Vereinbart, von anderen abgerufen und was ohne diesen Abruf übrig ist. */
  menge: number
  andere: number
  rest: number
  einheitText: string
  mindestabruf: number | null
  von: string
  bis: string
  /** Warum der Abruf einen Grund braucht. */
  fragen: string[]
}
/** Eine Ware aus einem laufenden Rahmen. */
export interface Rahmenzeile { rahmen: string; position: number; partner: string; kunde: string; bestellnummer: string | null; artikel: string | null; index: string | null; zeichnungsnummer: string | null; bezeichnung: string; menge: number; rest: number; einheitText: string; laufzeitBis: string; status: Rahmenstatus; halt: boolean }

export interface AuftragZeile {
  nummer: string
  art: Auftragsart
  /** Nur bei einem Abruf. */
  rahmen: string | null
  /** Die nächsten drei nur bei einem Rahmen. */
  laufzeitBis: string | null
  rahmenstatus: Rahmenstatus | null
  reste: Restmenge[]
  kunde: string
  partner: string
  bestellnummer: string | null
  eingang: string
  status: Auftragsstatus
  wartetAuf: Wartestelle | null
  /** Frühester zugesagter Versandtag. */
  termin: string | null
  wunschtermin: string | null
  /** Spätester; `termine` zählt die verschiedenen. */
  terminBis: string | null
  termine: number
  wunschterminBis: string | null
  wunschtermine: number
  /** Je Position, wenn sie sich unterscheiden. */
  einzeltermine: Einzeltermin[]
  halt: boolean
  /** Es gibt eine offene Änderung. */
  aenderung: boolean
  positionen: number
  /** Positionen ohne zugesagten Termin. */
  offen: number
  netto?: number | null
  waehrung: string
  betreuer: string | null
  angebot: string | null
  geaendertAm: string
}
export interface Einzeltermin { position: number; bezeichnung: string; termin: string | null; wunschtermin: string | null; /** Nur bei mehreren Teillieferungen. */ menge: number | null }
export interface Einteilung {
  nummer: number
  menge: number
  wunschtermin: string | null
  bestaetigterTermin: string | null
  /** Aus Starttag und Lieferzeit; null, wenn er sich nicht rechnen lässt. */
  fruehester: string | null
  /** Vorbelegung der Zusage: der Wunsch, aber nie früher als möglich. */
  vorschlag: string | null
  hinweis: string | null
  /** Sagt der Vertrieb mit der Bestätigung zu. */
  selbst: boolean
  /** Hinweis der Arbeitsvorbereitung zum Termin, nur intern. */
  vermerk: string | null
  /** Frühere Zusage, die nicht mehr gilt. */
  hinfaellig: string | null
  zugesagtVon: string | null
  zugesagtAm: string | null
  version: number
  geliefert: number
  erledigt: boolean
}
export type Positionsstatus = 'Offen' | 'Bestaetigt' | 'Teilgeliefert' | 'Geliefert' | 'Berechnet' | 'Storniert'
export interface Auftragsposition extends Zuschnittmasse {
  id: string
  nummer: number
  art: Auftragsteilart
  /** Aus dem Angebot übernommen: Artikel, Maße und Menge stehen fest. */
  angebotsposition: number | null
  artikel: string | null
  index: string | null
  zeichnungsnummer: string | null
  kundenSachnummer: string | null
  bestellposition: string | null
  bezeichnung: string
  bezeichnungEn: string | null
  text: string | null
  menge: number
  einheit: string
  einheitText: string
  preis?: number | null
  preiseinheit?: number
  wert?: number | null
  /** Gefundener Preis aus Angebot, Vereinbarung oder Liste. */
  fundpreis?: number | null
  /** Positiv = unter dem gefundenen Preis. */
  abweichungProzent?: number | null
  vonHand?: boolean
  preisgrund?: string | null
  herkunft?: string | null
  keinPreis?: string | null
  preishinweise?: string[]
  kalkulation: number | null
  kalkulationsversion: number | null
  werkstoff: string | null
  oberflaeche: string | null
  gewichtKg: number | null
  dickentoleranzMinusMm?: number | null
  /** Nur an der Ware eines Rahmens. */
  mindestabruf: number | null
  lieferzeitAt: number | null
  /** Lieferzeit der Einstellungen (OVA1), wenn an der Position keine steht. */
  lieferzeitVorgabe: number | null
  beistellung: boolean
  materialeingang: string | null
  zeugnis: string | null
  zuPosition: number | null
  eigentumKunde: boolean | null
  /** Zeilen unter der Bezeichnung, wie sie in der Auftragsbestätigung stehen. */
  angaben: string[]
  status: Positionsstatus
  /** Die erste; mehr als eine gibt es nur bei Teillieferungen. */
  einteilung: Einteilung | null
  einteilungen: Einteilung[]
  halt: boolean
  haltgrund: string | null
  stornogrund: string | null
  /** Teil nach Zeichnung, dem sich hier ein Artikel zuordnen lässt. */
  ohneArtikel: boolean
  /** Zugeordnet, obwohl Zeichnung oder Werkstoff des Artikels andere sind. */
  artikelgrund: string | null
  artikelunterschiede: Artikelunterschied[]
  /** Der Artikel ist durch diesen ersetzt. */
  nachfolger: string | null
  klaerung: Klaerung[]
}
export type Klaerungsart = 'Beistellung' | 'Zeugnis' | 'Fremdleistung' | 'Erstmuster' | 'Rueckfrage' | 'Regenerat'
export const KLAERUNGSART: Readonly<Record<Klaerungsart, string>> = { Beistellung: 'Material des Kunden', Zeugnis: 'Zeugnis', Fremdleistung: 'Fremdleistung', Erstmuster: 'Erstmuster', Rueckfrage: 'Rückfrage', Regenerat: 'Regenerat' }
export interface Klaerung {
  art: Klaerungsart
  bei: Wartestelle
  erledigt: boolean
  tag: string | null
  menge: number | null
  tage: number | null
  vermerk: string | null
  antwort: string | null
  von: string | null
  am: string | null
  antwortVon: string | null
  antwortAm: string | null
  /** 0 = noch nicht bearbeitet. */
  version: number
}
export interface KlaerungEingabe { position: number; art: Klaerungsart; version: number; erledigt?: boolean; tag?: string | null; menge?: number | null; tage?: number | null; vermerk?: string | null; antwort?: string | null }
export type Abweichungsmerkmal = 'Preis' | 'Menge' | 'Zeichnung' | 'Index' | 'Werkstoff' | 'Oberflaeche' | 'Termin' | 'Zahlungsbedingung' | 'Lieferbedingung' | 'Sonstiges'
export const MERKMAL: Readonly<Record<Abweichungsmerkmal, string>> = {
  Preis: 'Preis', Menge: 'Menge', Zeichnung: 'Zeichnung', Index: 'Zeichnungsindex', Werkstoff: 'Werkstoff', Oberflaeche: 'Oberfläche', Termin: 'Termin', Zahlungsbedingung: 'Zahlungsbedingung', Lieferbedingung: 'Lieferbedingung', Sonstiges: 'Sonstiges',
}
export type Abweichungsentscheidung = 'Offen' | 'Uebernommen' | 'UnserWertBleibt' | 'Rueckfrage' | 'ZurKenntnis'
export const ENTSCHEIDUNG: Readonly<Record<Abweichungsentscheidung, string>> = { Offen: 'offen', Uebernommen: 'übernommen', UnserWertBleibt: 'unser Wert bleibt', Rueckfrage: 'beim Kunden nachgefragt', ZurKenntnis: 'gelesen' }
/** Gegenüber der Bestellung; `id` fehlt bei Terminen, die der Server aus Wunsch und Zusage ermittelt. */
export interface Abweichung {
  id: string | null
  position: number | null
  merkmal: Abweichungsmerkmal
  lautBestellung: string | null
  unserWert: string | null
  lautZahl: number | null
  lautJe: number
  unserZahl: number | null
  unserJe: number
  einheit: string | null
  lautTag: string | null
  unserTag: string | null
  betragsdifferenz?: number | null
  /** Positiv = der Kunde nennt mehr. */
  prozentDifferenz?: number | null
  entscheidung: Abweichungsentscheidung
  abweichungsgrund?: string | null
  von: string | null
  am: string | null
}
export interface AbweichungEingabe { position: number | null; merkmal: Abweichungsmerkmal; laut?: string | null; zahl?: number | null; je?: number | null; entscheidung: Abweichungsentscheidung; grund?: string | null }
export interface Artikelunterschied { merkmal: 'Zeichnung' | 'Werkstoff'; bestellt: string; artikel: string | null }
export interface Artikelvorschlag { nummer: string; bezeichnung: string; zeichnungsnummer: string | null; index: string | null; werkstoff: string | null; status: string; unterschiede: Artikelunterschied[] }
/** Was vor der Bestätigung fehlt und wer es erledigt. */
export interface OffenerPunkt { bei: Wartestelle; text: string; position: number | null; feld: string | null; sprungziel: string | null }
export interface Belegverweis { dokument: string; version: number; demobeleg: boolean }
export interface Bestaetigung {
  nummer: number
  art: string
  datum: string
  ausgegebenVon: string
  ausgegebenAm: string
  freigabeVon: string | null
  versandweg: Versandweg | null
  versandempfaenger?: string | null
  versendetVon: string | null
  versendetAm: string | null
  beleg?: Belegverweis | null
  /** Was diese Version gegenüber der vorigen ändert. */
  aenderungen: Aenderungszeile[]
}
export type Aenderungsmerkmal = 'NeuePosition' | 'Storno' | 'Artikel' | 'Index' | 'Menge' | 'Termin' | 'Preis' | 'Zuschlag' | 'Laufzeit' | 'Netto'
/** Ein Wert im Vergleich; gefüllt ist, was zum Merkmal gehört. */
export interface Aenderungswert { text?: string | null; betrag?: number | null; je?: number | null; menge?: number | null; einheit?: string | null; tag?: string | null; teile?: { menge: number; tag: string | null }[] | null }
export interface Aenderungszeile { position: number | null; merkmal: Aenderungsmerkmal; bezeichnung: string | null; alt: Aenderungswert | null; neu: Aenderungswert | null }
export type Stornogrund = 'BedarfEntfallen' | 'Termin' | 'Preis' | 'Fehlbestellung' | 'Sonstiges'
export interface AenderungPosition { position: Auftragsposition; neu: boolean; preisBleibt?: boolean | null; /** Zur neuen Menge gehört ein anderer Preis. */ preisfrage?: boolean; vonHand?: boolean; storno: Stornogrund | null }
/** Offener Änderungsantrag; `nummer` 0 = nur gerechnet. */
export interface Auftragsaenderung {
  nummer: number
  ausloeser: 'Kunde' | 'Wir'
  grund?: string | null
  von: string
  am: string | null
  wartetAuf: Wartestelle | null
  /** Die Arbeitsvorbereitung wird gefragt. */
  brauchtStand: boolean
  fertigungsstand: string | null
  /** Neues Ende der Laufzeit eines Rahmens. */
  laufzeitBis?: string | null
  standVon: string | null
  standAm: string | null
  storno: boolean
  positionen: AenderungPosition[]
  vergleich: Aenderungszeile[]
  netto?: number | null
  freigabepflichtig: boolean
  freigabegruende?: string[]
  darfFreigeben: boolean
  freigabeVon: string | null
  freigabeAm: string | null
  offen: OffenerPunkt[]
  hinweise: string[]
  darfBestaetigen: boolean
}
export interface Lieferung { id: string; position: number; einteilung: number; menge: number; datum: string; lieferschein: string; vermerk: string | null; von: string; am: string; zurueckgenommen: boolean; ruecknahmegrund: string | null; ruecknehmbar: boolean }
export interface Terminwechsel { position: number; einteilung: number; art: 'Wunsch' | 'Bestaetigt'; alt: string | null; neu: string | null; grund: string | null; von: string; am: string }
export type Pruefanlass = 'Artikelsperre' | 'Kundensperre' | 'Vorgabe'
export interface Pruefzeile { auftrag: string; kunde: string; partner: string; position: number; bezeichnung: string; artikel: string | null; index: string | null; termin: string | null; anlass: Pruefanlass; merkmal: string; text: string; seit: string | null }
/** In einer Rückfrage zugesagter Termin; gültig wird er erst, wenn ihn jemand mit Recht übernimmt. */
export interface Terminvorschlag { rueckfrage: string; termin: string; von: string; am: string; /** Ein anderer Tag als gewünscht, keine Zusage. */ gegenvorschlag: boolean }
export const vorschlagstitel = (v: Terminvorschlag): string => `${v.gegenvorschlag ? 'Gegenvorschlag:' : 'Zugesagt zum'} ${formatDate(v.termin)}, noch nicht übernommen.`

export interface Auftrag {
  nummer: string
  terminvorschlaege?: Terminvorschlag[]
  art: Auftragsart
  rahmen: Rahmenangaben | null
  abruf: Abrufangaben | null
  status: Auftragsstatus
  wartetAuf: Wartestelle | null
  partner: string
  kunde: string
  angebot: string | null
  angebotsversion: number | null
  bestellart: Bestellart
  bestellnummer: string | null
  doppelgrund: string | null
  bestelldatum: string
  /** Stichtag der Preise. */
  eingang: string
  besteller?: string | null
  /** Bestellung, die schon am Angebot liegt. */
  bestellung: Belegverweis | null
  betreuer: string | null
  sprache: 'de' | 'en'
  waehrung: string
  rechnungsanschrift: string
  lieferanschrift: string | null
  ansprechpartner?: string | null
  ansprechpartnerEMail?: string | null
  zahlungsbedingung?: string | null
  /** Bedingung des Kunden zum Vergleich; eine andere braucht eine Freigabe. */
  zahlungsvorgabe?: string | null
  lieferbedingung: string | null
  lieferungsvorgabe?: string | null
  /** Warum ein Eingang stimmt, durch den ein abgelaufenes Angebot wieder gilt. */
  eingangsgrund?: string | null
  /** Welches Angebot nur wegen des früheren Eingangs gilt. */
  altangebot?: string | null
  /** Wer die Freigabegrenzen zuletzt geändert hat; nur für den, der freigeben darf. */
  grenzenstand?: { von: string; am: string } | null
  kopftext: string | null
  kopftextEigen: boolean
  fusstext: string | null
  fusstextEigen: boolean
  positionen: Auftragsposition[]
  zuschlaege?: { text: string; betrag: number; position: number | null }[]
  /** In der Summe steckt ein Mindermengenzuschlag, den der Benutzer nicht sehen darf. */
  zuschlaegeVerdeckt: boolean
  warenwert?: number | null
  netto?: number | null
  steuersatz: number | null
  steuer?: number | null
  endbetrag?: number | null
  freigabepflichtig: boolean
  freigabegruende?: string[]
  darfFreigeben: boolean
  freigabeVon: string | null
  freigabeAm: string | null
  rueckgabeVon: string | null
  rueckgabeAm: string | null
  rueckgabegrund?: string | null
  abweichungen: Abweichung[]
  /** „Bestellung entspricht“, solange sich seither nichts geändert hat. */
  abgleichVon: string | null
  abgleichAm: string | null
  offen: OffenerPunkt[]
  hinweise: string[]
  bestaetigungen: Bestaetigung[]
  belegfaehig: boolean
  halt: boolean
  haltgrund: string | null
  aenderung: Auftragsaenderung | null
  lieferungen: Lieferung[]
  /** Der jüngste Wechsel zuerst. */
  terminhistorie: Terminwechsel[]
  pruefung: Pruefzeile[]
  /** Kundenvorgabe „keine Teillieferung“. */
  keineTeillieferung: boolean
  erstelltVon: string
  geaendertAm: string
  version: number
}
export interface Einheit { kennung: string; text: string; nachkommastellen: number }
/** Bestellung zu einem Angebot, noch ohne Auftrag. */
export interface Angebotsannahme { nummer: string; /** Nummer der Bestellung zum Angebot, 1 = die erste. */ bestellung: number; version: number; partner: string | null; kunde: string; bestellnummer: string | null; bestelldatum: string | null }
export interface Angebotsstandort { nummer: string; version: number; angenommen: boolean; stand: string; kunde: string; auftrag: string | null; bestellungen?: { nummer: number; bestellnummer: string | null; bestelldatum: string; auftrag: string | null }[] }
export interface Bestellnummertreffer { auftrag: string; bestelldatum: string; status: Auftragsstatus; /** Worin ein anderer Abruf desselben Rahmens gleich ist. */ gleich?: 'Abrufnummer' | 'MengeUndTermin' | null }
export interface Wochenlast { woche: number; montag: string; termine: number }
export interface Auftragseinstellung {
  lieferzeitZuschnitt: number | null
  lieferzeitArtikel: number | null
  lieferzeitFertigteil: number | null
  selbstZuschnitt: boolean
  selbstArtikel: boolean
  endbetragAusweisen: boolean
  steuersatz: number
  /** Fehlen ohne das Recht auf Preise. */
  freigabeProzent?: number
  freigabeFreiEuro?: number
  version: number
}
export interface PositionEingabe extends Zuschnittmasse {
  id: string | null
  art: Auftragsteilart
  artikel: string | null
  artikelgrund: string | null
  index: string | null
  bezeichnung: string | null
  bezeichnungEn: string | null
  zeichnungsnummer: string | null
  kundenSachnummer: string | null
  bestellposition: string | null
  text: string | null
  menge: number | null
  einheit: string | null
  vonHand: boolean
  preis: number | null
  preiseinheit: number | null
  preisgrund: string | null
  werkstoff: string | null
  oberflaeche: string | null
  gewichtKg: number | null
  dickentoleranzMinusMm?: number | null
  lieferzeitAt: number | null
  beistellung: boolean
  zeugnis: string | null
  wunschtermin: string | null
  einteilungen?: EinteilungEingabe[]
  mindestabruf?: number | null
}
export interface EinteilungEingabe { nummer: number | null; menge: number | null; wunschtermin: string | null }
export interface AuftragEingabe {
  version: number
  partner: string | null
  bestellart: Bestellart
  bestellnummer: string | null
  bestelldatum: string | null
  eingang: string | null
  besteller: string | null
  doppelgrund: string | null
  rechnungsanschrift: string
  lieferanschrift: string | null
  ansprechpartner: string | null
  ansprechpartnerEMail: string | null
  zahlungsbedingung: string | null
  lieferbedingung: string | null
  eingangsgrund: string | null
  kopftext: string | null
  fusstext: string | null
  /** Früherer Auftrag, aus dem Positionen übernommen sind. */
  vorlage?: string
  art?: Auftragsart
  laufzeitVon?: string | null
  laufzeitBis?: string | null
  mindermengeJeAbruf?: boolean
  rahmen?: string
  rahmenposition?: number
  abrufnummer?: string | null
  abrufgrund?: string | null
  positionen: PositionEingabe[]
}
export interface Terminzusage { position: number; version: number; termin: string | null; materialeingang: string | null; grund: string | null; einteilung?: number }

export interface Auftragsfilter { art?: Auftragsart; suche?: string; status?: string; wartetAuf?: string; meine?: string; kunde?: string; von?: string; bis?: string; sortierung?: string; seite?: number; groesse?: number }
export const auftraegeUrl = (f: Auftragsfilter): string => listenUrl(A, { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getAuftraege = (f: Auftragsfilter, signal?: AbortSignal) => get<Listenseite<AuftragZeile>>(auftraegeUrl(f), signal)
/** „01.02. – 15.02.2027 (2 Termine)“; ein einziger Termin steht allein da. */
export function terminspanne(von: string | null, bis: string | null, termine: number): string {
  if (!von) return '–'
  if (!bis || bis === von) return formatDate(von)
  return `${von.slice(0, 4) === bis.slice(0, 4) ? formatDate(von).slice(0, 6) : formatDate(von)} – ${formatDate(bis)} (${termine} Termine)`
}
/** Die Arbeitsvorbereitung: Für sie zählt, was auf einen Termin wartet. */
export const sagtNurZu = (darf: (recht: string) => boolean): boolean => darf('auftrag.termin.zusagen') && !darf('auftrag.auftrag.aendern')
export const getAuftrag = (nummer: string, signal?: AbortSignal) => get<Auftrag>(`${A}/${encodeURIComponent(nummer)}`, signal)
export const getAuftragsstamm = (signal?: AbortSignal) => get<{ einheiten: Einheit[] }>('/api/auftrag/stamm', signal)
export const getAngebotsannahmen = (signal?: AbortSignal) => get<Angebotsannahme[]>('/api/auftrag/angebote', signal)
export const getAngebotsstandort = (angebot: string, signal?: AbortSignal) => get<Angebotsstandort>(`/api/auftrag/angebote/${encodeURIComponent(angebot)}`, signal)
/** Was einen Abruf von den anderen seines Rahmens unterscheidet. */
export interface Abrufvergleich { rahmen: string; rahmenposition: number; abrufnummer: string; menge: number | null; tag: string }
export const getBestellnummer = (partner: string, nummer: string, auftrag: string | null, signal?: AbortSignal, abruf?: Abrufvergleich) =>
  get<Bestellnummertreffer[]>(listenUrl('/api/auftrag/bestellnummer', { partner, nummer, auftrag: auftrag ?? undefined, ...(abruf ? { ...abruf, menge: abruf.menge ?? undefined } : {}) }), signal)
/** Was sich gerade abrufen lässt, je Ware eine Zeile; ohne Kunde alle. */
export const getLaufendeRahmen = (partner?: string, signal?: AbortSignal) => get<Rahmenzeile[]>(listenUrl('/api/auftrag/rahmen', { partner }), signal)
/** Neues Ende der Laufzeit, gleich mit der nächsten Fassung der Auftragsbestätigung. */
export const verlaengereRahmen = (a: Satz, bis: string) => aktion(a, 'verlaengern', { bis })
/** „350 von 1.200 Stk“ */
export const restText = (r: Pick<Restmenge, 'rest' | 'menge' | 'einheitText'>): string => `${mengenzahl(r.rest)} von ${mengenzahl(r.menge)}\u00A0${r.einheitText}`
const MENGENZAHL = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 6 })
export const mengenzahl = (n: number): string => MENGENZAHL.format(n)
export const getTerminlast = (signal?: AbortSignal) => get<Wochenlast[]>('/api/auftrag/terminlast', signal)
export const createAusAngebot = (angebot: string, doppelgrund: string | null, angebotsbestellung?: number, rahmen = false) => anfrage<Auftrag>('POST', A, { angebot, doppelgrund, angebotsbestellung, ...(rahmen ? { art: 'Rahmen' } : {}) })
export const createAuftrag = (e: AuftragEingabe) => anfrage<Auftrag>('POST', A, e)
/** Neuer Auftrag, wie er wäre: Kundendaten, Preise, früheste Termine. */
export const rechneNeu = (e: Partial<AuftragEingabe>, signal?: AbortSignal) => anfrage<Auftrag>('POST', `${A}/rechnen`, e, signal)
/** Neuer Abruf, noch ohne Menge; die Position ist nur bei mehreren Waren nötig. */
export const rechneAbruf = (rahmen: string, rahmenposition?: number, signal?: AbortSignal) => anfrage<Auftrag>('POST', `${A}/rechnen`, { rahmen, rahmenposition, positionen: [{ menge: null }] }, signal)
export type Satz = Pick<Auftrag, 'nummer' | 'version'>
export const aktion = (a: Satz, name: string, mehr: object = {}) => anfrage<Auftrag>('POST', `${A}/${a.nummer}/${name}`, { version: a.version, ...mehr })
export const updateAuftrag = (a: Satz, e: AuftragEingabe) => anfrage<Auftrag>('PUT', `${A}/${a.nummer}`, e)
export const rechne = (a: Satz, e: AuftragEingabe, signal?: AbortSignal) => anfrage<Auftrag>('POST', `${A}/${a.nummer}/rechnen`, e, signal)
export const deleteAuftrag = (a: Satz) => anfrage<void>('DELETE', `${A}/${a.nummer}?version=${a.version}`)
export const sageTermineZu = (a: Satz, zusagen: Terminzusage[], rueckfrage?: string) => anfrage<Auftrag>('POST', `${A}/${a.nummer}/termine`, { zusagen, ...(rueckfrage ? { rueckfrage } : {}) })
export const verwirfVorschlag = (a: Pick<Satz, 'nummer'>, rueckfrage: string) => anfrage<Auftrag>('POST', `${A}/${a.nummer}/terminvorschlaege/${encodeURIComponent(rueckfrage)}/verwerfen`, {})
export const gibFrei = (a: Satz) => aktion(a, 'freigeben')
export const gibZurueck = (a: Satz, grund: string) => aktion(a, 'freigabe/zurueck', { grund })
export const legeErneutVor = (a: Satz) => aktion(a, 'freigabe/vorlegen')
export const haltAbweichungFest = (a: Satz, e: AbweichungEingabe) => aktion(a, 'abweichungen', e)
export const entferneAbweichung = (a: Satz, id: string) => anfrage<Auftrag>('DELETE', `${A}/${a.nummer}/abweichungen/${id}?version=${a.version}`)
/** Ein Klärungspunkt hat seinen eigenen Stand (`e.version`); der des Auftrags bleibt. */
export const klaere = (a: Satz, e: KlaerungEingabe) => anfrage<Auftrag>('POST', `${A}/${a.nummer}/klaerung`, e)
export const getArtikelvorschlaege = (nummer: string, position: number, artikel?: string, signal?: AbortSignal) =>
  get<Artikelvorschlag[]>(`${A}/${encodeURIComponent(nummer)}/artikelvorschlaege?${new URLSearchParams({ position: String(position), ...(artikel ? { artikel } : {}) }).toString()}`, signal)
export const ordneArtikelZu = (a: Satz, position: number, artikel: string, grund: string | null) => aktion(a, 'artikel', { position, artikel, grund })
/** Wer bestätigt, hält fest: Die Bestellung entspricht dem Auftrag, bis auf die gezeigten Abweichungen. Mit den Terminen, die auf dem Bildschirm standen: Hat die Arbeitsvorbereitung inzwischen etwas geändert, lehnt der Server ab. */
export const bestaetigeAuftrag = (a: Auftrag) => aktion(a, 'bestaetigen', { entspricht: true, termine: a.positionen.flatMap((p) => teileVon(p).map((t) => ({ position: p.nummer, version: t.version, ...(t.nummer > 1 ? { einteilung: t.nummer } : {}) }))) })
export const meldeVersand = (a: Satz, weg: Versandweg, empfaenger: string) => aktion(a, 'versendet', { weg, empfaenger })
export const vorschauUrl = (a: Satz) => `${A}/${a.nummer}/vorschau?stand=${a.version}`
export const getAuftragAenderungen = (nummer: string, signal?: AbortSignal) => get<Aenderung[]>(`${A}/${encodeURIComponent(nummer)}/aenderungen`, signal)
export const getAuftragseinstellung = (signal?: AbortSignal) => get<Auftragseinstellung>('/api/auftrag/einstellung', signal)
export const updateAuftragseinstellung = (e: Auftragseinstellung) => anfrage<Auftragseinstellung>('PUT', '/api/auftrag/einstellung', e)
export const auftragsbezug = (nummer: string) => ({ modul: 'auftrag', objektart: 'Auftrag', schluessel: nummer })

// ---------- Teillieferungen ----------

/** Eine Teillieferung im Formular. Eine steht ohne eigene Menge da und trägt den Rest: So stimmt die Summe immer. */
export interface Teilform { nummer: number | null; menge: string; wunschtermin: string; geliefert: number; erledigt: boolean }
export const teileVon = (p: Pick<Auftragsposition, 'einteilung' | 'einteilungen'>): Einteilung[] => (p.einteilungen.length > 0 ? p.einteilungen : p.einteilung ? [p.einteilung] : [])
export const istGeteilt = (teile: readonly Teilform[] | null): boolean => teile !== null && teile.length > 1
/** Diese Teillieferung trägt den Rest: die letzte, die noch nicht geliefert ist. */
export const restStelle = (teile: readonly Teilform[]): number => teile.findLastIndex((t) => !t.erledigt)
/** Was für den Rest bleibt; NaN, solange eine Menge fehlt. */
export function restmenge(gesamt: string, teile: readonly Teilform[]): number {
  const rest = restStelle(teile)
  const summe = teile.reduce((s, t, i) => (i === rest ? s : s + (t.menge.trim() ? parseNumber(t.menge) : NaN)), 0)
  return Math.round(((gesamt.trim() ? parseNumber(gesamt) : NaN) - summe) * 1e6) / 1e6
}
export const teileAus = (p: Auftragsposition): Teilform[] | null => (p.einteilungen.length > 1 ? p.einteilungen.map((t) => ({ nummer: t.nummer, menge: feldwert(t.menge), wunschtermin: t.wunschtermin ?? '', geliefert: t.geliefert, erledigt: t.erledigt })) : null)
/** Eine Teillieferung mehr; sie trägt den Rest, die bisher letzte bekommt ein Feld für ihre Menge. */
export function teileAuf(teile: readonly Teilform[] | null, wunschtermin: string, ersteNummer: number | null): Teilform[] {
  const bisher = teile?.length ? teile : [{ nummer: ersteNummer, menge: '', wunschtermin, geliefert: 0, erledigt: false }]
  const rest = restStelle(bisher)
  return [...bisher.map((t, i) => (i === rest ? { ...t, menge: '' } : t)), { nummer: null, menge: '', wunschtermin: '', geliefert: 0, erledigt: false }]
}
/** Eingabe für den Server und was daran fehlt. */
export function teileEingabe(gesamt: string, teile: readonly Teilform[]): { einteilungen: EinteilungEingabe[]; fehler: string | null } {
  const [rest, bleibt] = [restStelle(teile), restmenge(gesamt, teile)]
  return {
    einteilungen: teile.map((t, i) => ({ nummer: t.nummer, menge: i === rest ? bleibt : parseNumber(t.menge), wunschtermin: t.wunschtermin || null })),
    fehler: Number.isNaN(bleibt) ? 'Bitte jede Menge der Teillieferungen als Zahl eintragen.' : bleibt <= 0 ? 'Für die letzte Teillieferung bleibt nichts übrig. Bitte die Mengen prüfen.' : null,
  }
}

// ---------- Formular ----------

export interface PositionFormular extends Zuschnittformular {
  key: number
  id: string | null
  art: Auftragsteilart
  nummer: number | null
  /** Aus dem Angebot: Ware und Menge stehen fest. */
  fest: boolean
  /** Ware eines Abrufs: Nur Menge, Termin und Texte gehören ihm selbst. */
  ausRahmen: boolean
  mindestabruf: string
  artikel: string
  artikelgrund: string
  index: string
  bezeichnung: string
  bezeichnungEn: string
  zeichnungsnummer: string
  kundenSachnummer: string
  bestellposition: string
  text: string
  menge: string
  einheit: string
  preiseinheit: string
  /** Preis von Hand; null = der gefundene. */
  preis: string | null
  preisgrund: string
  werkstoff: string
  oberflaeche: string
  gewichtKg: string
  lieferzeitAt: string
  beistellung: boolean
  zeugnis: string
  wunschtermin: string
  /** Teillieferungen; null = keine eingetragen. */
  teile: Teilform[] | null
  /** Neue Position: Fingerabdruck beim Anlegen, damit jede Eingabe auffällt; sonst leer. */
  ausgang: string
}
export interface AuftragFormular {
  bestellart: Bestellart
  bestellnummer: string
  bestelldatum: string
  eingang: string
  besteller: string
  doppelgrund: string
  rechnungsanschrift: string
  lieferanschrift: string
  ansprechpartner: string
  ansprechpartnerEMail: string
  zahlungsbedingung: string
  lieferbedingung: string
  eingangsgrund: string
  /** null = Vorgabetext des Textbausteins. */
  kopftext: string | null
  fusstext: string | null
  art: Auftragsart
  laufzeitVon: string
  laufzeitBis: string
  mindermengeJeAbruf: boolean
  /** Rahmen und Position eines Abrufs. */
  rahmen: string
  rahmenposition: number
  abrufnummer: string
  abrufgrund: string
  positionen: PositionFormular[]
}
export const LEERES_FORMULAR: AuftragFormular = {
  bestellart: 'Schriftlich', bestellnummer: '', bestelldatum: '', eingang: '', besteller: '', doppelgrund: '', rechnungsanschrift: '', lieferanschrift: '', ansprechpartner: '', ansprechpartnerEMail: '', zahlungsbedingung: '', lieferbedingung: '', eingangsgrund: '',
  kopftext: null, fusstext: null, art: 'Auftrag', laufzeitVon: '', laufzeitBis: '', mindermengeJeAbruf: false, rahmen: '', rahmenposition: 0, abrufnummer: '', abrufgrund: '', positionen: [],
}

let naechster = 1
const MASSE = ['laengeMm', 'breiteMm', 'staerkeMm', 'ausgangsdickeMm', 'masstoleranzMm'] as const
const MATERIAL = ['sorte', 'farbe', 'rezyklat', 'kante'] as const
const OHNE_MASSE: Zuschnittformular = { sorte: '', farbe: '', rezyklat: '', kante: '', laengeMm: '', breiteMm: '', staerkeMm: '', ausgangsdickeMm: '', dickentoleranzMm: '', masstoleranzMm: '' }
const abdruck = (p: PositionFormular): string => JSON.stringify(p, (feld, wert: unknown) => (['key', 'id', 'nummer', 'ausgang'].includes(feld) ? undefined : typeof wert === 'string' ? wert.trim() : wert))
const alsNeu = (p: PositionFormular): PositionFormular => ({ ...p, ausgang: abdruck(p) })
export type NeueArt = 'Artikel' | 'Zuschnitt' | 'Frei' | 'Text'

/** Neue Position hinter `voriger`: Der Wunschtermin gilt meist für die ganze Bestellung, das Material eines Zuschnitts meist auch für den nächsten. */
export function neuePosition(art: NeueArt, vorige: readonly PositionFormular[] = []): PositionFormular {
  const wunschtermin = art === 'Text' ? '' : (vorige.findLast((p) => p.wunschtermin)?.wunschtermin ?? '')
  const platte = art === 'Zuschnitt' ? vorige.findLast((p) => p.art === 'Zuschnitt') : undefined
  return alsNeu({
    ausgang: '', ...OHNE_MASSE, key: naechster++, id: null, art, nummer: null, fest: false, ausRahmen: false, mindestabruf: '', artikel: '', artikelgrund: '', index: '', bezeichnung: '', bezeichnungEn: '', zeichnungsnummer: '', kundenSachnummer: '', bestellposition: '', text: '', menge: '', einheit: 'STK',
    preiseinheit: '', preis: null, preisgrund: '', werkstoff: '', oberflaeche: '', gewichtKg: '', lieferzeitAt: '', beistellung: false, zeugnis: '', wunschtermin, teile: null,
    ...(platte ? { werkstoff: platte.werkstoff, sorte: platte.sorte, farbe: platte.farbe, staerkeMm: platte.staerkeMm, oberflaeche: platte.oberflaeche } : {}),
  })
}
/** Positionen, die Ware liefern: Sie haben Menge und Termin. */
export const liefert = (art: Auftragsteilart): boolean => art !== 'Text' && art !== 'Einmalkosten'

export const formularAus = (a: Auftrag): AuftragFormular => ({
  bestellart: a.bestellart, bestellnummer: a.bestellnummer ?? '', bestelldatum: a.bestelldatum, eingang: a.eingang, besteller: a.besteller ?? '', doppelgrund: a.doppelgrund ?? '', rechnungsanschrift: a.rechnungsanschrift, lieferanschrift: a.lieferanschrift ?? '',
  ansprechpartner: a.ansprechpartner ?? '', ansprechpartnerEMail: a.ansprechpartnerEMail ?? '', zahlungsbedingung: a.zahlungsbedingung ?? '', lieferbedingung: a.lieferbedingung ?? '', eingangsgrund: a.eingangsgrund ?? '',
  kopftext: a.kopftextEigen ? (a.kopftext ?? '') : null, fusstext: a.fusstextEigen ? (a.fusstext ?? '') : null,
  art: a.art, laufzeitVon: a.rahmen?.von ?? '', laufzeitBis: a.rahmen?.bis ?? '', mindermengeJeAbruf: a.rahmen?.mindermengeJeAbruf ?? false, rahmen: a.abruf?.rahmen ?? '', rahmenposition: a.abruf?.position ?? 0, abrufnummer: a.abruf?.abrufnummer ?? '', abrufgrund: a.abruf?.abrufgrund ?? '',
  positionen: a.positionen.map((p) => ({
    ausgang: '', key: naechster++, id: p.id, art: p.art, nummer: p.nummer, fest: p.angebotsposition !== null || (a.art === 'Abruf' && liefert(p.art)), ausRahmen: a.art === 'Abruf' && liefert(p.art), mindestabruf: feldwert(p.mindestabruf), ...OHNE_MASSE, ...Object.fromEntries([...MASSE.map((m) => [m, feldwert(p[m])]), ...MATERIAL.map((m) => [m, p[m] ?? ''])]),
    dickentoleranzMm: ((t) => (t ? toleranzText(t) : ''))(ausFeldern(p.dickentoleranzMm, p.dickentoleranzMinusMm)), artikel: p.artikel ?? '', artikelgrund: p.artikelgrund ?? '', index: p.index ?? '', bezeichnung: p.bezeichnung, bezeichnungEn: p.bezeichnungEn ?? '',
    zeichnungsnummer: p.zeichnungsnummer ?? '', kundenSachnummer: p.kundenSachnummer ?? '', bestellposition: p.bestellposition ?? '', text: p.text ?? '', menge: p.art === 'Text' ? '' : feldwert(p.menge), einheit: p.einheit,
    preiseinheit: p.preiseinheit === undefined ? '' : String(p.preiseinheit), preis: p.vonHand ? preiswert(p.preis) : null, preisgrund: p.preisgrund ?? '', werkstoff: p.werkstoff ?? '', oberflaeche: p.oberflaeche ?? '', gewichtKg: feldwert(p.gewichtKg),
    lieferzeitAt: feldwert(p.lieferzeitAt), beistellung: p.beistellung, zeugnis: p.zeugnis ?? '', wunschtermin: p.einteilung?.wunschtermin ?? '', teile: teileAus(p),
  })),
})

/** Neuer Abruf: Die Ware steht fest, die Menge fehlt noch. */
export const abrufformular = (a: Auftrag): AuftragFormular => { const f = formularAus(a); return { ...f, positionen: f.positionen.map((p) => (p.ausRahmen ? { ...p, id: null, menge: '' } : p)) } }

const text = (t: string) => t.trim() || null
/** Neue Position ohne jede Eingabe: Sie steht noch da, wie sie angelegt wurde, und zählt nicht. */
const unberuehrt = (p: PositionFormular) => p.id === null && !p.ausRahmen && abdruck(p) === p.ausgang
/** Neue Position, der noch eine Pflichtangabe fehlt: Beim Tippen wird sie nicht gerechnet und nicht bemängelt. */
export const unfertig = (p: PositionFormular): boolean =>
  p.id === null && !p.ausRahmen && p.art !== 'Text' && (!p.menge.trim() || (p.art === 'Artikel' && !p.artikel.trim()) || (p.art === 'Frei' && !p.bezeichnung.trim()) || (p.art === 'Zuschnitt' && ![p.werkstoff, p.laengeMm, p.breiteMm, p.staerkeMm || p.ausgangsdickeMm].every((t) => t.trim())))

/** Eingabe für den Server; hier fällt nur auf, was keine Zahl ist. `plaetze` ordnet die gesendeten Positionen denen des Formulars zu (unberührte neue fehlen, beim Rechnen auch unfertige). */
export function formularZuEingabe(f: AuftragFormular, version: number, partner: string | null, nurFertige = false): { eingabe: AuftragEingabe; fehler: Feldfehler; plaetze: number[] } {
  const fehler: Feldfehler = {}
  const zahl = (wert: string | null, feld: string): number | null => {
    if (!wert?.trim()) return null
    const n = parseNumber(wert)
    if (Number.isNaN(n)) fehler[feld] = zahlmeldung(wert, `„${wert.trim()}“ ist keine Zahl.`)
    return Number.isNaN(n) ? null : n
  }
  const toleranz = (wert: string, feld: string) => {
    const t = liesToleranz(wert)
    if (wert.trim() && !t) fehler[feld] = zahlmeldung(wert, TOLERANZ_HINWEIS)
    return alsFelder(t)
  }
  const plaetze = f.positionen.flatMap((p, i) => (unberuehrt(p) || (nurFertige && unfertig(p)) ? [] : [i]))
  const positionen = plaetze.map((i): PositionEingabe => {
    const p = f.positionen[i] as PositionFormular
    const o = `positionen[${i}]`
    // Im neuen Abruf heißt fehlend „wie im Rahmen“; wer einen Text leert, will ihn leer.
    const ausRahmen = p.ausRahmen && p.id === null ? (t: string) => t.trim() : text
    const teile = p.teile && istGeteilt(p.teile) ? teileEingabe(p.menge, p.teile) : null
    if (teile?.fehler) fehler[`${o}.einteilungen`] = teile.fehler
    return {
      id: p.id, art: p.art, artikel: text(p.artikel), artikelgrund: text(p.artikelgrund), index: text(p.index), bezeichnung: text(p.bezeichnung), bezeichnungEn: text(p.bezeichnungEn), zeichnungsnummer: text(p.zeichnungsnummer), kundenSachnummer: text(p.kundenSachnummer),
      bestellposition: ausRahmen(p.bestellposition), text: ausRahmen(p.text), menge: zahl(p.menge, `${o}.menge`), einheit: text(p.einheit), vonHand: p.preis !== null, preis: zahl(p.preis, `${o}.preis`), preiseinheit: p.preiseinheit ? Number(p.preiseinheit) : null,
      preisgrund: text(p.preisgrund), werkstoff: text(p.werkstoff), oberflaeche: text(p.oberflaeche), gewichtKg: zahl(p.gewichtKg, `${o}.gewichtKg`), sorte: text(p.sorte), farbe: text(p.farbe), rezyklat: text(p.rezyklat), kante: text(p.kante),
      laengeMm: zahl(p.laengeMm, `${o}.laengeMm`), breiteMm: zahl(p.breiteMm, `${o}.breiteMm`), staerkeMm: zahl(p.staerkeMm, `${o}.staerkeMm`), ausgangsdickeMm: zahl(p.ausgangsdickeMm, `${o}.ausgangsdickeMm`),
      ...toleranz(p.dickentoleranzMm, `${o}.dickentoleranzMm`), masstoleranzMm: zahl(p.masstoleranzMm, `${o}.masstoleranzMm`), lieferzeitAt: zahl(p.lieferzeitAt, `${o}.lieferzeitAt`), beistellung: p.beistellung, zeugnis: ausRahmen(p.zeugnis),
      wunschtermin: text(p.wunschtermin), ...(teile ? { einteilungen: teile.einteilungen } : {}), ...(f.art === 'Rahmen' && liefert(p.art) ? { mindestabruf: zahl(p.mindestabruf, `${o}.mindestabruf`) } : {}),
    }
  })
  return {
    eingabe: {
      version, partner, bestellart: f.bestellart, bestellnummer: text(f.bestellnummer), bestelldatum: text(f.bestelldatum), eingang: text(f.eingang), besteller: f.besteller.trim(), doppelgrund: text(f.doppelgrund), rechnungsanschrift: f.rechnungsanschrift,
      lieferanschrift: text(f.lieferanschrift), ansprechpartner: text(f.ansprechpartner), ansprechpartnerEMail: text(f.ansprechpartnerEMail), zahlungsbedingung: text(f.zahlungsbedingung), lieferbedingung: text(f.lieferbedingung), eingangsgrund: text(f.eingangsgrund),
      kopftext: f.kopftext, fusstext: f.fusstext,
      ...(f.art === 'Rahmen' ? { art: f.art, laufzeitVon: text(f.laufzeitVon), laufzeitBis: text(f.laufzeitBis), mindermengeJeAbruf: f.mindermengeJeAbruf } : {}),
      ...(f.art === 'Abruf' ? { rahmen: f.rahmen, rahmenposition: f.rahmenposition, abrufnummer: text(f.abrufnummer), abrufgrund: text(f.abrufgrund) } : {}), positionen,
    },
    fehler, plaetze,
  }
}

/** Antwort zu einer Position des Formulars: gesicherte über die Id, neue in der Reihenfolge, in der sie geschickt wurden (`gesendet`: ihre Schlüssel). */
export function gerechnet(antwort: Auftrag, gesendet: readonly number[], positionen: readonly PositionFormular[], p: PositionFormular): Auftragsposition | undefined {
  if (p.id) return antwort.positionen.find((x) => x.id === p.id)
  const bekannt = new Set(positionen.flatMap((x) => x.id ?? []))
  const neu = gesendet.filter((k) => positionen.some((x) => x.key === k && x.id === null))
  const stelle = neu.indexOf(p.key)
  return stelle < 0 ? undefined : antwort.positionen.filter((x) => !bekannt.has(x.id))[stelle]
}

export function fehlertextGesamt(fehler: Feldfehler, positionen: readonly PositionFormular[]): string {
  const alle = Object.entries(fehler).flatMap(([k, v]) => {
    const i = /^positionen\[(\d+)\]/.exec(k)?.[1]
    const p = i === undefined ? undefined : positionen[Number(i)]
    return v ? [p ? mitPosition(p.nummer ?? (p.bezeichnung.trim() || p.artikel.trim() || 'neu'), v) : v] : []
  })
  return alle.length > 3 ? `${alle.slice(0, 3).join(' ')} Und ${alle.length - 3} weitere.` : alle.join(' ')
}

// ---------- Rahmen und Abruf ----------

/** Warum die Bestellnummer nachfragt. */
export const doppelhinweis = (t: Bestellnummertreffer, bestellnummer: string, abrufnummer: string): string =>
  t.gleich === 'Abrufnummer' ? `Auftrag ${t.auftrag} vom ${formatDate(t.bestelldatum)} ist schon der Abruf ${abrufnummer}` : t.gleich === 'MengeUndTermin' ? `Auftrag ${t.auftrag} vom ${formatDate(t.bestelldatum)} ruft dieselbe Menge zum selben Tag ab`
    : `${bestellnummer} steht schon im Auftrag ${t.auftrag} vom ${formatDate(t.bestelldatum)}`
/** Laufende Rahmen, die einen Artikel des neuen Auftrags enthalten: Dort steht der vereinbarte Preis. */
export const passendeRahmen = (rahmen: readonly Rahmenzeile[], positionen: readonly Pick<PositionFormular, 'artikel'>[]): Rahmenzeile[] =>
  rahmen.filter((r) => !r.halt && r.artikel !== null && positionen.some((p) => p.artikel.trim() === r.artikel))
export const abrufziel = (r: Pick<Rahmenzeile, 'rahmen' | 'position'>) => ({ page: 'auftrag-anlegen', abruf: r.rahmen, position: r.position }) as const

// ---------- Termine ----------

/** Was jemand von Hand zu einer Zusage eingetragen hat, je Position und Teillieferung (`zusageort`). */
export interface Zusage { termin?: string; grund?: string; materialeingang?: string }
export type Zusagen = Readonly<Record<string, Zusage>>
export const zusageort = (position: number, einteilung = 1): string => (einteilung > 1 ? `${position}/${einteilung}` : String(position))

/** Beistellung ohne Material: Der Termin zählt erst ab dem Eingang, vorher verspricht ihn niemand. */
const wartetAufMaterial = (p: Auftragsposition): boolean => p.beistellung && p.materialeingang === null

/** Termin, der im Feld der Arbeitsvorbereitung steht. */
export const terminwert = (p: Auftragsposition, z: Zusage | undefined, heute = isoDate(new Date())): string => z?.termin ?? (terminVorbei(p, heute) ? null : p.einteilung?.bestaetigterTermin) ?? p.einteilung?.vorschlag ?? ''

/** Zugesagt, aber der Tag ist verstrichen, bevor der Auftrag bestätigt wurde: Es braucht einen neuen. */
export const terminVorbei = (p: Auftragsposition, heute = isoDate(new Date())): boolean => Boolean(p.einteilung?.bestaetigterTermin && p.einteilung.bestaetigterTermin < heute)

/**
 * Was die Arbeitsvorbereitung mit einem Klick zusagt: alles Eingetragene und jede Position, die noch keinen Termin hat und die der Vertrieb nicht selbst
 * zusagt. Ohne Vorschlag und ohne Eingabe bleibt eine Position stehen; sie steht dann in `ohne`.
 */
export function zusagenAus(positionen: readonly Auftragsposition[], eingaben: Zusagen, heute = isoDate(new Date())): { zusagen: Terminzusage[]; ohne: number[] } {
  const zusagen: Terminzusage[] = []
  const ohne: number[] = []
  for (const [p, t] of positionen.flatMap((q) => teileVon(q).map((x): [Auftragsposition, Einteilung] => [{ ...q, einteilung: x }, x]))) {
    const z = eingaben[zusageort(p.nummer, t.nummer)]
    const offen = terminVorbei(p, heute) || (t.bestaetigterTermin === null && !t.selbst && !wartetAufMaterial(p))
    if (!z && !offen) continue
    const termin = z?.termin || (offen || z?.grund ? terminwert(p, z, heute) : '') || null
    if (!termin && !z?.materialeingang) { if (!ohne.includes(p.nummer)) ohne.push(p.nummer); continue }
    zusagen.push({ position: p.nummer, version: t.version, termin, materialeingang: z?.materialeingang || null, grund: z?.grund?.trim() || null, ...(t.nummer > 1 ? { einteilung: t.nummer } : {}) })
  }
  return { zusagen, ohne }
}

/** Der vorgeschlagene Termin als Eingabe für jede Lieferung, die noch keinen oder einen späteren Termin hat; leer, wenn keine ihn braucht. */
export function zusagenZuVorschlag(positionen: readonly Auftragsposition[], v: Terminvorschlag): Zusagen {
  return Object.fromEntries(positionen.flatMap((p) => teileVon(p).filter((t) => !t.erledigt && !t.selbst && (t.bestaetigterTermin === null || t.bestaetigterTermin > v.termin))
    .map((t): [string, Zusage] => [zusageort(p.nummer, t.nummer), { termin: v.termin, grund: `Rückfrage ${v.rueckfrage}` }])))
}

/** Liegt eine Lieferung noch später als der Vorschlag? Sonst gibt es nichts zu übernehmen. */
export const vorschlagNuetzt = (positionen: readonly Auftragsposition[], v: Terminvorschlag): boolean =>
  positionen.some((p) => teileVon(p).some((t) => !t.erledigt && (t.bestaetigterTermin === null || t.bestaetigterTermin > v.termin)))

/** Der dringendste andere Auftrag, der auf die Arbeitsvorbereitung wartet; ohne ihn oder bei einem Fehler nichts. */
export const naechsterWartender = async (nummer: string): Promise<string | undefined> => {
  try {
    const l = await anfrage<Listenseite<AuftragZeile>>('GET', auftraegeUrl({ wartetAuf: 'Arbeitsvorbereitung', sortierung: 'wunschtermin', groesse: 2 }))
    return l.zeilen.find((z) => z.nummer !== nummer)?.nummer
  } catch { return undefined }
}

/** Was die zweite Person vor der Freigabe liest: die Gründe, was der Vertrieb zu seinen Preisen schreibt, und ob jemand an den Grenzen gedreht hat. */
export const freigabezeilen = (a: Pick<Auftrag, 'freigabegruende' | 'positionen' | 'grenzenstand'>): string[] => [
  ...(a.freigabegruende ?? []),
  ...a.positionen.flatMap((p) => (p.vonHand && p.preisgrund ? [`Begründung zu Position ${p.nummer}: ${p.preisgrund}`] : [])),
  ...(a.grenzenstand ? [`Die Freigabegrenzen hat ${a.grenzenstand.von} am ${formatTag(a.grenzenstand.am)} zuletzt geändert.`] : []),
]

/** Früher als möglich: Dann gehört ein Grund dazu. */
export const brauchtGrund = (p: Auftragsposition, z: Zusage | undefined): boolean => Boolean(p.einteilung?.fruehester && z?.termin && z.termin < p.einteilung.fruehester)

/** Später als der Wunsch des Kunden: Dann hilft dem Vertrieb ein Hinweis, warum. */
export const spaeterAlsWunsch = (p: Auftragsposition, z: Zusage | undefined): boolean => Boolean(p.einteilung?.wunschtermin && terminwert(p, z) > p.einteilung.wunschtermin)

/** Bestätigte Termine, die den Wunsch verfehlen: gehören vor dem Bestätigen gesagt. */
export const verfehlteTermine = (a: Pick<Auftrag, 'abweichungen'>): string[] => a.abweichungen.filter((x) => x.merkmal === 'Termin' && x.lautTag && (!x.unserTag || x.unserTag > x.lautTag))
  .map((x) => `Position ${x.position ?? ''}: gewünscht ${formatDate(x.lautTag ?? '')}, ${x.unserTag ? `bestätigt wird ${formatDate(x.unserTag)}` : 'bestätigt wird eine Lieferzeit ab Eingang des Materials'}`)

/** „5 % unter dem gefundenen Preis 35,22“ */
/** Nach geänderter Menge gilt eine andere Staffel; leer, solange der gefundene Preis derselbe ist. */
export function staffelhinweis(vorher: Auftragsposition | undefined, p: Auftragsposition): string {
  if (!vorher || vorher.menge === p.menge || vorher.artikel !== p.artikel || vorher.fundpreis == null || p.fundpreis == null) return ''
  const je = (x: Auftragsposition) => `${formatNumber(x.fundpreis ?? 0)} je ${x.preiseinheit ?? 1}`
  if (p.fundpreis * (vorher.preiseinheit ?? 1) === vorher.fundpreis * (p.preiseinheit ?? 1)) return ''
  return `Mit der neuen Menge gilt ein anderer Preis: ${je(p)} statt ${je(vorher)}.${p.vonHand ? ' Der Preis von Hand bleibt, bis Sie den gefundenen nehmen.' : ''}`
}

export function preisabweichung(p: Auftragsposition): string {
  if (!p.abweichungProzent || p.fundpreis == null) return ''
  return `${feldwert(Math.abs(p.abweichungProzent))}\u00A0% ${p.abweichungProzent > 0 ? 'unter' : 'über'} dem gefundenen Preis ${formatNumber(p.fundpreis)}`
}

/** „4500123 vom 05.12.2026“, „am Telefon, Erika Beispiel, 05.12.2026“ */
export const bestellungText = (a: Pick<Auftrag, 'bestellart' | 'bestellnummer' | 'bestelldatum' | 'besteller'>): string =>
  a.bestellart === 'Telefonisch' ? ['am Telefon', a.bestellnummer, a.besteller, formatDate(a.bestelldatum)].filter(Boolean).join(', ') : `${a.bestellnummer ?? '–'} vom ${formatDate(a.bestelldatum)}`

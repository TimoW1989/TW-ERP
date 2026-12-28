// Pflege der Verkaufspreise: Vereinbarungen (VK19), Sammeländerung (VK15), Einlesen aus CSV und Preise am Kunden. Prüfregeln und Rechnung stehen am Server.
import { anfrage, type Aenderung } from './api'
import type { Objektbezug } from './dokumente'
import { feldwert, parseNumber, preiswert, zahlmeldung } from './format'
import { listenUrl, type Listenseite } from './listenseite'
import { PREISBASIS, type Feldfehler, type Listenstand, type Preisbasis, type Staffelstufe, type StufeFormular } from './preise'
import { routeForTcode, type Route } from './router'

const get = <T,>(url: string, signal?: AbortSignal) => anfrage<T>('GET', url, undefined, signal)

// ---------- Vereinbarungen ----------

const V = '/api/preise/vereinbarungen'

export interface Vereinbarung {
  id: string
  nummer: string
  kunde: string
  kundenname: string
  artikel: string
  index: string | null
  artikelBezeichnung: string | null
  waehrung: string
  einheit: Preisbasis
  preismenge: number
  stufen: Staffelstufe[]
  gueltigAb: string
  gueltigBis: string | null
  stand: Listenstand
  /** Nach dieser neueren zahlt der Kunde heute. */
  abgeloestDurch: string | null
  beleg: string
  objekt: Objektbezug | null
  /** z. B. „VA23 2000001“; null, wenn das Modul den Beleg nicht auflöst. */
  transaktion: string | null
  bemerkung: string | null
  endegrund: string | null
  erstelltVon: string
  geaendertAm: string
  version: number
  freigabe?: Vereinbarungsfreigabe
  freigabeVon?: string | null
  freigabeAm?: string | null
  rueckgabegrund?: string | null
  erstelltAm?: string
  /** Wer sie zuletzt geändert hat, wenn das jemand anderes war. */
  geaendertVon?: string | null
}
export type Vereinbarungsfreigabe = 'Bestand' | 'Frei' | 'OhneStandardpreis' | 'ImBeleg' | 'Wartet' | 'Erteilt' | 'Zurueckgegeben'
/** Eine Stufe neben dem Standardpreis derselben Menge und dem, was bis zur Freigabe gilt; Preise je Preismenge der Vereinbarung. */
export interface Preisvergleich {
  abMenge: number
  preis: number
  standard: number | null
  standardAm: string | null
  standardAus: string | null
  /** Nach unten positiv. */
  abweichungProzent: number | null
  ueberGrenze: boolean
  unklar: string | null
  bisher: number | null
  bisherWaehrung: string | null
  bisherAus: string | null
}
export interface Freigabeansicht { vereinbarung: Vereinbarung; stufen: Preisvergleich[]; hinweis: string | null; entscheiden: boolean; warumNicht: string | null; grenze: number }
export interface VereinbarungEingabe {
  kunde: string | null
  artikel: string | null
  index: string | null
  einheit: Preisbasis
  preismenge: number | null
  stufen: Staffelstufe[]
  gueltigAb: string | null
  gueltigBis: string | null
  belegart: string | null
  belegnummer: string | null
  bemerkung: string | null
}
export interface Vereinbarungsergebnis { befund: string; vereinbarung: { nummer: string; wartetAufFreigabe?: boolean } | null; hinweise: string[]; freigabehinweis?: string | null }

export const vereinbarungenUrl = (f: { suche?: string; stand?: string; kunde?: string; artikel?: string; nummern?: readonly string[]; sortierung?: string; seite?: number }): string =>
  listenUrl(V, { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getVereinbarung = async (nummer: string, signal?: AbortSignal): Promise<Vereinbarung | null> => (await get<Listenseite<Vereinbarung>>(vereinbarungenUrl({ nummern: [nummer] }), signal)).zeilen[0] ?? null
export const pruefeVereinbarung = (e: VereinbarungEingabe) => anfrage<Vereinbarungsergebnis>('POST', `${V}/pruefen`, e)
export const createVereinbarung = (e: VereinbarungEingabe) => anfrage<Vereinbarungsergebnis>('POST', V, e)
/** Nur solange sie wartet oder zurückgegeben ist; der Server prüft den Preis neu. */
export const updateVereinbarung = (v: Pick<Vereinbarung, 'id' | 'version'>, e: VereinbarungEingabe) => anfrage<Vereinbarungsergebnis>('PUT', `${V}/${v.id}`, { ...e, version: v.version })
export const getFreigabeansicht = (id: string, signal?: AbortSignal) => get<Freigabeansicht>(`${V}/${id}/freigabe`, signal)
export const gibVereinbarungFrei = (v: Pick<Vereinbarung, 'id' | 'version'>) => anfrage<Freigabeansicht>('POST', `${V}/${v.id}/freigeben`, { version: v.version })
export const gibVereinbarungZurueck = (v: Pick<Vereinbarung, 'id' | 'version'>, grund: string) => anfrage<Freigabeansicht>('POST', `${V}/${v.id}/zurueckgeben`, { version: v.version, grund })
/** Ohne `letzterTag` ganz zurückziehen: Sie gilt dann auch für vergangene Tage nicht mehr. */
export const beendeVereinbarung = (v: Pick<Vereinbarung, 'id' | 'version'>, letzterTag: string | null, grund: string) => anfrage<Vereinbarung>('POST', `${V}/${v.id}/beenden`, { version: v.version, letzterTag, grund })
export const getVereinbarungAenderungen = (id: string, signal?: AbortSignal) => get<Aenderung[]>(`${V}/${id}/aenderungen`, signal)

/** Seite des Herkunftsbelegs. Angebote stehen fest, weil ihr Modul keine Transaktion meldet; anderes nennt der Server. */
export function belegziel(v: Pick<Vereinbarung, 'transaktion' | 'objekt'>): Route | null {
  if (v.transaktion) return routeForTcode(v.transaktion)
  return v.objekt?.modul === 'angebot' && v.objekt.objektart === 'Angebot' ? { page: 'angebot', nummer: v.objekt.schluessel.split('/')[0] ?? '', nurAnzeigen: true } : null
}

/** Stufen aus dem Formular; anders als in Preislisten darf die erste erst ab einer Mindestmenge gelten. Der Fehler nennt auch das Feld: `stufe1.preis` ist der Preis der zweiten Stufe. */
export function stufenAus(formular: readonly StufeFormular[]): { stufen: Staffelstufe[]; fehler: Feldfehler } {
  const stufen: Staffelstufe[] = []
  for (const [i, s] of formular.entries()) {
    const [ab, preis] = [s.ab.trim() ? parseNumber(s.ab) : i === 0 ? 0 : Number.NaN, parseNumber(s.preis)]
    if (Number.isNaN(ab)) {
      const text = zahlmeldung(s.ab, 'Die Menge der Stufe fehlt.')
      return { stufen: [], fehler: { stufen: text, [`stufe${i}.ab`]: text } }
    }
    if (Number.isNaN(preis)) {
      const text = s.preis.trim() ? zahlmeldung(s.preis, 'Der Preis ist keine Zahl.') : 'Der Preis fehlt.'
      return { stufen: [], fehler: { stufen: text, [`stufe${i}.preis`]: text } }
    }
    stufen.push({ abMenge: ab, preis })
  }
  return { stufen, fehler: {} }
}

// ---------- Preise am Kunden ----------

export interface Kundenliste { nummer: string; version: number; bezeichnung: string; gueltigAb: string; gueltigBis: string | null; stand: Listenstand }
export interface Kundenpreise { listen: Kundenliste[]; vereinbarungen: Vereinbarung[]; anzahlVereinbarungen: number }
export const getKundenpreise = (nummer: string, signal?: AbortSignal) => get<Kundenpreise>(`/api/preise/kunden/${encodeURIComponent(nummer)}`, signal)

// ---------- Sammeländerung ----------

const S = '/api/preise/sammelaenderung'

export type Aenderungsart = 'Prozent' | 'Betrag'
export interface Sammelauftrag { listen: { nummer: string; version?: number }[]; art: Aenderungsart; wert: number; einheit: Preisbasis | null; gueltigAb: string; gueltigBis: string | null }
export interface Sammelkandidat { nummer: string; version: number; bezeichnung: string; kunde: string | null; kundenname: string | null; seit: string; gueltigBis: string | null; entwurf: number | null; zeilen: number }
export interface Sammelliste {
  nummer: string
  version: number
  bezeichnung: string
  kunde: string | null
  kundenname: string | null
  waehrung: string
  gueltigAb: string
  gueltigBis: string | null
  gueltigBisNeu: string | null
  zeilen: number
  betroffen: number
  gleich: number
  hindernis: string | null
}
export interface Sammelzeile { nr: number; text: string; basis: Preisbasis; preismenge: number; alt: Staffelstufe[]; neu: Staffelstufe[]; betroffen: boolean; fehler: string | null }
export interface Sammellauf {
  id: string
  art: Aenderungsart
  wert: number
  einheit: Preisbasis | null
  gueltigAb: string
  gueltigBis: string | null
  listen: number
  offen: number
  bearbeitet: number
  freigegeben: number
  erstelltVon: string
  erstelltAm: string
  zurueckgenommenAm: string | null
  version: number
}

export const getSammelauswahl = (signal?: AbortSignal) => get<Sammelkandidat[]>(`${S}/auswahl`, signal)
export const getSammelvorschau = (a: Sammelauftrag) => anfrage<Sammelliste[]>('POST', `${S}/vorschau`, a)
export const getSammelzeilen = (nummer: string, a: Sammelauftrag, signal?: AbortSignal) => anfrage<Sammelzeile[]>('POST', `${S}/vorschau/${encodeURIComponent(nummer)}`, a, signal)
export const fuehreSammelaenderungAus = (a: Sammelauftrag) => anfrage<Sammellauf>('POST', S, a)
export const getSammellaeufe = (signal?: AbortSignal) => get<Sammellauf[]>(`${S}/laeufe`, signal)
export const nimmLaufZurueck = (l: Sammellauf) => anfrage<Sammellauf>('POST', `${S}/${l.id}/zuruecknehmen`, { version: l.version })
export const gibLaufFrei = (l: Sammellauf) => anfrage<Sammellauf>('POST', `${S}/${l.id}/freigeben`, { version: l.version })

/** „+4 %“ oder „−0,20 je kg“. */
export const aenderungText = (a: Pick<Sammelauftrag, 'art' | 'wert' | 'einheit'>): string =>
  `${a.wert > 0 ? '+' : '−'}${a.art === 'Prozent' ? `${feldwert(Math.abs(a.wert))} %` : `${preiswert(Math.abs(a.wert))} je ${a.einheit ? PREISBASIS[a.einheit] : ''}`}`

// ---------- Einlesen ----------

const E = '/api/preise/listen/einlesen'

export type Preisspalte = 'Ignorieren' | 'Artikel' | 'Index' | 'Werkstoff' | 'Sorte' | 'Form' | 'Farbe' | 'Oberflaeche' | 'Dicke' | 'DickeVon' | 'DickeBis' | 'Einheit' | 'Preismenge' | 'AbMenge' | 'Preis' | 'Mindestpreis' | 'Bemerkung'
export const PREISSPALTE: Readonly<Record<Exclude<Preisspalte, 'Ignorieren'>, string>> = {
  Artikel: 'Artikel', Index: 'Index', Werkstoff: 'Werkstoff', Sorte: 'Sorte', Form: 'Form', Farbe: 'Farbe', Oberflaeche: 'Oberfläche', Dicke: 'Dicke', DickeVon: 'Dicke von', DickeBis: 'Dicke bis',
  Einheit: 'Einheit', Preismenge: 'Preis je', AbMenge: 'ab Menge', Preis: 'Preis', Mindestpreis: 'Mindestpreis', Bemerkung: 'Bemerkung',
}
export type Punktbedeutung = 'Tausenderpunkt' | 'Dezimalpunkt'
export interface Einleseauftrag {
  dateiname: string
  /** Base64 */
  inhalt: string
  spalten: Preisspalte[] | null
  punkt: Punktbedeutung | null
  fehlerAuslassen: boolean
  nummer: string | null
  bezeichnung: string | null
  kunde: string | null
  waehrung: string | null
  gueltigAb: string | null
  gueltigBis: string | null
}
export interface Einlesezeile { dateizeilen: number[]; text: string; artikel: string | null; /** leer = Einheit der Datei unbekannt */ basis: Preisbasis | ''; preismenge: number; staffel: Staffelstufe[]; mindestpreis: number | null; meldungen: string[] }
export interface Einlesevorschau {
  spalten: { kopf: string; feld: Preisspalte; beispiele: string[] }[]
  gemerkt: boolean
  zeilen: Einlesezeile[]
  /** Preise */
  mitFehlern: number
  /** Zeilen der Datei, aus denen die Preise mit Fehlern bestehen */
  dateizeilenMitFehlern: number
  anzahlMehrdeutig: number
  mehrdeutig: string[]
  hinweise: string[]
  fehler: string | null
}
export interface Einleseergebnis { nummer: string; versionsnummer: number; zeilen: number; ausgelassen: number; hinweis: string | null }

export const getEinlesevorschau = (a: Einleseauftrag, signal?: AbortSignal) => anfrage<Einlesevorschau>('POST', `${E}/vorschau`, a, signal)
export const liesPreislisteEin = (a: Einleseauftrag) => anfrage<Einleseergebnis>('POST', E, a)

/** Warum sich die Datei noch nicht einlesen lässt, sonst null. */
export function einlesehindernis(v: Einlesevorschau, fehlerAuslassen: boolean): string | null {
  if (v.fehler) return v.fehler
  if (v.anzahlMehrdeutig > 0) return 'Erst sagen, was der Punkt in den Zahlen bedeutet.'
  if (v.zeilen.length === v.mitFehlern) return 'Keine Zeile lässt sich einlesen.'
  return v.mitFehlern > 0 && !fehlerAuslassen ? `${v.dateizeilenMitFehlern === 1 ? 'Eine Zeile hat' : `${v.dateizeilenMitFehlern} Zeilen haben`} Fehler: in der Datei berichtigen oder auslassen.` : null
}

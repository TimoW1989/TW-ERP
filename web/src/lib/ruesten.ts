// Rüsten (WZ25, WZ27, WZ31): Halter, Magazin und Rüstliste. Was fehlt, was reicht und wo Platz ist, rechnet nur der Server.
import type { BadgeTone } from '../components/StatusBadge'
import { anfrage } from './api'
import { formatNumber } from './format'
import { listenUrl, type Listenseite } from './listenseite'
import { messmeldung, messzahl } from './messprotokoll'
import { STANDGROESSE, fuerBeleg, mass, type Bestandszeile, type Bezug, type Lagerort, type Standgroessenart, type Zustand } from './werkzeuge'

const API = '/api/werkzeuge'
const H = `${API}/exemplare`
const M = `${API}/magazine`
const R = `${API}/ruestliste`
const an = (basis: string, ...teile: string[]) => [basis, ...teile.map(encodeURIComponent)].join('/')

export type Halterzustand = 'Bereit' | 'InMaschine' | 'Verschlissen' | 'Zerlegt'
export type Messquelle = 'Voreinstellgeraet' | 'Maschine' | 'Hand'
export type Entladeziel = 'Bereit' | 'Zerlegen' | 'ZumSchleifen' | 'Schrott'
export type Meldegrund = 'Bruch' | 'Verschlissen' | 'SchneideGedreht' | 'PlatteGewechselt'
export const HALTERZUSTAND: Readonly<Record<Halterzustand, { text: string; tone: BadgeTone }>> = {
  Bereit: { text: 'Bereit', tone: 'positive' }, InMaschine: { text: 'In der Maschine', tone: 'information' }, Verschlissen: { text: 'Verbraucht', tone: 'negative' }, Zerlegt: { text: 'Leer', tone: 'neutral' },
}
export const MESSQUELLE: Readonly<Record<Messquelle, string>> = { Voreinstellgeraet: 'am Voreinstellgerät', Maschine: 'in der Maschine', Hand: 'von Hand' }
export const MELDEGRUND: Readonly<Record<Meldegrund, { text: string; fertig: string }>> = {
  Bruch: { text: 'Gebrochen', fertig: 'als gebrochen gemeldet' }, Verschlissen: { text: 'Verschlissen', fertig: 'als verschlissen gemeldet' }, SchneideGedreht: { text: 'Schneide gedreht', fertig: 'Schneide gedreht' }, PlatteGewechselt: { text: 'Platte gewechselt', fertig: 'Platte gewechselt' },
}

export interface Halterzeile {
  kennzeichen: string; version: number; zustand: Halterzustand; komplettwerkzeug: string | null; bezeichnung: string | null; ort: string | null; arbeitsplatz: string | null; platz: number | null; laengeMm: number | null; radiusMm: number | null
  rest: number | null; restAm: string | null; standgroessenart: Standgroessenart | null; eingetragen: boolean; fest: boolean; gesperrt: boolean; brauchbar: boolean
}
export interface Halterteil { komponente: string; bezeichnung: string; kurztext: string | null; menge: number; schneidet: boolean; rueckort: string | null; orte: Bestandszeile[] }
export interface Bezugsanzeige { text: string; transaktion: string | null }
export interface Halterbewegung { id: string; art: string; artText: string; komplettwerkzeug: string | null; ort: string | null; bezug: Bezugsanzeige | null; zeit: string; person: string | null; zurueckgenommen: boolean; zuruecknehmbar: boolean }
export interface Halter {
  kennzeichen: string; version: number; zustand: Halterzustand; zustandText: string; komplettwerkzeug: string | null; bezeichnung: string | null; gesperrt: boolean; lagerortId: string | null; ort: string | null; arbeitsplatz: string | null; platz: number | null
  laengeMm: number | null; radiusMm: number | null; gemessenAm: string | null; messquelle: Messquelle | null; sollLaengeMm: number | null; laengeToleranzMm: number | null; sollRadiusMm: number | null; radiusToleranzMm: number | null
  rest: number | null; restAm: string | null; standgroesse: number | null; standgroessenart: Standgroessenart | null; eingetragen: boolean; fest: boolean; statt: string | null
  /** Lassen sich drehen und wechseln; leer, wenn an diesem Werkzeug nichts zu wechseln ist. */
  platten: Halterteil[]
  vorschlag: Entladeziel
  teile: Halterteil[]
  verlauf: Halterbewegung[]
  naechstes: Halterzeile | null
}
export interface Magazinzeile { arbeitsplatz: string; bezeichnung: string | null; plaetze: number; belegt: number; verschlissen: number }
/** `plaetze` null: Für die Maschine ist noch kein Magazin eingerichtet. */
export interface Magazin { arbeitsplatz: string; bezeichnung: string | null; version: number; plaetze: number | null; belegt: Halterzeile[] }

/** `RestUnbekannt`: Es stecken genug, aber ob sie reichen, weiß niemand. */
export type Ruestlage = 'Steckt' | 'RestUnbekannt' | 'Fehlt' | 'ReichtNicht'
export interface Ruestzeile {
  komplettwerkzeug: string; bezeichnung: string; lage: Ruestlage; fehlen: number; bedarf: number | null; rest: number | null; offen: number | null; standgroessenart: Standgroessenart | null; standgroesse: number | null; gesperrt: boolean
  platztext: string | null; platzVorschlag: number | null; bemerkung: string | null; steckt: Halterzeile[]; bereit: Halterzeile[]; montierbar: number; knapp: string[]
}
export interface Ruestkopf { bezug: Bezug; beleg: string; auftrag: string; arbeitsgang: string; teil: string; artikel: string | null; index: string | null; endtermin: string | null; laeuft: boolean; halt: string | null; meldecode: string | null }
export interface Ruestliste {
  schluessel: string; auftrag: Ruestkopf | null; arbeitsplatz: string; arbeitsplatzText: string | null; liste: string | null; versionsnummer: number | null; programm: string | null; stueck: number; hinweise: string[]
  plaetze: number | null; frei: number | null; fehlen: number; entladen: number; zeilen: Ruestzeile[]; vorschlag: Halterzeile[]; vorrichtungen: { nummer: string; bezeichnung: string | null; bemerkung: string | null }[]
  abweichungen: { kennzeichen: string; statt: string; genommen: string; platz: number }[]
}
export interface Ruestvorrat { code: string; beleg: string; auftrag: string; arbeitsgang: string; teil: string; artikel: string | null; index: string | null; stueck: number; endtermin: string | null; programm: string | null; laeuft: boolean; halt: boolean }

// ---- Aufrufe ----

export interface Teilangabe { komponente: string; lagerortId: string | null; zustand: Zustand | null }
interface Einmal { schluessel: string; version?: number }
export interface Montage extends Einmal { kennzeichen: string | null; komplettwerkzeug: string; teile: readonly Teilangabe[]; lagerortId: string; laengeMm: number | null; radiusMm: number | null; messquelle: Messquelle | null; rest: number | null; bestaetigt: boolean; bezug: Bezug | null }

export interface Halterfilter { suche?: string; zustand?: string; komplettwerkzeug?: string; arbeitsplatz?: string; seite?: number; groesse?: number }
export const halterUrl = (f: Halterfilter): string => listenUrl(H, { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getHalterliste = (f: Halterfilter, signal?: AbortSignal) => anfrage<Listenseite<Halterzeile>>('GET', halterUrl(f), undefined, signal)
export const getHalter = (kennzeichen: string, signal?: AbortSignal) => anfrage<Halter>('GET', an(H, kennzeichen), undefined, signal)
export const montiere = (e: Montage) => fuerBeleg(e, (x) => anfrage<Halter>('POST', H, x))
const bewege = <E extends Einmal & { bezug?: Bezug | null }>(was: string) => (kennzeichen: string, e: E) => fuerBeleg(e, (x) => anfrage<Halter>('POST', an(H, kennzeichen, was), x))
export const messe = bewege<Einmal & { laengeMm: number | null; radiusMm: number | null; messquelle: Messquelle; rest: number | null; bestaetigt: boolean }>('messen')
export const setzeEin = bewege<Einmal & { arbeitsplatz: string; platz: number; eingetragen: boolean; statt: string | null; stattFuer: string | null; bezug: Bezug | null }>('laden')
export const trageEin = bewege<Einmal>('eingetragen')
export const entlade = bewege<Einmal & { ziel: Entladeziel; lagerortId: string | null; teile: readonly Teilangabe[]; bezug: Bezug | null }>('entladen')
export const meldeWerkzeug = bewege<Einmal & { grund: Meldegrund; teile: readonly Teilangabe[]; bezug: Bezug | null }>('melden')
export const nimmHalterZurueck = bewege<Einmal & { bewegung: string }>('zuruecknehmen')
export const setzeFest = (kennzeichen: string, fest: boolean) => anfrage<Halter>('PUT', an(H, kennzeichen, 'fest'), { fest })
export const halteretikettUrl = (kennzeichen: string): string => listenUrl(`${H}/etiketten.pdf`, { nummern: [kennzeichen] })

export const getMagazine = (signal?: AbortSignal) => anfrage<Magazinzeile[]>('GET', M, undefined, signal)
export const getMagazin = (arbeitsplatz: string, signal?: AbortSignal) => anfrage<Magazin>('GET', an(M, arbeitsplatz), undefined, signal)
export const pflegeMagazin = (arbeitsplatz: string, version: number, plaetze: number | null) => anfrage<Magazin | null>('PUT', an(M, arbeitsplatz), { version, plaetze })

export interface Ruestfrage { code?: string; arbeitsplatz?: string; liste?: string; stueck?: number }
export const getRuestliste = (f: Ruestfrage, signal?: AbortSignal) => anfrage<Ruestliste>('GET', listenUrl(R, { ...f }), undefined, signal)
export const getRuestvorrat = (arbeitsplatz: string, signal?: AbortSignal) => anfrage<Ruestvorrat[]>('GET', listenUrl(`${R}/vorrat`, { arbeitsplatz }), undefined, signal)
export const beantworteAbweichung = (l: Pick<Ruestliste, 'schluessel' | 'arbeitsplatz' | 'liste'>, vorschlagen: boolean) => anfrage<null>('POST', `${R}/fertig`, { schluessel: l.schluessel, arbeitsplatz: l.arbeitsplatz, liste: l.liste, vorschlagen })

// ---- Scannen ----

export type Scanziel = { art: 'halter'; kennzeichen: string } | { art: 'komponente'; nummer: string } | { art: 'karte'; code: string }
/** Was hinter einem gescannten oder getippten Text steckt. Eine nackte Zahl ist ein Auftrag, „WK-…“ eine Komponente, alles andere ein Halter. */
export function deute(text: string): Scanziel | null {
  const t = text.trim().toUpperCase()
  if (!t) return null
  const wk = /^(?:WK)?(WK-\d{6,})$/.exec(t)
  if (wk?.[1]) return { art: 'komponente', nummer: wk[1] }
  if (/^FA\d{4,}-\d{2,}$/.test(t) || /^\d{4,}(\/\d{1,4})?$/.test(t)) return { art: 'karte', code: t }
  return { art: 'halter', kennzeichen: haltercode(t) }
}
/** Kennzeichen ohne den Vorsatz des Codes: „WHH-00003“ → „H-00003“. */
export const haltercode = (text: string): string => { const t = text.trim().toUpperCase(); return /^WH[A-Z0-9][A-Z0-9-]*$/.test(t) && /\d/.test(t.slice(2)) ? t.slice(2) : t }

// ---- Anzeige ----

/** Gemessenes steht mit drei Nachkommastellen da, wie an der Steuerung. */
export const messwert = (n: number | null): string => (n === null ? '–' : formatNumber(n, 3))
export const groesse = (n: number | null, art: Standgroessenart | null): string => mass(n === null ? null : Math.round(n * 10) / 10, art ? STANDGROESSE[art].einheit : null)
/** „noch 35 min“; ohne Angabe steht das da, geraten wird nicht. */
export const resttext = (h: Pick<Halterzeile, 'rest' | 'standgroessenart' | 'zustand'>): string => (h.zustand === 'Verschlissen' ? 'verbraucht' : h.rest === null ? 'Rest unbekannt' : `noch ${groesse(h.rest, h.standgroessenart)}`)
export const orttext = (h: Pick<Halterzeile, 'arbeitsplatz' | 'platz' | 'ort'>): string => (h.arbeitsplatz !== null && h.platz !== null ? `${h.arbeitsplatz}, Platz ${h.platz}` : h.ort ?? '–')
/** Warum eine Zeile der Rüstliste noch Arbeit macht. */
export function lagetext(z: Ruestzeile): string {
  const wieviele = z.fehlen === 1 ? 'eines' : String(z.fehlen)
  if (z.lage === 'Fehlt') return `${wieviele} einsetzen${z.bedarf === null ? '' : `, gebraucht werden ${groesse(z.bedarf, z.standgroessenart)}`}`
  if (z.lage === 'ReichtNicht') return `noch ${wieviele} einsetzen: gebraucht werden ${groesse(z.bedarf, z.standgroessenart)}, ${z.rest === null ? 'der Rest im Magazin ist unbekannt' : `im Magazin sind ${groesse(z.rest, z.standgroessenart)}`}`
  if (z.lage === 'RestUnbekannt') return `gebraucht werden ${groesse(z.bedarf, z.standgroessenart)}, der Rest im Magazin ist unbekannt`
  return z.bedarf === null ? 'im Magazin' : `reicht für ${groesse(z.bedarf, z.standgroessenart)}`
}
/** Zahlen zu Bereichen: 1, 2, 3, 7 → „1–3, 7“. */
export function bereiche(zahlen: readonly number[]): string {
  const teile: [number, number][] = []
  for (const n of zahlen) {
    const letzter = teile.at(-1)
    if (letzter && letzter[1] === n - 1) letzter[1] = n
    else teile.push([n, n])
  }
  return teile.map(([a, b]) => (a === b ? String(a) : b === a + 1 ? `${a}, ${b}` : `${a}–${b}`)).join(', ')
}
export const freiePlaetze = (m: Pick<Magazin, 'plaetze' | 'belegt'>): number[] => { const belegt = new Set(m.belegt.map((h) => h.platz)); return Array.from({ length: m.plaetze ?? 0 }, (_, i) => i + 1).filter((n) => !belegt.has(n)) }

// ---- Vorbelegung ----

export const SCHON_ENTNOMMEN = 'entnommen'
/** Woher ein Teil kommt: „Platz|Zustand“ oder „war schon entnommen“. */
export const quellwert = (b: Pick<Bestandszeile, 'lagerortId' | 'zustand'>): string => `${b.lagerortId}|${b.zustand}`
export const montagequellen = (orte: readonly Bestandszeile[]): Bestandszeile[] => orte.filter((b) => b.zustand === 'Neu' || b.zustand === 'Gebraucht')
/** Vorschlag: wo genug liegt; bei Haltern zuerst gebrauchte, bei Schneiden neue. Reicht es nirgends, bleibt die Wahl offen. */
export function quellvorschlag(orte: readonly Bestandszeile[], menge: number, schneidet: boolean): string {
  const genug = montagequellen(orte).filter((b) => b.menge >= menge)
  const wahl = genug.find((b) => b.zustand === (schneidet ? 'Neu' : 'Gebraucht')) ?? (schneidet ? undefined : genug[0])
  return wahl ? quellwert(wahl) : ''
}
export function teilangabe(komponente: string, wert: string): Teilangabe {
  if (wert === SCHON_ENTNOMMEN) return { komponente, lagerortId: null, zustand: null }
  const [lagerortId = '', zustand = 'Neu'] = wert.split('|')
  return { komponente, lagerortId, zustand: zustand as Zustand }
}
/** Ablage für fertige Werkzeuge: zuletzt gewählte, sonst der erste Wagen. */
export const ablagevorschlag = (orte: readonly Lagerort[], zuletzt: string): string => (orte.find((o) => o.id === zuletzt && !o.gesperrt) ?? orte.find((o) => o.art === 'Wagen' && !o.gesperrt))?.id ?? ''

/** Gemessene Länge oder Radius: „12.345“ wären sonst zwölftausend Millimeter, und die landen in der Steuerung. */
export function liesMass(text: string, feld: string, fehler: Record<string, string>): number | null {
  const n = messzahl(text)
  if (!Number.isNaN(n)) return n
  fehler[feld] = messmeldung(text)
  return null
}

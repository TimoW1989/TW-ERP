// Versandtermine und Rückstand (VA06), Aufträge am Kunden (BP03) und das Wiederholteil (VA01).
import { anfrage } from './api'
import { formularAus, neuePosition, type Auftrag, type AuftragFormular, type PositionFormular, type Rahmenzeile } from './auftrag'
import { formatDate } from './datum'
import { feldwert, formatNumber } from './format'
import { listenUrl, type Listenseite } from './listenseite'

export type Zeitraum = 'Ueberfaellig' | 'DieseWoche' | 'NaechsteWoche' | 'Alle'
/** Überfälliges gehört immer dazu; ohne Angabe nimmt der Server „bis Ende nächster Woche“. */
export const ZEITRAUM: Record<Exclude<Zeitraum, 'NaechsteWoche'>, string> = { Ueberfaellig: 'nur überfällig', DieseWoche: 'bis Ende dieser Woche', Alle: 'alle' }

export interface Terminzeile {
  auftrag: string
  position: number
  einteilung: number
  termin: string
  /** Arbeitstage seit dem zugesagten Tag; 0 = noch nicht überschritten. */
  verzug: number
  kunde: string
  partner: string
  bestellnummer: string | null
  artikel: string | null
  index: string | null
  zeichnungsnummer: string | null
  bezeichnung: string
  menge: number
  geliefert: number
  offen: number
  einheitText: string
  wunschtermin: string | null
  halt: boolean
  aenderung: boolean
  betreuer: string | null
  /** Offene Menge zum Preis der Position; fehlt ohne das Recht auf Preise. */
  wert?: number | null
  waehrung: string
}
export interface Betrag { waehrung: string; betrag: number }
export interface Kundenrueckstand { partner: string; kunde: string; lieferungen: number; auftraege: number; aeltester: string; verzug: number; wert?: Betrag[] }
export interface Rueckstand { stichtag: string; lieferungen: number; verzug: number; wert?: Betrag[]; kunden: Kundenrueckstand[]; kundenGesamt: number; termintreue: number | null; treueAlle: number; treueTage: number }
export interface Kundenauftraege {
  auftraege: number
  offen: number
  ueberfaellig: number
  lieferungen: Terminzeile[]
  unbestaetigtGesamt: number
  unbestaetigt: { nummer: string; bestellnummer: string | null; eingang: string; wunschtermin: string | null }[]
  /** Laufende Rahmen mit Restmenge. */
  rahmen: Rahmenzeile[]
  /** Fehlt ohne das Recht auf Preise. */
  umsatz?: { waehrung: string; jahr: number; offen: number; geliefert: number; geliefertVorjahr: number }[]
}
export interface Bestelltesteil { auftrag: string; position: number; artikel: string | null; index: string | null; zeichnungsnummer: string | null; bezeichnung: string; masse: string | null; menge: number; einheitText: string; eingang: string }
export interface Vorlagenhinweis { position: number | null; text: string; warnung: boolean }
export interface Auftragsvorlage { auftrag: string; eingang: string; neu: Auftrag; hinweise: Vorlagenhinweis[]; preishinweise?: Vorlagenhinweis[] }

export interface Terminfilter { suche?: string; zeitraum?: string; kunde?: string; meine?: string; sortierung?: string; seite?: number; groesse?: number }
export const termineUrl = (f: Terminfilter): string => listenUrl('/api/auftrag/termine', { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getTermine = (f: Terminfilter, signal?: AbortSignal) => anfrage<Listenseite<Terminzeile>>('GET', termineUrl(f), undefined, signal)
export const getRueckstand = (signal?: AbortSignal) => anfrage<Rueckstand>('GET', '/api/auftrag/termine/rueckstand', undefined, signal)
export const getKundenauftraege = (partner: string, signal?: AbortSignal) => anfrage<Kundenauftraege>('GET', `/api/auftrag/kunden/${encodeURIComponent(partner)}`, undefined, signal)
export const getZuletztBestellt = (partner: string, signal?: AbortSignal) => anfrage<Bestelltesteil[]>('GET', `/api/auftrag/kunden/${encodeURIComponent(partner)}/zuletzt`, undefined, signal)
export const getVorlage = (auftrag: string, position?: number, signal?: AbortSignal) =>
  anfrage<Auftragsvorlage>('GET', `/api/auftrag/auftraege/${encodeURIComponent(auftrag)}/vorlage${position === undefined ? '' : `?position=${position}`}`, undefined, signal)

export const arbeitstage = (n: number): string => (n === 1 ? '1 Arbeitstag' : `${formatNumber(n, 0)} Arbeitstage`)
export const seit = (n: number): string => `seit ${n === 1 ? '1 Arbeitstag' : `${formatNumber(n, 0)} Arbeitstagen`}`
/** „50 von 300 Stk“; ohne Teillieferung nur die Menge. */
export const offeneMenge = (z: Pick<Terminzeile, 'offen' | 'menge' | 'einheitText'>): string => `${feldwert(z.offen)}${z.offen === z.menge ? '' : ` von ${feldwert(z.menge)}`} ${z.einheitText}`

/**
 * Positionen eines früheren Auftrags als neue im Formular. Sie stehen da, als hätte sie jemand eingetippt: ohne Preis, Index und Termin, denn die kommen beim Rechnen von heute.
 */
export const positionenAusVorlage = (neu: Auftrag): PositionFormular[] => formularAus(neu).positionen.map((p): PositionFormular => {
  const leer = { id: null, nummer: null, ausgang: '', ausRahmen: false, bestellposition: '', wunschtermin: '', teile: null, preis: null, preisgrund: '', preiseinheit: '' }
  if (p.artikel && p.art !== 'Zuschnitt') return { ...neuePosition('Artikel'), ...leer, artikel: p.artikel, menge: p.menge, einheit: p.einheit, kundenSachnummer: p.kundenSachnummer, text: p.text, beistellung: p.beistellung, zeugnis: p.zeugnis }
  return { ...p, ...leer, ...(p.art === 'Zuschnitt' ? { bezeichnung: '', bezeichnungEn: '', lieferzeitAt: '', ...(p.werkstoff ? { artikel: '', index: '' } : {}) } : {}) }
})

/** Hängt Positionen an; eine noch leere Zeile davor weicht. Der Wunschtermin gilt meist für die ganze Bestellung. */
export function mitPositionen(f: AuftragFormular, dazu: readonly PositionFormular[]): AuftragFormular {
  const bleiben = f.positionen.filter((p) => p.id !== null || p.artikel.trim() || p.menge.trim() || p.bezeichnung.trim() || p.text.trim() || p.werkstoff.trim() || p.laengeMm.trim())
  const wunschtermin = bleiben.findLast((p) => p.wunschtermin)?.wunschtermin ?? ''
  return { ...f, positionen: [...bleiben, ...dazu.map((p) => (p.art === 'Text' ? p : { ...p, wunschtermin }))] }
}

/** Alle Unterschiede zu damals, mit dem Teil davor, sobald es mehrere sind. */
export function vorlagenhinweise(v: Auftragsvorlage, mitTeil = v.neu.positionen.length > 1): { text: string; warnung: boolean }[] {
  const ort = new Map(v.neu.positionen.map((p, i) => [p.nummer, `${i + 1}. ${p.artikel ?? p.bezeichnung}`]))
  const teil = (h: Vorlagenhinweis) => (h.position === null || !mitTeil ? '' : `${ort.get(h.position) ?? h.position}: `)
  const reihe = (h: Vorlagenhinweis) => h.position ?? 0
  return [...(v.preishinweise ?? []), ...v.hinweise].sort((a, b) => reihe(a) - reihe(b)).map((h) => ({ text: `${teil(h)}${h.text}`, warnung: h.warnung }))
}
export const vorlagentitel = (v: Pick<Auftragsvorlage, 'auftrag' | 'eingang'>): string => `Aus Auftrag ${v.auftrag} vom ${formatDate(v.eingang)} übernommen.`

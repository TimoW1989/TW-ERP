// Zuschnittvorgaben (OMB2): Schnittfuge, Mindestrest, Besäumrand und Zugaben des Mandanten; der Verschnittplan (KA31) rechnet damit.
import { anfrage, type Aenderung } from './api'
import { feldwert, parseNumber, zahlmeldung } from './format'
import type { Protokollnamen } from './protokoll'

export interface Zuschnittvorgaben {
  fugeMm: number
  /** Bis einschließlich dieser Dicke gilt fugeMm, darüber fugeDickMm. */
  fugeGrenzdickeMm: number
  fugeDickMm: number
  festeFugeMm: number | null
  restKurzMm: number
  restLangMm: number
  /** Lagerplatten; Pressplatten haben pressrandMm. */
  besaeumrandMm: number
  pressrandMm: number
  /** Platz für den Spanner, solange die Säge nichts nennt. */
  klemmrandMm: number
  hobelzugabeMm: number
  aufmassMm: number | null
  teileabstandMm: number | null
  drehen: boolean
}
export interface Vorgabenstand { vorgaben: Zuschnittvorgaben; auslieferung: boolean; version: number }

const V = '/api/material/zuschnittvorgaben'
export const getZuschnittvorgaben = (signal?: AbortSignal) => anfrage<Vorgabenstand>('GET', V, undefined, signal)
export const updateZuschnittvorgaben = (v: Partial<Zuschnittvorgaben>, version: number) => anfrage<Vorgabenstand>('PUT', V, { ...v, version })
export const getZuschnittvorgabenAenderungen = (signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${V}/aenderungen`, undefined, signal)

export type Vorgabenfeld = Exclude<keyof Zuschnittvorgaben, 'drehen'>
export type Vorgabenformular = Record<Vorgabenfeld, string> & { fest: boolean; drehen: boolean }

export const VORGABENFELDER: readonly Vorgabenfeld[] = ['fugeMm', 'fugeGrenzdickeMm', 'fugeDickMm', 'festeFugeMm', 'restKurzMm', 'restLangMm', 'besaeumrandMm', 'pressrandMm', 'klemmrandMm', 'hobelzugabeMm', 'aufmassMm', 'teileabstandMm']

/** Feldnamen im Änderungsprotokoll. */
export const VORGABENNAMEN: Protokollnamen = { felder: {
  FugeMm: 'Fuge', FugeGrenzdickeMm: 'Grenzdicke', FugeDickMm: 'Fuge darüber', FesteFugeMm: 'Feste Fuge', RestKurzMm: 'Mindestrest kurze Seite', RestLangMm: 'Mindestrest lange Seite',
  BesaeumrandMm: 'Besäumrand Lagerplatten', PressrandMm: 'Besäumrand Pressplatten', KlemmrandMm: 'Klemmrand', HobelzugabeMm: 'Hobelzugabe', AufmassMm: 'Aufmaß je Seite', TeileabstandMm: 'Abstand der Teile', Drehen: 'Drehen erlaubt',
} }

export function vorgabenformular(v: Zuschnittvorgaben): Vorgabenformular {
  return { ...(Object.fromEntries(VORGABENFELDER.map((k) => [k, feldwert(v[k])])) as Record<Vorgabenfeld, string>), fest: v.festeFugeMm !== null, drehen: v.drehen }
}

/** Nur, was keine Zahl ist, meldet die Seite selbst; Bereiche und Pflichtfelder prüft der Server. */
export function vorgabenAus(f: Vorgabenformular): { eingabe: Partial<Zuschnittvorgaben>; fehler: Partial<Record<Vorgabenfeld, string>> } {
  const fehler: Partial<Record<Vorgabenfeld, string>> = {}
  const werte = Object.fromEntries(VORGABENFELDER.map((k) => {
    if (!f[k].trim() || (k === 'festeFugeMm' && !f.fest)) return [k, null]
    const n = parseNumber(f[k])
    if (Number.isNaN(n)) fehler[k] = zahlmeldung(f[k], 'Eine Zahl, zum Beispiel 5 oder 4,5.')
    return [k, Number.isNaN(n) ? null : n]
  })) as Partial<Zuschnittvorgaben>
  if (f.fest && !f.festeFugeMm.trim()) fehler.festeFugeMm = 'Die feste Fuge eintragen oder den Haken entfernen.'
  return { eingabe: { ...werte, drehen: f.drehen }, fehler }
}

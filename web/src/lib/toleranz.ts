// Toleranzen von Platten und Zuschnitten: ein Feld für „0,3“, „±0,3“ und „-0/+4“, dazu die Vorgaben des Mandanten (OMB1).
import { useEffect, useState } from 'react'
import { anfrage } from './api'
import { feldwert, parseNumber } from './format'

/** Ohne Vorzeichen in mm: −0/+4 ist { minusMm: 0, plusMm: 4 }. */
export interface Dickentoleranz { minusMm: number; plusMm: number }
/** Ganze gehobelte Platten nach ihrer Dicke; jede Grenze zählt noch zur dünneren Stufe. */
export interface Plattentoleranzen { duenn: Dickentoleranz; mittel: Dickentoleranz; dick: Dickentoleranz; duennBisMm: number; mittelBisMm: number }
export interface Toleranzvorgaben { gehobelt: Dickentoleranz; pressblank: Dickentoleranz; laengeBreite: string; version: number; platte: Plattentoleranzen }

export const TOLERANZ_HINWEIS = 'Zum Beispiel 0,3 oder -0/+0,5.'
/** „± 0,3“, sonst „−0/+4“. */
export const toleranzText = (t: Dickentoleranz): string => (t.minusMm === t.plusMm ? `± ${feldwert(t.plusMm)}` : `−${feldwert(t.minusMm)}/+${feldwert(t.plusMm)}`)

/** null, wenn der Text keine Toleranz ist (oder beide Seiten 0 sind). Eine 0 braucht neben der anderen Seite kein Vorzeichen: „0/+0,2“. */
export function liesToleranz(text: string): Dickentoleranz | null {
  const t = text.replace(/[−–]/g, '-').replace(/\s|mm$/g, '').replace(/^(?:±|\+\/-|\+-)/, '').replace(/^0+(?:,0+)?\/([+-])/, (_, v: string) => `${v === '+' ? '-' : '+'}0/${v}`).replace(/^([+-])([\d,.]+)\/0+(?:,0+)?$/, (_, v: string, wert: string) => `${v}${wert}/${v === '+' ? '-' : '+'}0`)
  const zwei = /^-([\d,.]+)[/]?\+([\d,.]+)$/.exec(t) ?? /^\+([\d,.]+)[/]?-([\d,.]+)$/.exec(t)
  const [minusMm, plusMm] = zwei ? (t.startsWith('-') ? [parseNumber(zwei[1] ?? ''), parseNumber(zwei[2] ?? '')] : [parseNumber(zwei[2] ?? ''), parseNumber(zwei[1] ?? '')]) : [parseNumber(t), parseNumber(t)]
  return minusMm >= 0 && plusMm >= 0 && minusMm + plusMm > 0 ? { minusMm, plusMm } : null
}
/** Felder der Schnittstelle: nach unten nur, wenn es anders ist als nach oben. */
export const alsFelder = (t: Dickentoleranz | null): { dickentoleranzMm: number | null; dickentoleranzMinusMm: number | null } => ({ dickentoleranzMm: t?.plusMm ?? null, dickentoleranzMinusMm: t && t.minusMm !== t.plusMm ? t.minusMm : null })
export const ausFeldern = (plus: number | null, minus: number | null | undefined): Dickentoleranz | null => (plus === null && minus == null ? null : { plusMm: plus ?? 0, minusMm: minus ?? plus ?? 0 })

const T = '/api/material/toleranzen'
export const getToleranzen = (signal?: AbortSignal) => anfrage<Toleranzvorgaben>('GET', T, undefined, signal)
export const updateToleranzen = (e: Toleranzvorgaben) => anfrage<Toleranzvorgaben>('PUT', T, e)
/** Was ohne Eintrag gilt; bis zur Antwort und ohne Recht null. */
export function useToleranzen(gebraucht = true): Toleranzvorgaben | null {
  const [vorgaben, setVorgaben] = useState<Toleranzvorgaben | null>(null)
  useEffect(() => {
    if (!gebraucht) return
    const ctrl = new AbortController()
    getToleranzen(ctrl.signal).then(setVorgaben, () => undefined)
    return () => ctrl.abort()
  }, [gebraucht])
  return vorgaben
}
/** „± 0,2“ für die Oberfläche; ohne Angabe die des Hobelns, weil ein Zuschnitt sonst gehobelt ist. */
export const dickenvorgabe = (v: Toleranzvorgaben | null, oberflaeche: string): string => (v ? toleranzText(oberflaeche === 'Pressblank' ? v.pressblank : v.gehobelt) : 'Vorgabe')

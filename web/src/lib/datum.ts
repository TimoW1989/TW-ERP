// Datum und Zeiträume für Kapazität und Betriebskalender. Daten kommen als ISO-Text „2027-03-22“ (DateOnly) vom Server.
import type { Schichtmodell } from './api'
import { formatNumber } from './format'

export const WOCHENTAGE = ['Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa', 'So'] as const

const zwei = (n: number) => String(n).padStart(2, '0')

/** Lokales Datum → „2027-03-22“. */
export function isoDate(d: Date): string {
  return `${d.getFullYear()}-${zwei(d.getMonth() + 1)}-${zwei(d.getDate())}`
}

/** „2027-03-22“ → lokales Datum 00:00 (ohne Zeitzonenverschiebung). Ungültig → null. */
export function parseIsoDate(text: string): Date | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(text)
  if (!m) return null
  const d = new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]))
  return isoDate(d) === text ? d : null
}

export function addDays(iso: string, tage: number): string {
  const d = parseIsoDate(iso)
  if (!d) throw new Error(`Ungültiges Datum ${iso}`)
  d.setDate(d.getDate() + tage)
  return isoDate(d)
}

/** Montag der Woche (ISO 8601), in der der Tag liegt. */
export function mondayOf(d: Date): Date {
  const r = new Date(d.getFullYear(), d.getMonth(), d.getDate())
  r.setDate(r.getDate() - ((r.getDay() + 6) % 7))
  return r
}

/** Die nächsten n Wochen ab Montag der laufenden Woche: { von, bis } als ISO-Text. */
export function wochenAb(heute: Date, wochen = 4): { von: string; bis: string } {
  const von = isoDate(mondayOf(heute))
  return { von, bis: addDays(von, wochen * 7 - 1) }
}

/** „2027-03-22“ → „22.03.2027“. */
export function formatDate(iso: string): string {
  const [j, m, t] = iso.split('-')
  return `${t}.${m}.${j}`
}

/** Zeitpunkt vom Server (UTC) → Tag am Ort des Benutzers, „22.12.2026“. Nie den ISO-Text abschneiden: nach Mitternacht wäre das der Vortag. */
export function formatTag(zeitpunkt: string): string {
  const d = new Date(zeitpunkt)
  return Number.isNaN(d.getTime()) ? zeitpunkt : formatDate(isoDate(d))
}

/** Beginn eines laufenden Vorgangs am Ort des Benutzers: heute nur die Uhrzeit, sonst mit Tag davor. */
export function seit(zeitpunkt: string): string {
  const d = new Date(zeitpunkt)
  const uhrzeit = d.toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' })
  return d.toDateString() === new Date().toDateString() ? uhrzeit : `${formatTag(zeitpunkt)}, ${uhrzeit}`
}

/** Zeitraum „22.03.–28.03.2027“; über den Jahreswechsel „28.12.2026–03.01.2027“. */
export function formatRange(von: string, bis: string): string {
  if (von === bis) return formatDate(von)
  const v = formatDate(von)
  return `${von.slice(0, 4) === bis.slice(0, 4) ? v.slice(0, 6) : v}–${formatDate(bis)}`
}

/** Stunden mit zwei Nachkommastellen: 63.75 → „63,75“ (Einheit steht im Spaltenkopf). */
export function formatHours(h: number): string {
  return formatNumber(h, 2)
}

/** Kurzbeschreibung eines Schichtmodells: „Mo–Fr · 2 Schichten · 75,00 h je Woche“. */
export function describeSchichtmodell(m: Pick<Schichtmodell, 'schichten' | 'stundenJeWoche'>): string {
  const tage = [...new Set(m.schichten.map((s) => s.wochentag))].sort((a, b) => a - b)
  if (tage.length === 0) return 'keine Schichten · 0,00 h je Woche'
  const zusammenhaengend = tage.every((t, i) => i === 0 || t === (tage[i - 1] ?? 0) + 1)
  const name = (t: number) => WOCHENTAGE[t - 1] ?? '?'
  const tageText = zusammenhaengend && tage.length > 2 ? `${name(tage[0] ?? 1)}–${name(tage[tage.length - 1] ?? 7)}` : tage.map(name).join(', ')
  const jeTag = Math.max(...tage.map((t) => m.schichten.filter((s) => s.wochentag === t).length))
  return `${tageText} · ${jeTag} ${jeTag === 1 ? 'Schicht' : 'Schichten'} · ${formatHours(m.stundenJeWoche)} h je Woche`
}

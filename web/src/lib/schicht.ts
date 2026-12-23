// Schichtmodell aus einer einfachen Eingabe: gleiche Schichten an den gewählten Wochentagen.
import type { Schicht } from './api'
import { parseNumber } from './format'

export interface Schichtvorlage { beginn: string; ende: string; pause: string }

/** „6“, „6:00“, „06:00“ → „06:00“; ungültig → null. */
export function normalisiereUhrzeit(text: string): string | null {
  const m = /^(\d{1,2})(?::(\d{2}))?$/.exec(text.trim())
  if (!m) return null
  const h = Number(m[1]), min = Number(m[2] ?? '0')
  if (h > 23 || min > 59) return null
  return `${String(h).padStart(2, '0')}:${String(min).padStart(2, '0')}`
}

/** Netto-Minuten einer Schicht (über Mitternacht, gleiche Uhrzeit = 24 h) abzüglich Pause. */
export function nettoMinuten(beginn: string, ende: string, pause: number): number {
  const minuten = (t: string) => Number(t.slice(0, 2)) * 60 + Number(t.slice(3, 5))
  const brutto = (minuten(ende) - minuten(beginn) + 1440) % 1440 || 1440
  return brutto - pause
}

/**
 * Baut die Schichten für alle gewählten Tage (1 = Montag … 7 = Sonntag). Leere Zeilen werden übersprungen.
 * Fehler beschreiben die Zeile; fachliche Regeln (Überschneidung, Pause) prüft der Server.
 */
export function baueSchichten(tage: readonly number[], zeilen: readonly Schichtvorlage[]): { schichten: Schicht[]; fehler: string | null } {
  const schichten: Schicht[] = []
  const gefuellt = zeilen.filter((z) => z.beginn.trim() || z.ende.trim())
  if (tage.length === 0) return { schichten, fehler: 'Mindestens einen Wochentag wählen.' }
  if (gefuellt.length === 0) return { schichten, fehler: 'Mindestens eine Schicht mit Beginn und Ende eintragen.' }
  for (const [i, z] of gefuellt.entries()) {
    const beginn = normalisiereUhrzeit(z.beginn)
    const ende = normalisiereUhrzeit(z.ende)
    const pause = z.pause.trim() === '' ? 0 : parseNumber(z.pause)
    if (!beginn || !ende) return { schichten: [], fehler: `Schicht ${i + 1}: Beginn und Ende als Uhrzeit eintragen, z. B. 06:00.` }
    if (!Number.isInteger(pause) || pause < 0) return { schichten: [], fehler: `Schicht ${i + 1}: Pause in ganzen Minuten eintragen.` }
    for (const t of [...tage].sort((a, b) => a - b)) schichten.push({ wochentag: t, beginn, ende, pauseMinuten: pause })
  }
  return { schichten, fehler: null }
}

/** Eine Zeile im Editor „Schichtmodell ändern“: jede Schicht einzeln mit Wochentag. */
export interface Schichtzeile { wochentag: number; beginn: string; ende: string; pause: string }

/** Gespeicherte Schichten → Editorzeilen (sortiert nach Tag und Beginn). */
export function zeilenAusSchichten(schichten: readonly Schicht[]): Schichtzeile[] {
  return [...schichten]
    .sort((a, b) => a.wochentag - b.wochentag || a.beginn.localeCompare(b.beginn))
    .map((s) => ({ wochentag: s.wochentag, beginn: s.beginn, ende: s.ende, pause: String(s.pauseMinuten) }))
}

/**
 * Editorzeilen → Schichten. Leere Zeilen (ohne Beginn und Ende) entfallen; ein Modell ohne Schichten ist erlaubt
 * (z. B. vorübergehend stillgelegt). Fehler nennen die Zeile; Überschneidungen prüft der Server.
 */
export function pruefeSchichtzeilen(zeilen: readonly Schichtzeile[]): { schichten: Schicht[]; fehler: string | null } {
  const schichten: Schicht[] = []
  for (const [i, z] of zeilen.entries()) {
    if (!z.beginn.trim() && !z.ende.trim()) continue
    const beginn = normalisiereUhrzeit(z.beginn)
    const ende = normalisiereUhrzeit(z.ende)
    const pause = z.pause.trim() === '' ? 0 : parseNumber(z.pause)
    if (!Number.isInteger(z.wochentag) || z.wochentag < 1 || z.wochentag > 7) return { schichten: [], fehler: `Zeile ${i + 1}: Wochentag wählen.` }
    if (!beginn || !ende) return { schichten: [], fehler: `Zeile ${i + 1}: Beginn und Ende als Uhrzeit eintragen, z. B. 06:00.` }
    if (!Number.isInteger(pause) || pause < 0) return { schichten: [], fehler: `Zeile ${i + 1}: Pause in ganzen Minuten eintragen.` }
    schichten.push({ wochentag: z.wochentag, beginn, ende, pauseMinuten: pause })
  }
  return { schichten: schichten.sort((a, b) => a.wochentag - b.wochentag || a.beginn.localeCompare(b.beginn)), fehler: null }
}

/** Netto-Stunden je Woche (ein Platz, 100 %) für die Vorschau im Editor; über Mitternacht zählt zum Beginntag. */
export function stundenJeWoche(schichten: readonly Schicht[]): number {
  return schichten.reduce((s, x) => s + nettoMinuten(x.beginn, x.ende, x.pauseMinuten), 0) / 60
}

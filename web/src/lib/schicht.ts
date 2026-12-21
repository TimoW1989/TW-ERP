// Schichtmodell aus einer einfachen Eingabe: gleiche Schichten an den gewählten Wochentagen.
import type { Schicht } from './api'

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
    const pause = z.pause.trim() === '' ? 0 : Number(z.pause)
    if (!beginn || !ende) return { schichten: [], fehler: `Schicht ${i + 1}: Beginn und Ende als Uhrzeit eintragen, z. B. 06:00.` }
    if (!Number.isInteger(pause) || pause < 0) return { schichten: [], fehler: `Schicht ${i + 1}: Pause in ganzen Minuten eintragen.` }
    for (const t of [...tage].sort((a, b) => a - b)) schichten.push({ wochentag: t, beginn, ende, pauseMinuten: pause })
  }
  return { schichten, fehler: null }
}

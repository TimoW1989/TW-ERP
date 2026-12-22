// Erfolgsmeldung, die einen Seitenwechsel überlebt: nach dem Löschen steht sie über der Liste. Sie verschwindet beim
// nächsten Seitenwechsel oder per ×. Meldungen auf derselben Seite bleiben Sache der Seite (MessageStrip).
import { useSyncExternalStore } from 'react'

export interface Seitenmeldung { titel: string; text: string }
let aktuell: { meldung: Seitenmeldung; wechsel: number } | null = null
const hoerer = new Set<() => void>()
const melde = () => hoerer.forEach((h) => h())

/** Vor dem Seitenwechsel (`onOpen`) aufrufen. */
export function meldeNachWechsel(titel: string, text = '') {
  aktuell = { meldung: { titel, text }, wechsel: 0 }
  melde()
}
export function schliesseSeitenmeldung() {
  aktuell = null
  melde()
}
/** App ruft das bei jedem Seitenwechsel: der erste führt zur Zielseite, der zweite von ihr weg. */
export function seiteGewechselt() {
  if (!aktuell) return
  if (aktuell.wechsel > 0) schliesseSeitenmeldung()
  else aktuell.wechsel++
}
export const useSeitenmeldung = (): Seitenmeldung | null =>
  useSyncExternalStore((h) => { hoerer.add(h); return () => { hoerer.delete(h) } }, () => aktuell?.meldung ?? null)

// Fokusregeln aller Seiten: beim Öffnen ins Suchfeld bzw. erste Feld, nach einer abgelehnten Eingabe ins erste fehlerhafte.
import { useEffect } from 'react'
import { flushSync } from 'react-dom'

const FELDER = 'input:not([type="checkbox"]):not([type="radio"]):not([type="hidden"]), textarea, button[role="combobox"]'
const bereit = (el: HTMLElement) => !el.matches(':disabled, [readonly]') && !el.closest('[hidden]')

/**
 * Suchfeld der Liste, sonst das erste Eingabefeld des Formulars, sonst das erste Feld der Seite. null, solange das Formular noch
 * lädt (gesperrtes fieldset) und wenn die Seite nur anzeigt: ein Nebenfeld wie der Proberechner soll den Fokus nicht bekommen.
 * Ein Feld unter `data-kein-startfeld` bekommt ihn nie von selbst.
 */
export function startfeld(seite: ParentNode): HTMLElement | null {
  const suche = seite.querySelector<HTMLElement>('[role="search"] input')
  if (suche && bereit(suche)) return suche
  if (seite.querySelector('fieldset:disabled')) return null
  // Die Seite nennt ihr erstes sinnvolles Feld selbst, z. B. weil alles davor schon ausgefüllt ist.
  const genannt = seite.querySelector<HTMLElement>('[data-startfeld]')
  if (genannt && bereit(genannt)) return genannt
  const alle = [...seite.querySelectorAll<HTMLElement>(FELDER)].filter((el) => bereit(el) && !el.closest('[data-kein-startfeld]'))
  return alle.find((el) => el.closest('form')) ?? alle[0] ?? null
}

const WARTEN_MS = 5000

/**
 * Setzt nach jedem Seitenwechsel den Startfokus. Formulare sind bis zum Ende des Ladens gesperrt, deshalb wartet der Hook auf
 * das erste freie Feld – höchstens 5 s und nur, solange der Benutzer nichts anderes tut. Auf Touch bleibt der Fokus weg
 * (sonst klappt die Bildschirmtastatur auf).
 */
export function useStartfokus(seite: string, aktiv: boolean) {
  useEffect(() => {
    const main = document.querySelector<HTMLElement>('main:not([hidden])')
    if (!aktiv || !main || window.matchMedia?.('(pointer: coarse)').matches) return
    let fertig = false
    const beende = () => {
      fertig = true
      beobachter.disconnect()
      window.clearTimeout(ende)
      window.removeEventListener('keydown', beende, true)
      window.removeEventListener('pointerdown', beende, true)
    }
    const versuche = () => {
      if (fertig) return
      if (document.activeElement && document.activeElement !== document.body) { beende(); return }
      const ziel = startfeld(main)
      if (!ziel) return
      beende()
      // Liegt das Feld unter dem Falz, bliebe unsichtbar, wohin man tippt: dann kein Startfokus.
      if (ziel.getBoundingClientRect().bottom <= window.innerHeight) ziel.focus({ preventScroll: true })
    }
    const beobachter = new MutationObserver(versuche)
    const ende = window.setTimeout(beende, WARTEN_MS)
    window.addEventListener('keydown', beende, true)
    window.addEventListener('pointerdown', beende, true)
    beobachter.observe(main, { childList: true, subtree: true, attributes: true, attributeFilter: ['disabled'] })
    versuche()
    return beende
  }, [seite, aktiv])
}

/**
 * Feldfehler setzen und den Fokus ins erste als ungültig markierte Feld stellen: `mitFehlerfokus(() => setFeldfehler(fehler))`.
 * flushSync, weil die Markierung schon im DOM stehen muss.
 */
export function mitFehlerfokus(setze: () => void) {
  flushSync(setze)
  const felder = [...document.querySelectorAll<HTMLElement>('main:not([hidden]) [aria-invalid="true"]')]
  felder.find(bereit)?.focus()
}

/** Sprung aus einer Prüfliste oder über `?feld=` in ein Feld; ohne das Feld geschieht nichts. */
export function fokussiereFeld(id: string): void {
  const ziel = document.getElementById(id)
  ziel?.scrollIntoView({ block: 'center' })
  ziel?.focus({ preventScroll: true })
}

// Zuletzt Tastatur oder Maus? Gemerkt für die ganze Anwendung: Teile der Seite entstehen erst nach dem Tastendruck, der sie zeigt.
let tastatur = false
if (typeof document !== 'undefined') {
  for (const art of ['keydown', 'pointerdown', 'pointermove']) document.addEventListener(art, (e) => { tastatur = e.type === 'keydown' }, true)
}
/** Kam die letzte Eingabe von der Tastatur? Nur dann darf die Seite von selbst blättern; unter dem Mauszeiger rückte sie sonst weg. */
export const zuletztTastatur = (): boolean => tastatur

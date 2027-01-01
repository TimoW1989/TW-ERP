// Zahlenfelder nach dem Verlassen gruppiert zeigen („1500“ → „1.500“): So sieht man, was der Punkt bedeutet hat. Ein Lauscher für alle Felder mit
// inputMode="decimal"; ganze Zahlen (inputMode="numeric") nur mit data-gruppiert, denn dahinter stehen auch Nummern, Uhrzeiten und Minuten.
// Mit data-ungruppiert bleibt ein Feld, wie es getippt ist: Messwerte nehmen keinen Punkt an.
import { gruppiert } from './format'

const istZahlenfeld = (e: EventTarget | null): e is HTMLInputElement =>
  e instanceof HTMLInputElement && (e.inputMode === 'decimal' || e.dataset.gruppiert !== undefined) && e.dataset.ungruppiert === undefined && !e.readOnly && !e.disabled

/** Schreibt wie eine Eingabe, damit React den neuen Text übernimmt. */
function schreibe(feld: HTMLInputElement, text: string) {
  Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')?.set?.call(feld, text)
  feld.dispatchEvent(new Event('input', { bubbles: true }))
}

/** Einmal beim Start; gibt das Abmelden zurück. Nur geänderte Felder: Bloßes Durchlaufen macht nichts „ungesichert“. */
export function gruppiereZahlenfelder(ziel: Document = document): () => void {
  let vorher: { feld: HTMLInputElement; text: string } | null = null
  const rein = (e: FocusEvent) => { vorher = istZahlenfeld(e.target) ? { feld: e.target, text: e.target.value } : null }
  const raus = (e: FocusEvent) => {
    const feld = e.target
    if (!istZahlenfeld(feld) || vorher?.feld !== feld || vorher.text === feld.value) return
    const text = gruppiert(feld.value)
    if (text !== feld.value && (feld.maxLength < 0 || text.length <= feld.maxLength)) schreibe(feld, text)
  }
  ziel.addEventListener('focusin', rein)
  ziel.addEventListener('focusout', raus)
  return () => { ziel.removeEventListener('focusin', rein); ziel.removeEventListener('focusout', raus) }
}

import { useCallback, useEffect, useEffectEvent, useRef } from 'react'

/** Ein Scanner mit englischer Belegung liefert an einem deutschen Rechner „ß“ statt „-“; der Server liest Codes genauso (Scancode.Lies). */
export const scannertext = (getippt: string): string => getippt.replace(/ß(?=\d)/g, '-')

/** Nummer aus dem Code des Fachetiketts („WKWK-000001“), wenn das zuletzt Getippte damit endet. */
export function scannummer(getippt: string): string | null {
  return /WK(WK-\d{6,})$/i.exec(scannertext(getippt))?.[1]?.toUpperCase() ?? null
}

/** Halter, Fachetikett oder Auftragskarte: der ganze Code, wie er gescannt wurde. */
export function scancode(getippt: string): string | null {
  return /(WKWK-\d{6,}|FA\d{4,}-\d{2,}|WH(?=[A-Z0-9-]*\d)[A-Z0-9][A-Z0-9-]{0,19})$/i.exec(scannertext(getippt))?.[0].toUpperCase() ?? null
}

type Feld = HTMLInputElement | HTMLTextAreaElement
interface Anschlag { zeichen: string; feld: Feld | null; vorher: string }
/** Zuletzt Getipptes, für alle Seiten eines: Der erste Scan öffnet oft eine andere Seite, und der zweite tippt schon, während sie entsteht. */
let puffer: Anschlag[] = []

/**
 * Ein Scanner tippt dorthin, wo der Fokus steht, und schließt mit Enter. Ein gescanntes Etikett gilt auf diesen Seiten überall als Nummer:
 * `lies` erkennt sie; im Code stehen vor ihr zwei Zeichen für die Art. Das Enter löst weder den Knopf mit dem Fokus noch das Sichern aus, und das Feld bekommt seinen Text von davor zurück.
 */
export const useScan = (onNummer: (nummer: string) => void, lies: (getippt: string) => string | null = scannummer) => useCode(lies, 2, onNummer)
/** Wie `useScan`, für Seiten, auf denen auch Halter und Auftragskarten gescannt werden. */
export const useScancode = (onCode: (code: string) => void) => useCode(scancode, 0, onCode)

/** `vorsatz`: Zeichen des Codes, die im Ergebnis fehlen. */
function useCode(lies: (getippt: string) => string | null, vorsatz: number, onNummer: (nummer: string) => void) {
  const gelesen = useEffectEvent(onNummer)
  const erkenne = useEffectEvent(lies)
  useEffect(() => {
    const h = (e: KeyboardEvent) => {
      if (e.ctrlKey || e.altKey || e.metaKey) { puffer = []; return }
      if (e.key.length === 1) {
        const feld = e.target instanceof HTMLInputElement || e.target instanceof HTMLTextAreaElement ? e.target : null
        puffer = [...puffer, { zeichen: e.key, feld, vorher: feld?.value ?? '' }].slice(-40)
        return
      }
      if (e.key === 'Shift' || e.key === 'CapsLock') return
      const nummer = e.key === 'Enter' ? erkenne(puffer.map((a) => a.zeichen).join('')) : null
      const anschlaege = nummer ? puffer.slice(-(nummer.length + vorsatz)) : []
      puffer = []
      if (!nummer) return
      e.preventDefault()
      e.stopImmediatePropagation()
      // Wechselte die Seite oder der Fokus mitten im Code, steht er auf mehrere Felder verteilt; je Feld zählt der Text vor dem ersten Zeichen.
      for (const [feld, vorher] of new Map(anschlaege.reverse().map((a) => [a.feld, a.vorher]))) if (feld?.isConnected) setzeZurueck(feld, vorher)
      gelesen(nummer)
    }
    window.addEventListener('keydown', h, true)
    return () => window.removeEventListener('keydown', h, true)
  }, [vorsatz])
}

/**
 * Getipptes, das in keinem Textfeld landet, kommt ins Scanfeld: Sonst löste das Enter eines unbekannten Codes den Knopf aus, der gerade den Fokus hat.
 * Das Ergebnis sagt, ob eine Taste schon unten ist, ihr Zeichen aber noch in keinem Feld steht. Wer dann den Fokus versetzt, verliert es.
 */
export function useUmlenken(leere: () => HTMLInputElement | null): () => boolean {
  const unterwegs = useRef(false)
  const lenke = useEffectEvent((e: KeyboardEvent) => {
    if (e.ctrlKey || e.altKey || e.metaKey || e.key.length !== 1) return
    unterwegs.current = true
    if (e.key === ' ' || document.querySelector('dialog[open]')) return
    const t = e.target
    if (t instanceof HTMLButtonElement && t.getAttribute('role') === 'combobox' && t.getAttribute('aria-expanded') !== 'true') {
      // Die geschlossene Auswahl spränge sonst zum Anfangsbuchstaben und verschluckte den Code; in der offenen wird gesucht.
      e.stopPropagation()
      leere()?.focus()
      return
    }
    if (t instanceof HTMLElement && t.closest('.tw-auswahl')) return
    if (t instanceof HTMLTextAreaElement || (t instanceof HTMLInputElement && t.type !== 'radio' && t.type !== 'checkbox' && (t.inputMode !== 'decimal' || !/[a-z]/i.test(e.key)))) return
    leere()?.focus()
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => lenke(e)
    const da = () => { unterwegs.current = false }
    window.addEventListener('keydown', h, true)
    window.addEventListener('input', da, true)
    window.addEventListener('keyup', da, true)
    return () => { window.removeEventListener('keydown', h, true); window.removeEventListener('input', da, true); window.removeEventListener('keyup', da, true) }
  }, [])
  return useCallback(() => unterwegs.current, [])
}

/** Über den Setter des Browsers, damit React die Änderung als Eingabe sieht. */
function setzeZurueck(feld: Feld, wert: string) {
  const klasse = feld instanceof HTMLTextAreaElement ? HTMLTextAreaElement : HTMLInputElement
  Object.getOwnPropertyDescriptor(klasse.prototype, 'value')?.set?.call(feld, wert)
  feld.dispatchEvent(new Event('input', { bubbles: true }))
}

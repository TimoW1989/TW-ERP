import { useEffect, useEffectEvent } from 'react'

/** Nummer aus dem Code des Fachetiketts („WKWK-000001“), wenn das zuletzt Getippte damit endet. */
export function scannummer(getippt: string): string | null {
  return /WK(WK-\d{6,})$/i.exec(getippt)?.[1]?.toUpperCase() ?? null
}

type Feld = HTMLInputElement | HTMLTextAreaElement
interface Anschlag { zeichen: string; feld: Feld | null; vorher: string }

/**
 * Ein Scanner tippt dorthin, wo der Fokus steht, und schließt mit Enter. Ein gescanntes Etikett gilt auf diesen Seiten überall als Nummer:
 * `lies` erkennt sie; im Code stehen vor ihr zwei Zeichen für die Art. Das Enter löst weder den Knopf mit dem Fokus noch das Sichern aus, und das Feld bekommt seinen Text von davor zurück.
 */
export function useScan(onNummer: (nummer: string) => void, lies: (getippt: string) => string | null = scannummer) {
  const gelesen = useEffectEvent(onNummer)
  const erkenne = useEffectEvent(lies)
  useEffect(() => {
    let puffer: Anschlag[] = []
    const h = (e: KeyboardEvent) => {
      if (e.ctrlKey || e.altKey || e.metaKey) { puffer = []; return }
      if (e.key.length === 1) {
        const feld = e.target instanceof HTMLInputElement || e.target instanceof HTMLTextAreaElement ? e.target : null
        puffer = [...puffer, { zeichen: e.key, feld, vorher: feld?.value ?? '' }].slice(-40)
        return
      }
      if (e.key === 'Shift' || e.key === 'CapsLock') return
      const nummer = e.key === 'Enter' ? erkenne(puffer.map((a) => a.zeichen).join('')) : null
      const erster = nummer ? puffer.at(-(nummer.length + 2)) : undefined
      puffer = []
      if (!nummer) return
      e.preventDefault()
      e.stopImmediatePropagation()
      if (erster?.feld?.isConnected) setzeZurueck(erster.feld, erster.vorher)
      gelesen(nummer)
    }
    window.addEventListener('keydown', h, true)
    return () => window.removeEventListener('keydown', h, true)
  }, [])
}

/** Über den Setter des Browsers, damit React die Änderung als Eingabe sieht. */
function setzeZurueck(feld: Feld, wert: string) {
  const klasse = feld instanceof HTMLTextAreaElement ? HTMLTextAreaElement : HTMLInputElement
  Object.getOwnPropertyDescriptor(klasse.prototype, 'value')?.set?.call(feld, wert)
  feld.dispatchEvent(new Event('input', { bubbles: true }))
}

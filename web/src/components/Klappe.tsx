import { useEffect, useLayoutEffect, useRef, type ReactNode, type RefObject } from 'react'

/** Abstand zum Feld bzw. zum Fensterrand und größte Höhe der Klappe in px. */
const LUFT = 2
const RAND = 8
const HOECHSTENS = 380

/**
 * Lage der Klappe zum Feld: darunter, wenn sie passt oder dort mehr Platz ist, sonst darüber; waagerecht im Fenster.
 * Reine Rechnung (px im Fenster), damit sie ohne Browser prüfbar ist.
 */
export function klappenlage(feld: { left: number; top: number; bottom: number; width: number }, klappe: { width: number; height: number }, fenster: { width: number; height: number }) {
  const unten = fenster.height - feld.bottom - LUFT - RAND
  const oben = feld.top - LUFT - RAND
  const gewuenscht = Math.min(klappe.height, HOECHSTENS)
  const nachUnten = gewuenscht <= unten || unten >= oben
  const maxHeight = Math.max(0, Math.min(HOECHSTENS, nachUnten ? unten : oben))
  const breite = Math.min(Math.max(klappe.width, feld.width), fenster.width - 2 * RAND)
  return {
    left: Math.max(RAND, Math.min(feld.left, fenster.width - breite - RAND)),
    top: nachUnten ? feld.bottom + LUFT : null,
    bottom: nachUnten ? null : fenster.height - feld.top + LUFT,
    maxHeight,
  }
}

/**
 * Aufklappende Fläche unter einem Feld oder Knopf (Auswahlliste, Menüknopf). Sie liegt in der obersten Ebene des
 * Browsers (popover), Karten, Tabellen und Dialoge schneiden sie deshalb nicht ab; Farben kommen aus den Tokens.
 */
export function Klappe({ anker, onSchliessen, className, children }: {
  anker: RefObject<HTMLElement | null>
  /** Klick außerhalb oder Feld aus dem Bild gescrollt. */
  onSchliessen: () => void
  className?: string
  children: ReactNode
}) {
  const flaeche = useRef<HTMLDivElement>(null)

  useLayoutEffect(() => {
    const el = flaeche.current
    if (!el) return
    // Ohne popover (jsdom in den Tests, sehr alte Browser) reicht die feste Lage aus dem CSS.
    if (typeof el.showPopover !== 'function') el.removeAttribute('popover')
    else if (!el.matches(':popover-open')) el.showPopover()
  }, [])

  // Nach jedem Rendern: gefilterte Listen ändern ihre Höhe.
  useLayoutEffect(() => {
    const el = flaeche.current
    const a = anker.current
    if (!el || !a) return
    const setze = () => {
      const r = a.getBoundingClientRect()
      el.style.minWidth = `${r.width}px`
      el.style.maxHeight = 'none'
      const l = klappenlage(r, { width: el.offsetWidth, height: el.offsetHeight }, { width: window.innerWidth, height: window.innerHeight })
      el.style.left = `${l.left}px`
      el.style.top = l.top === null ? 'auto' : `${l.top}px`
      el.style.bottom = l.bottom === null ? 'auto' : `${l.bottom}px`
      el.style.maxHeight = `${l.maxHeight}px`
    }
    setze()
    const onScroll = (e: Event) => {
      if (e.target instanceof Node && el.contains(e.target)) return
      const r = a.getBoundingClientRect()
      if (r.bottom < 0 || r.top > window.innerHeight) onSchliessen()
      else setze()
    }
    window.addEventListener('scroll', onScroll, true)
    window.addEventListener('resize', setze)
    return () => {
      window.removeEventListener('scroll', onScroll, true)
      window.removeEventListener('resize', setze)
    }
  })

  useEffect(() => {
    const onZeiger = (e: PointerEvent) => {
      if (e.target instanceof Node && !flaeche.current?.contains(e.target) && !anker.current?.contains(e.target)) onSchliessen()
    }
    document.addEventListener('pointerdown', onZeiger, true)
    return () => document.removeEventListener('pointerdown', onZeiger, true)
  }, [anker, onSchliessen])

  return <div ref={flaeche} popover="manual" className={`tw-klappe${className ? ` ${className}` : ''}`}>{children}</div>
}

/** Zeile in ihrer Liste sichtbar machen, ohne die Seite dahinter zu scrollen. */
export function zeigeZeile(liste: HTMLElement | null, zeile: HTMLElement | null) {
  if (!liste || !zeile) return
  const l = liste.getBoundingClientRect()
  const z = zeile.getBoundingClientRect()
  if (z.top < l.top) liste.scrollTop -= l.top - z.top
  else if (z.bottom > l.bottom) liste.scrollTop += z.bottom - l.bottom
}

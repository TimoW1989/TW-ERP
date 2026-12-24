import { useEffect, useEffectEvent, useLayoutEffect, useRef, type ReactNode } from 'react'
import type { Planaufruf } from '../../lib/planaufruf'
import { VerschnittPage } from '../../pages/VerschnittPage'

/**
 * Legt den Verschnittplan über die aufrufende Seite. Sie bleibt geladen und nur verborgen, damit ungesicherte Eingaben, aufgeklappte Zeilen und die Stelle auf der
 * Seite nach dem Zurück noch da sind. Solange der Plan offen ist, muss die Seite ihre eigenen Tasten ruhen lassen.
 */
export function Verschnittebene({ aufruf, absender = '', onZurueck, children }: { aufruf: Planaufruf | null; absender?: string; onZurueck: () => void; children: ReactNode }) {
  const seite = useRef<HTMLDivElement>(null)
  const stelle = useRef<{ oben: number; feld: Element | null } | null>(null)
  const offen = aufruf !== null

  useLayoutEffect(() => {
    if (!offen) return
    const rahmen = seite.current?.closest('main')
    return () => {
      const s = stelle.current
      stelle.current = null
      if (!s) return
      // Erst wenn die Seite wieder sichtbar ist, lassen sich Stelle und Fokus setzen.
      requestAnimationFrame(() => {
        if (rahmen) rahmen.scrollTop = s.oben
        if (s.feld instanceof HTMLElement && s.feld.isConnected) s.feld.focus({ preventScroll: true })
      })
    }
  }, [offen])

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (document.querySelector('dialog[open]')) return
    if (e.key === 'F3') { e.preventDefault(); onZurueck() }
    // Gesichert wird auf der Seite darunter; hier soll wenigstens nicht der Browser fragen, wohin er sie speichern soll.
    else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') e.preventDefault()
  })
  useEffect(() => {
    if (!offen) return
    const taste = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', taste)
    return () => window.removeEventListener('keydown', taste)
  }, [offen])

  return (
    <>
      {/* Der Klick, der den Plan öffnet, kommt hier vorbei: Fokus und Stelle merken, bevor die Seite verborgen wird. */}
      <div ref={seite} className="tw-durchgang" hidden={offen} onClickCapture={() => { stelle.current = { oben: seite.current?.closest('main')?.scrollTop ?? 0, feld: document.activeElement } }}>{children}</div>
      {aufruf ? <VerschnittPage absender={absender} aufruf={aufruf} onZurueck={onZurueck} /> : null}
    </>
  )
}

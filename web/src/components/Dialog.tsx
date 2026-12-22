import { useEffect, useRef, type ReactNode } from 'react'

/**
 * Kleiner Dialog für Rückfragen (Grundlage von RueckfrageDialog und VerlassenDialog). Er sperrt die Seite dahinter, hält den
 * Fokus und gibt ihn beim Schließen zurück; Esc ruft `onAbbruch`. Tasten gehen nicht an die Seite darunter (dort verwirft Esc
 * Eingaben und F3 verlässt die Seite). Den Startfokus trägt `data-startfokus`: am ungefährlichen Knopf oder am Eingabefeld.
 * `formular`: Eingabedialog statt Rückfrage (breiter, `role="dialog"`).
 */
export function Dialog({ id, titel, text, onAbbruch, formular = false, children }: { id: string; titel: string; text?: string; onAbbruch: () => void; formular?: boolean; children: ReactNode }) {
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const d = dialog.current
    const vorher = document.activeElement
    if (d && !d.open) d.showModal()
    // autoFocus von React greift hier nicht: es läuft, bevor der Dialog offen ist.
    d?.querySelector<HTMLElement>('[data-startfokus]')?.focus()
    return () => {
      d?.close()
      if (vorher instanceof HTMLElement && vorher.isConnected) vorher.focus({ preventScroll: true })
    }
  }, [])
  return (
    <dialog ref={dialog} className={formular ? 'tw-dialog tw-frage tw-frage-formular' : 'tw-dialog tw-frage'} role={formular ? 'dialog' : 'alertdialog'} aria-labelledby={`${id}-titel`} aria-describedby={text ? `${id}-text` : undefined}
      onCancel={(e) => { e.preventDefault(); onAbbruch() }}
      onKeyDown={(e) => {
        e.stopPropagation()
        if (e.key === 'F3' || ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's')) e.preventDefault()
      }}>
      <h2 id={`${id}-titel`} className="tw-frage-titel">{titel}</h2>
      {text ? <p id={`${id}-text`}>{text}</p> : null}
      {children}
    </dialog>
  )
}

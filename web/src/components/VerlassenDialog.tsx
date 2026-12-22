import { useEffect, useRef } from 'react'
import type { Verlassenfrage } from '../lib/useRoute'

/**
 * Rückfrage „Ungesicherte Änderungen“ vor dem Verlassen einer Pflegeseite (lib/useRoute). Vorbelegt ist das Weiterarbeiten:
 * Enter und Esc bleiben auf der Seite. Tasten gehen nicht an die Seite darunter (dort verwirft Esc die Eingaben).
 */
export function VerlassenDialog({ frage }: { frage: Verlassenfrage }) {
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const d = dialog.current
    if (d && !d.open) d.showModal()
  }, [])
  return (
    <dialog ref={dialog} className="tw-dialog tw-frage" role="alertdialog" aria-labelledby="frage-titel" aria-describedby="frage-text"
      onCancel={(e) => { e.preventDefault(); frage.bleiben() }}
      onKeyDown={(e) => {
        e.stopPropagation()
        if (e.key === 'F3' || ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's')) e.preventDefault()
      }}>
      <h2 id="frage-titel" className="tw-frage-titel">Ungesicherte Änderungen</h2>
      <p id="frage-text">Die Eingaben auf dieser Seite sind noch nicht gesichert und gehen beim Verlassen verloren.</p>
      <div className="tw-frage-aktionen">
        <button type="button" className="tw-btn tw-btn-emphasized" autoFocus onClick={frage.bleiben}>Weiter bearbeiten</button>
        <button type="button" className="tw-btn tw-btn-negative" onClick={frage.verlassen}>Verlassen ohne Sichern</button>
      </div>
    </dialog>
  )
}

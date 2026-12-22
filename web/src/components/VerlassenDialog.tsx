import type { Verlassenfrage } from '../lib/useRoute'
import { Dialog } from './Dialog'

/**
 * Rückfrage „Ungesicherte Änderungen“ vor dem Verlassen einer Pflegeseite (lib/useRoute). Vorbelegt ist das Weiterarbeiten:
 * Enter und Esc bleiben auf der Seite.
 */
export function VerlassenDialog({ frage }: { frage: Verlassenfrage }) {
  return (
    <Dialog id="frage" titel="Ungesicherte Änderungen" text="Die Eingaben auf dieser Seite sind noch nicht gesichert und gehen beim Verlassen verloren." onAbbruch={frage.bleiben}>
      <div className="tw-frage-aktionen">
        <button type="button" className="tw-btn tw-btn-emphasized" data-startfokus onClick={frage.bleiben}>Weiter bearbeiten</button>
        <button type="button" className="tw-btn tw-btn-negative" onClick={frage.verlassen}>Verlassen ohne Sichern</button>
      </div>
    </Dialog>
  )
}

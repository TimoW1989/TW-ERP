import { einordnungText } from '../../lib/einordnung'
import { feldwert } from '../../lib/format'
import type { Plattenvorschlag as Vorschlag } from '../../lib/preise'

/** Die verlangte Neuware (oder das Regenerat) gibt es in der gewählten Sorte nicht, wohl aber in einer anderen Platte: Ein Klick übernimmt deren Sorte und Farbe. */
export function Plattenvorschlag({ v, name, onUebernehmen }: { v: Vorschlag; name?: string; onUebernehmen?: () => void }) {
  return (
    <p className="tw-va-vorschlag">
      Passende Platte: {[einordnungText(v.rezyklat ?? ''), v.sorte, v.farbe, `${feldwert(v.dickeMm)} mm`].filter(Boolean).join(' ')} ({v.platte} {v.bezeichnung}).
      {onUebernehmen ? <> <button type="button" className="tw-link" aria-label={`Platte ${v.platte} übernehmen${name ? `, ${name}` : ''}`} onClick={onUebernehmen}>Diese Platte nehmen</button></> : null}
    </p>
  )
}

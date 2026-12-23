import { FAELLIG, NIEMAND, type Faellig } from '../lib/leitung'
import { Auswahlliste } from './Auswahlliste'

/** Filter „Fällig“ einer Liste mit Fristen; Überfälliges steht nur unter „überfällig“, heute gehört auch zu dieser Woche. */
export function Faelligfilter({ id, value, disabled, onChange }: { id: string; value: Faellig | ''; disabled?: boolean; onChange: (faellig: string) => void }) {
  return (
    <div className="tw-field">
      <label htmlFor={id} className="tw-label">Fällig</label>
      <div className="tw-control tw-control-select">
        <Auswahlliste id={id} value={value} leer="Alle" disabled={disabled} onChange={(e) => onChange(e.target.value)} eintraege={Object.entries(FAELLIG).map(([wert, text]) => ({ wert, text }))} />
      </div>
    </div>
  )
}

/** Aus der Leitungsübersicht: nur, was bei dieser Person oder Rolle liegt. Der Knopf nimmt den Filter weg. */
export function Beifilter({ bei, onWeg }: { bei: string; onWeg: () => void }) {
  if (!bei) return null
  const wer = bei === NIEMAND ? 'niemandem zugeordnet' : `bei ${bei}`
  return <button type="button" className="tw-btn" aria-label={`Filter „${wer}“ entfernen`} onClick={onWeg}>{wer} <span aria-hidden="true">×</span></button>
}

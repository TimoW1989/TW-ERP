import { useState } from 'react'
import { formatTag } from '../../lib/datum'
import type { Fertigungsauftrag } from '../../lib/fertigung'
import { formatNumber } from '../../lib/format'
import { Auswahlliste } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'

const BLEIBT = 'Menge, Termin und Material dieses Auftrags bleiben.'
const gaenge = (n: number) => `${formatNumber(n, 0)} ${n === 1 ? 'Arbeitsgang' : 'Arbeitsgänge'}`

/** Arbeitsgänge eines früheren Auftrags desselben Teils übernehmen; was dabei wegfällt oder nicht passt, steht vorher da. */
export function Planuebernahme({ a, onUebernehmen, onAbbruch }: { a: Fertigungsauftrag; onUebernehmen: (von: string) => void; onAbbruch: () => void }) {
  const [von, setVon] = useState(a.planquellen[0]?.nummer ?? '')
  const index = a.planquellen.find((q) => q.nummer === von)?.index ?? null
  const da = a.arbeitsgaenge.length
  return (
    <Dialog id="fa-plan" titel="Arbeitsplan übernehmen" onAbbruch={onAbbruch} formular>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); onUebernehmen(von) }}>
        <Field id="fa-plan-von" label="Aus Fertigungsauftrag" hint={BLEIBT}>
          <Auswahlliste id="fa-plan-von" data-startfokus eintraege={a.planquellen.map((q) => ({ wert: q.nummer, text: `${q.nummer}, Index ${q.index ?? '–'}, ${gaenge(q.arbeitsgaenge)}, freigegeben ${formatTag(q.freigegebenAm)}` }))} value={von} onChange={(e) => setVon(e.target.value)} {...fieldAria('fa-plan-von', undefined, BLEIBT)} />
        </Field>
        {index !== a.index ? <MessageStrip tone="warning" title={`Anderer Zeichnungsindex: dort ${index ?? '–'}, hier ${a.index ?? '–'}.`}>Arbeitsgänge, Zeiten und Programme danach mit der Zeichnung vergleichen.</MessageStrip> : null}
        {da > 0 ? <MessageStrip tone="warning" title={`${gaenge(da)} ${da === 1 ? 'ist' : 'sind'} schon da.`}>{da === 1 ? 'Er wird ersetzt.' : 'Sie werden ersetzt.'}</MessageStrip> : null}
        <div className="tw-frage-aktionen"><button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button><button type="submit" className="tw-btn tw-btn-emphasized">{da > 0 ? 'Ersetzen' : 'Übernehmen'}</button></div>
      </form>
    </Dialog>
  )
}

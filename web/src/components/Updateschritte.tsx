import { SCHRITTE, type Schritt } from '../lib/update'

/** Schritte eines Updates mit erledigtem, laufendem und offenem Stand; der Stand steht auch als Wort da. */
export function Updateschritte({ schritt }: { schritt: Schritt | null }) {
  const stelle = SCHRITTE.findIndex((s) => s.schritt === schritt)
  return (
    <ol className="tw-updateschritte" aria-label="Fortschritt des Updates">
      {SCHRITTE.map((s, i) => {
        const stand = schritt === 'rueckfall' ? 'offen' : i < stelle ? 'fertig' : i === stelle ? 'laeuft' : 'offen'
        return (
          <li key={s.schritt} className={`tw-updateschritt tw-updateschritt-${stand}`} aria-current={stand === 'laeuft' ? 'step' : undefined}>
            <span className="tw-updateschritt-marke" aria-hidden="true">{stand === 'fertig' ? '✓' : i + 1}</span>
            <span>{s.text}{stand === 'fertig' ? <span className="tw-visually-hidden"> (erledigt)</span> : stand === 'laeuft' ? ' …' : ''}</span>
          </li>
        )
      })}
    </ol>
  )
}

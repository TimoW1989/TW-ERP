import { useEffect, useState } from 'react'
import { getZuletztBestellt, type Bestelltesteil } from '../../lib/auftragTermine'
import { formatDate } from '../../lib/datum'
import { feldwert } from '../../lib/format'
import { Card } from '../Card'

/** Was der Kunde zuletzt bestellt hat: ein Klick übernimmt das Teil in den neuen Auftrag. Ohne frühere Bestellung steht hier nichts. */
export function Zuletztkarte({ partner, sperre, onUebernehmen }: { partner: string; sperre: boolean; onUebernehmen: (t: Bestelltesteil) => void }) {
  const [teile, setTeile] = useState<Bestelltesteil[]>([])
  useEffect(() => {
    const ctrl = new AbortController()
    // Nur eine Hilfe: Ohne sie lässt sich der Auftrag genauso erfassen.
    getZuletztBestellt(partner, ctrl.signal).then(setTeile, () => undefined)
    return () => ctrl.abort()
  }, [partner])
  if (teile.length === 0) return null
  return (
    <Card title="Zuletzt bestellt" id="card-vo-zuletzt">
      <ul className="tw-list-plain tw-vo-zuletzt" aria-label="Zuletzt bestellt">
        {teile.map((t) => {
          const name = t.masse ?? ([t.artikel ?? t.zeichnungsnummer, t.bezeichnung].filter(Boolean).join(' '))
          return (
            <li key={`${t.auftrag}/${t.position}`}>
              <span>{name}<span className="tw-caption tw-vo-unten">{`${feldwert(t.menge)} ${t.einheitText} am ${formatDate(t.eingang)}`}</span></span>
              <button type="button" className="tw-btn tw-btn-transparent" disabled={sperre} aria-label={`${name} übernehmen`} onClick={() => onUebernehmen(t)}>Übernehmen</button>
            </li>
          )
        })}
      </ul>
    </Card>
  )
}

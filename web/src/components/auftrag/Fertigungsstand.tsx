import { useEffect, useState } from 'react'
import { anfrage } from '../../lib/api'
import { hrefFor, routeForTcode } from '../../lib/router'
import { Card } from '../Card'

interface Bindung { position: number; text: string; transaktion: string | null }

/** Was andere Module zu den Positionen schon tun, z. B. „40 von 100 gefertigt“: Wer den Auftrag ändert, soll es wissen. */
export function Fertigungsstand({ auftrag, stand }: { auftrag: string; stand: number }) {
  const [bindungen, setBindungen] = useState<Bindung[]>([])
  useEffect(() => {
    const ctrl = new AbortController()
    // Der Auftrag steht auch ohne diese Auskunft.
    anfrage<Bindung[]>('GET', `/api/auftrag/auftraege/${encodeURIComponent(auftrag)}/bindungen`, undefined, ctrl.signal).then(setBindungen, () => undefined)
    return () => ctrl.abort()
  }, [auftrag, stand])
  if (bindungen.length === 0) return null
  return (
    <Card title="Stand der Fertigung" id="card-vo-fertigung">
      <ul className="tw-list-plain">
        {bindungen.map((b, i) => {
          const ziel = b.transaktion ? routeForTcode(b.transaktion) : null
          return <li key={i}>{`Position ${b.position}: `}{ziel ? <a className="tw-link" href={hrefFor(ziel)}>{b.text}</a> : b.text}</li>
        })}
      </ul>
    </Card>
  )
}

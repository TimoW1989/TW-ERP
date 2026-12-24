import { useEffect, useState } from 'react'
import { fehlertext } from '../lib/api'
import { getBetriebsmittelliste, type Betriebsmittel } from '../lib/betriebsmittel'
import { formatNumber } from '../lib/format'
import { hrefFor } from '../lib/router'

/** Pressformen einer Presse (CR02); zugeordnet wird an der Form (CF02), sie trägt das Format. */
export function Pressformen({ presse, anlegen }: { presse: string; anlegen: boolean }) {
  const [stand, setStand] = useState<{ presse: string; formen: Betriebsmittel[]; fehler: string | null } | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getBetriebsmittelliste({ art: 'Pressform', arbeitsplatz: presse }, ctrl.signal).then(
      (formen) => setStand({ presse, formen, fehler: null }),
      (e: unknown) => { if (!ctrl.signal.aborted) setStand({ presse, formen: [], fehler: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [presse])
  const aktuell = stand?.presse === presse ? stand : null
  return (
    <div>
      <h3>Pressformen</h3>
      {aktuell?.fehler ? <p className="tw-msg-error">{`Pressformen nicht geladen: ${aktuell.fehler}`}</p> : null}
      {aktuell && !aktuell.fehler && aktuell.formen.length === 0 ? <p className="tw-muted">Noch keine Pressform zugeordnet. Ohne Form gibt es kein Format.</p> : null}
      {aktuell && aktuell.formen.length > 0 ? (
        <ul className="tw-vs-roh">
          {aktuell.formen.map((f) => (
            <li key={f.id}><a className="tw-link" href={hrefFor({ page: 'betriebsmittel', nummer: f.nummer })}>{f.nummer} {f.bezeichnung}, {formatNumber(f.formatLaengeMm ?? 0, 0)} × {formatNumber(f.formatBreiteMm ?? 0, 0)} mm</a>{f.einsetzbar ? '' : ` (${f.statusText})`}</li>
          ))}
        </ul>
      ) : null}
      <p className="tw-caption">Das Format steht an der Form, die Presse wird dort zugeordnet.{anlegen ? <> <a className="tw-link" href={hrefFor({ page: 'betriebsmittel-anlegen' })}>Pressform anlegen (CF01)</a></> : null}</p>
    </div>
  )
}

import { fehlertext } from '../lib/api'
import { useEffect, useState } from 'react'
import { getAnmeldeprotokoll, type Anmeldeereignis } from '../lib/benutzer'
import { zeitpunkt } from '../lib/protokoll'
import { Card } from './Card'
import { StatusBadge } from './StatusBadge'

/** SU01, Abschnitt „Anmeldungen“: letzte Anmeldeereignisse des Benutzers (erfolgreich, fehlgeschlagen, Sperre, Abmeldung). */
export function Anmeldungen({ benutzerId }: { benutzerId: string }) {
  const [zeilen, setZeilen] = useState<Anmeldeereignis[] | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getAnmeldeprotokoll(benutzerId, ctrl.signal).then(setZeilen, (e: unknown) => {
      if (!ctrl.signal.aborted) setFehler(fehlertext(e))
    })
    return () => ctrl.abort()
  }, [benutzerId])
  return (
    <Card title="Anmeldungen" id="su01-anmeldungen">
      {fehler ? <p className="tw-msg-error">{`Anmeldungen nicht geladen: ${fehler}`}</p> : null}
      {zeilen?.length === 0 ? <p className="tw-muted">Noch keine Anmeldung protokolliert.</p> : null}
      {zeilen && zeilen.length > 0 ? (
        <table className="tw-table" aria-labelledby="su01-anmeldungen">
          <thead>
            <tr>
              <th scope="col">Zeit</th>
              <th scope="col">Ereignis</th>
              <th scope="col">Mandant</th>
              <th scope="col">Adresse</th>
              <th scope="col">Ergebnis</th>
            </tr>
          </thead>
          <tbody>
            {zeilen.slice(0, 50).map((z) => (
              <tr key={z.id}>
                <td>{zeitpunkt(z.zeit)}</td>
                <td>{z.art}</td>
                <td className="tw-mono">{z.mandant ?? '–'}</td>
                <td className="tw-mono">{z.ip ?? '–'}</td>
                <td>{z.erfolg ? <StatusBadge tone="positive">Erfolg</StatusBadge> : <StatusBadge tone="negative">Fehlgeschlagen</StatusBadge>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : null}
    </Card>
  )
}

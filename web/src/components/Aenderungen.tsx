import { useEffect, useState } from 'react'
import type { Aenderung } from '../lib/api'
import { feldname, protokollwert, zeitpunkt } from '../lib/protokoll'
import { Card } from './Card'

/**
 * Abschnitt „Änderungen“ am Einzelsatz (KA02, CR02): wer hat wann was geändert, alt → neu.
 * Felder ohne Feldberechtigung liefert der Server nicht; ihre Zahl steht als Hinweis darunter.
 */
export function Aenderungen({ laden, stand }: { laden: (signal: AbortSignal) => Promise<Aenderung[]>; stand: string }) {
  const [zeilen, setZeilen] = useState<Aenderung[] | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)

  useEffect(() => {
    const ctrl = new AbortController()
    laden(ctrl.signal).then(
      (z) => { setZeilen(z); setFehler(null) },
      (e: unknown) => { if (!ctrl.signal.aborted) setFehler(e instanceof Error ? e.message : String(e)) },
    )
    return () => ctrl.abort()
    // stand (z. B. Version) lädt nach dem Sichern neu.
  }, [laden, stand])

  const verborgen = zeilen?.reduce((s, z) => s + z.verborgen, 0) ?? 0
  return (
    <Card title="Änderungen" id="card-aenderungen">
      {fehler ? <p className="tw-msg-error">{`Änderungen nicht geladen: ${fehler}`}</p> : null}
      {zeilen === null && !fehler ? <p className="tw-muted">Änderungen werden geladen …</p> : null}
      {zeilen?.length === 0 ? <p className="tw-muted">Noch keine Änderungen protokolliert.</p> : null}
      {zeilen && zeilen.length > 0 ? (
        <table className="tw-table" aria-labelledby="card-aenderungen">
          <thead>
            <tr>
              <th scope="col">Zeit</th>
              <th scope="col">Benutzer</th>
              <th scope="col">Aktion</th>
              <th scope="col">Feld</th>
              <th scope="col">Alt</th>
              <th scope="col">Neu</th>
            </tr>
          </thead>
          <tbody>
            {zeilen.flatMap((z) => {
              const felder = z.felder.length > 0 ? z.felder : [null]
              return felder.map((f, i) => (
                <tr key={`${z.id}-${i}`}>
                  <td>{i === 0 ? zeitpunkt(z.zeit) : ''}</td>
                  <td className="tw-mono">{i === 0 ? z.benutzer : ''}</td>
                  <td>{i === 0 ? z.aktion : ''}</td>
                  <td>{f ? feldname(f.feld) : z.verborgen > 0 ? 'nur ausgeblendete Felder' : '–'}</td>
                  <td>{f ? protokollwert(f, 'alt') : ''}</td>
                  <td>{f ? protokollwert(f, 'neu') : ''}</td>
                </tr>
              ))
            })}
          </tbody>
        </table>
      ) : null}
      {verborgen > 0 ? (
        <p className="tw-card-note tw-caption">{`${verborgen} Feldänderung${verborgen === 1 ? '' : 'en'} an Sätzen, Zuschlägen oder Kosten ohne Berechtigung ausgeblendet.`}</p>
      ) : null}
    </Card>
  )
}

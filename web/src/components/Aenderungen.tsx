import { beiSchreiben, fehlertext } from '../lib/api'
import { useEffect, useState } from 'react'
import type { Aenderung } from '../lib/api'
import { namenZu, protokollzeilen, wer, zeitpunkt, type Protokollnamen, type Protokollzeile } from '../lib/protokoll'
import { Card } from './Card'

/** So viele Einträge stehen sofort da; bei einer Anfrage mit vielen Positionen sind es sonst Hunderte. */
const ZUERST = 50
/** So lange nach dem Sichern wird nachgelesen: Meist folgt gleich die neue Version der Seite, dann genügt einmal. */
const NACHZIEHEN_MS = 150
/** Fragt nur, sichert nichts. */
const NUR_GERECHNET = /\/(?:rechnen|pruefen|vorschau)$/

/**
 * Abschnitt „Änderungen“ am Einzelsatz (KA02, CR02): wer hat wann was geändert, alt → neu.
 * Felder ohne Feldberechtigung liefert der Server nicht; ihre Zahl steht als Hinweis darunter. `namen` ergänzt Bezeichnungen, die nur
 * die Seite kennt (Schemazeilen, Gruppe und Schichtmodell).
 */
export function Aenderungen({ laden, stand, namen }: { laden: (signal: AbortSignal) => Promise<Aenderung[]>; stand: string; namen?: Protokollnamen }) {
  const [zeilen, setZeilen] = useState<Aenderung[] | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [alle, setAlle] = useState(false)
  const [gesichert, setGesichert] = useState(0)

  // Nicht jede Änderung hebt die Version des Kopfes (Terminzusage).
  useEffect(() => {
    let uhr = 0
    const ab = beiSchreiben((url) => { if (!NUR_GERECHNET.test(url.split('?')[0] ?? '')) { window.clearTimeout(uhr); uhr = window.setTimeout(() => setGesichert((n) => n + 1), NACHZIEHEN_MS) } })
    return () => { window.clearTimeout(uhr); ab() }
  }, [])
  useEffect(() => {
    const ctrl = new AbortController()
    laden(ctrl.signal).then(
      (z) => { setZeilen(z); setFehler(null) },
      (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) },
    )
    return () => ctrl.abort()
    // stand (z. B. Version) lädt nach dem Sichern neu.
  }, [laden, stand, gesichert])

  const verborgen = zeilen?.reduce((s, z) => s + z.verborgen, 0) ?? 0
  return (
    <Card title="Änderungen" id="card-aenderungen">
      {fehler ? <p className="tw-msg-error">{`Änderungen nicht geladen: ${fehler}`}</p> : null}
      {zeilen === null && !fehler ? <p className="tw-muted">Änderungen werden geladen …</p> : null}
      {zeilen?.length === 0 ? <p className="tw-muted">Noch keine Änderungen protokolliert.</p> : null}
      {zeilen && zeilen.length > 0 ? (
        <table className="tw-table tw-protokoll" aria-labelledby="card-aenderungen">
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
            {(alle ? zeilen : zeilen.slice(0, ZUERST)).flatMap((z) => {
              const felder: (Protokollzeile | null)[] = z.felder.flatMap((f) => protokollzeilen(f, namenZu(z.objektart, namen)))
              return (felder.length > 0 ? felder : [null]).map((f, i) => (
                <tr key={`${z.id}-${i}`}>
                  <td>{i === 0 ? zeitpunkt(z.zeit) : ''}</td>
                  <td className={z.vomSystem ? undefined : 'tw-mono'}>{i === 0 ? wer(z) : ''}</td>
                  <td>{i === 0 ? (z.teil ? `${z.teil}: ${z.aktion}` : z.aktion) : ''}</td>
                  <td className="tw-cell-wrap">{f?.feld ?? (z.verborgen > 0 ? 'nur ausgeblendete Felder' : '–')}</td>
                  <td className="tw-cell-wrap">{f?.alt}</td>
                  <td className="tw-cell-wrap">{f?.neu}</td>
                </tr>
              ))
            })}
          </tbody>
        </table>
      ) : null}
      {zeilen && zeilen.length > ZUERST && !alle ? <p className="tw-card-note"><button type="button" className="tw-link" onClick={() => setAlle(true)}>{`Alle ${zeilen.length} Einträge zeigen`}</button></p> : null}
      {verborgen > 0 ? (
        <p className="tw-card-note tw-caption">{`${verborgen} Feldänderung${verborgen === 1 ? '' : 'en'} ohne Berechtigung ausgeblendet.`}</p>
      ) : null}
    </Card>
  )
}

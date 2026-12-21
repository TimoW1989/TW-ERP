import { useEffect, useMemo, useState } from 'react'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { getSchemata, type Schemastatus, type SchemaUebersicht } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { hrefFor, type Route } from '../lib/router'
import { STATUS_TEXT } from '../lib/schema'

const STATUS_TON: Readonly<Record<Schemastatus, 'positive' | 'information' | 'neutral'>> = { Aktiv: 'positive', Entwurf: 'information', Abgeloest: 'neutral' }

export function Schemastatusbadge({ status, vorgabe }: { status: Schemastatus; vorgabe?: boolean }) {
  return (
    <>
      <StatusBadge tone={STATUS_TON[status]}>{STATUS_TEXT[status]}</StatusBadge>
      {vorgabe ? <> <StatusBadge tone="information">Vorgabe</StatusBadge></> : null}
    </>
  )
}

/**
 * Kalkulationsschemata (KS02 ändern, KS03 anzeigen): Kennung, Version, Status, gültig ab, Vorgabe und Verwendung.
 * Gesicherte Kalkulationen behalten ihre Version; eine neue Version löst die aktive beim Aktivieren ab.
 */
export function SchemataPage({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const aendern = darf('kalkulation.schema.aendern') && !nurAnzeigen
  const [liste, setListe] = useState<SchemaUebersicht[] | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [alle, setAlle] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    getSchemata(ctrl.signal).then(setListe, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(e instanceof Error ? e.message : String(e)) })
    return () => ctrl.abort()
  }, [])

  const sichtbar = useMemo(() => (liste ?? []).filter((s) => alle || s.status !== 'Abgeloest'), [liste, alle])
  const ziel = (s: SchemaUebersicht): Route => ({ page: 'schema', id: s.id, nurAnzeigen: !aendern })

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Kalkulationsschemata</h1>
          <p className="tw-objhead-sub">
            Schemata {aendern ? 'ändern' : 'anzeigen'} <span className="tw-mono">{aendern ? 'KS02' : 'KS03'}</span> · Zeilen, Sätze und Rechenreihenfolge der Zuschlagskalkulation
          </p>
        </div>
        <div className="tw-objhead-actions">
          {darf('kalkulation.schema.aendern') ? (
            <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'schema-anlegen' })}>Schema anlegen</button>
          ) : null}
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Schemata nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <label className="tw-check">
            <input type="checkbox" checked={alle} onChange={(e) => setAlle(e.target.checked)} />
            abgelöste Versionen zeigen
          </label>
          <p className="tw-caption tw-filterbar-count" aria-live="polite">
            {liste ? `${sichtbar.length} von ${liste.length} Schemaversionen` : 'Schemata werden geladen …'}
          </p>
        </div>

        <section className="tw-card" aria-labelledby="ks-liste-titel">
          <h2 id="ks-liste-titel" className="tw-visually-hidden">Schemaliste</h2>
          <table className="tw-table tw-table-list" aria-labelledby="ks-liste-titel">
            <thead>
              <tr>
                <th scope="col" className="tw-col-key">Kennung</th>
                <th scope="col" className="tw-end">Version</th>
                <th scope="col">Bezeichnung</th>
                <th scope="col">Status</th>
                <th scope="col">Gültig ab</th>
                <th scope="col" className="tw-end">Zeilen</th>
                <th scope="col" className="tw-end">Kalkulationen</th>
              </tr>
            </thead>
            <tbody>
              {sichtbar.map((s) => (
                <tr key={s.id} className="tw-row-link" onClick={() => onOpen(ziel(s))}>
                  <td className="tw-mono">
                    <a className="tw-link" href={hrefFor(ziel(s))} onClick={(e) => e.stopPropagation()}>{s.kennung}</a>
                  </td>
                  <td className="tw-end">{s.schemaVersion}</td>
                  <td className="tw-cell-wrap">{s.bezeichnung}</td>
                  <td><Schemastatusbadge status={s.status} vorgabe={s.vorgabe} /></td>
                  <td>{s.gueltigAb ? formatDate(s.gueltigAb) : '–'}</td>
                  <td className="tw-end">{s.zeilen}</td>
                  <td className="tw-end">{s.verwendungen}</td>
                </tr>
              ))}
              {liste && sichtbar.length === 0 ? <tr><td colSpan={7} className="tw-muted">Noch keine Schemata.</td></tr> : null}
            </tbody>
          </table>
        </section>
      </div>
    </div>
  )
}

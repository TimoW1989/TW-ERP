import { useEffect, useMemo, useState } from 'react'
import { MessageStrip } from '../components/MessageStrip'
import { getKalkulationen, type KalkulationUebersicht } from '../lib/api'
import { formatDate } from '../lib/datum'
import { formatCurrency, formatNumber } from '../lib/format'
import { useDarf } from '../lib/berechtigungen'
import { hrefFor, type Route } from '../lib/router'

/** Suche über Nummer und Bezeichnung (Groß-/Kleinschreibung egal). */
export function filterKalkulationen(liste: readonly KalkulationUebersicht[], suche: string): KalkulationUebersicht[] {
  const s = suche.trim().toLocaleLowerCase('de-DE')
  return s ? liste.filter((k) => String(k.nummer).includes(s) || k.bezeichnung.toLocaleLowerCase('de-DE').includes(s)) : [...liste]
}

/** Kalkulationen anzeigen (KA03): Liste mit Suche; Zeile öffnet die Kalkulation (KA02). */
export function KalkulationenPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const details = darf('kalkulation.details.sehen')
  const [liste, setListe] = useState<KalkulationUebersicht[] | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [suche, setSuche] = useState('')

  useEffect(() => {
    const ctrl = new AbortController()
    getKalkulationen(ctrl.signal).then(setListe, (e: unknown) => {
      if (!ctrl.signal.aborted) setFehler(e instanceof Error ? e.message : String(e))
    })
    return () => ctrl.abort()
  }, [])

  const sichtbar = useMemo(() => filterKalkulationen(liste ?? [], suche), [liste, suche])

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Kalkulationen</h1>
          <p className="tw-objhead-sub">
            Kalkulationen anzeigen <span className="tw-mono">KA03</span> · gespeicherte Kalkulationen des Mandanten, neueste zuerst
          </p>
        </div>
        <div className="tw-objhead-actions">
          {darf('kalkulation.kalkulation.anlegen') ? (
            <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'kalkulation' })}>
              Kalkulation anlegen
            </button>
          ) : null}
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Kalkulationen nicht geladen.">{fehler}</MessageStrip> : null}

        <div className="tw-filterbar" role="search">
          <div className="tw-field">
            <label htmlFor="ka-suche" className="tw-label">Suche</label>
            <div className="tw-control tw-control-search">
              <input id="ka-suche" className="tw-input" type="search" placeholder="Nummer oder Bezeichnung" value={suche} autoComplete="off" onChange={(e) => setSuche(e.target.value)} />
            </div>
          </div>
          <p className="tw-caption tw-filterbar-count" aria-live="polite">
            {liste ? `${sichtbar.length} von ${liste.length} Kalkulationen` : 'Kalkulationen werden geladen …'}
          </p>
        </div>

        <section className="tw-card" aria-labelledby="ka-liste-titel">
          <h2 id="ka-liste-titel" className="tw-visually-hidden">Kalkulationsliste</h2>
          <table className="tw-table tw-table-list" aria-labelledby="ka-liste-titel">
            <thead>
              <tr>
                <th scope="col" className="tw-col-key">Nummer</th>
                <th scope="col">Bezeichnung</th>
                <th scope="col">Schema</th>
                <th scope="col" className="tw-end">Losgröße Stk</th>
                {details ? <th scope="col" className="tw-end">HK je Stk</th> : null}
                <th scope="col" className="tw-end">Preis</th>
                <th scope="col" className="tw-end">PE Stk</th>
                <th scope="col" className="tw-end">Positionswert</th>
                <th scope="col" className="tw-end">Geändert am</th>
              </tr>
            </thead>
            <tbody>
              {sichtbar.map((k) => (
                <tr key={k.id} className="tw-row-link" onClick={() => onOpen({ page: 'kalkulation-bearbeiten', nummer: k.nummer })}>
                  <td className="tw-mono">
                    <a className="tw-link" href={hrefFor({ page: 'kalkulation-bearbeiten', nummer: k.nummer })} onClick={(e) => e.stopPropagation()}>
                      {k.nummer}
                    </a>
                  </td>
                  <td>
                    {k.bezeichnung}
                    {k.regelwerk === 1 ? <span className="tw-caption">{' · Regelwerk 1, Stand von damals'}</span> : null}
                  </td>
                  <td className="tw-mono">{k.kalkulationsschema ?? '–'}</td>
                  <td className="tw-end">{formatNumber(k.losgroesse, 0)}</td>
                  {details ? <td className="tw-end">{k.herstellkostenJeStueck === undefined ? '–' : formatCurrency(k.herstellkostenJeStueck)}</td> : null}
                  <td className="tw-end">{formatCurrency(k.preisJePreiseinheit)}</td>
                  <td className="tw-end">{formatNumber(k.preiseinheit, 0)}</td>
                  <td className="tw-end">{formatCurrency(k.positionswert)}</td>
                  <td className="tw-end" data-geaendert>{formatDate(k.geaendertAm.slice(0, 10))}</td>
                </tr>
              ))}
              {liste && sichtbar.length === 0 ? (
                <tr>
                  <td colSpan={details ? 9 : 8} className="tw-muted">
                    {liste.length === 0 ? 'Noch keine Kalkulation gespeichert. Mit „Kalkulation anlegen“ beginnen.' : 'Keine Kalkulation passt zur Suche.'}
                  </td>
                </tr>
              ) : null}
            </tbody>
          </table>
        </section>
      </div>
    </div>
  )
}

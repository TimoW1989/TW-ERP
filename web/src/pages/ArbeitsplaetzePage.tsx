import { useEffect, useMemo, useState } from 'react'
import { MessageStrip } from '../components/MessageStrip'
import { ArbeitsplatzStatus } from '../components/StatusBadge'
import { getArbeitsplaetze, type Arbeitsplatz } from '../lib/api'
import { formatHours } from '../lib/datum'
import { formatNumber } from '../lib/format'
import { useDarf } from '../lib/berechtigungen'
import { hrefFor, type Route } from '../lib/router'

/** Suche über Nummer und Bezeichnung (Groß-/Kleinschreibung egal), Filter nach Gruppe; gesperrte optional ausblenden. */
export function filterArbeitsplaetze(liste: readonly Arbeitsplatz[], suche: string, gruppeId: string, gesperrteAnzeigen = true): Arbeitsplatz[] {
  const s = suche.trim().toLocaleLowerCase('de-DE')
  return liste.filter(
    (a) =>
      (gesperrteAnzeigen || !a.gesperrt) &&
      (!gruppeId || a.gruppeId === gruppeId) &&
      (!s || a.nummer.toLocaleLowerCase('de-DE').includes(s) || a.bezeichnung.toLocaleLowerCase('de-DE').includes(s)),
  )
}

/** Arbeitsplätze (CR01): Liste mit Suche, Gruppenfilter, gesperrte ein-/ausblenden (Standard: aus) und Summenzeile. */
export function ArbeitsplaetzePage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const saetze = darf('fertigungsplanung.saetze.sehen')
  const [liste, setListe] = useState<Arbeitsplatz[] | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [suche, setSuche] = useState('')
  const [gruppe, setGruppe] = useState('')
  const [gesperrteAnzeigen, setGesperrteAnzeigen] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    getArbeitsplaetze(ctrl.signal).then(setListe, (e: unknown) => {
      if (!ctrl.signal.aborted) setFehler(e instanceof Error ? e.message : String(e))
    })
    return () => ctrl.abort()
  }, [])

  const gruppen = useMemo(() => {
    const m = new Map<string, string>()
    for (const a of liste ?? []) m.set(a.gruppeId, `${a.gruppeNummer} · ${a.gruppeBezeichnung}`)
    return [...m.entries()].sort((x, y) => x[1].localeCompare(y[1], 'de'))
  }, [liste])

  const sichtbar = useMemo(() => filterArbeitsplaetze(liste ?? [], suche, gruppe, gesperrteAnzeigen), [liste, suche, gruppe, gesperrteAnzeigen])
  const gesperrt = liste?.filter((a) => a.gesperrt).length ?? 0
  const summePlaetze = sichtbar.reduce((s, a) => s + a.plaetze, 0)
  const summeKapazitaet = sichtbar.filter((a) => !a.gesperrt).reduce((s, a) => s + a.kapazitaetStundenJeWoche, 0)

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Arbeitsplätze</h1>
          <p className="tw-objhead-sub">
            Arbeitsplätze anzeigen <span className="tw-mono">CR01</span> · Maschinen, Handarbeitsplätze und ihre Kapazität
          </p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={hrefFor({ page: 'schichtmodelle' })}>Gruppen und Schichtmodelle</a>
          <a className="tw-btn" href={hrefFor({ page: 'betriebskalender' })}>Betriebskalender</a>
          <a className="tw-btn" href={hrefFor({ page: 'kapazitaet' })}>Kapazitätsübersicht</a>
          {darf('fertigungsplanung.arbeitsplatz.anlegen') ? (
            <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'arbeitsplatz-anlegen' })}>
              Arbeitsplatz anlegen
            </button>
          ) : null}
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Arbeitsplätze nicht geladen.">{fehler}</MessageStrip> : null}

        <div className="tw-filterbar" role="search">
          <div className="tw-field">
            <label htmlFor="ap-suche" className="tw-label">Suche</label>
            <div className="tw-control tw-control-search">
              <input id="ap-suche" className="tw-input" type="search" placeholder="Nummer oder Bezeichnung" value={suche} autoComplete="off" onChange={(e) => setSuche(e.target.value)} />
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="ap-gruppe" className="tw-label">Arbeitsplatzgruppe</label>
            <div className="tw-control tw-control-select">
              <select id="ap-gruppe" className="tw-input tw-select" value={gruppe} onChange={(e) => setGruppe(e.target.value)}>
                <option value="">Alle Gruppen</option>
                {gruppen.map(([id, text]) => (
                  <option key={id} value={id}>{text}</option>
                ))}
              </select>
            </div>
          </div>
          <label className="tw-check tw-filterbar-check">
            <input type="checkbox" role="switch" checked={gesperrteAnzeigen} onChange={(e) => setGesperrteAnzeigen(e.target.checked)} />
            Gesperrte anzeigen ({gesperrt})
          </label>
          <p className="tw-caption tw-filterbar-count" aria-live="polite">
            {liste ? `${sichtbar.length} von ${liste.length} Arbeitsplätzen${!gesperrteAnzeigen && gesperrt ? ` · ${gesperrt} gesperrte ausgeblendet` : ''}` : 'Arbeitsplätze werden geladen …'}
          </p>
        </div>

        <section className="tw-card" aria-labelledby="ap-liste-titel">
          <h2 id="ap-liste-titel" className="tw-visually-hidden">Arbeitsplatzliste</h2>
          <table className="tw-table tw-table-list" aria-labelledby="ap-liste-titel">
            <thead>
              <tr>
                <th scope="col" className="tw-col-key">Arbeitsplatz</th>
                <th scope="col">Bezeichnung</th>
                <th scope="col">Gruppe</th>
                {saetze ? <th scope="col" className="tw-end">Satz €/h</th> : null}
                <th scope="col" className="tw-end">Plätze</th>
                <th scope="col" className="tw-end">Nutzungsgrad %</th>
                <th scope="col" className="tw-end">Kapazität h/Woche</th>
                <th scope="col">Status</th>
              </tr>
            </thead>
            <tbody>
              {sichtbar.map((a) => (
                <tr key={a.id} className="tw-row-link" onClick={() => onOpen({ page: 'arbeitsplatz', nummer: a.nummer })}>
                  <td className="tw-mono">
                    <a className="tw-link" href={hrefFor({ page: 'arbeitsplatz', nummer: a.nummer })} onClick={(e) => e.stopPropagation()}>
                      {a.nummer}
                    </a>
                  </td>
                  <td>{a.bezeichnung}</td>
                  <td>{a.gruppeBezeichnung}</td>
                  {saetze ? <td className="tw-end">{a.stundensatzEuro === undefined ? '–' : formatNumber(a.stundensatzEuro)}</td> : null}
                  <td className="tw-end">{formatNumber(a.plaetze, 0)}</td>
                  <td className="tw-end">{formatNumber(a.nutzungsgradProzent, 1)}</td>
                  <td className="tw-end">{formatHours(a.kapazitaetStundenJeWoche)}</td>
                  <td><ArbeitsplatzStatus gesperrt={a.gesperrt} /></td>
                </tr>
              ))}
              {liste && sichtbar.length === 0 ? (
                <tr>
                  <td colSpan={saetze ? 8 : 7} className="tw-muted">
                    {liste.length === 0 ? 'Noch keine Arbeitsplätze angelegt. Mit „Arbeitsplatz anlegen“ beginnen.' : `Kein Arbeitsplatz passt zur Suche${!gesperrteAnzeigen && gesperrt ? ' (gesperrte sind ausgeblendet)' : ''}.`}
                  </td>
                </tr>
              ) : null}
            </tbody>
            {sichtbar.length > 0 ? (
              <tfoot>
                <tr>
                  <td colSpan={saetze ? 4 : 3}>Summe (ohne gesperrte bei der Kapazität)</td>
                  <td className="tw-end">{formatNumber(summePlaetze, 0)}</td>
                  <td />
                  <td className="tw-end">{formatHours(summeKapazitaet)}</td>
                  <td />
                </tr>
              </tfoot>
            ) : null}
          </table>
        </section>
      </div>
    </div>
  )
}

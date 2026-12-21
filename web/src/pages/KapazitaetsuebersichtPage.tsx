import { Fragment, useEffect, useMemo, useState } from 'react'
import { MessageStrip } from '../components/MessageStrip'
import { getKapazitaetsuebersicht, type Kapazitaetsuebersicht } from '../lib/api'
import { addDays, formatHours, formatRange, isoDate, mondayOf } from '../lib/datum'
import { tabellenzeilen, wochenkopf } from '../lib/kapazitaet'
import { hrefFor, type Route } from '../lib/router'

const WOCHEN = 8

/** Kapazitätsübersicht (CM01, angelehnt an SAP CM01): Stunden je Arbeitsplatzgruppe und Arbeitsplatz für 8 Kalenderwochen. */
export function KapazitaetsuebersichtPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const heute = isoDate(mondayOf(new Date()))
  const [ab, setAb] = useState(heute)
  const [daten, setDaten] = useState<Kapazitaetsuebersicht | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [offen, setOffen] = useState<ReadonlySet<string>>(new Set())

  useEffect(() => {
    const ctrl = new AbortController()
    getKapazitaetsuebersicht(ab, WOCHEN, ctrl.signal).then((u) => { setDaten(u); setFehler(null) }, (e: unknown) => {
      if (!ctrl.signal.aborted) setFehler(e instanceof Error ? e.message : String(e))
    })
    return () => ctrl.abort()
  }, [ab])

  const zeilen = useMemo(() => (daten ? tabellenzeilen(daten, offen) : []), [daten, offen])
  const alleOffen = !!daten && daten.gruppen.length > 0 && daten.gruppen.every((g) => offen.has(g.nummer))
  const umschalten = (nummer: string) => setOffen((o) => {
    const n = new Set(o)
    if (!n.delete(nummer)) n.add(nummer)
    return n
  })
  const spalten = (daten?.wochen.length ?? WOCHEN) + 3

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Kapazitätsübersicht</h1>
          <p className="tw-objhead-sub">
            <span className="tw-mono">CM01</span> · Kapazität in Stunden je Arbeitsplatzgruppe und Kalenderwoche
            {daten ? ` · ${formatRange(daten.von, daten.bis)}` : ''}
          </p>
        </div>
        <div className="tw-objhead-actions">
          <button type="button" className="tw-btn" onClick={() => setAb((a) => addDays(a, -7 * WOCHEN))}><span aria-hidden="true">‹ </span>Frühere Wochen</button>
          <button type="button" className="tw-btn" disabled={ab === heute} onClick={() => setAb(heute)}>Aktuelle Woche</button>
          <button type="button" className="tw-btn" onClick={() => setAb((a) => addDays(a, 7 * WOCHEN))}>Spätere Wochen<span aria-hidden="true"> ›</span></button>
          <a className="tw-btn tw-btn-transparent" href={hrefFor({ page: 'betriebskalender' })}>Betriebskalender</a>
          <a className="tw-btn tw-btn-transparent" href={hrefFor({ page: 'arbeitsplaetze' })}>Arbeitsplätze</a>
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Kapazität nicht geladen.">{fehler}</MessageStrip> : null}
        <MessageStrip tone="information" title="Belastung ab Plantafel.">
          Bis Aufträge eingeplant werden, zeigt die Übersicht nur die Kapazität laut Schichtmodell, Nutzungsgrad und Betriebskalender; die Spalte Belastung bleibt leer.
        </MessageStrip>

        <div className="tw-filterbar">
          <button type="button" className="tw-btn" disabled={!daten?.gruppen.length} onClick={() => setOffen(alleOffen ? new Set() : new Set(daten?.gruppen.map((g) => g.nummer)))}>
            {alleOffen ? 'Alle zuklappen' : 'Alle aufklappen'}
          </button>
          <p className="tw-caption tw-filterbar-count" aria-live="polite">
            {daten
              ? `${daten.gruppen.length} Gruppen · ${daten.gruppen.reduce((s, g) => s + g.arbeitsplaetze.length, 0)} Arbeitsplätze${daten.gesperrteNichtEnthalten ? ` · ${daten.gesperrteNichtEnthalten} gesperrte nicht enthalten` : ''}`
              : 'Kapazität wird berechnet …'}
          </p>
        </div>

        <section className="tw-card" aria-labelledby="cm-titel">
          <h2 id="cm-titel" className="tw-visually-hidden">Kapazität je Woche</h2>
          <table className="tw-table tw-table-kapazitaet" aria-labelledby="cm-titel">
            <thead>
              <tr>
                <th scope="col">Gruppe / Arbeitsplatz</th>
                {daten?.wochen.map((w) => {
                  const k = wochenkopf(w)
                  return (
                    <th key={`${w.jahr}-${w.kalenderwoche}`} scope="col" className="tw-end">
                      {k.titel}
                      <span className="tw-th-sub">{k.zeitraum}</span>
                      {k.frei ? <span className="tw-th-sub tw-th-frei" title={k.frei}>{w.freieTage.length === 1 ? '1 Tag frei' : `${w.freieTage.length} Tage frei`}</span> : null}
                    </th>
                  )
                })}
                <th scope="col" className="tw-end">Summe h</th>
                <th scope="col" className="tw-end" title="Belastung ab Plantafel">Belastung h</th>
              </tr>
            </thead>
            <tbody>
              {zeilen.map((z) => (
                <Fragment key={`${z.art}-${z.nummer}`}>
                  {z.art === 'gruppe' ? (
                    <tr className="tw-row-group">
                      <th scope="row">
                        <button type="button" className="tw-tree-toggle" aria-expanded={z.offen} onClick={() => umschalten(z.nummer)}>
                          <span className="tw-tree-icon" aria-hidden="true">{z.offen ? '▾' : '▸'}</span>
                          <span className="tw-mono">{z.nummer}</span> {z.bezeichnung}
                          <span className="tw-muted"> ({z.anzahl})</span>
                        </button>
                      </th>
                      {z.zeile.stunden.map((h, i) => <td key={i} className="tw-end">{formatHours(h)}</td>)}
                      <td className="tw-end">{formatHours(z.zeile.summe)}</td>
                      <td className="tw-end tw-muted">–</td>
                    </tr>
                  ) : (
                    <tr>
                      <th scope="row" className="tw-tree-child">
                        <a className="tw-link tw-mono" href={hrefFor({ page: 'arbeitsplatz', nummer: z.nummer })} onClick={(e) => { e.preventDefault(); onOpen({ page: 'arbeitsplatz', nummer: z.nummer }) }}>{z.nummer}</a> {z.bezeichnung}
                      </th>
                      {z.zeile.stunden.map((h, i) => <td key={i} className="tw-end">{formatHours(h)}</td>)}
                      <td className="tw-end">{formatHours(z.zeile.summe)}</td>
                      <td className="tw-end tw-muted">–</td>
                    </tr>
                  )}
                </Fragment>
              ))}
              {daten && daten.gruppen.length === 0 ? (
                <tr><td colSpan={spalten} className="tw-muted">Keine freigegebenen Arbeitsplätze. Arbeitsplätze in CR01 anlegen.</td></tr>
              ) : null}
            </tbody>
            {daten && daten.gruppen.length > 0 ? (
              <tfoot>
                <tr>
                  <th scope="row">Summe</th>
                  {daten.stunden.map((h, i) => <td key={i} className="tw-end">{formatHours(h)}</td>)}
                  <td className="tw-end">{formatHours(daten.summe)}</td>
                  <td className="tw-end">–</td>
                </tr>
              </tfoot>
            ) : null}
          </table>
        </section>
      </div>
    </div>
  )
}

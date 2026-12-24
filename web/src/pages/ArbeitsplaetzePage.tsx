import { useEffect, useMemo, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { KeineTreffer, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { ArbeitsplatzStatus, StatusBadge } from '../components/StatusBadge'
import { getArbeitsplaetze, getTechnologien, type Arbeitsplatz, type Technologie, fehlertext } from '../lib/api'
import { formatHours } from '../lib/datum'
import { formatNumber } from '../lib/format'
import { useDarf } from '../lib/berechtigungen'
import { hrefFor, type Route } from '../lib/router'
import { useSuchvorgabe } from '../lib/listen'
import { sucher } from '../lib/suche'
import { technologieText } from '../lib/technologie'

/** Suche (lib/suche) über Nummer, Bezeichnung und Gruppe, Filter nach Gruppe; gesperrte optional ausblenden. */
export function filterArbeitsplaetze(liste: readonly Arbeitsplatz[], suche: string, gruppeId: string, gesperrteAnzeigen = true): Arbeitsplatz[] {
  const trifft = sucher(suche)
  return liste.filter(
    (a) =>
      (gesperrteAnzeigen || !a.gesperrt) &&
      (!gruppeId || a.gruppeId === gruppeId) &&
      trifft(a.nummer, a.bezeichnung, a.gruppeBezeichnung),
  )
}

/** Arbeitsplätze (CR01): Liste mit Suche, Gruppenfilter, gesperrte ein-/ausblenden (Standard: aus) und Summenzeile. */
export function ArbeitsplaetzePage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const saetze = darf('ressourcen.saetze.sehen')
  const [liste, setListe] = useState<Arbeitsplatz[] | null>(null)
  const [technologien, setTechnologien] = useState<Technologie[]>([])
  const [fehler, setFehler] = useState<string | null>(null)
  const [suche, setSuche] = useSuchvorgabe()
  const [gruppe, setGruppe] = useState('')
  const [gesperrteAnzeigen, setGesperrteAnzeigen] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    getArbeitsplaetze(ctrl.signal).then(setListe, (e: unknown) => {
      if (!ctrl.signal.aborted) setFehler(fehlertext(e))
    })
    getTechnologien(ctrl.signal).then(setTechnologien, () => undefined)
    return () => ctrl.abort()
  }, [])

  const gruppen = useMemo(() => {
    const m = new Map<string, string>()
    for (const a of liste ?? []) m.set(a.gruppeId, `${a.gruppeNummer} · ${a.gruppeBezeichnung}`)
    return [...m.entries()].sort((x, y) => x[1].localeCompare(y[1], 'de'))
  }, [liste])

  const sichtbar = useMemo(() => filterArbeitsplaetze(liste ?? [], suche, gruppe, gesperrteAnzeigen), [liste, suche, gruppe, gesperrteAnzeigen])
  const zuruecksetzen = () => { setSuche(''); setGruppe(''); setGesperrteAnzeigen(false) }
  const gesperrt = liste?.filter((a) => a.gesperrt).length ?? 0
  const summePlaetze = sichtbar.reduce((s, a) => s + a.plaetze, 0)
  const summeKapazitaet = sichtbar.filter((a) => !a.gesperrt).reduce((s, a) => s + a.kapazitaetStundenJeWoche, 0)

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Arbeitsplätze</h1>
          <p className="tw-objhead-sub">
            Maschinen, Handarbeitsplätze und ihre Kapazität
          </p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={hrefFor({ page: 'schichtmodelle' })}>Gruppen und Schichtmodelle</a>
          <a className="tw-btn" href={hrefFor({ page: 'betriebskalender' })}>Betriebskalender</a>
          <a className="tw-btn" href={hrefFor({ page: 'kapazitaet' })}>Kapazitätsübersicht</a>
          {darf('ressourcen.arbeitsplatz.anlegen') ? (
            <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'arbeitsplatz-anlegen' })}>
              Arbeitsplatz anlegen
            </button>
          ) : null}
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Arbeitsplätze nicht geladen.">{fehler}</MessageStrip> : null}

        <div className="tw-filterbar" role="search">
          <Suchfeld id="ap-suche" placeholder="Nummer oder Bezeichnung" value={suche} onChange={setSuche} treffer={sichtbar} onOeffne={(a) => onOpen({ page: 'arbeitsplatz', nummer: a.nummer })} />
          <div className="tw-field">
            <label htmlFor="ap-gruppe" className="tw-label">Arbeitsplatzgruppe</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="ap-gruppe" value={gruppe} onChange={(e) => setGruppe(e.target.value)} leer="Alle Gruppen" eintraege={gruppen.map(([wert, text]) => ({ wert, text }))} />
            </div>
          </div>
          <label className="tw-check tw-filterbar-check">
            <input type="checkbox" role="switch" checked={gesperrteAnzeigen} onChange={(e) => setGesperrteAnzeigen(e.target.checked)} />
            Gesperrte anzeigen ({gesperrt})
          </label>
          <Trefferzahl sichtbar={sichtbar.length} gesamt={liste?.length ?? null} mehrzahl="Arbeitsplätzen" einzahl="Arbeitsplatz" zusatz={!gesperrteAnzeigen && gesperrt ? `${gesperrt} gesperrte ausgeblendet` : undefined} />
        </div>

        <section className="tw-card" aria-labelledby="ap-liste-titel">
          <h2 id="ap-liste-titel" className="tw-visually-hidden">Arbeitsplatzliste</h2>
          <table className="tw-table tw-table-list" aria-labelledby="ap-liste-titel">
            <thead>
              <tr>
                <th scope="col" className="tw-col-key">Arbeitsplatz</th>
                <th scope="col">Bezeichnung</th>
                <th scope="col">Gruppe</th>
                <th scope="col">Technologie</th>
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
                  <td>{a.technologien.length > 0 ? technologieText(a.technologien, technologien) : <StatusBadge tone="warning">Technologie fehlt</StatusBadge>}</td>
                  {saetze ? <td className="tw-end">{a.stundensatzEuro === undefined ? '–' : formatNumber(a.stundensatzEuro)}</td> : null}
                  <td className="tw-end">{formatNumber(a.plaetze, 0)}</td>
                  <td className="tw-end">{formatNumber(a.nutzungsgradProzent, 1)}</td>
                  <td className="tw-end">{formatHours(a.kapazitaetStundenJeWoche)}</td>
                  <td><ArbeitsplatzStatus gesperrt={a.gesperrt} /></td>
                </tr>
              ))}
              {liste && sichtbar.length === 0 ? (
                <KeineTreffer spalten={saetze ? 9 : 8} leer={liste.length === 0} leerText="Noch keine Arbeitsplätze angelegt. Mit „Arbeitsplatz anlegen“ beginnen." text={`Kein Arbeitsplatz passt zur Suche${!gesperrteAnzeigen && gesperrt ? ' (gesperrte sind ausgeblendet)' : ''}.`} onZuruecksetzen={zuruecksetzen} />
              ) : null}
            </tbody>
            {sichtbar.length > 0 ? (
              <tfoot>
                <tr>
                  <td colSpan={saetze ? 5 : 4}>Summe (ohne gesperrte bei der Kapazität)</td>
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

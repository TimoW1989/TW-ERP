import { useEffect, useMemo, useState } from 'react'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useDarf } from '../lib/berechtigungen'
import {
  filterBetriebsmittel,
  getBetriebsmittelliste,
  getBetriebsmittelstamm,
  type Betriebsmittel,
  type Betriebsmittelstamm,
} from '../lib/betriebsmittel'
import { formatDate } from '../lib/datum'
import { hrefFor, type Route } from '../lib/router'

/** Frist als Badge: überfällig negativ, bald fällig Warnung, sonst Text. */
export function Fristbadge({ b }: { b: Pick<Betriebsmittel, 'frist' | 'faelligAm'> }) {
  if (!b.faelligAm) return <span className="tw-muted">–</span>
  const datum = formatDate(b.faelligAm)
  if (b.frist === 'Ueberfaellig') return <StatusBadge tone="negative">{`Überfällig ${datum}`}</StatusBadge>
  if (b.frist === 'BaldFaellig') return <StatusBadge tone="warning">{`Fällig ${datum}`}</StatusBadge>
  return <span>{datum}</span>
}

/** Status als Badge; nicht einsetzbar (gesperrt, Wartung, Prüfmittel überfällig) als Warnung. */
export function Statusbadge({ b }: { b: Pick<Betriebsmittel, 'status' | 'statusText' | 'einsetzbar'> }) {
  if (b.einsetzbar) return <StatusBadge tone="positive">{b.statusText}</StatusBadge>
  return <StatusBadge tone={b.status === 'Ausgemustert' ? 'neutral' : 'warning'}>{b.status === 'Verfuegbar' ? 'Nicht einsetzbar' : b.statusText}</StatusBadge>
}

/** Betriebsmittel (CF02/CF03): Liste mit Art, Eigentum, Arbeitsplatz, Frist und Status. */
export function BetriebsmittellistePage({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const aendern = darf('ressourcen.betriebsmittel.aendern') && !nurAnzeigen
  const [liste, setListe] = useState<Betriebsmittel[] | null>(null)
  const [stamm, setStamm] = useState<Betriebsmittelstamm | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [suche, setSuche] = useState('')
  const [art, setArt] = useState('')
  const [eigentum, setEigentum] = useState('')

  useEffect(() => {
    const ctrl = new AbortController()
    const fehlt = (e: unknown) => { if (!ctrl.signal.aborted) setFehler(e instanceof Error ? e.message : String(e)) }
    getBetriebsmittelliste({}, ctrl.signal).then(setListe, fehlt)
    getBetriebsmittelstamm(ctrl.signal).then(setStamm, fehlt)
    return () => ctrl.abort()
  }, [])

  const sichtbar = useMemo(() => filterBetriebsmittel(liste ?? [], suche, art, eigentum), [liste, suche, art, eigentum])
  const ziel = (b: Betriebsmittel): Route => ({ page: 'betriebsmittel', nummer: b.nummer, nurAnzeigen: !aendern })
  const faellig = (liste ?? []).filter((b) => b.frist === 'Ueberfaellig' || b.frist === 'BaldFaellig').length

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Betriebsmittel</h1>
          <p className="tw-objhead-sub">
            Betriebsmittel {aendern ? 'ändern' : 'anzeigen'} <span className="tw-mono">{aendern ? 'CF02' : 'CF03'}</span> · Werkzeuge, Vorrichtungen, Formen und Prüfmittel
          </p>
        </div>
        <div className="tw-objhead-actions">
          {darf('ressourcen.betriebsmittel.anlegen') ? (
            <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'betriebsmittel-anlegen' })}>Betriebsmittel anlegen</button>
          ) : null}
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Betriebsmittel nicht geladen.">{fehler}</MessageStrip> : null}
        {faellig > 0 ? (
          <MessageStrip tone="warning" title={`${faellig} Betriebsmittel mit fälliger Prüfung oder Wartung.`}>
            Bald fällig heißt: in den nächsten {stamm?.vorlaufTage ?? 30} Tagen. Prüfmittel mit überfälliger Frist sind nicht einsetzbar.
          </MessageStrip>
        ) : null}
        <div className="tw-filterbar" role="search">
          <div className="tw-field">
            <label htmlFor="cf-suche" className="tw-label">Suche</label>
            <div className="tw-control tw-control-search">
              <input id="cf-suche" className="tw-input" type="search" placeholder="Nummer, Bezeichnung, Kunde, Arbeitsplatz …" value={suche} autoComplete="off" onChange={(e) => setSuche(e.target.value)} />
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="cf-art" className="tw-label">Art</label>
            <div className="tw-control tw-control-select">
              <select id="cf-art" className="tw-input tw-select" value={art} onChange={(e) => setArt(e.target.value)}>
                <option value="">Alle Arten</option>
                {stamm?.arten.map((a) => <option key={a.wert} value={a.wert}>{a.text}</option>)}
              </select>
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="cf-eigentum" className="tw-label">Eigentum</label>
            <div className="tw-control tw-control-select">
              <select id="cf-eigentum" className="tw-input tw-select" value={eigentum} onChange={(e) => setEigentum(e.target.value)}>
                <option value="">Alle</option>
                {stamm?.eigentum.map((a) => <option key={a.wert} value={a.wert}>{a.text}</option>)}
              </select>
            </div>
          </div>
          <p className="tw-caption tw-filterbar-count" aria-live="polite">
            {liste ? `${sichtbar.length} von ${liste.length} Betriebsmitteln` : 'Betriebsmittel werden geladen …'}
          </p>
        </div>

        <section className="tw-card" aria-labelledby="cf-liste-titel">
          <h2 id="cf-liste-titel" className="tw-visually-hidden">Betriebsmittelliste</h2>
          <table className="tw-table tw-table-list" aria-labelledby="cf-liste-titel">
            <thead>
              <tr>
                <th scope="col" className="tw-col-key">Nummer</th>
                <th scope="col">Bezeichnung</th>
                <th scope="col">Art</th>
                <th scope="col">Eigentum</th>
                <th scope="col">Arbeitsplatz / Standort</th>
                <th scope="col">Prüfung / Wartung</th>
                <th scope="col">Status</th>
              </tr>
            </thead>
            <tbody>
              {sichtbar.map((b) => (
                <tr key={b.id} className="tw-row-link" onClick={() => onOpen(ziel(b))}>
                  <td className="tw-mono">
                    <a className="tw-link" href={hrefFor(ziel(b))} onClick={(e) => e.stopPropagation()}>{b.nummer}</a>
                  </td>
                  <td className="tw-cell-wrap">{b.bezeichnung}</td>
                  <td>{b.artText}</td>
                  <td className="tw-cell-wrap">{b.eigentum === 'Kunde' ? <>Kunde · {b.kunde}{b.kundenkennzeichnung ? <span className="tw-mono"> ({b.kundenkennzeichnung})</span> : null}</> : 'Eigen'}</td>
                  <td className="tw-cell-wrap">{b.arbeitsplatz ? <><span className="tw-mono">{b.arbeitsplatz}</span> · {b.arbeitsplatzBezeichnung}</> : (b.standort ?? '–')}</td>
                  <td><Fristbadge b={b} /></td>
                  <td><Statusbadge b={b} /></td>
                </tr>
              ))}
              {liste && sichtbar.length === 0 ? (
                <tr><td colSpan={7} className="tw-muted">{liste.length === 0 ? 'Noch keine Betriebsmittel.' : 'Kein Betriebsmittel passt zur Suche.'}</td></tr>
              ) : null}
            </tbody>
          </table>
        </section>
      </div>
    </div>
  )
}

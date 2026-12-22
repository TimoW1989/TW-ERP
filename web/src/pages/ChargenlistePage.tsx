import { useEffect, useMemo, useState } from 'react'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useDarf } from '../lib/berechtigungen'
import { getChargen, getChargenstamm, kgText, prozentText, restText, type ChargeKurz, type Chargenstamm } from '../lib/chargen'
import { formatDate } from '../lib/datum'
import { mengeText } from '../lib/material'
import { hrefFor, type Route } from '../lib/router'
import { sucher } from '../lib/suche'

/** Suche (lib/suche) über Charge, Artikel, Bezeichnung, Werkstoff, Schmelze und Lieferantencharge; Filter Stufe und Status. */
export function filterChargen(liste: readonly ChargeKurz[], suche: string, stufe: string, status: string): ChargeKurz[] {
  const trifft = sucher(suche)
  return liste.filter(
    (c) =>
      (!stufe || c.stufe === stufe) &&
      (!status || c.status === status) &&
      trifft(c.nummer, c.artikel, c.artikelBezeichnung, c.werkstoff, c.werkstoffBezeichnung, c.schmelze, c.lieferantenCharge),
  )
}

/** Chargen (MSC2/MSC3): Liste mit Masse, Rezyklatanteil und Status; neueste zuerst. */
export function ChargenlistePage({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const aendern = darf('material.charge.aendern') && !nurAnzeigen
  const [liste, setListe] = useState<ChargeKurz[] | null>(null)
  const [stamm, setStamm] = useState<Chargenstamm | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [suche, setSuche] = useState('')
  const [stufe, setStufe] = useState('')
  const [status, setStatus] = useState('')

  useEffect(() => {
    const ctrl = new AbortController()
    const fehlt = (e: unknown) => { if (!ctrl.signal.aborted) setFehler(e instanceof Error ? e.message : String(e)) }
    getChargen({}, ctrl.signal).then(setListe, fehlt)
    getChargenstamm(ctrl.signal).then(setStamm, fehlt)
    return () => ctrl.abort()
  }, [])

  const sichtbar = useMemo(() => filterChargen(liste ?? [], suche, stufe, status), [liste, suche, stufe, status])
  const ziel = (c: ChargeKurz): Route => ({ page: 'charge', nummer: c.nummer, nurAnzeigen: !aendern })

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Chargen</h1>
          <p className="tw-objhead-sub">
            Charge {aendern ? 'ändern' : 'anzeigen'} <span className="tw-mono">{aendern ? 'MSC2' : 'MSC3'}</span> · Herkunft, Masse und Rezyklatanteil
          </p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={hrefFor({ page: 'verwendung' })}>Verwendungsnachweis</a>
          {darf('material.charge.anlegen') ? (
            <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'charge-anlegen' })}>Charge anlegen</button>
          ) : null}
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Chargen nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <div className="tw-field">
            <label htmlFor="msc-suche" className="tw-label">Suche</label>
            <div className="tw-control tw-control-search">
              <input id="msc-suche" className="tw-input" type="search" placeholder="Charge, Artikel, Werkstoff …" value={suche} autoComplete="off" onChange={(e) => setSuche(e.target.value)} />
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="msc-stufe" className="tw-label">Stufe</label>
            <div className="tw-control tw-control-select">
              <select id="msc-stufe" className="tw-input tw-select" value={stufe} onChange={(e) => setStufe(e.target.value)}>
                <option value="">Alle Stufen</option>
                {stamm?.stufen.map((s) => <option key={s.wert} value={s.wert}>{s.text}</option>)}
              </select>
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="msc-status" className="tw-label">Status</label>
            <div className="tw-control tw-control-select">
              <select id="msc-status" className="tw-input tw-select" value={status} onChange={(e) => setStatus(e.target.value)}>
                <option value="">Alle</option>
                <option value="Frei">Frei</option>
                <option value="Gesperrt">Gesperrt</option>
              </select>
            </div>
          </div>
          <p className="tw-caption tw-filterbar-count" aria-live="polite">
            {liste ? `${sichtbar.length} von ${liste.length} Chargen` : 'Chargen werden geladen …'}
          </p>
        </div>

        <section className="tw-card" aria-labelledby="msc-liste-titel">
          <h2 id="msc-liste-titel" className="tw-visually-hidden">Chargenliste</h2>
          <table className="tw-table tw-table-list" aria-labelledby="msc-liste-titel">
            <thead>
              <tr>
                <th scope="col" className="tw-col-key">Charge</th>
                <th scope="col">Artikel</th>
                <th scope="col">Stufe</th>
                <th scope="col" className="tw-end">Menge</th>
                <th scope="col" className="tw-end">Masse</th>
                <th scope="col" className="tw-end" title="Entstehung minus Verwendung in Folgechargen; kein Lagerbestand">Nicht verwendet</th>
                <th scope="col" className="tw-end">Rezyklat</th>
                <th scope="col">Entstanden</th>
                <th scope="col">Status</th>
              </tr>
            </thead>
            <tbody>
              {sichtbar.map((c) => (
                <tr key={c.id} className="tw-row-link" onClick={() => onOpen(ziel(c))}>
                  <td className="tw-mono">
                    <a className="tw-link" href={hrefFor(ziel(c))} onClick={(e) => e.stopPropagation()}>{c.nummer}</a>
                  </td>
                  <td className="tw-cell-wrap"><span className="tw-mono">{c.artikel}</span> · {c.artikelBezeichnung}</td>
                  <td>{c.stufeText}</td>
                  <td className="tw-end">{mengeText(c.menge)} {c.einheitAnzeige}</td>
                  <td className="tw-end">{kgText(c.masseKg)}</td>
                  <td className="tw-end">{c.nichtVerwendetKg < 0 ? <StatusBadge tone="negative">{`überbucht ${restText({ ...c, nichtVerwendetKg: -c.nichtVerwendetKg, nichtVerwendeteMenge: -c.nichtVerwendeteMenge })}`}</StatusBadge> : restText(c)}</td>
                  <td className="tw-end">{prozentText(c.rezyklatAnteilProzent)}</td>
                  <td>{formatDate(c.entstandenAm)}</td>
                  <td>{c.status === 'Gesperrt' ? <StatusBadge tone="warning">Gesperrt</StatusBadge> : <StatusBadge tone="positive">Frei</StatusBadge>}</td>
                </tr>
              ))}
              {liste && sichtbar.length === 0 ? (
                <tr><td colSpan={9} className="tw-muted">{liste.length === 0 ? 'Noch keine Chargen. Chargen gibt es nur für chargenpflichtige Artikel.' : 'Keine Charge passt zur Suche.'}</td></tr>
              ) : null}
            </tbody>
          </table>
          <p className="tw-caption tw-caption-inset">„Nicht verwendet“ = Entstehung minus Verwendung in Folgechargen, kein Lagerbestand (Entnahmen und Bestand kommen mit dem Lager).</p>
        </section>
      </div>
    </div>
  )
}

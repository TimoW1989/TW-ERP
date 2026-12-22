import { fehlertext } from '../lib/api'
import { useEffect, useMemo, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { KeineTreffer, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useDarf } from '../lib/berechtigungen'
import { getWerkstoffe, zahlText, type Werkstoff } from '../lib/material'
import { hrefFor, type Route } from '../lib/router'
import { sucher } from '../lib/suche'

/** Suche (lib/suche) über Nummer, Bezeichnung, Kurzname, Werkstoffnummer und Norm; Filter Art. */
export function filterWerkstoffe(liste: readonly Werkstoff[], suche: string, art: string, gesperrteAnzeigen = true): Werkstoff[] {
  const trifft = sucher(suche)
  return liste.filter(
    (w) =>
      (gesperrteAnzeigen || !w.gesperrt) &&
      (!art || w.art === art) &&
      trifft(w.nummer, w.bezeichnung, w.kurzname, w.werkstoffnummer, w.norm),
  )
}

/** Werkstoffe (MW02): Liste mit Suche, Artfilter, gesperrte ein-/ausblenden; Zeile öffnet den Werkstoff. */
export function WerkstoffePage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const [liste, setListe] = useState<Werkstoff[] | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [suche, setSuche] = useState('')
  const [art, setArt] = useState('')
  const [gesperrteAnzeigen, setGesperrteAnzeigen] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    getWerkstoffe('', ctrl.signal).then(setListe, (e: unknown) => {
      if (!ctrl.signal.aborted) setFehler(fehlertext(e))
    })
    return () => ctrl.abort()
  }, [])

  const arten = useMemo(() => [...new Set(liste?.map((w) => w.art) ?? [])].sort((a, b) => a.localeCompare(b, 'de')), [liste])
  const sichtbar = useMemo(() => filterWerkstoffe(liste ?? [], suche, art, gesperrteAnzeigen), [liste, suche, art, gesperrteAnzeigen])
  const zuruecksetzen = () => { setSuche(''); setArt(''); setGesperrteAnzeigen(false) }
  const gesperrt = liste?.filter((w) => w.gesperrt).length ?? 0

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Werkstoffe</h1>
          <p className="tw-objhead-sub">
            Dichte für die Umrechnung, Zerspanungsgruppe für die Schnittwerte
          </p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={hrefFor({ page: 'artikelliste' })}>Artikel</a>
          {darf('material.werkstoff.anlegen') ? (
            <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'werkstoff-anlegen' })}>Werkstoff anlegen</button>
          ) : null}
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Werkstoffe nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="mw-suche" placeholder="Nummer, Bezeichnung, 1.4301, EN 573 …" value={suche} onChange={setSuche} treffer={sichtbar} onOeffne={(w) => onOpen({ page: 'werkstoff', nummer: w.nummer })} />
          <div className="tw-field">
            <label htmlFor="mw-art" className="tw-label">Art</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="mw-art" value={art} onChange={(e) => setArt(e.target.value)} leer="Alle Arten" eintraege={arten.map((a) => ({ wert: a, text: a }))} />
            </div>
          </div>
          <label className="tw-check tw-filterbar-check">
            <input type="checkbox" role="switch" checked={gesperrteAnzeigen} onChange={(e) => setGesperrteAnzeigen(e.target.checked)} />
            Gesperrte anzeigen ({gesperrt})
          </label>
          <Trefferzahl sichtbar={sichtbar.length} gesamt={liste?.length ?? null} mehrzahl="Werkstoffen" einzahl="Werkstoff" />
        </div>

        <section className="tw-card" aria-labelledby="mw-liste-titel">
          <h2 id="mw-liste-titel" className="tw-visually-hidden">Werkstoffliste</h2>
          <table className="tw-table tw-table-list" aria-labelledby="mw-liste-titel">
            <thead>
              <tr>
                <th scope="col" className="tw-col-key">Werkstoff</th>
                <th scope="col">Bezeichnung</th>
                <th scope="col">Art</th>
                <th scope="col" className="tw-end">Dichte g/cm³</th>
                <th scope="col">Zerspanungsgruppe</th>
                <th scope="col">Norm</th>
                <th scope="col" className="tw-end">Artikel</th>
                <th scope="col">Status</th>
              </tr>
            </thead>
            <tbody>
              {sichtbar.map((w) => (
                <tr key={w.id} className="tw-row-link" onClick={() => onOpen({ page: 'werkstoff', nummer: w.nummer })}>
                  <td className="tw-mono">
                    <a className="tw-link" href={hrefFor({ page: 'werkstoff', nummer: w.nummer })} onClick={(e) => e.stopPropagation()}>{w.nummer}</a>
                  </td>
                  <td>{w.bezeichnung}{w.kurzname ? <span className="tw-muted"> · {w.kurzname}</span> : null}</td>
                  <td>{w.art}</td>
                  <td className="tw-end">{zahlText(w.dichteGcm3)}</td>
                  <td>{w.zerspanungsgruppe ? `${w.zerspanungsgruppe} · ${w.zerspanungsgruppeBezeichnung ?? ''}` : '–'}</td>
                  <td>{w.norm ?? '–'}</td>
                  <td className="tw-end">{w.anzahlArtikel}</td>
                  <td>{w.gesperrt ? <StatusBadge tone="warning">Gesperrt</StatusBadge> : <StatusBadge tone="positive">Aktiv</StatusBadge>}</td>
                </tr>
              ))}
              {liste && sichtbar.length === 0 ? (
                <KeineTreffer spalten={8} leer={liste.length === 0} leerText="Noch keine Werkstoffe angelegt. Mit „Werkstoff anlegen“ beginnen." text="Kein Werkstoff passt zur Suche." onZuruecksetzen={zuruecksetzen} />
              ) : null}
            </tbody>
          </table>
        </section>
      </div>
    </div>
  )
}

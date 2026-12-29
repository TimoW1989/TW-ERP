import { useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useScan } from '../components/werkzeuge/useScan'
import { useDarf } from '../lib/berechtigungen'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { hrefFor, type Route } from '../lib/router'
import { getKlassen, komplettwerkzeugeUrl, massText, type Klasse, type Komplettwerkzeugzeile } from '../lib/werkzeuge'

/** Komplettwerkzeuge zum Ändern (WZ12) und Anzeigen (WZ13). */
export function KomplettwerkzeugelistePage({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const pflegen = useDarf()('werkzeuge.stamm.aendern') && !nurAnzeigen
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', klasse: '', gesperrte: '' }, 'nummer')
  const { liste, aktuell, fehler } = useListe<Listenseite<Komplettwerkzeugzeile>>(komplettwerkzeugeUrl({ ...filter, gesperrte: filter.gesperrte === 'true', sortierung, seite }), blaettere)
  const [klassen, setKlassen] = useState<readonly Klasse[]>([])
  useEffect(() => {
    const ctrl = new AbortController()
    getKlassen(ctrl.signal).then(setKlassen, () => undefined)
    return () => ctrl.abort()
  }, [])
  const zeilen = liste?.zeilen ?? []
  const ziel = (nummer: string): Route => ({ page: 'komplettwerkzeug', nummer, ...(pflegen ? {} : { nurAnzeigen: true }) })
  useScan((nummer) => onOpen({ page: 'werkzeugkomponente', nummer, ...(pflegen ? {} : { nurAnzeigen: true }) }))
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Komplettwerkzeuge</h1>
          <p className="tw-objhead-sub">Fertig montiert: Schneide, Spannung und Halter mit ihren Sollmaßen</p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={hrefFor({ page: 'werkzeugbestand', ...(pflegen ? {} : { nurAnzeigen: true }) })}>Werkzeugbestand</a>
          {pflegen ? <a className="tw-btn tw-btn-emphasized" href={hrefFor({ page: 'komplettwerkzeug-anlegen' })}>Komplettwerkzeug anlegen</a> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Komplettwerkzeuge nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="kw-suche" placeholder="Nummer, Bezeichnung, Aufnahme" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => onOpen(ziel(z.nummer))} />
          <div className="tw-field">
            <label htmlFor="kw-klassenwahl" className="tw-label">Klasse</label>
            <div className="tw-control tw-control-select"><Auswahlliste id="kw-klassenwahl" filter wirktSofort leer="Alle Klassen" keineTreffer="Keine Klasse gefunden." value={filter.klasse} onChange={(e) => setze({ klasse: e.target.value })} eintraege={klassen.map((t) => ({ wert: t.schluessel, text: t.bezeichnung }))} /></div>
          </div>
          <label className="tw-check tw-filterbar-check"><input type="checkbox" checked={filter.gesperrte === 'true'} onChange={(e) => setze({ gesperrte: e.target.checked ? 'true' : '' })} />Auch nicht mehr verwendete</label>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Komplettwerkzeugen" einzahl="Komplettwerkzeug" />
        </div>
        <Card title="Komplettwerkzeuge" id="kw-liste">
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="kw-liste" aria-busy={!aktuell}>
              <thead><tr><Sortierkopf feld="nummer" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf><Sortierkopf feld="bezeichnung" sortierung={sortierung} onSortiere={sortiere}>Bezeichnung</Sortierkopf><th scope="col">Sollmaße</th><th scope="col">Aufnahme</th></tr></thead>
              <tbody>
                {zeilen.map((z) => (
                  <tr key={z.nummer} className="tw-row-link" onClick={() => onOpen(ziel(z.nummer))}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(ziel(z.nummer))} onClick={(e) => e.stopPropagation()}>{z.nummer}</a></td>
                    <td className="tw-cell-wrap">{z.bezeichnung}{z.gesperrt ? <> <StatusBadge tone="neutral">Nicht mehr verwenden</StatusBadge></> : null}{z.teile === 0 ? <span className="tw-caption tw-vo-unten">Stückliste fehlt noch</span> : null}</td>
                    <td className="tw-cell-wrap">{massText(z)}</td>
                    <td className="tw-cell-wrap">{z.aufnahme ?? '–'}</td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? <KeineTreffer spalten={4} leer={!filter.suche && !filter.klasse} leerText="Noch keine Komplettwerkzeuge." text="Kein Komplettwerkzeug passt zu Suche und Filter." onZuruecksetzen={() => zuruecksetzen()} /> : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </Card>
      </div>
    </div>
  )
}

import { Card } from '../components/Card'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useDarf } from '../lib/berechtigungen'
import { formatNumber } from '../lib/format'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { hrefFor, type Route } from '../lib/router'
import { LISTENSTATUS, werkzeuglistenUrl, type Listenkopf } from '../lib/werkzeuge'

/** Werkzeuglisten zum Ändern (WZ22) und Anzeigen (WZ23): je Maschine und Programm eine. */
export function WerkzeuglistenPage({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const pflegen = useDarf()('werkzeuge.liste.aendern') && !nurAnzeigen
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', gesperrte: '' }, 'nummer')
  const { liste, aktuell, fehler } = useListe<Listenseite<Listenkopf>>(werkzeuglistenUrl({ suche: filter.suche, gesperrte: filter.gesperrte === 'true', sortierung, seite }), blaettere)
  const zeilen = liste?.zeilen ?? []
  // Wer nur nachsieht, bekommt die freigegebene Fassung; zum Ändern öffnet die neueste.
  const ziel = (z: Listenkopf): Route => (pflegen ? { page: 'werkzeugliste', nummer: z.nummer } : { page: 'werkzeugliste', nummer: z.nummer, nurAnzeigen: true })
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Werkzeuglisten</h1>
          <p className="tw-objhead-sub">Welche Werkzeuge ein Programm auf welcher Maschine braucht</p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={hrefFor({ page: 'komplettwerkzeuge', ...(nurAnzeigen ? { nurAnzeigen } : {}) })}>Komplettwerkzeuge</a>
          {pflegen ? <a className="tw-btn tw-btn-emphasized" href={hrefFor({ page: 'werkzeugliste-anlegen' })}>Werkzeugliste anlegen</a> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Werkzeuglisten nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="wl-suche" placeholder="Programm, Maschine, Artikel" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => onOpen(ziel(z))} />
          <label className="tw-check tw-filterbar-check"><input type="checkbox" checked={filter.gesperrte === 'true'} onChange={(e) => setze({ gesperrte: e.target.checked ? 'true' : '' })} />Auch nicht mehr verwendete</label>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Werkzeuglisten" einzahl="Werkzeugliste" />
        </div>
        <Card title="Werkzeuglisten" id="wl-liste">
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="wl-liste" aria-busy={!aktuell}>
              <thead><tr><Sortierkopf feld="nummer" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf><Sortierkopf feld="programm" sortierung={sortierung} onSortiere={sortiere}>Programm</Sortierkopf><th scope="col">Maschine</th><th scope="col">Teil</th><th scope="col">Stand</th></tr></thead>
              <tbody>
                {zeilen.map((z) => (
                  <tr key={z.nummer} className="tw-row-link" onClick={() => onOpen(ziel(z))}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(ziel(z))} onClick={(e) => e.stopPropagation()}>{z.nummer}</a></td>
                    <td className="tw-cell-wrap">{z.programm}{z.bezeichnung ? <span className="tw-caption tw-vo-unten">{z.bezeichnung}</span> : null}</td>
                    <td className="tw-mono">{z.arbeitsplatz}</td>
                    <td className="tw-cell-wrap">{z.artikel ? `${z.artikel}${z.index ? ` Index ${z.index}` : ''}${z.arbeitsgang ? `, Arbeitsgang ${z.arbeitsgang}` : ''}` : '–'}</td>
                    <td className="tw-cell-wrap"><StatusBadge tone={LISTENSTATUS[z.status].tone}>{LISTENSTATUS[z.status].text}</StatusBadge>{z.gesperrt ? <> <StatusBadge tone="neutral">Nicht mehr verwenden</StatusBadge></> : null}
                      <span className="tw-caption tw-vo-unten">{`Version ${z.versionsnummer}, ${z.werkzeuge === 1 ? 'ein Werkzeug' : `${formatNumber(z.werkzeuge, 0)} Werkzeuge`}${z.status === 'InArbeit' && z.freigegebeneVersion !== null ? `; freigegeben ist Version ${z.freigegebeneVersion}` : ''}`}</span></td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? <KeineTreffer spalten={5} leer={!filter.suche} leerText="Noch keine Werkzeuglisten." text="Keine Werkzeugliste passt zur Suche." onZuruecksetzen={() => zuruecksetzen()} /> : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </Card>
      </div>
    </div>
  )
}

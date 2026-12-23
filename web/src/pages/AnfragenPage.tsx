import { Auswahlliste } from '../components/Auswahlliste'
import { Beifilter, Faelligfilter } from '../components/Faelligfilter'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ANFRAGESTATUS, ANFRAGETON, anfragenUrl, fristText, type Anfrageliste, type Anfragezeile } from '../lib/anfragen'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { faelligwert } from '../lib/leitung'
import { formatNumber } from '../lib/format'
import { useListe, useListenzustand } from '../lib/listen'
import { hrefFor, type Route } from '../lib/router'

/** Anfragen (KA22, KA23): offene zuerst nach Angebotsfrist, mit Fortschritt; „nur meine“ zeigt den eigenen Arbeitsvorrat. */
export function AnfragenPage({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const pflegen = useDarf()('kalkulation.anfrage.aendern') && !nurAnzeigen
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', status: 'Offen', meine: '', faellig: '', bei: '' })
  // Fristen zählen nur an offenen Anfragen.
  const offen = filter.meine === 'ja' || filter.status === 'Offen'
  const faellig = offen ? faelligwert(filter.faellig) : ''
  const { liste, aktuell, fehler } = useListe<Anfrageliste>(anfragenUrl({ suche: filter.suche, status: filter.status, nurMeine: filter.meine === 'ja', faellig, bei: filter.bei, sortierung, seite }), blaettere)
  const zeilen = liste?.zeilen ?? []
  const ziel = (a: Anfragezeile): Route => ({ page: 'anfrage', nummer: a.nummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Anfragen</h1>
          <p className="tw-objhead-sub">{liste ? `${formatNumber(liste.offen, 0)} offen, davon ${formatNumber(liste.meine, 0)} mit meiner Beteiligung` : 'Kundenanfragen mit ihren Zeichnungsteilen'}</p>
        </div>
        <div className="tw-objhead-actions">
          {pflegen ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'anfrage-anlegen' })}>Anfrage anlegen</button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Anfragen nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="an-suche" placeholder="Nummer, Kunde oder Kundenreferenz" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(a) => onOpen(ziel(a))} />
          <div className="tw-field">
            <label htmlFor="an-status" className="tw-label">Status</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="an-status" value={filter.meine ? 'Offen' : filter.status} leer="Alle" disabled={filter.meine === 'ja'} onChange={(e) => setze({ status: e.target.value })} eintraege={Object.entries(ANFRAGESTATUS).map(([wert, text]) => ({ wert, text }))} />
            </div>
          </div>
          <Faelligfilter id="an-faellig" value={faellig} disabled={!offen} onChange={(f) => setze({ faellig: f })} />
          <Beifilter bei={filter.bei} onWeg={() => setze({ bei: '' })} />
          <label className="tw-check tw-filterbar-check"><input type="checkbox" checked={filter.meine === 'ja'} onChange={(e) => setze({ meine: e.target.checked ? 'ja' : '' })} />{`nur meine${liste ? ` (${liste.meine})` : ''}`}</label>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Anfragen" einzahl="Anfrage" />
        </div>
        <section className="tw-card" aria-labelledby="an-liste-titel">
          <h2 id="an-liste-titel" className="tw-visually-hidden">Anfrageliste</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table tw-table-list" aria-labelledby="an-liste-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Anfrage</Sortierkopf>
                  <Sortierkopf feld="kunde" sortierung={sortierung} onSortiere={sortiere}>Kunde</Sortierkopf>
                  <th scope="col">Kundenreferenz</th>
                  <Sortierkopf feld="eingang" sortierung={sortierung} onSortiere={sortiere}>Eingang</Sortierkopf>
                  <Sortierkopf feld="angebotsfrist" sortierung={sortierung} onSortiere={sortiere}>Angebot bis</Sortierkopf>
                  <th scope="col">Vertrieb</th>
                  <th scope="col">Kalkulation</th>
                  <th scope="col">Status</th>
                  <th scope="col" className="tw-end">Fertig</th>
                  <th scope="col" className="tw-end">Rückfragen</th>
                  <th scope="col" className="tw-end">Offen bei mir</th>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((a) => {
                  const frist = fristText(a.angebotsfrist)
                  return (
                    <tr key={a.id} className="tw-row-link" onClick={() => onOpen(ziel(a))}>
                      <td className="tw-mono"><a className="tw-link" href={hrefFor(ziel(a))} onClick={(e) => e.stopPropagation()}>{a.nummer}</a></td>
                      <td className="tw-cell-wrap">{a.kunde}</td>
                      <td className="tw-cell-wrap">{a.kundenreferenz ?? '–'}</td>
                      <td>{formatDate(a.eingang)}</td>
                      <td>{frist ? <span className={frist.dringend && a.status === 'Offen' ? 'tw-an-warnung' : undefined}>{a.status === 'Offen' ? frist.text : formatDate(a.angebotsfrist ?? '')}</span> : '–'}</td>
                      <td>{a.vertrieb ?? '–'}</td>
                      <td>{a.kalkulator ?? '–'}</td>
                      <td><StatusBadge tone={ANFRAGETON[a.status]}>{ANFRAGESTATUS[a.status]}</StatusBadge></td>
                      <td className="tw-end">{`${a.fertig + a.nichtMachbar} von ${a.positionen}`}</td>
                      <td className="tw-end">{a.rueckfragen || '–'}</td>
                      <td className="tw-end">{a.meine || '–'}</td>
                    </tr>
                  )
                })}
                {liste && zeilen.length === 0 ? (
                  <KeineTreffer spalten={11} leer={liste.gesamt === 0 && filter.status === '' && !filter.meine && !filter.bei} leerText="Noch keine Anfrage erfasst. Mit „Anfrage anlegen“ beginnen." text={filter.suche ? 'Keine Anfrage passt zur Suche.' : faellig || filter.bei ? 'Keine Anfrage passt zum Filter.' : 'Keine offene Anfrage.'} onZuruecksetzen={() => zuruecksetzen({ status: '' })} />
                ) : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </section>
      </div>
    </div>
  )
}

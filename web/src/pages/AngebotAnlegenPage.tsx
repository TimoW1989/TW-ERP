import { useState } from 'react'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { legeAngebotAn } from '../lib/angebotAnlegen'
import { anfragenUrl, type Anfragezeile } from '../lib/anfragen'
import { fehlertext } from '../lib/api'
import { formatDate } from '../lib/datum'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { hrefFor, type Route } from '../lib/router'

/** Angebot anlegen (VA21): offene Anfrage wählen, das Angebot entsteht mit einem Klick aus ihren freigegebenen Kalkulationen. */
export function AngebotAnlegenPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '' }, '')
  const { liste, aktuell, fehler } = useListe<Listenseite<Anfragezeile>>(anfragenUrl({ ...filter, status: 'Offen', sortierung, seite }), blaettere)
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const zeilen = liste?.zeilen ?? []
  const lege = async (a: Anfragezeile) => {
    if (laeuft) return
    setLaeuft(true)
    setMeldung(null)
    try {
      const ziel = await legeAngebotAn(a.nummer)
      if (ziel) { onOpen(ziel); return }
    } catch (e) { setMeldung(fehlertext(e)) }
    setLaeuft(false)
  }
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Angebot anlegen</h1>
          <p className="tw-objhead-sub">Anfrage wählen; Positionen, Staffeln, Preise und Anschrift kommen aus Kalkulation und Kundenstamm</p>
        </div>
        <div className="tw-objhead-actions">
          <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'angebote' })}>Angebote</button>
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Anfragen nicht geladen.">{fehler}</MessageStrip> : null}
        {meldung ? <MessageStrip tone="negative" title="Angebot nicht angelegt." onClose={() => setMeldung(null)}>{meldung}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="va-anfrage" placeholder="Anfrage, Kunde oder Referenz" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(a) => void lege(a)} />
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Anfragen" einzahl="Anfrage" />
        </div>
        <section className="tw-card" aria-labelledby="va-anlegen-titel">
          <h2 id="va-anlegen-titel" className="tw-visually-hidden">Offene Anfragen</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="va-anlegen-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Anfrage</Sortierkopf>
                  <Sortierkopf feld="kunde" sortierung={sortierung} onSortiere={sortiere}>Kunde</Sortierkopf>
                  <th scope="col">Referenz</th>
                  <Sortierkopf feld="angebotsfrist" sortierung={sortierung} onSortiere={sortiere}>Angebot bis</Sortierkopf>
                  <th scope="col">Kalkuliert</th>
                  <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((a) => (
                  <tr key={a.id}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'anfrage', nummer: a.nummer })}>{a.nummer}</a></td>
                    <td className="tw-cell-wrap">{a.kunde}</td>
                    <td className="tw-cell-wrap">{a.kundenreferenz ?? '–'}</td>
                    <td>{a.angebotsfrist ? formatDate(a.angebotsfrist) : '–'}</td>
                    <td>{`${a.fertig} von ${a.positionen}`}</td>
                    <td className="tw-end"><button type="button" className="tw-btn" disabled={laeuft || a.fertig === 0} title={a.fertig === 0 ? 'Noch keine Position kalkuliert' : undefined} aria-label={`Angebot anlegen zu Anfrage ${a.nummer}`} onClick={() => void lege(a)}>Angebot anlegen</button></td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? <KeineTreffer spalten={6} leer={liste.gesamt === 0} leerText="Keine Anfrage. Angebote entstehen aus einer Anfrage (KA21)." text="Keine offene Anfrage passt zur Suche." onZuruecksetzen={() => zuruecksetzen()} /> : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </section>
      </div>
    </div>
  )
}

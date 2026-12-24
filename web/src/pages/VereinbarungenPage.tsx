import { useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Staffeltabelle } from '../components/preise/Staffeltabelle'
import { Vereinbarungsdialog } from '../components/preise/Vereinbarungsdialog'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, isoDate } from '../lib/datum'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { STAND, type Listenstand } from '../lib/preise'
import { vereinbarungenUrl, type Vereinbarung } from '../lib/preispflege'
import { hrefFor, type Route } from '../lib/router'
import { meldeNachWechsel } from '../lib/seitenmeldung'

const STAENDE = (['Gueltig', 'Kuenftig', 'Abgelaufen', 'Abgeloest', 'Zurueckgezogen'] as Listenstand[]).map((s) => ({ wert: s, text: STAND[s].text }))

/** Vereinbarte Preise finden und von Hand anlegen (VK19). Aus einem Angebot entstehen sie dort. */
export function VereinbarungenPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', stand: '', kunde: '', artikel: '' }, '-gueltigAb')
  const { liste, aktuell, fehler } = useListe<Listenseite<Vereinbarung>>(vereinbarungenUrl({ ...filter, sortierung, seite }), blaettere)
  const [neu, setNeu] = useState(false)
  const ziel = (v: Vereinbarung): Route => ({ page: 'vereinbarung', nummer: v.nummer })
  const zeilen = liste?.zeilen ?? []
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Vereinbarte Preise</h1>
          <p className="tw-objhead-sub">Preis für genau einen Kunden und Artikel; er geht Preisblatt und Standardpreis vor</p>
        </div>
        <div className="tw-objhead-actions">
          <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'preislisten' })}>Preislisten</button>
          {darf('preise.vereinbarung.aendern') ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => setNeu(true)}>Vereinbarung anlegen</button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Vereinbarte Preise nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="vb-suche" placeholder="Kunde, Artikel, Beleg oder Nummer" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(v) => onOpen(ziel(v))} />
          <div className="tw-field">
            <label htmlFor="vb-stand" className="tw-label">Stand</label>
            <div className="tw-control tw-control-select"><Auswahlliste id="vb-stand" leer="Aktuelle" value={filter.stand} onChange={(e) => setze({ stand: e.target.value })} eintraege={STAENDE} /></div>
          </div>
          {filter.kunde ? <button type="button" className="tw-btn" onClick={() => setze({ kunde: '' })}>nur Kunde {filter.kunde} ×</button> : null}
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Vereinbarungen" einzahl="Vereinbarung" />
        </div>
        <section className="tw-card" aria-labelledby="vb-liste-titel">
          <h2 id="vb-liste-titel" className="tw-visually-hidden">Vereinbarte Preise</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="vb-liste-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
                  <Sortierkopf feld="kundenname" sortierung={sortierung} onSortiere={sortiere}>Kunde</Sortierkopf>
                  <Sortierkopf feld="artikel" sortierung={sortierung} onSortiere={sortiere}>Artikel</Sortierkopf>
                  <th scope="col">Preis</th>
                  <Sortierkopf feld="gueltigAb" sortierung={sortierung} onSortiere={sortiere}>Gültig ab</Sortierkopf>
                  <Sortierkopf feld="gueltigBis" sortierung={sortierung} onSortiere={sortiere}>Gültig bis</Sortierkopf>
                  <th scope="col">Stand</th>
                  <th scope="col">Vereinbart in</th>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((v) => (
                  <tr key={v.id} className="tw-row-link" onClick={() => onOpen(ziel(v))}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(ziel(v))} onClick={(e) => e.stopPropagation()}>{v.nummer}</a></td>
                    <td className="tw-cell-wrap">{v.kunde} {v.kundenname}</td>
                    <td className="tw-cell-wrap">{v.artikel}{v.index ? `/${v.index}` : ''} {v.artikelBezeichnung ?? ''}</td>
                    <td><Staffeltabelle staffel={v.stufen} basis={v.einheit} preismenge={v.preismenge} waehrung={v.waehrung} /></td>
                    <td>{formatDate(v.gueltigAb)}</td>
                    <td>{v.gueltigBis ? formatDate(v.gueltigBis) : 'offen'}</td>
                    <td className="tw-nowrap"><StatusBadge tone={STAND[v.stand].tone}>{STAND[v.stand].text}</StatusBadge>{v.abgeloestDurch ? <span className="tw-caption tw-va-offenwert">durch {v.abgeloestDurch}</span> : null}</td>
                    <td className="tw-cell-wrap">{v.beleg}</td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? <KeineTreffer spalten={8} leer={liste.gesamt === 0} leerText="Noch keine vereinbarten Preise." text="Keine Vereinbarung passt zu Suche und Filter." onZuruecksetzen={() => zuruecksetzen()} /> : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </section>
      </div>
      {neu ? (
        <Vereinbarungsdialog kunde={filter.kunde} onAbbruch={() => setNeu(false)} onFertig={(nummer, gueltigAb, hinweise) => {
          meldeNachWechsel(`Vereinbarung ${nummer} angelegt.`, [gueltigAb > isoDate(new Date()) ? `Sie wirkt ab ${formatDate(gueltigAb)}; bis dahin gilt der bisherige Preis.` : 'Sie wirkt sofort in der Preisauskunft.', ...hinweise].join(' '))
          onOpen({ page: 'vereinbarung', nummer })
        }} />
      ) : null}
    </div>
  )
}

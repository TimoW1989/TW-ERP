import { useCallback, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useDarf } from '../lib/berechtigungen'
import { formatTag } from '../lib/datum'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { PARTNERROLLEN, partnerUrl, rollenText, SPERRE, type PartnerZeile } from '../lib/partner'
import { hrefFor, type Route } from '../lib/router'

const STATUS = [{ wert: 'Interessent', text: 'Interessent' }, { wert: 'Angefragt', text: 'angefragt' }, { wert: 'Aktiv', text: 'aktiv' }]

/** Geschäftspartner finden (BP02, BP03): eine Liste für alle Rollen, eine Suche über alles, was man am Telefon hört. */
export function PartnerlistePage({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const kontakte = darf('partner.ansprechpartner.sehen')
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', rolle: '', status: '', gesperrte: '' }, 'name')
  const { liste, aktuell, fehler } = useListe<Listenseite<PartnerZeile>>(partnerUrl({ ...filter, gesperrte: filter.gesperrte === 'ja', sortierung, seite }), blaettere)
  const [ohne] = useState(() => ({ suche: '', rolle: '', status: '' }))
  const oeffne = useCallback((p: PartnerZeile): Route => ({ page: 'partner', nummer: p.nummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) }), [nurAnzeigen])
  const zeilen = liste?.zeilen ?? []
  const auswahl = (id: string, label: string, wert: string, leer: string, eintraege: { wert: string; text: string }[], onWahl: (w: string) => void) => (
    <div className="tw-field">
      <label htmlFor={id} className="tw-label">{label}</label>
      <div className="tw-control tw-control-select"><Auswahlliste id={id} leer={leer} value={wert} onChange={(e) => onWahl(e.target.value)} eintraege={eintraege} /></div>
    </div>
  )
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Geschäftspartner</h1>
          <p className="tw-objhead-sub">Kunden, Interessenten, Lieferanten, Fremdbearbeiter und Spediteure; jede Firma steht einmal da</p>
        </div>
        <div className="tw-objhead-actions">
          {darf('partner.zuordnung.ausfuehren') ? <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'kunden-zuordnen' })}>Partner zuordnen</button> : null}
          {darf('partner.import.ausfuehren') ? <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'partner-einlesen' })}>Einlesen</button> : null}
          {darf('partner.stamm.anlegen') ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'partner-anlegen' })}>Partner anlegen</button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Partner nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="bp-suche" placeholder={kontakte ? 'Firma, Ort, Nummer, Person, Telefon …' : 'Firma, Ort oder Nummer'} value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(p) => onOpen(oeffne(p))} />
          {auswahl('bp-rolle', 'Rolle', filter.rolle, 'Alle Rollen', PARTNERROLLEN.map((r) => ({ wert: r, text: r })), (rolle) => setze({ rolle }))}
          {auswahl('bp-status', 'Status', filter.status, 'Alle', STATUS, (status) => setze({ status }))}
          <label className="tw-check tw-filterbar-check"><input type="checkbox" checked={filter.gesperrte === 'ja'} onChange={(e) => setze({ gesperrte: e.target.checked ? 'ja' : '' })} />gesperrte Stammsätze</label>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Partnern" einzahl="Partner" />
        </div>
        <section className="tw-card" aria-labelledby="bp-liste-titel">
          <h2 id="bp-liste-titel" className="tw-visually-hidden">Partnerliste</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="bp-liste-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
                  <Sortierkopf feld="name" sortierung={sortierung} onSortiere={sortiere}>Name</Sortierkopf>
                  <Sortierkopf feld="ort" sortierung={sortierung} onSortiere={sortiere}>Ort</Sortierkopf>
                  <th scope="col">Rolle</th>
                  <th scope="col">Sperren</th>
                  {kontakte ? <th scope="col">Telefon</th> : null}
                  <Sortierkopf feld="betreuer" sortierung={sortierung} onSortiere={sortiere}>Betreuer</Sortierkopf>
                  <Sortierkopf feld="geaendertAm" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Geändert am</Sortierkopf>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((p) => (
                  <tr key={p.id} className="tw-row-link" onClick={() => onOpen(oeffne(p))}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(oeffne(p))} onClick={(e) => e.stopPropagation()}>{p.nummer}</a></td>
                    <td className="tw-cell-wrap">{[p.name, p.name2].filter(Boolean).join(', ')}</td>
                    <td className="tw-cell-wrap">{[p.land === 'DE' ? null : p.land, p.plz, p.ort].filter(Boolean).join(' ') || '–'}</td>
                    <td className="tw-cell-wrap">{rollenText(p.rollen)}</td>
                    <td>{p.sperren.length === 0 ? '–' : p.sperren.map((s) => <span key={s} className="tw-nowrap"><StatusBadge tone="negative">{SPERRE[s]}</StatusBadge> </span>)}</td>
                    {kontakte ? <td className="tw-nowrap">{p.telefon ?? '–'}</td> : null}
                    <td>{p.betreuer ?? '–'}</td>
                    <td className="tw-end" data-geaendert>{formatTag(p.geaendertAm)}</td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? (
                  <KeineTreffer spalten={kontakte ? 8 : 7} leer={liste.gesamt === 0} leerText="Noch kein Partner. Mit „Partner anlegen“ beginnen, ein Name genügt." text="Kein Partner passt zu Suche und Filter." onZuruecksetzen={() => zuruecksetzen(ohne)} />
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

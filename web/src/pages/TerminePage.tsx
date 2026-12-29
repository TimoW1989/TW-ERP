import { useEffect, useState } from 'react'
import { Kundenfilter } from '../components/auftrag/Kundenfilter'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { arbeitstage, getRueckstand, offeneMenge, seit, termineUrl, ZEITRAUM, type Betrag, type Rueckstand, type Terminzeile } from '../lib/auftragTermine'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { formatNumber } from '../lib/format'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { geldText } from '../lib/preise'
import { hrefFor, type Route } from '../lib/router'

const ZEITRAEUME = (Object.keys(ZEITRAUM) as (keyof typeof ZEITRAUM)[]).map((wert) => ({ wert, text: ZEITRAUM[wert] }))
const betraege = (w: Betrag[] | undefined) => (w ?? []).map((x) => geldText(x.betrag, x.waehrung)).join(' + ')
const zahl = (n: number, einzahl: string, mehrzahl: string) => `${formatNumber(n, 0)} ${n === 1 ? einzahl : mehrzahl}`

/** Was zugesagt und nicht hinaus ist, je Kunde. Ein Klick zeigt seine Lieferungen. */
function Rueckstandskarte({ r, gewaehlt, onKunde }: { r: Rueckstand; gewaehlt: string; onKunde: (partner: string) => void }) {
  const treue = r.termintreue === null ? null : `Termintreue ${r.termintreue}\u00A0% (${zahl(r.treueAlle, 'Termin', 'Termine')} in ${r.treueTage} Tagen)`
  return (
    <Card title="Rückstand" id="card-vo-rueckstand">
      <p className="tw-vo-lage">
        {r.lieferungen === 0 ? 'Kein zugesagter Versandtag ist überschritten.' : [zahl(r.lieferungen, 'Lieferung überfällig', 'Lieferungen überfällig'), `die älteste ${seit(r.verzug)}`, betraege(r.wert)].filter(Boolean).join(', ')}
        {treue ? <span className="tw-caption">{treue}</span> : null}
      </p>
      {r.kunden.length > 0 ? (
        <ul className="tw-list-plain tw-vo-kunden" aria-label="Rückstand je Kunde">
          {r.kunden.map((k) => (
            <li key={k.partner}>
              <button type="button" className="tw-link" aria-pressed={gewaehlt === k.partner} onClick={() => onKunde(k.partner)}>{k.kunde}</button>
              <span className="tw-caption">{[zahl(k.lieferungen, 'Lieferung', 'Lieferungen'), arbeitstage(k.verzug), betraege(k.wert)].filter(Boolean).join(' · ')}</span>
            </li>
          ))}
          {r.kundenGesamt > r.kunden.length ? <li className="tw-caption">{`und ${zahl(r.kundenGesamt - r.kunden.length, 'weiterer Kunde', 'weitere Kunden')}`}</li> : null}
        </ul>
      ) : null}
    </Card>
  )
}

/** Versandtermine (VA06): was bestätigt und noch nicht geliefert ist, das Überfällige zuerst. Von hier meldet die Arbeitsvorbereitung die Lieferung. */
export function TerminePage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const preise = darf('auftrag.preis.sehen')
  const meldet = darf('auftrag.lieferung.melden')
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', zeitraum: '', kunde: '', meine: '' }, 'termin')
  const { liste, aktuell, fehler } = useListe<Listenseite<Terminzeile>>(termineUrl({ ...filter, sortierung, seite }), blaettere)
  const [rueckstand, setRueckstand] = useState<Rueckstand | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    // Die Liste steht auch ohne die Zahlen darüber.
    getRueckstand(ctrl.signal).then(setRueckstand, () => undefined)
    return () => ctrl.abort()
  }, [])
  const zeilen = liste?.zeilen ?? []
  const ziel = (z: Terminzeile): Route => ({ page: 'auftrag', nummer: z.auftrag })
  const spalten = 7 + (preise ? 1 : 0) + (meldet ? 1 : 0)
  const kundenname = zeilen[0]?.kunde ?? rueckstand?.kunden.find((k) => k.partner === filter.kunde)?.kunde
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Versandtermine</h1>
          <p className="tw-objhead-sub">Bestätigt und noch nicht geliefert, Überfälliges zuerst</p>
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Termine nicht geladen.">{fehler}</MessageStrip> : null}
        {rueckstand ? <Rueckstandskarte r={rueckstand} gewaehlt={filter.kunde} onKunde={(kunde) => setze(filter.kunde === kunde ? { kunde: '', zeitraum: '' } : { kunde, zeitraum: 'Ueberfaellig' })} /> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="vt-suche" placeholder="Auftrag, Bestellung, Kunde oder Teil" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => onOpen(ziel(z))} />
          <div className="tw-field">
            <label htmlFor="vt-zeitraum" className="tw-label">Versand</label>
            <div className="tw-control tw-control-select"><Auswahlliste id="vt-zeitraum" leer="bis Ende nächster Woche" value={filter.zeitraum} onChange={(e) => setze({ zeitraum: e.target.value })} eintraege={ZEITRAEUME} /></div>
          </div>
          {darf('auftrag.auftrag.aendern') ? <label className="tw-check"><input type="checkbox" checked={filter.meine === 'true'} onChange={(e) => setze({ meine: e.target.checked ? 'true' : '' })} />nur meine</label> : null}
          <Kundenfilter kunde={filter.kunde} name={kundenname} onAufheben={() => setze({ kunde: '' })} />
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Lieferungen" einzahl="Lieferung" />
        </div>
        <section className="tw-card" aria-labelledby="vt-liste-titel">
          <h2 id="vt-liste-titel" className="tw-visually-hidden">Lieferungen</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table tw-vt-liste" aria-labelledby="vt-liste-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="termin" sortierung={sortierung} onSortiere={sortiere}>Versand</Sortierkopf>
                  <Sortierkopf feld="auftrag" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Auftrag</Sortierkopf>
                  <Sortierkopf feld="kunde" sortierung={sortierung} onSortiere={sortiere}>Kunde</Sortierkopf>
                  <th scope="col">Teil</th>
                  <th scope="col" className="tw-end">Offen</th>
                  <Sortierkopf feld="wunschtermin" sortierung={sortierung} onSortiere={sortiere}>Wunsch</Sortierkopf>
                  {preise ? <th scope="col" className="tw-end">Wert</th> : null}
                  <th scope="col">Bearbeitung</th>
                  {meldet ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}
                </tr>
              </thead>
              <tbody>
                {zeilen.map((z) => (
                  <tr key={`${z.auftrag}/${z.position}/${z.einteilung}`} className="tw-row-link" onClick={() => onOpen(ziel(z))}>
                    <td className="tw-nowrap" data-tag>{formatDate(z.termin)}{z.verzug > 0 ? <span className="tw-vo-unten"><StatusBadge tone="negative">{seit(z.verzug)}</StatusBadge></span> : null}</td>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(ziel(z))} onClick={(e) => e.stopPropagation()}>{z.auftrag}</a><span className="tw-caption tw-vo-unten">{`Pos. ${z.position}`}</span></td>
                    <td className="tw-cell-wrap">{z.kunde}{z.bestellnummer ? <span className="tw-caption tw-vo-unten">{z.bestellnummer}</span> : null}</td>
                    <td className="tw-cell-wrap">{z.bezeichnung}{z.halt ? <> <StatusBadge tone="negative">Halt</StatusBadge></> : null}{z.aenderung ? <> <StatusBadge tone="warning">Änderung offen</StatusBadge></> : null}
                      {z.artikel ?? z.zeichnungsnummer ? <span className="tw-caption tw-vo-unten">{`${z.artikel ?? z.zeichnungsnummer ?? ''}${z.index ? `/${z.index}` : ''}`}</span> : null}</td>
                    <td className="tw-end tw-nowrap">{offeneMenge(z)}</td>
                    <td data-tag>{z.wunschtermin ? formatDate(z.wunschtermin) : '–'}</td>
                    {preise ? <td className="tw-end tw-nowrap">{z.wert == null ? '–' : geldText(z.wert, z.waehrung)}</td> : null}
                    <td className="tw-cell-wrap">{z.betreuer ?? '–'}</td>
                    {meldet ? <td className="tw-end">{z.halt ? null : <a className="tw-btn tw-btn-transparent" aria-label={`Lieferung melden zu Auftrag ${z.auftrag}, Position ${z.position}`} href={hrefFor({ page: 'auftrag', nummer: z.auftrag, liefern: true })} onClick={(e) => e.stopPropagation()}>Lieferung melden</a>}</td> : null}
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? (
                  <KeineTreffer spalten={spalten} leer={!filter.suche && !filter.kunde && !filter.meine && !filter.zeitraum} leerText="Bis Ende nächster Woche steht keine Lieferung aus." text="Keine Lieferung passt zu Suche und Filter." onZuruecksetzen={() => zuruecksetzen()} />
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

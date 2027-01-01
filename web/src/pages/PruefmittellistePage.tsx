import { useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { AehnlicheTreffer, KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Faelligkeit, Pruefmittelstatus } from '../components/pruefmittel/Pruefmittelstand'
import { fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatNumber } from '../lib/format'
import { useListe, useListenzustand } from '../lib/listen'
import { etikettenUrl, getTypen, pruefmittelUrl, type Pruefmittelseite, type Pruefmittelzeile, type Typ, type Zustand } from '../lib/pruefmittel'
import { legeSendungAn } from '../lib/pruefmittelversand'
import { hrefFor, type Route } from '../lib/router'

const SCHALTER: readonly { wert: Zustand; text: string }[] = [
  { wert: 'Ueberfaellig', text: 'Überfällig' }, { wert: 'BaldFaellig', text: 'Bald fällig' }, { wert: 'Gesperrt', text: 'Gesperrt' }, { wert: 'Ungeprueft', text: 'Ungeprüft' }, { wert: 'Bewerten', text: 'Zu bewerten' }, { wert: 'Unvollstaendig', text: 'Angaben fehlen' }, { wert: 'Ausgemustert', text: 'Ausgemustert' },
]

/** Prüfmittel und Fälligkeit (PM05); dieselbe Liste zum Ändern (PM02) und Anzeigen (PM03). */
export function PruefmittellistePage({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', zustand: '', typ: '', bis: '' }, 'faelligAm')
  const { liste, aktuell, fehler } = useListe<Pruefmittelseite>(pruefmittelUrl({ ...filter, sortierung, seite }), blaettere)
  const [typen, setTypen] = useState<readonly Typ[]>([])
  const [gewaehlt, setGewaehlt] = useState<ReadonlySet<string>>(new Set())
  useEffect(() => {
    const ctrl = new AbortController()
    getTypen(ctrl.signal).then(setTypen, () => undefined)
    return () => ctrl.abort()
  }, [])
  const [abgelehnt, setAbgelehnt] = useState<string | null>(null)
  const zeilen = liste?.zeilen ?? []
  const markiert = zeilen.filter((z) => gewaehlt.has(z.nummer)).map((z) => z.nummer)
  const ziel = (z: Pruefmittelzeile): Route => ({ page: 'pruefmittel', nummer: z.nummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })
  const waehle = (nummern: readonly string[], an: boolean) => setGewaehlt((alt) => { const neu = new Set(alt); for (const n of nummern) { if (an) neu.add(n); else neu.delete(n) } return neu })
  const versende = async () => {
    try { onOpen({ page: 'sendung', nummer: (await legeSendungAn({ nummern: markiert })).nummer }) } catch (e) { setAbgelehnt(fehlertext(e)) }
  }
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">{nurAnzeigen ? 'Prüfmittel anzeigen' : 'Prüfmittel und Fälligkeit'}</h1>
          <p className="tw-objhead-sub">Womit gemessen wird und was zur Kalibrierung ansteht</p>
        </div>
        <div className="tw-objhead-actions">
          {markiert.length > 0 ? <a className="tw-btn" href={etikettenUrl(markiert)} target="_blank" rel="noreferrer">{markiert.length === 1 ? 'Etikett drucken' : `${markiert.length} Etiketten drucken`}</a> : null}
          {markiert.length > 0 && !nurAnzeigen && darf('pruefmittel.sendung.bearbeiten') ? <button type="button" className="tw-btn" onClick={() => void versende()}>Sendung anlegen</button> : null}
          {darf('pruefmittel.einstellung.aendern') && !nurAnzeigen ? <a className="tw-btn" href={hrefFor({ page: 'pruefmittel-einstellen' })}>Einstellen</a> : null}
          {darf('pruefmittel.pruefmittel.anlegen') && !nurAnzeigen ? <a className="tw-btn tw-btn-emphasized" href={hrefFor({ page: 'pruefmittel-anlegen' })}>Prüfmittel anlegen</a> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Prüfmittel nicht geladen.">{fehler}</MessageStrip> : null}
        {abgelehnt ? <MessageStrip tone="negative" title="Sendung nicht angelegt." onClose={() => setAbgelehnt(null)}>{abgelehnt}</MessageStrip> : null}
        <div className="tw-fa-schalter" role="group" aria-label="Stand">
          {SCHALTER.map(({ wert, text }) => <button key={wert} type="button" className="tw-btn" aria-pressed={filter.zustand === wert} onClick={() => setze({ zustand: filter.zustand === wert ? '' : wert })}>{text}{wert === 'Ausgemustert' ? null : <> <span className="tw-fa-zahl">{formatNumber(liste?.zahlen[wert] ?? 0, 0)}</span></>}</button>)}
        </div>
        <div className="tw-filterbar" role="search">
          <Suchfeld id="pm-suche" placeholder="Nummer, Seriennummer, Ort …" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => onOpen(ziel(z))} />
          <div className="tw-field">
            <label htmlFor="pm-typwahl" className="tw-label">Typ</label>
            <div className="tw-control tw-control-select"><Auswahlliste id="pm-typwahl" filter wirktSofort leer="Alle Typen" keineTreffer="Keinen Typ gefunden." value={filter.typ} onChange={(e) => setze({ typ: e.target.value })} eintraege={typen.map((t) => ({ wert: t.schluessel, text: t.bezeichnung }))} /></div>
          </div>
          <div className="tw-field">
            <label htmlFor="pm-bis" className="tw-label">Fällig bis</label>
            <div className="tw-control"><input id="pm-bis" className="tw-input" type="date" value={filter.bis} onChange={(e) => setze({ bis: e.target.value })} /></div>
          </div>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Prüfmitteln" einzahl="Prüfmittel" />
        </div>
        {liste?.aehnlich ? <AehnlicheTreffer suche={filter.suche} /> : null}
        <Card title="Prüfmittel" id="pm-liste">
          <div className="tw-tabelle-region">
            <table className="tw-table tw-fa-liste" aria-labelledby="pm-liste" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <th scope="col" className="tw-fa-wahl"><input type="checkbox" aria-label="Alle dieser Seite auswählen" disabled={zeilen.length === 0} checked={zeilen.length > 0 && markiert.length === zeilen.length} onChange={(e) => waehle(zeilen.map((z) => z.nummer), e.target.checked)} /></th>
                  <Sortierkopf feld="nummer" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
                  <Sortierkopf feld="bezeichnung" sortierung={sortierung} onSortiere={sortiere}>Prüfmittel</Sortierkopf>
                  <th scope="col">Ort</th>
                  <Sortierkopf feld="faelligAm" sortierung={sortierung} onSortiere={sortiere}>Fällig</Sortierkopf>
                  <th scope="col">Stand</th>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((z) => (
                  <tr key={z.nummer} className="tw-row-link" onClick={() => onOpen(ziel(z))}>
                    <td className="tw-fa-wahl" onClick={(e) => e.stopPropagation()}><input type="checkbox" aria-label={`Prüfmittel ${z.nummer} auswählen`} checked={gewaehlt.has(z.nummer)} onChange={(e) => waehle([z.nummer], e.target.checked)} /></td>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(ziel(z))} onClick={(e) => e.stopPropagation()}>{z.nummer}</a></td>
                    <td className="tw-cell-wrap">{z.bezeichnung}{z.seriennummer ? <span className="tw-caption tw-vo-unten">{`Seriennummer ${z.seriennummer}`}</span> : null}</td>
                    <td className="tw-cell-wrap">{z.ort ?? '–'}</td>
                    <td data-tag><Faelligkeit p={z} /></td>
                    <td className="tw-cell-wrap"><Pruefmittelstatus p={z} />{z.klasse === 'Ueberwacht' ? null : <> <StatusBadge tone="neutral">{z.klasse === 'Normal' ? 'Normal' : 'Hilfsmittel'}</StatusBadge></>}
                      {z.erfasst ? <span className="tw-vo-unten"><a className="tw-link" href={hrefFor({ page: 'kalibrierung', nummer: z.erfasst })} onClick={(e) => e.stopPropagation()}>{`${z.erfasst} bewerten`}</a></span> : null}
                      {z.status === 'Gesperrt' && z.hindernis ? <span className="tw-caption tw-vo-unten">{z.hindernis}</span> : z.fehlt.length > 0 ? <span className="tw-caption tw-vo-unten">{`Fehlt: ${z.fehlt.join(', ')}`}</span> : null}</td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? <KeineTreffer spalten={6} leer={!filter.suche && !filter.typ && !filter.bis && !filter.zustand} leerText="Noch keine Prüfmittel." text="Kein Prüfmittel passt zu Suche und Filter." onZuruecksetzen={() => zuruecksetzen()} /> : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </Card>
      </div>
    </div>
  )
}

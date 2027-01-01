import { useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { AehnlicheTreffer, KeineTreffer, Schalterzahl, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useScan } from '../components/werkzeuge/useScan'
import { useDarf } from '../lib/berechtigungen'
import { formatNumber } from '../lib/format'
import { useListe, useListenzustand } from '../lib/listen'
import { hrefFor, type Route } from '../lib/router'
import { ZUSTAND, fachetikettenUrl, getKlassen, getLagerorte, komponentenUrl, stueck, type Klasse, type Komponentenseite, type Komponentenzeile, type Komponentenzustand, type Lagerort } from '../lib/werkzeuge'

const SCHALTER: readonly { wert: Komponentenzustand; text: string }[] = [{ wert: 'Nachbestellen', text: 'Nachbestellen' }, { wert: 'ZumSchleifen', text: 'Zum Schleifen' }, { wert: 'BeimSchleifer', text: 'Beim Schleifer' }, { wert: 'Gesperrt', text: 'Nicht mehr verwendet' }]

/** Werkzeugbestand und Suche (WZ05); dieselbe Liste zum Ändern (WZ02) und Anzeigen (WZ03). Ein gescanntes Fachetikett öffnet die Komponente. */
export function WerkzeugbestandPage({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', zustand: '', klasse: '', lagerort: '', durchmesser: '' }, 'nummer')
  const { liste, aktuell, fehler } = useListe<Komponentenseite>(komponentenUrl({ ...filter, sortierung, seite }), blaettere)
  const [klassen, setKlassen] = useState<readonly Klasse[]>([])
  const [orte, setOrte] = useState<readonly Lagerort[]>([])
  const [gewaehlt, setGewaehlt] = useState<ReadonlySet<string>>(new Set())
  useEffect(() => {
    const ctrl = new AbortController()
    getKlassen(ctrl.signal).then(setKlassen, () => undefined)
    getLagerorte(ctrl.signal).then(setOrte, () => undefined)
    return () => ctrl.abort()
  }, [])
  const zeilen = liste?.zeilen ?? []
  const markiert = zeilen.filter((z) => gewaehlt.has(z.nummer)).map((z) => z.nummer)
  const anzeigen = nurAnzeigen || !darf('werkzeuge.stamm.aendern') ? { nurAnzeigen: true } : {}
  const ziel = (nummer: string): Route => ({ page: 'werkzeugkomponente', nummer, ...anzeigen })
  useScan((nummer) => onOpen(ziel(nummer)))
  const waehle = (nummern: readonly string[], an: boolean) => setGewaehlt((alt) => { const neu = new Set(alt); for (const n of nummern) { if (an) neu.add(n); else neu.delete(n) } return neu })
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">{nurAnzeigen ? 'Werkzeugkomponenten anzeigen' : 'Werkzeugbestand'}</h1>
          <p className="tw-objhead-sub">Suchen oder das Etikett am Fach scannen</p>
        </div>
        <div className="tw-objhead-actions">
          {markiert.length > 0 ? <a className="tw-btn" href={fachetikettenUrl(markiert)} target="_blank" rel="noreferrer">{markiert.length === 1 ? 'Etikett drucken' : `${markiert.length} Etiketten drucken`}</a> : null}
          <a className="tw-btn" href={hrefFor({ page: 'komplettwerkzeuge', ...anzeigen })}>Komplettwerkzeuge</a>
          <a className="tw-btn" href={hrefFor({ page: 'werkzeuglisten', ...(nurAnzeigen || !darf('werkzeuge.liste.aendern') ? { nurAnzeigen: true } : {}) })}>Werkzeuglisten</a>
          {darf('werkzeuge.bestellung.vorschlagen') && !nurAnzeigen ? <a className="tw-btn" href={hrefFor({ page: 'werkzeuge-bestellen' })}>Bestellen</a> : null}
          {darf('werkzeuge.stamm.aendern') && !nurAnzeigen ? (
            <>
              <a className="tw-btn" href={hrefFor({ page: 'werkzeuge-einstellen' })}>Einstellen</a>
              <a className="tw-btn" href={hrefFor({ page: 'werkzeugkomponenten-einlesen' })}>Tabelle einfügen</a>
              <a className="tw-btn tw-btn-emphasized" href={hrefFor({ page: 'werkzeugkomponente-anlegen' })}>Komponente anlegen</a>
            </>
          ) : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Werkzeuge nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-fa-schalter" role="group" aria-label="Stand">
          {SCHALTER.map(({ wert, text }) => <button key={wert} type="button" className="tw-btn" aria-pressed={filter.zustand === wert} onClick={() => setze({ zustand: filter.zustand === wert ? '' : wert })}>{text}{wert === 'Gesperrt' ? null : <> <Schalterzahl zahl={liste ? liste.zahlen[wert] ?? 0 : undefined} /></>}</button>)}
        </div>
        <div className="tw-filterbar" role="search">
          <Suchfeld id="wz-suche" placeholder="Bezeichnung, Maß, Bestellnummer" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => onOpen(ziel(z.nummer))} />
          <div className="tw-field">
            <label htmlFor="wz-durchmesser" className="tw-label">Durchmesser</label>
            <div className="tw-control"><input id="wz-durchmesser" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={8} value={filter.durchmesser} onChange={(e) => setze({ durchmesser: e.target.value })} /><span className="tw-unit">mm</span></div>
          </div>
          <div className="tw-field">
            <label htmlFor="wz-klassenwahl" className="tw-label">Klasse</label>
            <div className="tw-control tw-control-select"><Auswahlliste id="wz-klassenwahl" filter wirktSofort leer="Alle Klassen" keineTreffer="Keine Klasse gefunden." value={filter.klasse} onChange={(e) => setze({ klasse: e.target.value })} eintraege={klassen.map((t) => ({ wert: t.schluessel, text: t.bezeichnung }))} /></div>
          </div>
          <div className="tw-field">
            <label htmlFor="wz-ortwahl" className="tw-label">Lagerort</label>
            <div className="tw-control tw-control-select"><Auswahlliste id="wz-ortwahl" filter wirktSofort leer="Alle Lagerorte" keineTreffer="Keinen Lagerort gefunden." value={filter.lagerort} onChange={(e) => setze({ lagerort: e.target.value })} eintraege={orte.map((l) => ({ wert: l.id, text: l.pfad }))} /></div>
          </div>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Komponenten" einzahl="Komponente" />
        </div>
        {liste?.aehnlich ? <AehnlicheTreffer suche={filter.suche} /> : null}
        <Card title="Werkzeugkomponenten" id="wz-liste">
          <div className="tw-tabelle-region">
            <table className="tw-table tw-fa-liste tw-wz-liste" aria-labelledby="wz-liste" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <th scope="col" className="tw-fa-wahl"><input type="checkbox" aria-label="Alle dieser Seite auswählen" disabled={zeilen.length === 0} checked={zeilen.length > 0 && markiert.length === zeilen.length} onChange={(e) => waehle(zeilen.map((z) => z.nummer), e.target.checked)} /></th>
                  <Sortierkopf feld="nummer" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
                  <Sortierkopf feld="bezeichnung" sortierung={sortierung} onSortiere={sortiere}>Werkzeug</Sortierkopf>
                  <th scope="col">Wo es liegt</th>
                  <Sortierkopf feld="bestandNeu" sortierung={sortierung} onSortiere={sortiere}>Neu</Sortierkopf>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((z) => (
                  <tr key={z.nummer} className="tw-row-link" onClick={() => onOpen(ziel(z.nummer))}>
                    <td className="tw-fa-wahl" onClick={(e) => e.stopPropagation()}><input type="checkbox" aria-label={`${z.nummer} auswählen`} checked={gewaehlt.has(z.nummer)} onChange={(e) => waehle([z.nummer], e.target.checked)} /></td>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(ziel(z.nummer))} onClick={(e) => e.stopPropagation()}>{z.nummer}</a></td>
                    <td className="tw-cell-wrap">{z.bezeichnung}{z.kurztext ? <span className="tw-caption tw-vo-unten">{z.kurztext}</span> : null}{z.bestellnummer || z.hersteller ? <span className="tw-caption tw-vo-unten">{[z.hersteller, z.bestellnummer].filter(Boolean).join(' ')}</span> : null}</td>
                    <td className="tw-cell-wrap"><Orte zeile={z} /></td>
                    <td className="tw-cell-wrap">{stueck(z.bestandNeu)}{z.nachbestellen ? <span className="tw-vo-unten"><StatusBadge tone="warning">Nachbestellen</StatusBadge></span> : z.bestellt > 0 ? <span className="tw-caption tw-vo-unten">{`${formatNumber(z.bestellt, 0)} bestellt`}</span> : null}{z.gesperrt ? <span className="tw-vo-unten"><StatusBadge tone="neutral">Nicht mehr verwenden</StatusBadge></span> : null}</td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? <KeineTreffer spalten={5} leer={!filter.suche && !filter.klasse && !filter.lagerort && !filter.durchmesser && !filter.zustand} leerText="Noch keine Werkzeuge." text="Kein Werkzeug passt zu Suche und Filter." onZuruecksetzen={() => zuruecksetzen()} /> : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </Card>
      </div>
    </div>
  )
}

const GEZEIGT = 3
function Orte({ zeile }: { zeile: Komponentenzeile }) {
  if (zeile.bestand.length === 0) return <span className="tw-muted">nichts da</span>
  return (
    <>
      {zeile.bestand.slice(0, GEZEIGT).map((b) => <span key={`${b.lagerortId}${b.zustand}`} className="tw-wz-zeile">{b.lagerort}{b.zustand === 'Neu' ? '' : `, ${ZUSTAND[b.zustand]}`}: {formatNumber(b.menge, 0)}</span>)}
      {zeile.bestand.length > GEZEIGT ? <span className="tw-caption">{`und ${zeile.bestand.length - GEZEIGT} weitere`}</span> : null}
    </>
  )
}

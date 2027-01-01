import { useState, useSyncExternalStore } from 'react'
import { Card } from '../components/Card'
import { Uebergangshinweis } from '../components/fertigung/Uebergangshinweis'
import { AehnlicheTreffer, KeineTreffer, Schalterzahl, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Fragezeichen } from '../components/Fragezeichen'
import { fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { FERTIGUNGSART, FERTIGUNGSSTATUS, fertigungUrl, gibFrei, kartenUrl, mitIndex, type Auftragszeile, type Fertigungsseite, type Fertigungsstatus, type Wartet } from '../lib/fertigung'
import { formatNumber } from '../lib/format'
import { useListe, useListenzustand } from '../lib/listen'
import { hrefFor, type Route } from '../lib/router'
import { fertigungsfragen, useFragezeichen } from '../lib/objektfragen'
import { OhneFertigungsauftragPage } from './OhneFertigungsauftragPage'

type Schalter = Fertigungsstatus | Exclude<Wartet, 'Freigabe'>
const SCHALTER: readonly { wert: Schalter; text: string }[] = [
  { wert: 'Angelegt', text: 'Angelegt' }, { wert: 'Freigegeben', text: 'Freigegeben' }, { wert: 'InArbeit', text: 'In Arbeit' }, { wert: 'Fertig', text: 'Fertig' }, { wert: 'Ueberfaellig', text: 'Überfällig' }, { wert: 'Halt', text: 'Halt' }, { wert: 'Kundenaenderung', text: 'Kunde will ändern' }, { wert: 'Index', text: 'Neuer Index' }, { wert: 'Abgeschlossen', text: 'Abgeschlossen' },
]
interface Meldung { tone: Tone; title: string; zeilen?: string[]; pdf?: string }

function Pruefung({ z }: { z: Auftragszeile }) {
  const fehlt = z.pruefung?.filter((p) => p.text) ?? []
  if (!z.pruefung) return <span className="tw-muted">–</span>
  if (fehlt.length === 0) return <StatusBadge tone="positive">Vollständig</StatusBadge>
  return <ul className="tw-list-plain tw-fa-pruefung">{fehlt.map((p) => <li key={p.merkmal}><StatusBadge tone={p.sperrt ? 'negative' : 'warning'}>{p.merkmal}</StatusBadge> <span className="tw-caption">{p.text}</span></li>)}</ul>
}

const beiHash = (neu: () => void) => { window.addEventListener('hashchange', neu); return () => window.removeEventListener('hashchange', neu) }
const ohneAnsicht = () => new URLSearchParams(window.location.hash.split('?')[1] ?? '').get('ansicht') === 'ohne'

/** CO05 mit zwei Ansichten: die Fertigungsaufträge und, mit `?ansicht=ohne`, die Kundenaufträge ohne einen. */
export function FertigungsauftraegePage(props: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  return useSyncExternalStore(beiHash, ohneAnsicht) && !props.nurAnzeigen ? <OhneFertigungsauftragPage onOpen={props.onOpen} /> : <Auftragsliste {...props} />
}

/** Fertigungsaufträge: prüfen, viele auf einmal freigeben und ihre Karten drucken. */
function Auftragsliste({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const freigeben = darf('fertigung.auftrag.freigeben') && !nurAnzeigen
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', status: '', wartetAuf: '', bis: '' }, 'endtermin')
  const [stand, setStand] = useState(0)
  const { liste, aktuell, fehler } = useListe<Fertigungsseite>(fertigungUrl({ ...filter, sortierung, seite }), blaettere, { stand })
  const [gewaehlt, setGewaehlt] = useState<ReadonlySet<string>>(new Set())
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const zeilen = liste?.zeilen ?? []
  const fragen = useFragezeichen(fertigungsfragen(''), liste?.zeilen.map((z) => z.nummer))
  const frei = zeilen.filter((z) => z.freigebbar)
  const markiert = frei.filter((z) => gewaehlt.has(z.nummer))
  const kunde = darf('fertigung.kunde.sehen')
  const ziel = (z: Auftragszeile): Route => ({ page: 'fertigungsauftrag', nummer: z.nummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })
  const aktiv = filter.wartetAuf || filter.status
  const schalte = (wert: Schalter) => {
    const halt = wert === 'Halt' || wert === 'Kundenaenderung' || wert === 'Index' || wert === 'Ueberfaellig'
    setze({ status: !halt && aktiv !== wert ? wert : '', wartetAuf: halt && aktiv !== wert ? wert : '' })
  }
  const waehle = (nummern: readonly string[], an: boolean) => setGewaehlt((alt) => { const neu = new Set(alt); for (const n of nummern) { if (an) neu.add(n); else neu.delete(n) } return neu })
  const gibMarkierteFrei = async () => {
    if (laeuft || markiert.length === 0) return
    // Das Fenster muss im Klick aufgehen; die Adresse bekommt es nach der Freigabe.
    const fenster = window.open('', '_blank')
    setLaeuft(true)
    try {
      const { freigegeben, abgelehnt } = await gibFrei(markiert)
      const pdf = freigegeben.length > 0 ? kartenUrl(freigegeben) : undefined
      if (pdf && fenster) fenster.location.href = pdf
      else fenster?.close()
      setGewaehlt(new Set())
      setMeldung({
        tone: abgelehnt.length > 0 ? 'warning' : 'positive', pdf,
        title: freigegeben.length === 0 ? 'Nichts freigegeben.' : freigegeben.length === 1 ? `Fertigungsauftrag ${freigegeben[0]} freigegeben.` : `${freigegeben.length} Fertigungsaufträge freigegeben.`,
        zeilen: abgelehnt.map((x) => `${x.nummer}: ${x.text}`),
      })
      setStand((s) => s + 1)
    } catch (e) {
      fenster?.close()
      setMeldung({ tone: 'negative', title: 'Nichts freigegeben.', zeilen: [fehlertext(e)] })
    }
    setLaeuft(false)
  }
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">{nurAnzeigen ? 'Fertigungsaufträge anzeigen' : 'Fertigungsaufträge'}</h1>
          <p className="tw-objhead-sub">Offene Aufträge nach Endtermin</p>
        </div>
        <div className="tw-objhead-actions">
          {freigeben ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || markiert.length === 0} onClick={() => void gibMarkierteFrei()}>{markiert.length === 0 ? 'Freigeben und Karten drucken' : `${markiert.length} freigeben und Karten drucken`}</button> : null}
          {darf('fertigung.rueckmeldung.melden') && !nurAnzeigen ? <a className="tw-btn" href={hrefFor({ page: 'rueckmelden' })}>Rückmelden</a> : null}
          {nurAnzeigen ? null : <a className="tw-btn" href={`${hrefFor({ page: 'fertigungsauftraege' })}?ansicht=ohne`}>Ohne Fertigungsauftrag</a>}
          {darf('fertigung.auftrag.anlegen') && !nurAnzeigen ? <a className="tw-btn" href={hrefFor({ page: 'fertigungsauftrag-anlegen' })}>Anlegen</a> : null}
        </div>
        {meldung ? (
          <div className="tw-objhead-meldung">
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.pdf ? <a className="tw-btn" href={meldung.pdf} target="_blank" rel="noreferrer">Karten öffnen</a> : undefined}>
              {meldung.zeilen?.length ? <ul className="tw-vo-hinweise">{meldung.zeilen.map((z) => <li key={z}>{z}</li>)}</ul> : null}
            </MessageStrip>
          </div>
        ) : null}
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Fertigungsaufträge nicht geladen.">{fehler}</MessageStrip> : null}
        {liste?.ohneChargeBis ? <Uebergangshinweis bis={liste.ohneChargeBis} zurEinstellung /> : null}
        <div className="tw-fa-schalter" role="group" aria-label="Stand">
          {SCHALTER.map(({ wert, text }) => <button key={wert} type="button" className="tw-btn" aria-pressed={aktiv === wert} onClick={() => schalte(wert)}>{text}{wert === 'Abgeschlossen' ? null : <> <Schalterzahl zahl={liste ? liste.zahlen[wert] ?? 0 : undefined} /></>}</button>)}
        </div>
        <div className="tw-filterbar" role="search">
          <Suchfeld id="fa-suche" placeholder={kunde ? 'Nummer, Teil, Kunde, Auftrag …' : 'Nummer oder Teil'} value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => onOpen(ziel(z))} />
          <div className="tw-field">
            <label htmlFor="fa-bis" className="tw-label">Endtermin bis</label>
            <div className="tw-control"><input id="fa-bis" className="tw-input" type="date" value={filter.bis} onChange={(e) => setze({ bis: e.target.value })} /></div>
          </div>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Fertigungsaufträgen" einzahl="Fertigungsauftrag" />
        </div>
        {liste?.aehnlich ? <AehnlicheTreffer suche={filter.suche} /> : null}
        <Card title="Aufträge" id="fa-liste">
          <div className="tw-tabelle-region">
            <table className="tw-table tw-fa-liste" aria-labelledby="fa-liste" aria-busy={!aktuell}>
              <thead>
                <tr>
                  {freigeben ? <th scope="col" className="tw-fa-wahl"><input type="checkbox" aria-label="Alle freigebbaren auswählen" disabled={frei.length === 0} checked={frei.length > 0 && markiert.length === frei.length} onChange={(e) => waehle(frei.map((z) => z.nummer), e.target.checked)} /></th> : null}
                  <Sortierkopf feld="nummer" sortierung={sortierung} onSortiere={sortiere}>Auftrag</Sortierkopf>
                  <Sortierkopf feld="bezeichnung" sortierung={sortierung} onSortiere={sortiere}>Teil</Sortierkopf>
                  <Sortierkopf feld="menge" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Gut / Menge</Sortierkopf>
                  <Sortierkopf feld="endtermin" sortierung={sortierung} onSortiere={sortiere}>Endtermin</Sortierkopf>
                  <th scope="col">Stand</th>
                  <th scope="col">Prüfung</th>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((z) => (
                  <tr key={z.nummer} className="tw-row-link" onClick={() => onOpen(ziel(z))}>
                    {freigeben ? <td className="tw-fa-wahl" onClick={(e) => e.stopPropagation()}>{z.freigebbar ? <input type="checkbox" aria-label={`Fertigungsauftrag ${z.nummer} auswählen`} checked={gewaehlt.has(z.nummer)} onChange={(e) => waehle([z.nummer], e.target.checked)} /> : null}</td> : null}
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(ziel(z))} onClick={(e) => e.stopPropagation()}>{z.nummer}</a><span className="tw-caption tw-vo-unten">{z.auftrag ? `${z.auftrag}/${z.auftragsposition ?? ''}` : FERTIGUNGSART[z.art]}</span></td>
                    <td className="tw-cell-wrap">{z.bezeichnung}<span className="tw-caption tw-vo-unten">{[mitIndex(z.artikel, z.index), z.kunde].filter(Boolean).join(' · ')}</span></td>
                    <td className="tw-end tw-nowrap">{z.status === 'Angelegt' ? formatNumber(z.menge, 0) : `${formatNumber(z.gut, 0)} / ${formatNumber(z.menge, 0)}`}</td>
                    <td data-tag>{z.endtermin ? formatDate(z.endtermin) : '–'}{z.ueberfaellig ? <span className="tw-caption tw-vo-unten"><span className="tw-dringend">überfällig</span></span> : null}</td>
                    <td className="tw-cell-wrap"><StatusBadge tone={FERTIGUNGSSTATUS[z.status].tone}>{FERTIGUNGSSTATUS[z.status].text}</StatusBadge>{z.halt.length > 0 ? <> <StatusBadge tone="negative">Halt</StatusBadge></> : null}<Fragezeichen z={fragen.get(z.nummer)} />{z.kundenaenderung ? <> <StatusBadge tone="warning">Kunde will ändern</StatusBadge></> : null}{z.neuerIndex ? <> <StatusBadge tone="warning">{`Neuer Index ${z.neuerIndex}`}</StatusBadge></> : null}
                      {z.halt[0] ?? z.arbeitsgang ? <span className="tw-caption tw-vo-unten">{z.halt[0] ?? z.arbeitsgang}</span> : null}</td>
                    <td className="tw-cell-wrap"><Pruefung z={z} /></td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? <KeineTreffer spalten={freigeben ? 7 : 6} leer={!filter.suche && !filter.bis && !aktiv} leerText="Es ist kein Fertigungsauftrag offen. Mit der Bestätigung eines Kundenauftrags entstehen sie von selbst." text="Kein Fertigungsauftrag passt zu Suche und Filter." onZuruecksetzen={() => zuruecksetzen()} /> : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </Card>
      </div>
    </div>
  )
}

import { useEffect, useEffectEvent, useRef, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { KeineTreffer, Seitenwahl, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Scanfeld } from '../components/pruefmittel/Scanfeld'
import { Sperrdialog } from '../components/pruefmittel/Sperrdialoge'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext, ungewiss } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { getPruefmittel, type Ausleihzeile, type Pruefmittel } from '../lib/pruefmittel'
import { ausgabenUrl, getAusgabeziele, getOffeneAusgabe, gibAus, nimmZurueck, werHat, type Ausgabeziele } from '../lib/pruefmittelversand'
import { zeitpunkt } from '../lib/protokoll'
import { hrefFor, type Route } from '../lib/router'

/** Steht im Tablet, seit dort rückgemeldet wird (CO11); hier nur gelesen. */
const lesePlatz = () => { try { return localStorage.getItem('tw-erp.rueckmelden.arbeitsplatz') ?? '' } catch { return '' } }

const satz = (text: string) => (/[.!?]$/.test(text) ? text : `${text}.`)

interface Meldung { tone: Tone; title: string; text?: string; /** Gerade zurückgegeben: noch auffällig zu melden. */ zurueck?: Ausleihzeile; /** Zweimal derselbe Code: erst fragen. */ frage?: { nummer: string; offen: Ausleihzeile | null } }

/** Prüfmittel ausgeben und zurücknehmen (PM21): Ein Scan bucht. Was ausgegeben ist, geht zurück, alles andere geht hinaus. */
export function AusgabePage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const [ziele, setZiele] = useState<Ausgabeziele | null>(null)
  /** null = der angemeldete Benutzer. */
  const [person, setPerson] = useState<string | null>(null)
  const [platz, setPlatz] = useState(lesePlatz)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [sperren, setSperren] = useState<{ p: Pruefmittel; ausgabe: string } | null>(null)
  const [stand, setStand] = useState(0)
  /** Zuletzt gebucht: Derselbe Code gleich noch einmal ist meist ein Versehen und bucht nicht. */
  const letzte = useRef<string | null>(null)
  const scanfeld = useRef<HTMLInputElement>(null)
  const { filter, setze, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', verlauf: '' })
  const verlauf = filter.verlauf === 'ja'
  const { liste, aktuell, fehler } = useListe<Listenseite<Ausleihzeile>>(ausgabenUrl({ suche: filter.suche, verlauf, seite }), blaettere, { stand })
  useEffect(() => {
    const ctrl = new AbortController()
    getAusgabeziele(ctrl.signal).then(setZiele, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Auswahllisten nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [])

  const an = person ?? ziele?.ich ?? ''
  const gescheitert = (nummer: string, e: unknown) => {
    if (ungewiss(e)) { letzte.current = nummer; setMeldung({ tone: 'warning', title: `Keine Antwort zu ${nummer}.`, text: 'Vielleicht ist es gebucht. Bitte noch einmal scannen, dann steht hier der Stand.' }) }
    else if (e instanceof ApiError && e.status === 404) setMeldung({ tone: 'negative', title: `Prüfmittel ${nummer} gibt es nicht.`, text: 'Bitte die Nummer prüfen oder noch einmal scannen.' })
    else setMeldung({ tone: 'negative', title: `${nummer} nicht gebucht.`, text: e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e) })
  }
  const buche = async (nummer: string, offen: Ausleihzeile | null) => {
    setLaeuft(true)
    try {
      if (offen) {
        const a = await nimmZurueck(offen)
        setMeldung({ tone: a.hindernis ? 'warning' : 'positive', title: `${a.pruefmittel} ist zurück.`, text: a.hindernis ? `Bitte beiseitelegen. ${satz(a.hindernis)}` : `${a.bezeichnung}, bisher bei ${werHat(a)}.`, zurueck: a })
      } else {
        const a = await gibAus(nummer, an, platz)
        setMeldung({ tone: 'positive', title: `${a.pruefmittel} hat jetzt ${werHat(a)}.`, text: a.bezeichnung })
      }
      letzte.current = nummer
    } catch (e) { gescheitert(nummer, e) }
    setLaeuft(false)
    setStand((n) => n + 1)
    scanfeld.current?.focus()
  }
  const gescannt = async (nummer: string) => {
    if (sperren) return
    try {
      const offen = await getOffeneAusgabe(nummer)
      if (letzte.current === nummer) setMeldung({ tone: 'information', title: offen ? `${nummer} hat ${werHat(offen)}.` : `${nummer} ist da.`, text: offen ? 'Schon wieder zurück?' : 'Noch einmal ausgeben?', frage: { nummer, offen } })
      else await buche(nummer, offen)
    } catch (e) { gescheitert(nummer, e) }
  }
  const melde = async (a: Ausleihzeile) => {
    setLaeuft(true)
    try { setSperren({ p: await getPruefmittel(a.pruefmittel), ausgabe: a.id }) } catch (e) { gescheitert(a.pruefmittel, e) }
    setLaeuft(false)
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => { if (e.key === 'F3') { e.preventDefault(); onOpen({ page: 'pruefmittelliste' }) } })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const zeilen = liste?.zeilen ?? []
  const frage = meldung?.frage
  const zurueck = meldung?.zurueck
  return (
    <div className="tw-listpage tw-rm">
      <header className="tw-objhead">
        <h1 className="tw-objhead-title">Prüfmittel ausgeben</h1>
        <Scanfeld id="pa-code" label="Etikett scannen: ausgeben oder zurücknehmen" feld={scanfeld} onNummer={gescannt} />
        <div className="tw-field tw-rm-platz">
          <label htmlFor="pa-an" className="tw-label">Ausgeben an</label>
          <div className="tw-control"><Auswahlliste id="pa-an" freitext nurVorschlag maxLength={120} value={an} onChange={(e) => setPerson(e.target.value)} eintraege={(ziele?.personen ?? []).map((p) => ({ wert: p, text: p }))} /></div>
        </div>
        <div className="tw-field tw-rm-platz">
          <label htmlFor="pa-platz" className="tw-label">Arbeitsplatz</label>
          <div className="tw-control"><Auswahlliste id="pa-platz" filter wirktSofort leer="Ohne" value={platz} onChange={(e) => setPlatz(e.target.value)} eintraege={(ziele?.arbeitsplaetze ?? []).map((p) => ({ wert: p.nummer, text: `${p.nummer} ${p.bezeichnung}` }))} /></div>
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? (
          <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
            actions={frage ? <button type="button" className="tw-btn tw-btn-emphasized tw-rm-knopf" disabled={laeuft} onClick={() => void buche(frage.nummer, frage.offen)}>{frage.offen ? 'Zurücknehmen' : 'Ausgeben'}</button>
              : zurueck && darf('pruefmittel.pruefmittel.sperren') ? <button type="button" className="tw-btn tw-btn-negative tw-rm-knopf" disabled={laeuft} onClick={() => void melde(zurueck)}>Auffällig</button> : undefined}>{meldung.text}</MessageStrip>
        ) : null}
        {fehler ? <MessageStrip tone="negative" title="Ausgaben nicht geladen.">{fehler}</MessageStrip> : null}
        <section className="tw-card" aria-labelledby="pa-titel">
          <header className="tw-card-head"><h2 id="pa-titel" className="tw-card-title">Wer hat was?</h2></header>
          <div className="tw-filterbar tw-card-section" role="search" aria-label="Ausgaben suchen">
            <Suchfeld id="pa-suche" placeholder="Name, Prüfmittel, Platz …" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => onOpen({ page: 'pruefmittel', nummer: z.pruefmittel })} />
            <label className="tw-check tw-filterbar-check"><input type="checkbox" checked={verlauf} onChange={(e) => setze({ verlauf: e.target.checked ? 'ja' : '' })} />Auch zurückgegebene</label>
            <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Ausgaben" einzahl="Ausgabe" />
          </div>
          <ul className="tw-list-plain tw-rm-vorrat" aria-busy={!aktuell}>
            {zeilen.map((z) => (
              <li key={z.id} className="tw-pm-ausgabe">
                <a className="tw-rm-zeile" href={hrefFor({ page: 'pruefmittel', nummer: z.pruefmittel })}>
                  <span className="tw-rm-zeilentitel"><strong>{z.an}</strong><span>{`${z.pruefmittel} ${z.bezeichnung}`}</span></span>
                  <span className="tw-rm-zeilenende">{z.arbeitsplatz ? `Platz ${z.arbeitsplatz}` : 'ohne Platz'}<span data-tag>{z.zurueckAm ? `${zeitpunkt(z.seit)} bis ${zeitpunkt(z.zurueckAm)}` : `seit ${zeitpunkt(z.seit)}`}</span></span>
                  {z.hindernis ? <span className="tw-pm-hindernis"><StatusBadge tone="negative">Nicht benutzen</StatusBadge> {z.hindernis}</span> : z.rueckgabe === 'Auffaellig' ? <StatusBadge tone="negative">Auffällig zurück</StatusBadge> : z.rueckgabe === 'Versendet' ? <StatusBadge tone="neutral">Ans Labor</StatusBadge> : null}
                </a>
                {z.zurueckAm ? null : <button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} aria-label={`Zurück: ${z.pruefmittel}`} onClick={() => void buche(z.pruefmittel, z)}>Zurück</button>}
              </li>
            ))}
          </ul>
          {liste && zeilen.length === 0 ? <table className="tw-table"><tbody><KeineTreffer spalten={1} leer={!filter.suche} leerText={verlauf ? 'Noch nichts ausgegeben.' : 'Gerade ist nichts ausgegeben.'} text="Keine Ausgabe passt zur Suche." onZuruecksetzen={() => zuruecksetzen()} /></tbody></table> : null}
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </section>
      </div>
      {sperren ? <Sperrdialog p={sperren.p} ausgabe={sperren.ausgabe} onAbbruch={() => setSperren(null)} onFertig={(x) => { setSperren(null); letzte.current = null; setMeldung({ tone: 'positive', title: `${x.nummer} ist gesperrt.`, text: 'Bitte beiseitelegen und kennzeichnen.' }); setStand((n) => n + 1); scanfeld.current?.focus() }} /> : null}
    </div>
  )
}

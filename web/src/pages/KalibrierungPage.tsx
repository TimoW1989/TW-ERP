import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Field } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Kalibrierformular } from '../components/pruefmittel/Kalibrierformular'
import { Protokollkarte } from '../components/pruefmittel/Protokollkarte'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { ART, URTEIL, VORGANGSSTATUS, WEG, aendereVorgang, ausserHaus, getVorgang, getVorgangsaenderungen, kalibrierungAus, mass, storniereVorgang, type Vorgangsausgabe } from '../lib/pruefmittel'
import { zeitpunkt } from '../lib/protokoll'
import { hrefFor, type Route } from '../lib/router'
import { frageText } from '../lib/rueckfrage'

/** Kalibrierung anzeigen (PM13): Nachweis eines Vorgangs; ein festgehaltener wird hier bewertet. Ohne Nummer fragt die Seite danach. */
export function KalibrierungPage({ nummer, onOpen }: { nummer?: string; onOpen: (r: Route) => void }) {
  return nummer ? <Vorgangsseite nummer={nummer} onOpen={onOpen} /> : <Einstieg onOpen={onOpen} />
}

function Einstieg({ onOpen }: { onOpen: (r: Route) => void }) {
  const [text, setText] = useState('')
  return (
    <div className="tw-listpage">
      <header className="tw-objhead"><div className="tw-objhead-main"><h1 className="tw-objhead-title">Kalibrierung anzeigen</h1><p className="tw-objhead-sub">Nachweis einer Kalibrierung öffnen</p></div></header>
      <div className="tw-listbody">
        <Card title="Welche Kalibrierung?" id="card-kv-wahl">
          <form className="tw-form-row tw-fa-suche" aria-label="Kalibrierung öffnen" noValidate onSubmit={(e) => { e.preventDefault(); if (text.trim()) onOpen({ page: 'kalibrierung', nummer: text.trim().toUpperCase() }) }}>
            <Field id="kv-nummer" label="Nummer"><input id="kv-nummer" className="tw-input tw-mono" autoComplete="off" maxLength={20} placeholder="KV-2027-00001" value={text} onChange={(e) => setText(e.target.value)} /></Field>
            <button type="submit" className="tw-btn tw-btn-emphasized" disabled={!text.trim()}>Öffnen</button>
          </form>
          <p className="tw-caption tw-card-note">Alle Kalibrierungen eines Prüfmittels stehen an ihm selbst, <a className="tw-link" href={hrefFor({ page: 'pruefmittelliste', nurAnzeigen: true })}>Prüfmittel anzeigen (PM03)</a>.</p>
        </Card>
      </div>
    </div>
  )
}

function Vorgangsseite({ nummer, onOpen }: { nummer: string; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const [a, setA] = useState<Vorgangsausgabe | null>(null)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text?: string } | null>(null)
  const [stoss, setStoss] = useState(0)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    const ctrl = new AbortController()
    getVorgang(nummer, ctrl.signal).then(setA, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 404 ? `Kalibrierung ${nummer} gibt es nicht.` : 'Kalibrierung nicht geladen.', text: e instanceof ApiError && e.status === 404 ? 'Bitte die Nummer prüfen.' : fehlertext(e) }) })
    return () => ctrl.abort()
  }, [nummer, stoss])
  const v = a?.vorgang
  const zurueck: Route = a ? { page: 'pruefmittel', nummer: a.pruefmittel } : { page: 'pruefmittelliste' }
  const onTaste = useEffectEvent((e: KeyboardEvent) => { if (e.key === 'F3') { e.preventDefault(); onOpen(zurueck) } })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const ladeAenderungen = useCallback((signal: AbortSignal) => getVorgangsaenderungen(nummer, signal), [nummer])
  const storniere = async () => {
    if (!v || laeuft) return
    const grund = await frageText({ titel: `Kalibrierung ${v.nummer} stornieren?`, text: 'Stand und Fälligkeit des Prüfmittels gelten danach wieder wie vor dieser Kalibrierung. Der Vorgang bleibt mit dem Grund stehen.', aktion: 'Stornieren', feld: 'Grund', maxLength: 300 })
    if (grund === null) return
    setLaeuft(true)
    try { setA(await storniereVorgang(v, grund)); setMeldung({ tone: 'positive', title: 'Storniert.' }) } catch (e) { setMeldung({ tone: 'negative', title: 'Nicht storniert.', text: fehlertext(e) }) }
    setLaeuft(false)
  }
  const offen = v?.status === 'Erfasst' && !v.mitProtokoll && darf('pruefmittel.kalibrierung.erfassen')
  const zeilen: readonly (readonly [string, string | null | undefined])[] = v ? [
    ['Kalibriert am', formatDate(v.datum)], ['Anlass', ART[v.art]], ['Wo', WEG[v.weg]], [ausserHaus(v.weg) ? 'Labor' : 'Geprüft von', v.pruefer], ['Nummer des Zeugnisses', v.zeugnisnummer], ['Vorgefunden', v.vorgefunden && URTEIL[v.vorgefunden]], ['Hinterlassen', v.hinterlassen && URTEIL[v.hinterlassen]],
    ['Größte Abweichung', v.groessteAbweichung === null ? null : mass(v.groessteAbweichung, v.einheit)], ['Erlaubt', v.fehlergrenze === null ? null : `± ${mass(v.fehlergrenze, v.einheit)}`], ['Nächste Fälligkeit', v.naechsteFaelligkeit && formatDate(v.naechsteFaelligkeit)],
    ['Teile seit der letzten guten Kalibrierung', v.rueckwirkung], ['Kosten', v.kostenEuro === undefined || v.kostenEuro === null ? null : mass(v.kostenEuro, '€')], ['Bemerkung', v.bemerkung], ['Festgehalten', `${zeitpunkt(v.erfasstAm)} ${v.erfasstVon}`],
    ['Bewertet', v.abgeschlossenAm && `${zeitpunkt(v.abgeschlossenAm)} ${v.abgeschlossenVon ?? ''}`], ['Storniert', v.storniertAm && `${zeitpunkt(v.storniertAm)} ${v.storniertVon ?? ''}: ${v.stornogrund ?? ''}`],
  ] : []
  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow"><h1 className="tw-objhead-title">{`Kalibrierung ${nummer}`}</h1>{v ? <StatusBadge tone={VORGANGSSTATUS[v.status].tone}>{VORGANGSSTATUS[v.status].text}</StatusBadge> : null}</div>
          {a ? <p className="tw-objhead-sub"><a className="tw-link tw-mono" href={hrefFor(zurueck)}>{a.pruefmittel}</a>{` ${a.bezeichnung}${a.seriennummer ? ` · Seriennummer ${a.seriennummer}` : ''}`}</p> : null}
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {v && v.status !== 'Storniert' && darf('pruefmittel.kalibrierung.abschliessen') ? <button type="button" className="tw-btn tw-btn-negative" disabled={laeuft} onClick={() => void storniere()}>Stornieren</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen(zurueck)}>{a ? 'Zum Prüfmittel' : 'Zur Liste'} <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        {meldung ? <div className="tw-objhead-meldung"><MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.tone === 'negative' && v ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStoss((n) => n + 1) }}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip></div> : null}
      </header>
      <div className="tw-objbody">
        <div className="tw-col-main">
          {a && v?.mitProtokoll && (v.status === 'Erfasst' || v.status === 'InArbeit') ? <MessageStrip tone="warning" title={v.status === 'Erfasst' ? 'Wartet auf die Bewertung.' : 'Es wird noch gemessen.'} actions={darf('pruefmittel.kalibrierung.erfassen') ? <a className="tw-btn tw-btn-emphasized" href={hrefFor({ page: 'messprotokoll', nummer: a.pruefmittel })}>{v.status === 'Erfasst' && darf('pruefmittel.kalibrierung.abschliessen') ? 'Bewerten' : 'Im Messprotokoll öffnen'}</a> : undefined}>{v.status === 'Erfasst' ? 'Das Urteil kommt aus den Messwerten.' : 'Bis zum Abschluss gilt der alte Stand.'}</MessageStrip> : null}
          {a && v ? (offen ? (
            <Kalibrierformular key={v.version} start={kalibrierungAus(v)} version={v.version} einheit={v.einheit} grenze={v.fehlergrenze === null ? '' : `± ${mass(v.fehlergrenze, v.einheit)}`}
              onNeuLaden={() => setStoss((n) => n + 1)}
              onSichern={async (eingabe, _dateien, abschliessen) => { setA(await aendereVorgang(v.nummer, eingabe)); setMeldung({ tone: 'positive', title: abschliessen ? 'Bewertet und abgeschlossen.' : 'Festgehalten.' }) }} />
          ) : (
            <Card title="Ergebnis" id="card-kv-ergebnis"><dl className="tw-va-angaben">{zeilen.map(([label, wert]) => (wert ? <div key={label}><dt className="tw-label">{label}</dt><dd data-tag={/\d\d\.\d\d\./.test(wert) || undefined}>{wert}</dd></div> : null))}</dl></Card>
          )) : null}
          {v && a?.protokoll ? <Protokollkarte v={v} protokoll={a.protokoll} /> : null}
          {v ? <Aenderungen laden={ladeAenderungen} stand={`${v.nummer}-${v.version}`} /> : null}
        </div>
        <div className="tw-col-side">{v ? <Dokumentekarte titel="Zeugnis und Protokoll" art="Zeugnis" stand={v.status} objekt={{ modul: 'pruefmittel', objektart: 'Kalibriervorgang', schluessel: v.nummer }} /> : null}</div>
      </div>
    </div>
  )
}

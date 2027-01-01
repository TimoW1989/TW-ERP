import { useEffect, useEffectEvent, useState } from 'react'
import { ApiError, fehlertext, ungewiss } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import { entscheidungstext, eingabeschluessel, fertigungsfragen, fragenaktion, fragestand, getFrageblatt, meldeGelesen, RUECKFRAGE_SEHEN, stelleFrage, TEXT_MAX, type Frageblatt, type Fragetyp, type Objektfrage } from '../../lib/objektfragen'
import { zeitpunkt } from '../../lib/protokoll'
import { useUngesichert } from '../../lib/ungesichert'
import { MessageStrip } from '../MessageStrip'

/** Rückfragen zum gescannten Auftrag. Ohne Recht oder ohne Antwort vom Server fehlen sie nur, gemeldet wird trotzdem. */
export function useWerkstattfragen(nummer: string | null, stand: unknown) {
  const darf = useDarf()(RUECKFRAGE_SEHEN)
  const [geladen, setGeladen] = useState<{ nummer: string; blatt: Frageblatt } | null>(null)
  useEffect(() => {
    if (!nummer || !darf) return
    const ctrl = new AbortController()
    getFrageblatt(fertigungsfragen(nummer), ctrl.signal).then((blatt) => { if (!ctrl.signal.aborted) setGeladen({ nummer, blatt }) }, () => undefined)
    return () => ctrl.abort()
  }, [nummer, darf, stand])
  const blatt = geladen?.nummer === nummer ? geladen.blatt : null
  const uebernimm = (r: Objektfrage) => setGeladen((g) => (g && r.schluessel === g.nummer
    ? { ...g, blatt: { ...g.blatt, rueckfragen: g.blatt.rueckfragen.some((x) => x.id === r.id) ? g.blatt.rueckfragen.map((x) => (x.id === r.id ? r : x)) : [r, ...g.blatt.rueckfragen] } } : g))
  return { blatt, typ: blatt?.typen.find((t) => t.amTerminal) ?? null, uebernimm }
}

/** Neue Antworten und Nachfragen groß, alles andere eingeklappt. Was hier steht, gilt als gelesen. */
export function Werkstattantworten({ fragen, onGelesen, onAntworten }: { fragen: readonly Objektfrage[]; onGelesen: (r: Objektfrage) => void; onAntworten: (r: Objektfrage) => void }) {
  const [gezeigt, setGezeigt] = useState<ReadonlySet<string>>(new Set())
  const neu = fragen.filter((r) => r.neu && !gezeigt.has(r.id)).map((r) => r.id).join(' ')
  const melde = useEffectEvent((id: string) => { meldeGelesen(id).then((r) => { setGezeigt((alt) => new Set([...alt, id])); onGelesen(r) }, () => undefined) })
  useEffect(() => { if (neu) for (const id of neu.split(' ')) melde(id) }, [neu])
  const vorn = (r: Objektfrage) => r.neu || gezeigt.has(r.id) || (r.status === 'Nachgefragt' && r.darf.ergaenzen)
  const uebrige = fragen.filter((r) => !vorn(r))
  return (
    <>
      {fragen.filter(vorn).map((r) => (r.status === 'Nachgefragt'
        ? <MessageStrip key={r.id} tone="warning" title={`Nachfrage zu „${r.text}“`} actions={<button type="button" className="tw-btn tw-rm-knopf" onClick={() => onAntworten(r)}>Antworten</button>}><span className="tw-of-text">{r.verlauf.findLast((b) => b.art === 'Nachgefragt')?.text}</span></MessageStrip>
        : <MessageStrip key={r.id} tone="positive" title={`Antwort auf „${r.text}“`}><span className="tw-of-text">{[entscheidungstext(r.entscheidung, r.entscheidungsdatum), r.antwort].filter(Boolean).join('. ')}</span><span className="tw-caption">{`${r.beantwortetVon ?? ''}${r.beantwortetAm ? `, ${zeitpunkt(r.beantwortetAm)}` : ''}`}</span></MessageStrip>))}
      {uebrige.length > 0 ? (
        <details className="tw-rm-andere"><summary>{`Fragen zum Auftrag (${uebrige.length})`}</summary>
          <ul className="tw-list-plain tw-of-liste">{uebrige.map((r) => (
            <li key={r.id} className="tw-of-eintrag"><p className="tw-of-text">{r.text}</p>{r.antwort ? <p className="tw-of-antwort tw-of-text">{r.antwort}</p> : null}<p className="tw-caption">{`${r.nummer} · ${fragestand(r).text}`}</p></li>
          ))}</ul>
        </details>
      ) : null}
    </>
  )
}

/** Frage aus der Werkstatt: Ein Stichwort antippen sendet sie, die Zeichnung hängt von selbst daran. Mit `zu` beantwortet der Werker eine Nachfrage. */
export function Werkstattfrage({ auftrag, gang, typ, belege, zu, scanIn, onScan, onZurueck, onGesendet }: {
  auftrag: string
  /** Arbeitsgang, an dem gefragt wird. */
  gang: string | null
  /** Ohne ihn lässt sich nur eine Nachfrage beantworten. */
  typ: Fragetyp | null
  belege: Frageblatt['belege']
  zu: Objektfrage | null
  scanIn: (text: string) => string | undefined
  onScan: (code: string) => void
  onZurueck: () => void
  onGesendet: (r: Objektfrage) => void
}) {
  const [text, setText] = useState('')
  const [fehler, setFehler] = useState<string | null>(null)
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [schluessel] = useState(eingabeschluessel)
  const freigeben = useUngesichert(text.trim() !== '')
  const sende = async (stichwort: string | null) => {
    if (laeuft) return
    const naechste = scanIn(text)
    if (naechste) { freigeben(); onScan(naechste); return }
    const eigen = text.trim()
    if (!zu && !typ) return
    if (!stichwort && !eigen) { setFehler(zu ? 'Bitte die Antwort schreiben.' : 'Bitte etwas antippen oder schreiben.'); return }
    setLaeuft(true)
    setMeldung(null)
    setFehler(null)
    try {
      let r: Objektfrage
      if (zu) {
        const e = { text: eigen }
        r = await fragenaktion(zu, 'antworten', schluessel({ version: zu.version, e }), e)
      } else {
        const was = [stichwort, eigen].filter(Boolean).join(': ')
        const e = { typ: typ?.typ ?? '', schluessel: auftrag, text: gang ? `Arbeitsgang ${gang}. ${was}` : was, ...(belege.length > 0 ? { belege: belege.map((b) => ({ dokument: b.dokument, version: b.version })) } : {}) }
        r = await stelleFrage(schluessel(e), e)
      }
      freigeben()
      onGesendet(r)
    } catch (x) {
      setLaeuft(false)
      const felder = x instanceof ApiError ? x.fields : {}
      if (felder.text) setFehler(felder.text)
      else setMeldung(ungewiss(x) ? 'Keine Antwort vom Server. Noch einmal antippen; die Frage zählt nur einmal.' : Object.values(felder).join(' ') || fehlertext(x))
    }
  }
  return (
    <form className="tw-rm-form" aria-label={zu ? 'Nachfrage beantworten' : 'Frage stellen'} noValidate onSubmit={(e) => { e.preventDefault(); void sende(null) }}>
      {zu ? <p className="tw-rm-frage tw-of-text">{zu.verlauf.findLast((b) => b.art === 'Nachgefragt')?.text}</p> : (
        <>
          <p className="tw-rm-frage">Was ist unklar? Antippen sendet die Frage.</p>
          <div className="tw-rm-knoepfe">{typ?.stichworte.map((s) => <button key={s} type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} onClick={() => void sende(s)}>{s}</button>)}</div>
        </>
      )}
      <label className="tw-rm-feld tw-rm-breit">{zu ? 'Antwort' : 'Genauer (freiwillig, vorher schreiben)'}<input className="tw-rm-eingabe tw-rm-text" autoComplete="off" maxLength={Math.min(TEXT_MAX, 500)} aria-invalid={fehler ? true : undefined} value={text} onChange={(e) => setText(e.target.value)} />{fehler ? <span className="tw-msg tw-msg-error" role="alert">{fehler}</span> : null}</label>
      {meldung ? <MessageStrip tone="negative" title="Nicht gesendet.">{meldung}</MessageStrip> : null}
      <div className="tw-rm-knoepfe">
        <button type="submit" className={`tw-btn tw-rm-knopf${zu ? ' tw-btn-emphasized' : ''}`} disabled={laeuft}>{zu ? 'Antwort senden' : 'Nur den Text senden'}</button>
        <button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={onZurueck}>Zurück</button>
      </div>
    </form>
  )
}

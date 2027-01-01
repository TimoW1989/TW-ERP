import { useCallback, useEffect, useState, type KeyboardEvent, type ReactNode } from 'react'
import { ApiError, fehlertext } from '../lib/api'
import { AUFGABEN_BEARBEITEN, fristText, type Empfaenger } from '../lib/aufgaben'
import { useDarf } from '../lib/berechtigungen'
import { isoDate } from '../lib/datum'
import { fokussiereFeld, mitFehlerfokus } from '../lib/fokus'
import type { Objektbezug } from '../lib/dokumente'
import { eingabeschluessel, getFrageblatt, getFrageempfaenger, istOffen, RUECKFRAGE_SEHEN, stelleFrage, TEXT_MAX, type Fragebeleg, type Frageblatt, type Fragetyp, type Objektfrage } from '../lib/objektfragen'
import { useUngesichert } from '../lib/ungesichert'
import { Aufgabenanlage } from './Aufgabenanlage'
import { Card } from './Card'
import { Dialog } from './Dialog'
import { Empfaengerwahl, empfaengerAus } from './Empfaengerwahl'
import { Field, fieldAria } from './Field'
import { MessageStrip } from './MessageStrip'
import { Rueckfrageeintrag } from './Rueckfrageeintrag'

/**
 * Karte „Rückfragen“ an jedem Objekt, zu dem sich etwas fragen lässt: offene oben, frühere eingeklappt. Gesichert wird sofort, unabhängig vom Formular der Seite.
 * Ohne Recht, oder wenn es nichts zu fragen und nichts zu lesen gibt, fehlt sie.
 */
export function Rueckfragenkarte({ objekt, stand = '', onGeaendert, folgelink }: {
  objekt: Objektbezug
  /** Zustand des Objekts: Ein neuer Wert lädt neu, z. B. nach dem Abschließen. */
  stand?: string | number
  /** Nach jeder Frage oder Antwort auf dieser Seite. */
  onGeaendert?: (r: Objektfrage) => void
  folgelink?: ReactNode
}) {
  const darf = useDarf()
  if (!darf(RUECKFRAGE_SEHEN)) return null
  return <Karte key={`${objekt.modul}|${objekt.objektart}|${objekt.schluessel}`} objekt={objekt} stand={String(stand)} aufgaben={darf(AUFGABEN_BEARBEITEN)} onGeaendert={onGeaendert} folgelink={folgelink} />
}

/** Dieselben Rückfragen in einem Dialog, wo die Seite keinen Platz für eine Karte hat (Positionen einer Anfrage). */
export function Rueckfragendialog({ objekt, titel, onSchliessen }: { objekt: Objektbezug; titel: string; onSchliessen: () => void }) {
  const darf = useDarf()
  return (
    <Dialog id="rf-dialog" formular titel={titel} onAbbruch={onSchliessen}>
      <Karte objekt={objekt} stand="" aufgaben={darf(AUFGABEN_BEARBEITEN)} ohneRahmen />
      <div className="tw-frage-aktionen"><button type="button" className="tw-btn" data-startfokus onClick={onSchliessen}>Schließen</button></div>
    </Dialog>
  )
}

const Rahmen = ({ ohne, children }: { ohne: boolean; children: ReactNode }) => (ohne ? <>{children}</> : <Card title="Rückfragen" id="card-rueckfragen">{children}</Card>)

function Karte({ objekt, stand, aufgaben, onGeaendert, folgelink, ohneRahmen = false }: { objekt: Objektbezug; stand: string; aufgaben: boolean; onGeaendert?: (r: Objektfrage) => void; folgelink?: ReactNode; ohneRahmen?: boolean }) {
  const { modul, objektart, schluessel } = objekt
  const [blatt, setBlatt] = useState<Frageblatt | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [laden, setLaden] = useState(0)
  const [fragt, setFragt] = useState<Fragetyp | null>(null)
  const [aufgabe, setAufgabe] = useState(false)
  const [getan, setGetan] = useState<string | null>(null)
  /** Hier beantwortet, gestellt oder eben gelesen: bleibt ausgeklappt stehen, solange die Seite offen ist. */
  const [gezeigt, setGezeigt] = useState<ReadonlySet<string>>(new Set())
  useEffect(() => {
    const ctrl = new AbortController()
    getFrageblatt({ modul, objektart, schluessel }, ctrl.signal).then((b) => {
      if (ctrl.signal.aborted) return
      setBlatt(b)
      setFehler(null)
      // Im Dialog hat der Befehl den Typ schon genannt: Ist noch nichts gefragt, steht gleich das Textfeld da.
      const [einziger, ...weitere] = b.typen
      if (ohneRahmen && einziger && weitere.length === 0 && b.rueckfragen.length === 0) setFragt(einziger)
      setGezeigt((alt) => new Set([...alt, ...b.rueckfragen.filter((r) => r.neu || r.kenntnis || r.folge).map((r) => r.id)]))
    }, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(e instanceof ApiError && e.status === 404 ? null : fehlertext(e)) })
    return () => ctrl.abort()
  }, [modul, objektart, schluessel, stand, laden, ohneRahmen])
  const uebernimm = (r: Objektfrage) => {
    setBlatt((b) => (b ? { ...b, rueckfragen: b.rueckfragen.some((x) => x.id === r.id) ? b.rueckfragen.map((x) => (x.id === r.id ? r : x)) : [r, ...b.rueckfragen] } : b))
    setGezeigt((alt) => new Set([...alt, r.id]))
    onGeaendert?.(r)
  }
  const neuLaden = useCallback(() => setLaden((n) => n + 1), [])
  const schliesse = () => setFragt(null)

  if (fehler) return <Rahmen ohne={ohneRahmen}><MessageStrip tone="negative" title="Rückfragen nicht geladen." actions={<button type="button" className="tw-btn" onClick={neuLaden}>Neu laden</button>}>{fehler}</MessageStrip></Rahmen>
  if (!blatt || (blatt.typen.length === 0 && blatt.rueckfragen.length === 0)) return ohneRahmen && blatt ? <p>Keine Rückfragen.</p> : null
  // Die Frage aus der Werkstatt stellt man am Gerät; hier wäre sie ein Knopf zu viel.
  const typen = blatt.typen.filter((t) => !t.amTerminal)
  const vorn = blatt.rueckfragen.filter((r) => istOffen(r) || gezeigt.has(r.id))
  const frueher = blatt.rueckfragen.filter((r) => !vorn.includes(r))
  const eintrag = (r: Objektfrage) => <li key={r.id}><Rueckfrageeintrag r={r} onGeaendert={uebernimm} onNeuLaden={neuLaden} folgelink={folgelink} /></li>
  return (
    <Rahmen ohne={ohneRahmen}>
      <div className="tw-of">
        {getan ? <MessageStrip tone="positive" title={getan} onClose={() => setGetan(null)}>Die Antwort kommt zu „Meine Aufgaben“ und steht dann hier.</MessageStrip> : null}
        {vorn.length > 0 ? <ul className="tw-list-plain tw-of-liste" aria-label="Aktuelle Rückfragen">{vorn.map(eintrag)}</ul> : null}
        {fragt ? <Frageformular key={fragt.typ} objekt={objekt} typ={fragt} belege={blatt.belege} onAbbrechen={schliesse} onGestellt={(r) => { schliesse(); uebernimm(r); setGetan(`${r.nummer} ist bei ${r.zustaendig ?? r.rolle}.`) }} />
          : aufgabe ? <Aufgabenanlage objekt={objekt} onFertig={() => setAufgabe(false)} onAbbrechen={() => setAufgabe(false)} />
            : typen.length > 0 || aufgaben ? (
              <div className="tw-aufgabe-knoepfe" role="group" aria-label="Neue Rückfrage">
                {typen.map((t) => <button key={t.typ} type="button" className="tw-btn" onClick={() => { setGetan(null); setFragt(t) }}>{t.bezeichnung}</button>)}
                {aufgaben && !blatt.geschlossen ? <button type="button" className="tw-btn tw-btn-transparent" onClick={() => { setGetan(null); setAufgabe(true) }}>Aufgabe anlegen</button> : null}
              </div>
            ) : null}
        {blatt.geschlossen ? <p className="tw-caption">{blatt.geschlossen}</p> : null}
        {frueher.length > 0 ? <details><summary>{`Frühere Rückfragen (${frueher.length})`}</summary><ul className="tw-list-plain tw-of-liste">{frueher.map(eintrag)}</ul></details> : null}
      </div>
    </Rahmen>
  )
}

/** Neue Rückfrage: Text und „Senden“. Empfänger und Frist stehen als Satz da und lassen sich bei Bedarf ändern. */
function Frageformular({ objekt, typ, belege, onAbbrechen, onGestellt }: { objekt: Objektbezug; typ: Fragetyp; belege: readonly Fragebeleg[]; onAbbrechen: () => void; onGestellt: (r: Objektfrage) => void }) {
  const [text, setText] = useState('')
  const [datum, setDatum] = useState('')
  const [anders, setAnders] = useState(false)
  const [an, setAn] = useState('')
  const [frist, setFrist] = useState('')
  const [dabei, setDabei] = useState<readonly string[]>([])
  const [empfaenger, setEmpfaenger] = useState<Empfaenger | null>(null)
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [schluessel] = useState(eingabeschluessel)
  const freigeben = useUngesichert(text.trim() !== '')
  const heute = isoDate(new Date())
  useEffect(() => { fokussiereFeld('rf-text') }, [])
  useEffect(() => {
    if (!anders) return
    const ctrl = new AbortController()
    getFrageempfaenger(typ.typ, ctrl.signal).then(setEmpfaenger, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung(fehlertext(e)) })
    return () => ctrl.abort()
  }, [anders, typ.typ])
  const beleg = (b: Fragebeleg) => `${b.dokument}/${b.version}`

  const sende = async () => {
    if (laeuft) return
    const eigene: Record<string, string> = { ...(text.trim() ? {} : { text: 'Bitte die Frage schreiben.' }), ...(typ.datumsfeld && !datum ? { datum: 'Bitte einen Tag angeben.' } : {}) }
    if (Object.keys(eigene).length > 0) { mitFehlerfokus(() => setFehler(eigene)); return }
    const e = {
      typ: typ.typ, schluessel: objekt.schluessel, text: text.trim(), ...(typ.datumsfeld ? { datum } : {}), ...empfaengerAus(an), ...(frist ? { frist } : {}),
      ...(dabei.length > 0 ? { belege: belege.filter((b) => dabei.includes(beleg(b))).map((b) => ({ dokument: b.dokument, version: b.version })) } : {}),
    }
    setLaeuft(true)
    setMeldung(null)
    setFehler({})
    try {
      const r = await stelleFrage(schluessel(e), e)
      freigeben()
      onGestellt(r)
    } catch (x) {
      setLaeuft(false)
      const felder = x instanceof ApiError && x.status === 400 ? x.fields : {}
      if (felder.empfaenger || felder.frist) setAnders(true)
      const ohneFeld = felder.objekt ?? felder.belege ?? felder.eingabe
      if (Object.keys(felder).length > 0 && !ohneFeld) mitFehlerfokus(() => setFehler(felder))
      else setMeldung(ohneFeld ?? fehlertext(x))
    }
  }
  const onTaste = (e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key === 'Enter') { e.preventDefault(); e.stopPropagation(); void sende() }
    else if (e.key === 'Escape' && !e.defaultPrevented) { e.preventDefault(); e.stopPropagation(); onAbbrechen() }
  }
  return (
    <form className="tw-of-form" aria-label={typ.bezeichnung} noValidate onKeyDown={onTaste} onSubmit={(e) => { e.preventDefault(); void sende() }}>
      <Field id="rf-text" label={typ.bezeichnung} required error={fehler.text}>
        <textarea id="rf-text" className="tw-input" rows={3} maxLength={TEXT_MAX} value={text} aria-required="true" onChange={(e) => setText(e.target.value)} {...fieldAria('rf-text', fehler.text)} />
      </Field>
      {typ.datumsfeld ? (
        <Field id="rf-datum" label={typ.datumsfeld} required error={fehler.datum}>
          <input id="rf-datum" className="tw-input" type="date" min={heute} value={datum} aria-required="true" onChange={(e) => setDatum(e.target.value)} {...fieldAria('rf-datum', fehler.datum)} />
        </Field>
      ) : null}
      {belege.length > 0 ? (
        <fieldset className="tw-of-belege"><legend className="tw-label">Dokumente dazu</legend>
          {belege.map((b) => <label key={beleg(b)}><input type="checkbox" checked={dabei.includes(beleg(b))} onChange={(e) => { const an = e.target.checked; setDabei((alt) => (an ? [...alt, beleg(b)] : alt.filter((x) => x !== beleg(b)))) }} /> {b.bezeichnung}</label>)}
        </fieldset>
      ) : null}
      {anders ? (
        <>
          <Empfaengerwahl id="rf-an" value={an} onChange={setAn} empfaenger={empfaenger} leer={typ.rolle} error={fehler.empfaenger} />
          <Field id="rf-frist" label="Antwort bis" error={fehler.frist} hint={`Leer heißt ${fristText(typ.frist)}`}>
            <input id="rf-frist" className="tw-input" type="date" min={heute} value={frist} onChange={(e) => setFrist(e.target.value)} {...fieldAria('rf-frist', fehler.frist, 'h')} />
          </Field>
        </>
      ) : <p className="tw-caption">{`An ${typ.rolle}, Antwort bis ${fristText(typ.frist)}.`} <button type="button" className="tw-link" onClick={() => setAnders(true)}>Ändern</button></p>}
      {meldung ? <MessageStrip tone="negative" title="Nicht gesendet.">{meldung}</MessageStrip> : null}
      <div className="tw-aufgabe-knoepfe">
        <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Senden</button>
        <button type="button" className="tw-btn tw-btn-transparent" onClick={onAbbrechen}>Abbrechen</button>
      </div>
    </form>
  )
}

import { useEffect, useState, type KeyboardEvent } from 'react'
import { ApiError, fehlertext } from '../lib/api'
import { getHandempfaenger, legeAufgabeAn, type Aufgabendetail, type Empfaenger } from '../lib/aufgaben'
import { isoDate } from '../lib/datum'
import type { Objektbezug } from '../lib/dokumente'
import { fokussiereFeld, mitFehlerfokus } from '../lib/fokus'
import { eingabeschluessel } from '../lib/objektfragen'
import { useUngesichert } from '../lib/ungesichert'
import { Empfaengerwahl, empfaengerAus } from './Empfaengerwahl'
import { Field, fieldAria } from './Field'
import { MessageStrip } from './MessageStrip'

/** Aufgabe von Hand: für mich, eine Rolle oder eine Person, auf Wunsch zu dem Objekt, an dem die Karte steht. */
export function Aufgabenanlage({ objekt, onFertig, onAbbrechen }: { objekt?: Objektbezug; onFertig: (a: Aufgabendetail) => void; onAbbrechen: () => void }) {
  const [text, setText] = useState('')
  const [an, setAn] = useState('')
  const [frist, setFrist] = useState('')
  const [empfaenger, setEmpfaenger] = useState<Empfaenger | null>(null)
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [schluessel] = useState(eingabeschluessel)
  const freigeben = useUngesichert(text.trim() !== '')
  const { modul, objektart } = objekt ?? {}
  useEffect(() => { fokussiereFeld('ha-text') }, [])
  useEffect(() => {
    const ctrl = new AbortController()
    getHandempfaenger({ modul, objektart }, ctrl.signal).then(setEmpfaenger, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung(fehlertext(e)) })
    return () => ctrl.abort()
  }, [modul, objektart])
  const lege = async () => {
    if (laeuft) return
    if (!text.trim()) { mitFehlerfokus(() => setFehler({ text: 'Bitte schreiben, was zu tun ist.' })); return }
    const e = { text: text.trim(), ...empfaengerAus(an), ...(frist ? { frist } : {}), ...objekt }
    setLaeuft(true)
    setMeldung(null)
    setFehler({})
    try {
      const a = await legeAufgabeAn(schluessel(e), e)
      freigeben()
      onFertig(a)
    } catch (x) {
      setLaeuft(false)
      if (x instanceof ApiError && x.status === 400 && Object.keys(x.fields).length > 0) mitFehlerfokus(() => setFehler(x.fields))
      else setMeldung(fehlertext(x))
    }
  }
  const onTaste = (e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key === 'Enter') { e.preventDefault(); e.stopPropagation(); void lege() }
    else if (e.key === 'Escape' && !e.defaultPrevented) { e.preventDefault(); e.stopPropagation(); onAbbrechen() }
  }
  return (
    <form className="tw-of-form" aria-label="Aufgabe anlegen" noValidate onKeyDown={onTaste} onSubmit={(e) => { e.preventDefault(); void lege() }}>
      <Field id="ha-text" label="Was ist zu tun?" required error={fehler.text}>
        <textarea id="ha-text" className="tw-input" rows={2} maxLength={500} value={text} aria-required="true" onChange={(e) => setText(e.target.value)} {...fieldAria('ha-text', fehler.text)} />
      </Field>
      <div className="tw-of-zwei">
        <Empfaengerwahl id="ha-an" value={an} onChange={setAn} empfaenger={empfaenger} leer="Für mich" error={fehler.empfaenger} />
        <Field id="ha-frist" label="Fällig am" error={fehler.frist}>
          <input id="ha-frist" className="tw-input" type="date" min={isoDate(new Date())} value={frist} onChange={(e) => setFrist(e.target.value)} {...fieldAria('ha-frist', fehler.frist)} />
        </Field>
      </div>
      {meldung ? <MessageStrip tone="negative" title="Nicht angelegt.">{meldung}</MessageStrip> : null}
      <div className="tw-aufgabe-knoepfe">
        <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Anlegen</button>
        <button type="button" className="tw-btn tw-btn-transparent" onClick={onAbbrechen}>Abbrechen</button>
      </div>
    </form>
  )
}

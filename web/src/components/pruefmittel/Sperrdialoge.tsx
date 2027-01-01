import { useState } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import { formatDate, isoDate } from '../../lib/datum'
import type { Entscheidung } from '../../lib/messprotokoll'
import { SPERRGRUND, auswahl, sperre, uebersteuere, type Pruefmittel, type Sperrgrund } from '../../lib/pruefmittel'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'

const GRUENDE = auswahl(SPERRGRUND)

/** Was ist passiert? Ein Tippen auf den Grund sperrt; nur „Sonstiges“ verlangt einen Satz. */
export function Sperrdialog({ p, ausgabe, onFertig, onAbbruch }: { p: Pick<Pruefmittel, 'nummer' | 'bezeichnung' | 'klasse'>; /** Bei der Rückgabe aufgefallen (PM21). */ ausgabe?: string; onFertig: (x: Pruefmittel) => void; onAbbruch: () => void }) {
  const [sonstiges, setSonstiges] = useState(false)
  const [text, setText] = useState('')
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const melde = async (grund: Sperrgrund) => {
    if (laeuft) return
    if (grund === 'Sonstiges' && !text.trim()) { setFehler('Bitte kurz beschreiben, was passiert ist.'); document.getElementById('pm-sperrtext')?.focus(); return }
    setLaeuft(true)
    try { onFertig(await sperre(p.nummer, grund, grund === 'Sonstiges' ? text.trim() : undefined, ausgabe)) } catch (e) { setFehler(fehlertext(e)); setLaeuft(false) }
  }
  return (
    <Dialog id="pm-sperren" titel={`${p.nummer} ${p.bezeichnung} sperren`} text={`Was ist passiert? Danach darf niemand mehr damit ${p.klasse === 'Hilfsmittel' ? 'arbeiten, bis es wieder freigegeben ist' : 'prüfen, bis es kalibriert ist'}.`} onAbbruch={onAbbruch} formular>
      {fehler && !sonstiges ? <MessageStrip tone="negative" title="Nicht gesperrt.">{fehler}</MessageStrip> : null}
      <div className="tw-rm-knoepfe" role="group" aria-label="Grund">
        {GRUENDE.map(({ wert, text: name }, i) => (
          <button key={wert} type="button" className="tw-btn tw-rm-knopf" data-startfokus={i === 0 || undefined} disabled={laeuft} aria-expanded={wert === 'Sonstiges' ? sonstiges : undefined}
            onClick={() => { if (wert === 'Sonstiges') setSonstiges(true); else { setSonstiges(false); void melde(wert) } }}>{name}</button>
        ))}
      </div>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void melde('Sonstiges') }}>
        {sonstiges ? (
          <Field id="pm-sperrtext" label="Was ist passiert?" required error={fehler}>
            <input id="pm-sperrtext" className="tw-input" autoComplete="off" autoFocus maxLength={300} aria-required="true" value={text} onChange={(e) => { setText(e.target.value); setFehler(null) }} {...fieldAria('pm-sperrtext', fehler)} />
          </Field>
        ) : null}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          {sonstiges ? <button type="submit" className="tw-btn tw-btn-negative" disabled={laeuft}>Sperren</button> : null}
        </div>
      </form>
    </Dialog>
  )
}

/** Messprotokoll mit durchgefallenem Messpunkt verwerfen (PM11): Vorgabe ist Sperren, „Nicht sperren“ geht nur mit Grund. */
export function Verwerfdialog({ p, verwirf, onFertig, onAbbruch }: { p: Pick<Pruefmittel, 'nummer' | 'bezeichnung'>; verwirf: (e: Entscheidung) => Promise<void>; onFertig: () => void; onAbbruch: () => void }) {
  const [ohne, setOhne] = useState(false)
  const [grund, setGrund] = useState('')
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const los = async (e: Entscheidung) => {
    if (laeuft) return
    if (!e.sperren && !e.grund) { setFehler('Bitte kurz begründen, warum es nicht gesperrt wird.'); document.getElementById('mp-verwerfgrund')?.focus(); return }
    setLaeuft(true)
    try { await verwirf(e); onFertig() } catch (x) { setFehler(x instanceof ApiError ? x.fields.grund ?? fehlertext(x) : fehlertext(x)); setLaeuft(false) }
  }
  return (
    <Dialog id="mp-verwerfen" titel="Verwerfen und Prüfmittel sperren?" text={`${p.nummer} ${p.bezeichnung} hat einen Messpunkt nicht bestanden. Gesperrt darf niemand mehr damit prüfen, bis es kalibriert ist. Die Messwerte bleiben als storniert im Verlauf stehen.`} onAbbruch={onAbbruch} formular>
      {fehler && !ohne ? <MessageStrip tone="negative" title="Nicht verworfen.">{fehler}</MessageStrip> : null}
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void los(ohne ? { sperren: false, grund: grund.trim() } : { sperren: true }) }}>
        {ohne ? (
          <label className="tw-rm-feld tw-rm-breit">Warum nicht sperren? Zum Beispiel: falsch abgelesen
            <input id="mp-verwerfgrund" className="tw-rm-eingabe tw-rm-text" autoComplete="off" autoFocus maxLength={300} aria-required="true" aria-invalid={fehler ? true : undefined} value={grund} onChange={(e) => { setGrund(e.target.value); setFehler(null) }} />
            {fehler ? <span className="tw-msg tw-msg-error" role="alert">{fehler}</span> : null}
          </label>
        ) : null}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          {ohne ? <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Verwerfen ohne Sperre</button> : (
            <>
              <button type="button" className="tw-btn" disabled={laeuft} onClick={() => { setFehler(null); setOhne(true) }}>Nicht sperren …</button>
              <button type="submit" className="tw-btn tw-btn-negative" data-startfokus disabled={laeuft}>Verwerfen und sperren</button>
            </>
          )}
        </div>
      </form>
    </Dialog>
  )
}

/** Abgelaufene Frist für wenige Tage übergehen; bis wann es höchstens geht, sagt der Server. */
export function Uebersteuerdialog({ p, onFertig, onAbbruch }: { p: Pruefmittel; onFertig: (x: Pruefmittel) => void; onAbbruch: () => void }) {
  const hoechstens = p.uebersteuerbarBis ?? ''
  const [bis, setBis] = useState(hoechstens)
  const [grund, setGrund] = useState('')
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [laeuft, setLaeuft] = useState(false)
  const sichern = async () => {
    if (laeuft) return
    if (!grund.trim()) { setFehler({ grund: 'Bitte kurz begründen, warum es trotzdem benutzt werden muss.' }); document.getElementById('pm-ueber-grund')?.focus(); return }
    setLaeuft(true)
    try { onFertig(await uebersteuere(p, bis, grund.trim())) } catch (e) { setFehler(e instanceof ApiError && Object.keys(e.fields).length > 0 ? e.fields : { alles: fehlertext(e) }); setLaeuft(false) }
  }
  return (
    <Dialog id="pm-ueber" titel={`${p.nummer} trotz abgelaufener Frist benutzen`} text="Ihr Name und der Grund bleiben am Prüfmittel stehen. Danach muss es kalibriert werden." onAbbruch={onAbbruch} formular>
      {fehler.alles ? <MessageStrip tone="negative" title="Nicht übersteuert.">{fehler.alles}</MessageStrip> : null}
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        <div className="tw-form-grid">
          <Field id="pm-ueber-grund" label="Grund" required wide error={fehler.grund}>
            <input id="pm-ueber-grund" className="tw-input" data-startfokus autoComplete="off" maxLength={300} aria-required="true" value={grund} onChange={(e) => { setGrund(e.target.value); setFehler({}) }} {...fieldAria('pm-ueber-grund', fehler.grund)} />
          </Field>
          <Field id="pm-ueber-bis" label="Bis" required error={fehler.bis} hint={hoechstens ? `Höchstens bis ${formatDate(hoechstens)}` : undefined}>
            <input id="pm-ueber-bis" className="tw-input" type="date" min={isoDate(new Date())} max={hoechstens} aria-required="true" value={bis} onChange={(e) => { setBis(e.target.value); setFehler({}) }} {...fieldAria('pm-ueber-bis', fehler.bis, 'hint')} />
          </Field>
        </div>
        <div className="tw-frage-aktionen"><button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button><button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Übersteuern</button></div>
      </form>
    </Dialog>
  )
}

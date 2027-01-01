import { useEffect, useRef, useState } from 'react'
import { REGEL, auswahl, belegtePunkte, neuerPunkt, type Planform, type Punktform, type Typ } from '../../lib/pruefmittel'
import { Auswahlliste } from '../Auswahlliste'
import { Field, fieldAria } from '../Field'

const REGELN = auswahl(REGEL)
const PUNKTE_MAX = 150
type Fehler = Readonly<Partial<Record<string, string>>>
type Textfeld = 'messunsicherheit' | 'temperaturVon' | 'temperaturBis' | 'feuchteBis'
const EINZELFELDER = ['regel', 'messunsicherheit', 'temperaturVon', 'temperaturBis', 'feuchteBis', 'normale']

/** Vorgaben für das Messprotokoll: Messpunkte, Normale, Regel und Umgebung. Am Prüfmittel (PM01, PM02) und am Typ (OPM1). */
export function Planfelder({ id, plan, setPlan, fehler, einheit, normaltypen, vorschlag, onVorschlag, hinweis }: {
  /** Vorsatz der Feldnamen auf der Seite. */
  id: string
  plan: Planform
  setPlan: (f: (alt: Planform) => Planform) => void
  fehler: Fehler
  einheit: string
  /** Typen der Klasse „Normal“. */
  normaltypen: readonly Typ[]
  /** So viele Messpunkte gibt der Typ her; 0 = nichts zu übernehmen. */
  vorschlag?: number
  onVorschlag?: () => void
  hinweis?: string
}) {
  const [offen, setOffen] = useState(false)
  const neu = useRef(false)
  const tabelle = useRef<HTMLTableElement>(null)
  useEffect(() => {
    if (!neu.current) return
    neu.current = false
    tabelle.current?.querySelector<HTMLInputElement>('tbody tr:last-child input')?.focus()
  })
  const punkt = (key: number, teil: Partial<Punktform>) => setPlan((p) => ({ ...p, punkte: p.punkte.map((x) => (x.key === key ? { ...x, ...teil } : x)) }))
  const setze = (feld: Textfeld | 'regel') => (e: { target: { value: string } }) => { const w = e.target.value; setPlan((p) => ({ ...p, [feld]: w })) }
  const belegt = belegtePunkte(plan)
  const zahl = (feld: Textfeld, label: string, unit: string, hint?: string) => (
    <Field id={`${id}-${feld}`} label={label} number unit={unit || undefined} error={fehler[feld]} hint={hint}>
      <input id={`${id}-${feld}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={15} value={plan[feld]} onChange={setze(feld)} {...fieldAria(`${id}-${feld}`, fehler[feld], hint)} />
    </Field>
  )
  const zeile = (x: Punktform, i: number) => {
    const stelle = belegt.indexOf(x) + 1
    const meldung = stelle > 0 ? fehler[`punkt${stelle}`] : undefined
    const feld = (name: 'soll' | 'grenze' | 'text', label: string, max: number) => (
      <input className={name === 'text' ? 'tw-input-cell' : 'tw-input-cell tw-input-end'} aria-label={`${label} für Messpunkt ${i + 1}`} inputMode={name === 'text' ? undefined : 'decimal'} autoComplete="off" maxLength={max} value={x[name]} onChange={(e) => punkt(x.key, { [name]: e.target.value })}
        aria-invalid={meldung && name !== 'text' ? true : undefined} aria-describedby={meldung ? `${id}-punkt-${x.key}` : undefined} />
    )
    return (
      <tr key={x.key}>
        <td className="tw-mp-zahlspalte">{feld('soll', 'Soll', 15)}{meldung ? <p id={`${id}-punkt-${x.key}`} className="tw-msg tw-msg-error" role="alert">{meldung}</p> : null}</td>
        <td className="tw-mp-zahlspalte">{feld('grenze', 'Eigene Grenze', 15)}</td>
        <td>{feld('text', 'Stück oder Stelle', 40)}</td>
        <td className="tw-end"><button type="button" className="tw-btn tw-btn-transparent" aria-label={`Messpunkt ${i + 1} entfernen`} onClick={() => setPlan((p) => ({ ...p, punkte: p.punkte.filter((y) => y.key !== x.key) }))}>Entfernen</button></td>
      </tr>
    )
  }
  return (
    <div className="tw-mp-plan">
      <h3 id={`${id}-messpunkte`} className="tw-label">Messpunkte</h3>
      {hinweis ? <p className="tw-caption">{hinweis}</p> : null}
      {plan.punkte.length > 0 ? (
        <table ref={tabelle} className="tw-table" aria-labelledby={`${id}-messpunkte`}>
          <thead><tr><th scope="col" className="tw-end">{`Soll${einheit ? ` in ${einheit}` : ''}`}</th><th scope="col" className="tw-end">Eigene Grenze ±</th><th scope="col">Stück oder Stelle</th><th scope="col"><span className="tw-visually-hidden">Aktion</span></th></tr></thead>
          <tbody>{plan.punkte.map(zeile)}</tbody>
        </table>
      ) : null}
      {fehler.messpunkte ? <p className="tw-msg tw-msg-error" role="alert">{fehler.messpunkte}</p> : null}
      <div className="tw-mp-planknoepfe">
        <button type="button" className="tw-btn" disabled={plan.punkte.length >= PUNKTE_MAX} onClick={() => { neu.current = true; setPlan((p) => ({ ...p, punkte: [...p.punkte, neuerPunkt()] })) }}>Messpunkt hinzufügen</button>
        {vorschlag && onVorschlag ? <button type="button" className="tw-btn tw-btn-transparent" onClick={onVorschlag}>{`${vorschlag} Messpunkte aus dem Typ übernehmen`}</button> : null}
      </div>
      <details className="tw-mp-mehr" open={offen || EINZELFELDER.some((k) => fehler[k])} onToggle={(e) => setOffen(e.currentTarget.open)}>
        <summary>Normale, Regel und Umgebung</summary>
        <div className="tw-form-grid">
          <fieldset className="tw-checks tw-checks-compact tw-mp-normalwahl" aria-describedby={fehler.normale ? `${id}-normale-msg` : undefined}>
            <legend className="tw-label">Gemessen wird gegen</legend>
            {normaltypen.filter((t) => !t.gesperrt || plan.normale.includes(t.schluessel)).map((t) => <label key={t.schluessel} className="tw-check"><input type="checkbox" checked={plan.normale.includes(t.schluessel)} onChange={(e) => { const an = e.target.checked; setPlan((p) => ({ ...p, normale: an ? [...p.normale, t.schluessel] : p.normale.filter((n) => n !== t.schluessel) })) }} />{t.bezeichnung}</label>)}
            {fehler.normale ? <p id={`${id}-normale-msg`} className="tw-msg tw-msg-error" role="alert">{fehler.normale}</p> : null}
          </fieldset>
          <Field id={`${id}-regel`} label="Bestanden" error={fehler.regel} hint={plan.regel === 'Schutzband' ? 'Dazwischen ist es nicht eindeutig' : 'Die Messunsicherheit soll höchstens ein Drittel der Grenze sein'}>
            <Auswahlliste id={`${id}-regel`} value={plan.regel} eintraege={REGELN} onChange={setze('regel')} {...fieldAria(`${id}-regel`, fehler.regel, 'hint')} />
          </Field>
          {zahl('messunsicherheit', 'Messunsicherheit', einheit, 'Aus dem Zeugnis des Normals und der eigenen Messung')}
          {zahl('temperaturVon', 'Temperatur von', '°C')}
          {zahl('temperaturBis', 'Temperatur bis', '°C')}
          {zahl('feuchteBis', 'Luftfeuchte bis', '%')}
        </div>
      </details>
    </div>
  )
}

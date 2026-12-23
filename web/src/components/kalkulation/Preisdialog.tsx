import { useState } from 'react'
import { ApiError, fehlertext, type Abrechnungsbasis } from '../../lib/api'
import { mitFehlerfokus } from '../../lib/fokus'
import { leereStufe, preiseingabe, preisformular, sichereFremdpreis, type Fremdleistungsart, type Fremdpreiszeile, type Preisformular } from '../../lib/fremdleistungen'
import { BASIS_EINHEIT, BASIS_TEXT } from '../../lib/kalkulationFormular'
import { Auswahlliste } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'
import { Kundenname } from '../partner/Kundenname'

const BASEN: readonly Abrechnungsbasis[] = ['JeStueck', 'JeKg', 'JeM2', 'Pauschal']
const STUFEN_MAX = 10

/** Preis eines Lieferanten für eine Fremdleistung: Abrechnung, Staffel, Mindestpreis, Transport, Lieferzeit, Stand und Gültigkeit. */
export function Preisdialog({ art, preis, onFertig, onKonflikt, onAbbruch }: {
  art: Fremdleistungsart
  preis: Fremdpreiszeile | null
  onFertig: (a: Fremdleistungsart) => void
  /** Jemand anderes hat den Preis geändert: neu laden statt überschreiben. */
  onKonflikt: () => void
  onAbbruch: () => void
}) {
  const [f, setF] = useState<Preisformular>(() => preisformular(preis))
  const [fehler, setFehler] = useState<Record<string, string>>({})
  const [meldung, setMeldung] = useState<{ text: string; konflikt: boolean } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const setze = (teil: Partial<Preisformular>) => setF((alt) => ({ ...alt, ...teil }))
  const sichern = async () => {
    if (laeuft) return
    const { eingabe, fehler: offen } = preiseingabe(f)
    if (!eingabe) { mitFehlerfokus(() => setFehler(offen)); return }
    setLaeuft(true)
    setMeldung(null)
    try {
      onFertig(await sichereFremdpreis(art.kennung, preis, eingabe))
    } catch (e) {
      setLaeuft(false)
      if (e instanceof ApiError && Object.keys(e.fields).length > 0) mitFehlerfokus(() => setFehler(e.fields))
      setMeldung({ text: fehlertext(e), konflikt: e instanceof ApiError && e.status === 409 })
    }
  }
  const feld = (name: 'mindest' | 'transport' | 'lieferzeit' | 'stand' | 'gueltigAb' | 'gueltigBis' | 'bemerkung', schluessel: string, label: string, mehr: { unit?: string; hint?: string; type?: string; max?: number } = {}) => {
    const id = `fp-${name}`
    const zahl = mehr.type === undefined && mehr.max === undefined
    return (
      <Field id={id} label={label} unit={mehr.unit} hint={mehr.hint} number={zahl} error={fehler[schluessel]}>
        <input id={id} className={zahl ? 'tw-input tw-input-end' : 'tw-input'} type={mehr.type} inputMode={zahl ? 'decimal' : undefined} maxLength={mehr.max} autoComplete="off" value={f[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(id, fehler[schluessel], mehr.hint)} />
      </Field>
    )
  }
  const stufen = f.basis === 'Pauschal' ? f.staffel.slice(0, 1) : f.staffel
  const einheit = BASIS_EINHEIT[f.basis]
  return (
    <Dialog id="fl-preis" formular titel={preis ? `Preis für ${art.bezeichnung} ändern` : `Preis für ${art.bezeichnung}`} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht gesichert." actions={meldung.konflikt ? <button type="button" className="tw-btn" onClick={onKonflikt}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip> : null}
        <div className="tw-form-grid">
          <Field id="fp-lieferant" label="Lieferant" error={fehler.lieferant} hint="aus dem Partnerstamm oder frei; leer = eigener Richtwert">
            <Kundenname id="fp-lieferant" rolle="Fremdbearbeiter" maxLength={200} value={f.lieferant} onChange={(e) => setze({ lieferant: e.target.value, lieferantennummer: null })} onPartner={(nr) => setze({ lieferantennummer: nr })} {...fieldAria('fp-lieferant', fehler.lieferant, 'hint')} />
          </Field>
          <Field id="fp-basis" label="Abrechnung" required error={fehler.basis}>
            <Auswahlliste id="fp-basis" value={f.basis} onChange={(e) => setze({ basis: e.target.value as Abrechnungsbasis })} eintraege={BASEN.map((b) => ({ wert: b, text: BASIS_TEXT[b] }))} />
          </Field>
        </div>
        <fieldset className="tw-fieldset-plain">
          <legend className="tw-label">{f.basis === 'Pauschal' ? 'Preis je Los' : `Preis ${BASIS_TEXT[f.basis]}, gestaffelt nach Menge je Los`}</legend>
          <div className="tw-fl-staffel">
            {stufen.map((s, i) => (
              <div key={s.key} className="tw-form-row">
                {f.basis === 'Pauschal' ? null : i === 0 ? <span className="tw-fl-ab">ab 0</span> : (
                  <label className="tw-fl-ab">ab{' '}<input className="tw-input-cell tw-input-end tw-input-xs" inputMode="decimal" autoComplete="off" aria-label={`Staffel ${i + 1} ab ${einheit}`} aria-invalid={fehler.staffel ? true : undefined} value={s.ab} onChange={(e) => setze({ staffel: f.staffel.map((x) => (x.key === s.key ? { ...x, ab: e.target.value } : x)) })} />{` ${einheit}`}</label>
                )}
                <label><input id={i === 0 ? 'fp-preis' : undefined} className="tw-input-cell tw-input-end tw-input-xs" inputMode="decimal" autoComplete="off" aria-label={`Preis Staffel ${i + 1}`} aria-invalid={fehler.staffel ? true : undefined} value={s.preis} onChange={(e) => setze({ staffel: f.staffel.map((x) => (x.key === s.key ? { ...x, preis: e.target.value } : x)) })} />{' €'}</label>
                {i > 0 ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Staffel ${i + 1} entfernen`} onClick={() => setze({ staffel: f.staffel.filter((x) => x.key !== s.key) })}>×</button> : null}
              </div>
            ))}
          </div>
          {fehler.staffel ? <p className="tw-msg tw-msg-error" role="alert">{fehler.staffel}</p> : null}
          {f.basis !== 'Pauschal' && stufen.length < STUFEN_MAX ? <p><button type="button" className="tw-link" onClick={() => setze({ staffel: [...f.staffel, leereStufe()] })}>Stufe hinzufügen</button></p> : null}
        </fieldset>
        <div className="tw-form-grid">
          {feld('mindest', 'mindestpreisEuro', 'Mindestpreis', { unit: '€ je Los' })}
          {feld('transport', 'transportEuro', 'Transport', { unit: '€ je Los' })}
          {feld('lieferzeit', 'lieferzeitAt', 'Lieferzeit', { unit: 'Arbeitstage' })}
          {feld('stand', 'stand', 'Stand', { type: 'date', hint: preis ? undefined : 'leer = heute' })}
          {feld('gueltigAb', 'gueltigAb', 'Gültig ab', { type: 'date' })}
          {feld('gueltigBis', 'gueltigBis', 'Gültig bis', { type: 'date', hint: 'leer = unbefristet' })}
        </div>
        {feld('bemerkung', 'bemerkung', 'Bemerkung', { max: 200, hint: 'z. B. Angebot vom …' })}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Sichern</button>
        </div>
      </form>
    </Dialog>
  )
}

import { useEffect, useEffectEvent, useState } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import { mitFehlerfokus } from '../../lib/fokus'
import { ART, URTEIL, WEG, auswahl, ausserHaus, kalibrierungZuEingabe, type Kalibrierform } from '../../lib/pruefmittel'
import { useUngesichert } from '../../lib/ungesichert'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'
import { Zeugniswahl } from './Dateiwahl'

type Feld = keyof Kalibrierform
const ARTEN = auswahl(ART)
const WEGE = auswahl(WEG, ['Keiner'])
const OHNE_ZWISCHENPRUEFUNG = auswahl(WEG, ['Keiner', 'NurZwischenpruefung'])
const URTEILE = auswahl(URTEIL)

/**
 * Ergebnis einer Kalibrierung eintragen: nur der Kopf, die Messreihe steht im Zeugnis oder Protokoll. Wer nicht bewerten darf, hält fest, was er hat;
 * der Prüfmittelbeauftragte schließt ab. `onSichern` wirft bei Ablehnung, die Eingaben bleiben dann stehen.
 */
export function Kalibrierformular({ start, version, einheit, grenze, neu = false, zeugnisse, onSichern, onNeuLaden, onAbbrechen }: {
  start: Kalibrierform
  version: number
  einheit: string | null
  /** Erlaubte Abweichung als Text; leer = keine hinterlegt. */
  grenze: string
  /** Neuer Vorgang: Das Zeugnis wird hier mitgegeben. */
  neu?: boolean
  /** Schon zugeordnete Zeugnisse aus der Sendung. */
  zeugnisse?: readonly File[]
  onSichern: (eingabe: object, dateien: readonly File[], abschliessen: boolean) => Promise<void>
  /** Hat inzwischen jemand etwas geändert: neuen Stand holen; die Eingaben hier bleiben. */
  onNeuLaden: () => Promise<void> | void
  onAbbrechen?: () => void
}) {
  const darf = useDarf()
  const bewerten = darf('pruefmittel.kalibrierung.abschliessen')
  const [form, setForm] = useState(start)
  const [dateien, setDateien] = useState<readonly File[]>(zeugnisse ?? [])
  const [fehler, setFehler] = useState<Readonly<Partial<Record<string, string>>>>({})
  const [meldung, setMeldung] = useState<{ text: string; veraltet?: boolean } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useUngesichert(dateien.length > 0 || JSON.stringify(form) !== JSON.stringify(start))
  const setze = (feld: Feld) => (e: { target: { value: string } }) => { const w = e.target.value; setForm((f) => ({ ...f, [feld]: w })); setFehler((f) => ({ ...f, [feld]: undefined })) }
  const sichern = async (abschliessen: boolean) => {
    if (laeuft) return
    const { eingabe, fehler: falsch } = kalibrierungZuEingabe(form, version, abschliessen)
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return }
    setLaeuft(true)
    setMeldung(null)
    try { await onSichern(eingabe, dateien, abschliessen) } catch (e) {
      const felder = e instanceof ApiError ? e.fields : {}
      mitFehlerfokus(() => setFehler(felder))
      // Was kein Feld dieser Karte ist (z. B. das fehlende Intervall), steht oben.
      const uebrig = Object.entries(felder).filter(([k]) => !(k in form) || k === 'sendung').map(([, t]) => t)
      if (uebrig.length > 0 || Object.keys(felder).length === 0) setMeldung({ text: uebrig.join(' ') || fehlertext(e), veraltet: e instanceof ApiError && e.status === 409 })
    }
    setLaeuft(false)
  }
  const ladeNeu = async () => {
    setLaeuft(true)
    try { await onNeuLaden(); setMeldung(null) } catch (e) { setMeldung({ text: fehlertext(e), veraltet: true }) }
    setLaeuft(false)
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void sichern(bewerten) }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    if (neu) document.getElementById('kv-groessteAbweichung')?.focus()
    return () => window.removeEventListener('keydown', h)
  }, [neu])
  const text = (feld: Feld, label: string, x: { hint?: string; required?: boolean; max?: number; wide?: boolean; unit?: string; typ?: string } = {}) => {
    const zahl = x.unit !== undefined
    return (
      <Field id={`kv-${feld}`} label={label} error={fehler[feld]} hint={x.hint} required={x.required} wide={x.wide} number={zahl} unit={x.unit || undefined}>
        <input id={`kv-${feld}`} className={zahl ? 'tw-input tw-input-end' : 'tw-input'} type={x.typ} inputMode={zahl ? 'decimal' : undefined} maxLength={x.max ?? 80} autoComplete="off" aria-required={x.required || undefined} value={form[feld]} onChange={setze(feld)} {...fieldAria(`kv-${feld}`, fehler[feld], x.hint)} />
      </Field>
    )
  }
  const urteil = (feld: 'vorgefunden' | 'hinterlassen', legende: string) => (
    <fieldset className="tw-checks tw-checks-compact tw-pm-urteil" aria-describedby={fehler[feld] ? `kv-${feld}-msg` : undefined}>
      <legend className="tw-label">{legende}{bewerten ? <span className="tw-required" aria-hidden="true"> *</span> : null}</legend>
      {URTEILE.map(({ wert, text: name }) => <label key={wert} className="tw-check"><input type="radio" name={`kv-${feld}`} aria-invalid={fehler[feld] ? true : undefined} checked={form[feld] === wert} onChange={() => setze(feld)({ target: { value: wert } })} />{name}</label>)}
      {fehler[feld] ? <p id={`kv-${feld}-msg`} className="tw-msg tw-msg-error" role="alert">{fehler[feld]}</p> : null}
    </fieldset>
  )
  const schlecht = form.vorgefunden === 'NichtBestanden'
  const fremd = ausserHaus(form.weg)
  return (
    <>
      {meldung ? <MessageStrip tone="negative" title="Nicht gesichert." onClose={() => setMeldung(null)} actions={meldung.veraltet ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void ladeNeu()}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip> : null}
      <Card title={neu ? 'Kalibrierung eintragen' : 'Kalibrierung bewerten'} id="card-kv" actions={onAbbrechen ? <button type="button" className="tw-btn tw-btn-transparent" onClick={onAbbrechen}>Abbrechen</button> : undefined}>
        <form className="tw-form" aria-label="Kalibrierung" noValidate onSubmit={(e) => { e.preventDefault(); void sichern(bewerten) }}>
          <div className="tw-form-grid">
            <Field id="kv-art" label="Anlass" error={fehler.art}><Auswahlliste id="kv-art" value={form.art} eintraege={ARTEN} onChange={setze('art')} {...fieldAria('kv-art', fehler.art)} /></Field>
            <Field id="kv-weg" label="Wo" error={fehler.weg}><Auswahlliste id="kv-weg" value={form.weg} eintraege={start.weg === 'NurZwischenpruefung' ? WEGE : OHNE_ZWISCHENPRUEFUNG} onChange={setze('weg')} {...fieldAria('kv-weg', fehler.weg)} /></Field>
            {text('datum', 'Kalibriert am', { required: true, typ: 'date' })}
            {text('pruefer', fremd ? 'Labor' : 'Geprüft von', { required: bewerten })}
            {fremd ? text('zeugnisnummer', 'Nummer des Zeugnisses', { required: bewerten }) : null}
            {text('groessteAbweichung', 'Größte Abweichung', { unit: einheit ?? '', required: bewerten && grenze !== '', hint: grenze ? `Erlaubt ${grenze}` : 'Aus Zeugnis oder Protokoll', max: 15 })}
            {urteil('vorgefunden', 'So kam es an (vorgefunden)')}
            {schlecht ? urteil('hinterlassen', 'Nach dem Justieren (hinterlassen)') : null}
            {schlecht && form.art !== 'Erstpruefung' ? text('rueckwirkung', 'Was ist mit den Teilen, die seit der letzten guten Kalibrierung damit geprüft worden sind?', { required: bewerten, max: 500, wide: true }) : null}
            {darf('pruefmittel.kosten.sehen') ? text('kostenEuro', 'Kosten', { unit: '€', max: 15 }) : null}
            {text('bemerkung', 'Bemerkung', { max: 500, wide: true })}
          </div>
          <div className="tw-frage-aktionen">
            {bewerten ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void sichern(false)}>Nur festhalten</button> : null}
            <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>{bewerten ? 'Bewerten und abschließen' : 'Zur Bewertung geben'} <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
          </div>
        </form>
      </Card>
      {neu ? <Zeugniswahl dateien={dateien} setDateien={setDateien} laeuft={laeuft} /> : null}
    </>
  )
}

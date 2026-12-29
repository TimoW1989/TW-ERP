import { useCallback, useEffect, useRef, useState } from 'react'
import { createPortal, flushSync } from 'react-dom'
import { ApiError, anfrage, fehlertext } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import { useOffeneEingabe } from '../../lib/offeneEingabe'
import { getPartnerliste, ortText, rollenText, sperrText, type Partner, type Partnerrolle, type PartnerZeile } from '../../lib/partner'
import { Auswahlliste, type Auswahltreffer } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'
import { Dublettenhinweis } from './Dublettenhinweis'

const HOECHSTENS = 20
const SPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Name' }, { kopf: 'Ort' }, { kopf: 'Rolle', gedaempft: true }]
type Kurz = Pick<PartnerZeile, 'nummer' | 'kurzname'>

/**
 * Partnerwahl für alle Belege: ein Feld über Nummer, Name, Ort (und mit Recht Ansprechpartner, Telefon, E-Mail), der Server sucht. Wert ist
 * immer die Partnernummer oder leer; getippter Text allein ist noch keine Wahl. Gesperrte Stammsätze stehen mit Grund da, sind aber nicht wählbar. Gibt es die Firma nicht, legt
 * „… als Interessent anlegen“ sie ohne Seitenwechsel an.
 */
export function Partnerwahl({ id, label, value, onChange, rolle, hint, error, required, disabled, anlegen = true, onText, onSucht }: {
  id: string
  label: string
  /** Partnernummer oder leer. */
  value: string
  onChange: (nummer: string) => void
  /** Nur Partner mit dieser Rolle; eine Schnellanlage bekommt sie auch. */
  rolle?: Partnerrolle
  hint?: string
  error?: string | null
  required?: boolean
  disabled?: boolean
  anlegen?: boolean
  /** Der Name allein genügt auch: meldet, was getippt, aber nicht gewählt ist. */
  onText?: (text: string) => void
  /** true, solange zum getippten Text noch keine Antwort da ist: So lange steht nicht fest, welcher Partner gemeint ist. Muss stabil sein. */
  onSucht?: (laeuft: boolean) => void
}) {
  const darf = useDarf()
  const treffer = useRef(new Map<string, PartnerZeile>())
  const [gewaehlt, setGewaehlt] = useState<Kurz | null>(null)
  const [text, setText] = useState('')
  const [neu, setNeu] = useState<string | null>(null)
  const [sucht, setSucht] = useState(false)
  /** Der Partner zur ganz getippten Nummer, wenn er gesperrt ist. */
  const [gesperrt, setGesperrt] = useState<PartnerZeile | null>(null)
  const meldeSuche = useCallback((laeuft: boolean) => { setSucht(laeuft); onSucht?.(laeuft) }, [onSucht])
  const bekannt = gewaehlt?.nummer === value ? gewaehlt : null

  // Wert von außen (geladener Beleg): Namen dazu holen.
  useEffect(() => {
    if (!value || gewaehlt?.nummer === value) return
    const ctrl = new AbortController()
    getPartnerliste({ nummern: [value] }, ctrl.signal).then((l) => { if (!ctrl.signal.aborted) setGewaehlt(l.zeilen[0] ?? null) }, () => undefined)
    return () => ctrl.abort()
  }, [value, gewaehlt])

  const lade = useCallback(async (suche: string, signal: AbortSignal): Promise<Auswahltreffer> => {
    const l = await getPartnerliste({ suche, rolle, gesperrte: true, groesse: HOECHSTENS }, signal)
    treffer.current = new Map(l.zeilen.map((p) => [p.nummer, p]))
    setGesperrt(l.zeilen.find((p) => p.nummer === suche && sperrText(p) !== null) ?? null)
    return { eintraege: l.zeilen.map((p) => ({ wert: p.nummer, text: p.nummer, suche: p.kurzname, gesperrt: sperrText(p) !== null, vorschlag: p.nurVorschlag, zellen: [p.nummer, p.name, ortText(p), sperrText(p) ?? rollenText(p.rollen)] })), treffer: l.treffer }
  }, [rolle])

  const waehlbar = (eingabe: string) => { const p = treffer.current.get(eingabe.trim()); return p && !sperrText(p) ? p : undefined }
  const waehle = (p: Kurz) => { setGewaehlt(p); setText(''); onText?.(''); onChange(p.nummer) }
  const tippe = (eingabe: string) => {
    const p = waehlbar(eingabe)
    if (p) { waehle(p); return }
    setText(eingabe)
    onText?.(eingabe.trim())
    if (value) onChange('')
  }
  /** Ganz getippte Nummer: Die Auswahlliste meldet sie nicht als Änderung, weil sie schon im Feld steht. */
  const uebernimm = (eingabe: string) => { const p = waehlbar(eingabe); if (p && p.nummer !== value) waehle(p) }
  const anzeige = value ? (bekannt ? `${bekannt.nummer} ${bekannt.kurzname}` : value) : text
  const offen = !value && text.trim() !== ''
  const rahmen = useRef<HTMLSpanElement>(null)
  const [angehalten, setAngehalten] = useState<string | null>(null)
  useOffeneEingabe(rahmen, offen && !onText && !sucht, () => {
    const p = waehlbar(text)
    if (p) { flushSync(() => waehle(p)); return false }
    setAngehalten(text)
    return true
  })
  const istGesperrt = offen && gesperrt?.nummer === text.trim() ? gesperrt : null
  const falsch = error ?? (istGesperrt ? `${istGesperrt.nummer} ${istGesperrt.kurzname} ist ${sperrText(istGesperrt)}.` : undefined) ?? (offen && angehalten === text ? `„${text.trim()}“ ist kein gewählter Partner: aus der Liste wählen oder das Feld leeren.` : undefined)
  const meldung = falsch ?? (offen ? sucht ? 'Wird gesucht …' : (onText ? `Ohne Stammsatz, nur der Name „${text.trim()}“.` : 'Noch kein Partner gewählt.') : hint)

  return (
    <>
      <Field id={id} label={label} error={falsch} hint={meldung} required={required}
        extra={offen && !istGesperrt && anlegen && !disabled && darf('partner.stamm.anlegen') ? (
          <button type="button" className="tw-link" onClick={() => setNeu(text.trim())}>{`„${text.trim()}“ als ${rolle && rolle !== 'Kunde' ? rolle : 'Interessent'} anlegen`}</button>
        ) : undefined}>
        {/* Anklicken markiert die bisherige Wahl: Tippen ersetzt sie, statt sich daran zu hängen. */}
        <span ref={rahmen} className="tw-auswahl" onFocusCapture={(e) => { if (e.target instanceof HTMLInputElement) e.target.select() }} onBlurCapture={() => { if (offen) uebernimm(text) }}>
          <Auswahlliste id={id} freitext lade={lade} value={anzeige} onChange={(e) => tippe(e.target.value)} onUebernommen={uebernimm} onGefunden={uebernimm} onSucht={meldeSuche} spalten={SPALTEN} disabled={disabled} maxLength={80} placeholder="Nummer, Name oder Ort"
            keineTreffer="Kein Partner gefunden." {...fieldAria(id, falsch, meldung)} />
        </span>
      </Field>
      {neu !== null ? <Schnellanlage name={neu} rolle={rolle ?? 'Kunde'} onAbbruch={() => setNeu(null)} onFertig={(p) => { setNeu(null); waehle(p) }} /> : null}
    </>
  )
}

/** Neuer Partner in drei Angaben, ohne die Seite zu verlassen; Pflicht ist nur der Name. */
export function Schnellanlage({ name: vorgabe, rolle, onAbbruch, onFertig }: { name: string; rolle: Partnerrolle; onAbbruch: () => void; onFertig: (p: Kurz) => void }) {
  const darf = useDarf()
  const [f, setF] = useState({ name: vorgabe, ort: '', telefon: '' })
  const [fehler, setFehler] = useState<Record<string, string>>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const setze = (feld: keyof typeof f) => (e: { target: { value: string } }) => { const wert = e.target.value; setF((x) => ({ ...x, [feld]: wert })); setFehler((x) => ({ ...x, [feld]: '' })) }
  const sichern = async () => {
    if (laeuft) return
    if (!f.name.trim()) { setFehler({ name: 'Der Name fehlt.' }); return }
    setLaeuft(true)
    try {
      onFertig(await anfrage<Partner>('POST', '/api/partner', { ...f, rollen: [rolle] }))
    } catch (e) {
      setLaeuft(false)
      if (e instanceof ApiError && Object.keys(e.fields).length > 0) setFehler(e.fields)
      else setMeldung(fehlertext(e))
    }
  }
  const feld = (name: keyof typeof f, label: string, start = false, hint?: string) => (
    <Field id={`sa-${name}`} label={label} required={name === 'name'} wide={name === 'name'} error={fehler[name] || null} hint={hint}>
      <input id={`sa-${name}`} className="tw-input" value={f[name]} maxLength={80} autoComplete="off" data-startfokus={start || undefined} aria-required={name === 'name' || undefined} onChange={setze(name)} {...fieldAria(`sa-${name}`, fehler[name] || null, hint)} />
    </Field>
  )
  // Neben, nicht in dem Formular der Seite (kein Formular im Formular); das Absenden bleibt trotzdem hier.
  return createPortal(
    <Dialog id="schnellanlage" formular titel={rolle === 'Kunde' ? 'Interessent anlegen' : `${rolle} anlegen`} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); e.stopPropagation(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht angelegt.">{meldung}</MessageStrip> : null}
        <div className="tw-form-grid">
          {feld('name', 'Name')}
          {feld('ort', 'PLZ und Ort', true, 'z. B. 12345 Musterstadt')}
          {darf('partner.ansprechpartner.sehen') ? feld('telefon', 'Telefon') : null}
        </div>
        <Dublettenhinweis anfrage={f} aktion={(d) => (d.gesperrt || (rolle && !d.rollen.some((r) => r.rolle === rolle)) ? null : <button type="button" className="tw-link" onClick={() => onFertig({ nummer: d.nummer, kurzname: d.name })}>Diesen nehmen</button>)} />
        <p className="tw-caption">Die Nummer ist endgültig. Alles Weitere lässt sich am Partner ergänzen, wenn es gebraucht wird.</p>
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Anlegen</button>
        </div>
      </form>
    </Dialog>,
    document.body,
  )
}

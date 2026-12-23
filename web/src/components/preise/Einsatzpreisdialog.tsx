import { useState } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import { sucheArtikelMitVorartikeln, useArtikelZu } from '../../lib/auswahlsuche'
import { formatDate } from '../../lib/datum'
import { einsatzpreisEingabe, einsatzpreisFormular, materialtext, mitDicke, sichereEinsatzpreis, type Einsatzpreis, type EinsatzpreisFormular } from '../../lib/einsatzpreise'
import { mitFehlerfokus } from '../../lib/fokus'
import type { Form, Werkstoff } from '../../lib/material'
import { BASISWAHL, PREISBASIS, type Feldfehler, type Preisbasis } from '../../lib/preise'
import { Auswahlliste } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'

const ARTIKELSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]
const FUER = [{ wert: 'werkstoff', text: 'einen Werkstoff' }, { wert: 'artikel', text: 'einen Artikel' }]

/**
 * Materialpreis anlegen oder berichtigen. `vorlage` ohne `berichtigen`: der nächste Preis desselben Materials; er löst den alten ab seinem Beginn ab. Beim Berichtigen stehen Material und Beginn fest.
 */
export function Einsatzpreisdialog({ vorlage, berichtigen, werkstoffe, formen, onFertig, onAbbruch }: { vorlage: Einsatzpreis | null; berichtigen: boolean; werkstoffe: readonly Werkstoff[]; formen: readonly Form[]; onFertig: (z: Einsatzpreis) => void; onAbbruch: () => void }) {
  const [f, setF] = useState<EinsatzpreisFormular>(() => einsatzpreisFormular(vorlage, berichtigen))
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const artikel = useArtikelZu(f.fuer === 'artikel' ? f.artikel : '')
  const sorten = (werkstoffe.find((w) => w.nummer === f.werkstoff)?.sorten ?? []).filter((s) => !s.gesperrt || s.bezeichnung === f.sorte)
  const setze = (teil: Partial<EinsatzpreisFormular>) => { setF((x) => ({ ...x, ...teil })); setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !(k in teil)))) }
  const sichern = async () => {
    if (laeuft) return
    const { eingabe, fehler: falsch } = einsatzpreisEingabe(f, berichtigen ? (vorlage?.version ?? 0) : 0)
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return }
    setLaeuft(true)
    setMeldung(null)
    try {
      onFertig(await sichereEinsatzpreis(berichtigen ? (vorlage?.id ?? null) : null, eingabe))
    } catch (e) {
      setLaeuft(false)
      const felder = e instanceof ApiError ? e.fields : {}
      mitFehlerfokus(() => setFehler(felder))
      if (Object.keys(felder).length === 0) setMeldung(fehlertext(e))
    }
  }
  const text = (name: 'dickeVon' | 'dickeBis' | 'preismenge' | 'preis' | 'gueltigAb' | 'gueltigBis' | 'bemerkung', label: string, mehr: { type?: string; max?: number; required?: boolean; hint?: string; wide?: boolean; start?: boolean } = {}) => (
    <Field id={`ep-${name}`} label={label} required={mehr.required} error={fehler[name]} hint={mehr.hint} wide={mehr.wide}>
      <input id={`ep-${name}`} className="tw-input" type={mehr.type} inputMode={mehr.type || name === 'bemerkung' ? undefined : 'decimal'} maxLength={mehr.max ?? 20} autoComplete="off" data-startfokus={mehr.start || undefined} aria-required={mehr.required || undefined} value={f[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`ep-${name}`, fehler[name], mehr.hint)} />
    </Field>
  )
  const fest = vorlage !== null
  return (
    <Dialog id="ep" formular titel={berichtigen ? 'Materialpreis berichtigen' : 'Neuer Materialpreis'} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht gesichert.">{meldung}</MessageStrip> : null}
        {fest ? <p>{`${materialtext(vorlage, formen)}${vorlage.bezeichnung ? `, ${vorlage.bezeichnung}` : ''}${berichtigen ? `, gültig ab ${formatDate(vorlage.gueltigAb)}` : ''}`}</p> : null}
        <div className="tw-form-grid">
          {fest ? null : (
            <Field id="ep-fuer" label="Preis für"><Auswahlliste id="ep-fuer" value={f.fuer} eintraege={FUER} onChange={(e) => setze(e.target.value === 'artikel' ? { fuer: 'artikel' } : { fuer: 'werkstoff', einheit: f.einheit === 'STK' ? 'KG' : f.einheit })} /></Field>
          )}
          {fest ? null : f.fuer === 'artikel' ? (
            <Field id="ep-artikel" label="Artikel" required error={fehler.artikel} hint={artikel?.bezeichnung}>
              <Auswahlliste id="ep-artikel" freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} value={f.artikel} maxLength={40} placeholder="Nummer oder Suchwort" keineTreffer="Kein Artikel gefunden." onChange={(e) => setze({ artikel: e.target.value })} {...fieldAria('ep-artikel', fehler.artikel, artikel?.bezeichnung)} />
            </Field>
          ) : (
            <>
              <Field id="ep-werkstoff" label="Werkstoff" required error={fehler.werkstoff}>
                <Auswahlliste id="ep-werkstoff" filter eintraege={werkstoffe.filter((w) => !w.gesperrt).map((w) => ({ wert: w.nummer, text: w.nummer, suche: `${w.bezeichnung} ${w.kurzname ?? ''}` }))} value={f.werkstoff} onChange={(e) => setze({ werkstoff: e.target.value, sorte: '' })} {...fieldAria('ep-werkstoff', fehler.werkstoff)} />
              </Field>
              {sorten.length > 0 ? (
                <Field id="ep-sorte" label="Sorte" error={fehler.sorte}><Auswahlliste id="ep-sorte" leer="alle" eintraege={sorten.map((s) => ({ wert: s.bezeichnung, text: s.bezeichnung }))} value={f.sorte} onChange={(e) => setze({ sorte: e.target.value })} {...fieldAria('ep-sorte', fehler.sorte)} /></Field>
              ) : null}
              <Field id="ep-form" label="Form" error={fehler.form}><Auswahlliste id="ep-form" leer="alle" eintraege={formen.filter((x) => x.form !== 'Teil').map((x) => ({ wert: x.form, text: x.bezeichnung }))} value={f.form} onChange={(e) => setze({ form: e.target.value, ...(mitDicke(e.target.value) ? {} : { dickeVon: '', dickeBis: '' }) })} {...fieldAria('ep-form', fehler.form)} /></Field>
              {mitDicke(f.form) ? <>{text('dickeVon', 'Dicke von mm', { hint: 'leer = jede Dicke' })}{text('dickeBis', 'Dicke bis mm', { hint: 'einschließlich' })}</> : null}
            </>
          )}
          {text('preis', 'Preis in €', { required: true, start: fest })}
          {text('preismenge', 'Preis je', { hint: PREISBASIS[f.einheit] })}
          <Field id="ep-einheit" label="Einheit" error={fehler.einheit}>
            <Auswahlliste id="ep-einheit" value={f.einheit} eintraege={BASISWAHL.filter((b) => b.wert !== 'STK' || f.fuer === 'artikel')} onChange={(e) => setze({ einheit: e.target.value as Preisbasis })} {...fieldAria('ep-einheit', fehler.einheit)} />
          </Field>
          {berichtigen ? null : text('gueltigAb', 'Gültig ab', { type: 'date', required: true })}
          {text('gueltigBis', 'Gültig bis', { type: 'date', hint: 'leer = unbefristet' })}
          {text('bemerkung', 'Bemerkung', { max: 200, wide: true })}
        </div>
        <p className="tw-caption">{berichtigen ? 'Gesicherte Kalkulationen behalten ihren Preis; Entwürfe weisen auf die Änderung hin.' : 'Ab seinem Beginn löst der Preis den bisherigen desselben Materials ab. Läuft er ab, meldet die Kalkulation den fehlenden Preis.'}</p>
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Sichern</button>
        </div>
      </form>
    </Dialog>
  )
}

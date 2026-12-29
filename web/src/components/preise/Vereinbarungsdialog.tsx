import { useState } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import { sucheArtikelMitVorartikeln, useArtikelZu } from '../../lib/auswahlsuche'
import { formatDate, isoDate } from '../../lib/datum'
import { mitFehlerfokus } from '../../lib/fokus'
import { feldwert, parseNumber, zahlmeldung } from '../../lib/format'
import { BASISWAHL, jeEingabe, neueStufe, PREISBASIS, STUFEN_MAX, type Feldfehler, type Preisbasis, type StufeFormular } from '../../lib/preise'
import { createVereinbarung, pruefeVereinbarung, stufenAus, updateVereinbarung, type Vereinbarung, type VereinbarungEingabe } from '../../lib/preispflege'
import { bestaetige } from '../../lib/rueckfrage'
import { Auswahlliste } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'
import { Partnerwahl } from '../partner/Partnerwahl'

const ARTIKELSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]

export interface Vereinbart { nummer: string; gueltigAb: string; hinweise: string[]; wartet: boolean; freigabehinweis: string | null }

/** Was nach dem Anlegen oder Ändern gilt, für die Meldung. */
export const fertigtext = (x: Vereinbart): string =>
  [...(x.wartet ? ['Sie wartet auf die Freigabe durch eine zweite Person; bis dahin gilt der bisherige Preis.']
    : [x.gueltigAb > isoDate(new Date()) ? `Sie wirkt ab ${formatDate(x.gueltigAb)}; bis dahin gilt der bisherige Preis.` : 'Sie wirkt sofort in der Preisauskunft.', ...(x.freigabehinweis ? [x.freigabehinweis] : [])]), ...x.hinweise].join(' ')

/**
 * Preis von Hand vereinbaren, z. B. aus einer Bestellung. Was die Prüfung zu bedenken gibt (Überschneidung, Beginn in der Vergangenheit, Freigabe durch eine zweite Person), fragt vor dem Anlegen nach.
 * Mit `vorlage` steht deren Inhalt schon da: `aendern` ändert sie selbst (nur solange sie nicht gilt), sonst entsteht daneben eine neue.
 */
export function Vereinbarungsdialog({ kunde, vorlage, aendern = false, onFertig, onAbbruch }: { kunde: string; vorlage?: Vereinbarung; aendern?: boolean; onFertig: (x: Vereinbart) => void; onAbbruch: () => void }) {
  const heute = isoDate(new Date())
  const trenner = vorlage?.beleg.lastIndexOf(' ') ?? -1
  const [f, setF] = useState(() => ({
    kunde: vorlage?.kunde ?? kunde, artikel: vorlage?.artikel ?? '', index: vorlage ? (vorlage.index ?? '') : (null as string | null), einheit: (vorlage?.einheit ?? '') as Preisbasis | '', preismenge: vorlage ? feldwert(vorlage.preismenge) : '1',
    gueltigAb: vorlage && (aendern || vorlage.gueltigAb > heute) ? vorlage.gueltigAb : heute, gueltigBis: vorlage?.gueltigBis && (aendern || vorlage.gueltigBis >= heute) ? vorlage.gueltigBis : '',
    belegart: aendern && vorlage && trenner > 0 ? vorlage.beleg.slice(0, trenner) : 'Bestellung', belegnummer: aendern && vorlage ? vorlage.beleg.slice(trenner + 1) : '', bemerkung: aendern ? (vorlage?.bemerkung ?? '') : '',
  }))
  const [stufen, setStufen] = useState<StufeFormular[]>(() => vorlage?.stufen.map((s) => ({ ...neueStufe(), ab: s.abMenge === 0 ? '' : feldwert(s.abMenge), preis: feldwert(s.preis) })) ?? [neueStufe()])
  // Aus einem Angebot: Der Bezug bleibt, auch wenn der Preis sich ändert.
  const fest = aendern && vorlage?.objekt ? vorlage.beleg : null
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const artikel = useArtikelZu(f.artikel)
  const index = f.index ?? artikel?.zeichnungsindex ?? ''
  // Gibt es die Einheit des Artikels als Preiseinheit nicht, rechnet man je Stück.
  const einheit: Preisbasis = f.einheit || BASISWAHL.map((b) => b.wert).find((b) => b === (artikel?.verkaufseinheit ?? artikel?.lagereinheit)) || 'STK'
  const setze = (teil: Partial<typeof f>) => { setF((x) => ({ ...x, ...teil })); setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !(k in teil)))) }
  const setzeStufe = (key: number, teil: Partial<StufeFormular>) => { setStufen((x) => x.map((s) => (s.key === key ? { ...s, ...teil } : s))); setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !k.startsWith('stufe')))) }
  const sichern = async () => {
    if (laeuft) return
    const { stufen: preise, fehler: falsch } = stufenAus(stufen)
    const preismenge = parseNumber(f.preismenge)
    if (Number.isNaN(preismenge)) falsch.preismenge = zahlmeldung(f.preismenge, 'Bitte eine Zahl angeben.')
    if (Object.keys(falsch).length > 0) {
      // Was sonst noch fehlt, gleich mit nennen und nicht erst nach dem nächsten Versuch.
      if (!f.kunde.trim()) falsch.kunde = 'Den Kunden angeben.'
      if (!f.artikel.trim()) falsch.artikel = 'Den Artikel angeben.'
      if (!f.belegart.trim() || !f.belegnummer.trim()) falsch.beleg = 'Den Beleg angeben, aus dem der Preis stammt.'
      mitFehlerfokus(() => setFehler(falsch)); return }
    const t = (x: string) => x.trim() || null
    const eingabe: VereinbarungEingabe = { kunde: t(f.kunde), artikel: t(f.artikel), index: t(index), einheit, preismenge, stufen: preise, gueltigAb: t(f.gueltigAb), gueltigBis: t(f.gueltigBis), belegart: t(f.belegart), belegnummer: t(f.belegnummer), bemerkung: t(f.bemerkung) }
    setLaeuft(true)
    setMeldung(null)
    try {
      const { hinweise, vereinbarung, freigabehinweis } = await pruefeVereinbarung(eingabe)
      const vorlegen = vereinbarung?.wartetAufFreigabe === true
      const fragen = vorlegen && freigabehinweis ? [freigabehinweis, ...hinweise] : hinweise
      if (fragen.length > 0 && !(await bestaetige({ titel: vorlegen ? 'Zur Freigabe vorlegen?' : aendern ? 'Trotzdem ändern?' : 'Trotzdem anlegen?', text: fragen.join(' '), aktion: vorlegen ? 'Vorlegen' : aendern ? 'Ändern' : 'Anlegen', ton: 'normal' }))) { setLaeuft(false); return }
      const e = aendern && vorlage ? await updateVereinbarung(vorlage, eingabe) : await createVereinbarung(eingabe)
      onFertig({ nummer: e.vereinbarung?.nummer ?? '', gueltigAb: f.gueltigAb, hinweise, wartet: e.vereinbarung?.wartetAufFreigabe === true, freigabehinweis: e.freigabehinweis ?? null })
    } catch (e) {
      setLaeuft(false)
      const felder = e instanceof ApiError ? e.fields : {}
      mitFehlerfokus(() => setFehler(felder))
      if (Object.keys(felder).length === 0) setMeldung(fehlertext(e))
    }
  }
  const text = (name: 'gueltigAb' | 'gueltigBis' | 'belegart' | 'belegnummer' | 'bemerkung' | 'preismenge', label: string, mehr: { type?: string; max?: number; required?: boolean; hint?: string; wide?: boolean; error?: string } = {}) => {
    const falsch = mehr.error ?? fehler[name]
    return (
      <Field id={`vb-${name}`} label={label} required={mehr.required} error={falsch} hint={mehr.hint} wide={mehr.wide}>
        <input id={`vb-${name}`} className="tw-input" type={mehr.type} maxLength={mehr.max ?? 40} autoComplete="off" aria-required={mehr.required || undefined} value={f[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`vb-${name}`, falsch, mehr.hint)} />
      </Field>
    )
  }
  // Der Server meldet die Staffel als Ganzes, dann sind alle Felder gemeint.
  const einzeln = Object.keys(fehler).some((k) => /^stufe\d/.test(k))
  const stufeFalsch = (n: number, feld: 'ab' | 'preis') => (fehler[`stufe${n}.${feld}`] || (fehler.stufen && !einzeln) ? true : undefined)
  const mitIndex = artikel !== null && (artikel.zeichnungsteil || artikel.indizes.length > 0)
  return (
    <Dialog id="vb-neu" formular titel={!vorlage ? 'Preis vereinbaren' : aendern ? `${vorlage.nummer} ändern` : 'Neuen Preis vereinbaren'} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title={aendern ? 'Nicht geändert.' : 'Nicht angelegt.'}>{meldung}</MessageStrip> : null}
        <div className="tw-form-grid">
          <Partnerwahl id="vb-kunde" label="Kunde" rolle="Kunde" anlegen={false} required value={f.kunde} onChange={(k) => setze({ kunde: k })} error={fehler.kunde} />
          <Field id="vb-artikel" label="Artikel" required error={fehler.artikel} hint={artikel?.bezeichnung}>
            <Auswahlliste id="vb-artikel" freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} value={f.artikel} maxLength={40} placeholder="Nummer oder Suchwort" keineTreffer="Kein Artikel gefunden." onChange={(e) => setze({ artikel: e.target.value, index: null, einheit: '' })} {...fieldAria('vb-artikel', fehler.artikel, artikel?.bezeichnung)} />
          </Field>
          {mitIndex ? (
            <Field id="vb-index" label="Index" error={fehler.index} hint="Der Preis gilt nur für diesen Stand der Zeichnung.">
              <Auswahlliste id="vb-index" leer="ohne" value={index} onChange={(e) => setze({ index: e.target.value })} eintraege={artikel.indizes.map((i) => ({ wert: i.index, text: i.index }))} {...fieldAria('vb-index', fehler.index, 'h')} />
            </Field>
          ) : null}
          <Field id="vb-einheit" label="Einheit" error={fehler.einheit}>
            <Auswahlliste id="vb-einheit" value={einheit} onChange={(e) => setze({ einheit: e.target.value as Preisbasis })} eintraege={BASISWAHL} {...fieldAria('vb-einheit', fehler.einheit)} />
          </Field>
          {text('preismenge', 'Preis je', { max: 8, hint: PREISBASIS[einheit] })}
        </div>
        <div role="group" aria-label="Preise">
          <p className="tw-label">Preis{jeEingabe(f.preismenge, einheit) === PREISBASIS[einheit] ? '' : ` je ${jeEingabe(f.preismenge, einheit)}`}, je Stufe für die ganze Menge</p>
          <div className="tw-fl-staffel">
            {stufen.map((s, n) => (
              <div key={s.key} className="tw-form-row">
                <label className="tw-fl-ab">ab{' '}<input className="tw-input-cell tw-input-end tw-input-xs" inputMode="decimal" autoComplete="off" aria-label={`Stufe ${n + 1} ab Menge`} placeholder={n === 0 ? '0' : undefined} aria-invalid={stufeFalsch(n, 'ab')} value={s.ab} onChange={(e) => setzeStufe(s.key, { ab: e.target.value })} />{` ${PREISBASIS[einheit]}`}</label>
                <span className="tw-vk-stufenpreis"><input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" aria-label={`Preis Stufe ${n + 1}`} aria-invalid={stufeFalsch(n, 'preis')} value={s.preis} onChange={(e) => setzeStufe(s.key, { preis: e.target.value })} /></span>
                {n > 0 ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Stufe ${n + 1} entfernen`} onClick={() => setStufen((x) => x.filter((y) => y.key !== s.key))}>×</button> : null}
              </div>
            ))}
          </div>
          {fehler.stufen ? <p className="tw-msg tw-msg-error" role="alert">{fehler.stufen}</p> : <p className="tw-caption">Unter der ersten Menge gilt die Vereinbarung nicht.</p>}
          {stufen.length < STUFEN_MAX ? <button type="button" className="tw-link" onClick={() => setStufen((x) => [...x, neueStufe()])}>Stufe hinzufügen</button> : null}
        </div>
        <div className="tw-form-grid">
          {text('gueltigAb', 'Gültig ab', { type: 'date', required: true, hint: 'Tag des Bestelleingangs zählt' })}
          {text('gueltigBis', 'Gültig bis', { type: 'date', hint: 'leer = unbefristet' })}
          {fest ? null : text('belegart', 'Vereinbart in', { required: true, error: fehler.beleg })}
          {fest ? null : text('belegnummer', 'Nummer', { required: true, error: fehler.beleg })}
          {text('bemerkung', 'Bemerkung', { max: 200, wide: true, hint: 'Warum dieser Preis? Wer ihn freigibt, liest es mit.' })}
        </div>
        {fest ? <p className="tw-caption">Vereinbart in {fest}</p> : null}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>{aendern ? 'Sichern' : 'Anlegen'}</button>
        </div>
      </form>
    </Dialog>
  )
}

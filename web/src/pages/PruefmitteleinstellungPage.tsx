import { useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Dialog } from '../components/Dialog'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Planfelder } from '../components/pruefmittel/Planfelder'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { feldwert, parseNumber } from '../lib/format'
import { mitFehlerfokus } from '../lib/fokus'
import { KLASSE, LEERER_PLAN, WEG, aenderePruefmitteleinstellung, auswahl, getPruefmitteleinstellung, getTypen, grenztext, messbereich, pflegeTyp, planAus, planZuEingabe, type Einstellung, type Typ } from '../lib/pruefmittel'
import { useUngesichert } from '../lib/ungesichert'

const KLASSEN = auswahl(KLASSE)
const WEGE = auswahl(WEG, ['Keiner'])
const LEER: Typ = { schluessel: '', version: 0, abWerk: false, bezeichnung: '', messgroesse: '', klasse: 'Ueberwacht', weg: 'Intern', intervallMonate: 12, einheit: 'mm', messbereichVon: null, messbereichBis: null, aufloesung: null, fehlergrenzeFest: null, fehlergrenzeJeLaenge: null, vorEinsatz: null, richtlinie: null, gesperrt: false, plan: planZuEingabe(LEERER_PLAN, {}) }
/** „Prüfstift ⌀“ → „E_PRUEFSTIFT“; eigene Typen tragen den Vorsatz, damit spätere mitgelieferte nie zusammenfallen. */
const schluesselAus = (text: string) => `E_${text.toUpperCase().replace(/Ä/g, 'AE').replace(/Ö/g, 'OE').replace(/Ü/g, 'UE').replace(/ß|ẞ/g, 'SS').replace(/[^A-Z0-9]+/g, '_').replace(/^_+|_+$/g, '').slice(0, 30)}`
const ganz = (text: string): number | null => { const n = parseNumber(text); return Number.isInteger(n) ? n : null }

/** Prüfmittel einstellen (OPM1): Vorlauf der Erinnerung, Tage zum Übersteuern und die Typen mit ihren Vorgaben. */
export function PruefmitteleinstellungPage() {
  const pflegen = useDarf()('pruefmittel.einstellung.aendern')
  const [alt, setAlt] = useState<Einstellung | null>(null)
  const [typen, setTypen] = useState<readonly Typ[]>([])
  const [form, setForm] = useState({ vorlaufTage: '', uebersteuernTage: '' })
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [offen, setOffen] = useState<Typ | null>(null)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text?: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const uebernimm = (e: Einstellung) => { setAlt(e); setForm({ vorlaufTage: feldwert(e.vorlaufTage), uebersteuernTage: feldwert(e.uebersteuernTage) }) }
  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getPruefmitteleinstellung(ctrl.signal), getTypen(ctrl.signal)]).then(([e, t]) => { uebernimm(e); setTypen(t) }, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Einstellungen nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [])
  const geaendert = alt !== null && (form.vorlaufTage !== feldwert(alt.vorlaufTage) || form.uebersteuernTage !== feldwert(alt.uebersteuernTage))
  useUngesichert(geaendert)
  const sichern = async () => {
    if (!alt || laeuft) return
    setLaeuft(true)
    try {
      uebernimm(await aenderePruefmitteleinstellung({ version: alt.version, vorlaufTage: ganz(form.vorlaufTage), uebersteuernTage: ganz(form.uebersteuernTage) }))
      setFehler({})
      setMeldung({ tone: 'positive', title: 'Einstellungen gesichert.' })
    } catch (e) {
      setFehler(e instanceof ApiError ? e.fields : {})
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e) })
    }
    setLaeuft(false)
  }
  const tage = (feld: 'vorlaufTage' | 'uebersteuernTage', label: string, hint: string) => (
    <Field id={`opm-${feld}`} label={label} unit="Tage" number short error={fehler[feld]} hint={hint}>
      <input id={`opm-${feld}`} className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" maxLength={3} readOnly={!pflegen || laeuft} value={form[feld]} onChange={(e) => { const w = e.target.value; setForm((f) => ({ ...f, [feld]: w })); setFehler({}) }} {...fieldAria(`opm-${feld}`, fehler[feld], hint)} />
    </Field>
  )
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main"><h1 className="tw-objhead-title">Prüfmittel einstellen</h1><p className="tw-objhead-sub">Fristen und Vorgaben je Typ</p></div>
        {meldung ? <div className="tw-objhead-meldung"><MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip></div> : null}
      </header>
      <div className="tw-listbody">
        <Card title="Fristen" id="card-opm-fristen" actions={pflegen ? <button type="submit" form="opm-fristen" className="tw-btn tw-btn-emphasized" disabled={!geaendert || laeuft}>Sichern</button> : undefined}>
          <form id="opm-fristen" className="tw-form" aria-label="Fristen" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
            <div className="tw-form-grid">
              {tage('vorlaufTage', 'Erinnern', 'So lange vorher gilt ein Prüfmittel als bald fällig, und die Aufgabe entsteht')}
              {tage('uebersteuernTage', 'Übersteuern höchstens', `So lange darf ein überfälliges mit Grund weiter benutzt werden; 0 heißt nie, höchstens ${alt?.uebersteuernMax ?? 14}`)}
            </div>
          </form>
        </Card>
        <Card title="Typen" id="card-opm-typen" actions={pflegen ? <button type="button" className="tw-btn" onClick={() => setOffen(LEER)}>Typ hinzufügen</button> : undefined}>
          <p className="tw-caption tw-card-note">Mitgelieferte Werte sind Richtwerte. Der Betrieb legt fest, was für ihn gilt; vorhandene Prüfmittel behalten ihre Werte.</p>
          <div className="tw-tabelle-region">
            <table className="tw-table tw-fa-liste" aria-labelledby="card-opm-typen">
              <thead><tr><th scope="col">Typ</th><th scope="col">Wofür</th><th scope="col">Messbereich</th><th scope="col">Erlaubt</th><th scope="col">Kalibrierung</th><th scope="col">Stand</th>{pflegen ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}</tr></thead>
              <tbody>
                {typen.map((t) => (
                  <tr key={t.schluessel}>
                    <th scope="row" className="tw-cell-wrap">{t.bezeichnung}<span className="tw-caption tw-vo-unten">{t.messgroesse}</span></th>
                    <td className="tw-cell-wrap">{KLASSE[t.klasse]}</td><td className="tw-nowrap">{messbereich(t) || '–'}</td><td className="tw-nowrap">{grenztext(t) || '–'}</td>
                    <td className="tw-cell-wrap">{t.klasse === 'Hilfsmittel' ? '–' : `${WEG[t.weg]}, alle ${t.intervallMonate ?? '?'} Monate`}</td>
                    <td>{t.gesperrt ? <StatusBadge tone="neutral">gesperrt</StatusBadge> : t.version === 0 ? 'Richtwert' : 'eigene Vorgabe'}</td>
                    {pflegen ? <td className="tw-end"><button type="button" className="tw-btn tw-btn-transparent" aria-label={`${t.bezeichnung} ändern`} onClick={() => setOffen(t)}>Ändern …</button></td> : null}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      </div>
      {offen ? <Typdialog key={offen.schluessel} t={offen} vergeben={typen} einheiten={alt?.einheiten ?? []} onAbbruch={() => setOffen(null)} onFertig={(neu, name) => { setTypen(neu); setOffen(null); setMeldung({ tone: 'positive', title: `„${name}“ gesichert.` }) }} /> : null}
    </div>
  )
}

const ZAHLEN = ['intervallMonate', 'messbereichVon', 'messbereichBis', 'aufloesung', 'fehlergrenzeFest', 'fehlergrenzeJeLaenge'] as const
function Typdialog({ t, vergeben, einheiten, onFertig, onAbbruch }: { t: Typ; vergeben: readonly Typ[]; einheiten: readonly string[]; onFertig: (typen: Typ[], name: string) => void; onAbbruch: () => void }) {
  const [form, setForm] = useState(() => ({ bezeichnung: t.bezeichnung, messgroesse: t.messgroesse, klasse: t.klasse as string, weg: t.weg === 'Keiner' ? 'Intern' : t.weg as string, einheit: t.einheit ?? '', vorEinsatz: t.vorEinsatz ?? '', richtlinie: t.richtlinie ?? '', gesperrt: t.gesperrt, plan: planAus(t.plan), ...(Object.fromEntries(ZAHLEN.map((k) => [k, feldwert(t[k])])) as Record<(typeof ZAHLEN)[number], string>) }))
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [laeuft, setLaeuft] = useState(false)
  type Textfeld = Exclude<keyof typeof form, 'gesperrt' | 'plan'>
  const setze = (feld: Textfeld) => (e: { target: { value: string } }) => { const w = e.target.value; setForm((f) => ({ ...f, [feld]: w })); setFehler({}) }
  const sichern = async () => {
    if (laeuft) return
    const falsch: Record<string, string> = Object.fromEntries(ZAHLEN.filter((k) => form[k].trim() && Number.isNaN(parseNumber(form[k]))).map((k) => [k, 'Bitte eine Zahl.']))
    if (form.intervallMonate.trim() && ganz(form.intervallMonate) === null) falsch.intervallMonate = 'Bitte eine ganze Zahl.'
    const plan = planZuEingabe(form.plan, falsch)
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return }
    let schluessel = t.schluessel
    if (!schluessel) for (let n = 1; !schluessel || vergeben.some((x) => x.schluessel === schluessel); n++) schluessel = schluesselAus(form.bezeichnung) + (n > 1 ? `_${n}` : '')
    setLaeuft(true)
    try {
      onFertig(await pflegeTyp(schluessel, { ...form, ...Object.fromEntries(ZAHLEN.map((k) => [k, form[k].trim() ? parseNumber(form[k]) : null])), einheit: form.einheit || null, plan, version: t.version }), form.bezeichnung.trim())
    } catch (e) { mitFehlerfokus(() => setFehler(e instanceof ApiError && Object.keys(e.fields).length > 0 ? e.fields : { alles: fehlertext(e) })); setLaeuft(false) }
  }
  const feld = (name: Textfeld, label: string, x: { unit?: string; required?: boolean; max?: number; wide?: boolean } = {}) => (
    <Field id={`opm-t-${name}`} label={label} error={fehler[name]} required={x.required} wide={x.wide} number={x.unit !== undefined} unit={x.unit || undefined}>
      <input id={`opm-t-${name}`} className={x.unit === undefined ? 'tw-input' : 'tw-input tw-input-end'} data-startfokus={name === 'bezeichnung' || undefined} inputMode={x.unit === undefined ? undefined : 'decimal'} autoComplete="off" maxLength={x.max ?? 80} aria-required={x.required || undefined} value={form[name]} onChange={setze(name)} {...fieldAria(`opm-t-${name}`, fehler[name])} />
    </Field>
  )
  const wahl = (name: Textfeld, label: string, eintraege: readonly { wert: string; text: string }[], leer?: string) => (
    <Field id={`opm-t-${name}`} label={label} error={fehler[name]}><Auswahlliste id={`opm-t-${name}`} leer={leer} value={form[name]} eintraege={eintraege} onChange={setze(name)} {...fieldAria(`opm-t-${name}`, fehler[name])} /></Field>
  )
  const einheit = form.einheit
  return (
    <Dialog id="opm-typ" titel={t.schluessel ? `${t.bezeichnung} ändern` : 'Typ hinzufügen'} onAbbruch={onAbbruch} formular>
      {fehler.alles ?? fehler.schluessel ? <MessageStrip tone="negative" title="Nicht gesichert.">{fehler.alles ?? fehler.schluessel}</MessageStrip> : null}
      <form className="tw-form tw-pm-typ" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        <div className="tw-form-grid">
          {feld('bezeichnung', 'Bezeichnung', { required: true })}{feld('messgroesse', 'Was es misst', { required: true })}
          {wahl('klasse', 'Wofür', KLASSEN)}{wahl('einheit', 'Einheit', einheiten.map((x) => ({ wert: x, text: x })), '–')}
          {form.klasse === 'Hilfsmittel' ? null : <>{wahl('weg', 'Kalibrierung', WEGE)}{feld('intervallMonate', 'Alle', { unit: 'Monate', required: true, max: 3 })}</>}
          {feld('messbereichVon', 'Messbereich von', { unit: einheit })}{feld('messbereichBis', 'Messbereich bis', { unit: einheit })}
          {feld('aufloesung', 'Ablesbar auf', { unit: einheit })}{feld('fehlergrenzeFest', 'Erlaubte Abweichung ±', { unit: einheit })}
          {feld('fehlergrenzeJeLaenge', 'dazu je Einheit der Länge', { unit: '' })}{feld('richtlinie', 'Richtlinie')}
          {feld('vorEinsatz', 'Vor jedem Benutzen prüfen', { wide: true, max: 300 })}
        </div>
        {form.klasse === 'Hilfsmittel' ? null : <Planfelder id="opm-t" plan={form.plan} einheit={einheit} fehler={fehler} normaltypen={vergeben.filter((x) => x.klasse === 'Normal')} setPlan={(f) => { setForm((alt) => ({ ...alt, plan: f(alt.plan) })); setFehler({}) }} hinweis="Vorschlag für neue Prüfmittel. Bei einem anderen Messbereich wandern die Messpunkte mit." />}
        <label className="tw-check"><input type="checkbox" checked={form.gesperrt} onChange={(e) => { const w = e.target.checked; setForm((f) => ({ ...f, gesperrt: w })) }} /> Nicht mehr zur Wahl stellen</label>
        <div className="tw-frage-aktionen"><button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button><button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Sichern</button></div>
      </form>
    </Dialog>
  )
}

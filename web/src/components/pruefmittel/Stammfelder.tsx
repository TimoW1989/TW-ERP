import { useEffect, useState } from 'react'
import { getArbeitsplaetze, type Arbeitsplatz } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import { KLASSE, WEG, auswahl, ausserHaus, belegtePunkte, mitPunkten, mitTyp, punktvorschlag, type Pruefmittel, type Stammfeld, type Stammform, type Typ } from '../../lib/pruefmittel'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { Kundenname } from '../partner/Kundenname'
import { Partnermarke } from '../partner/Partnermarke'
import { Planfelder } from './Planfelder'

const PLATZSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }]
const EIGENTUM = [{ wert: 'Eigen', text: 'Eigen' }, { wert: 'Kunde', text: 'Kunde' }, { wert: 'Mitarbeiter', text: 'Mitarbeiter' }]
const KLASSEN = auswahl(KLASSE)
const WEGE = auswahl(WEG, ['Keiner'])
const PLANFEHLER = /^(punkt\d+|messpunkte|normale|regel|messunsicherheit|temperatur(Von|Bis)|feuchteBis)$/
interface Angaben { hint?: string; required?: boolean; max?: number; wide?: boolean; /** Zahlenfeld; '' = ohne Einheit. */ unit?: string; typ?: string; mono?: boolean }

/** Stamm und Plan eines Prüfmittels. Mit dem Typ sind Messbereich, Fehlergrenze und Intervall vorbelegt. */
export function Stammfelder({ form, setForm, fehler, setFehler, typen, einheiten, p }: {
  form: Stammform
  setForm: (f: (alt: Stammform) => Stammform) => void
  fehler: Readonly<Partial<Record<string, string>>>
  setFehler: (f: (alt: Readonly<Partial<Record<string, string>>>) => Readonly<Partial<Record<string, string>>>) => void
  typen: readonly Typ[]
  einheiten: readonly string[]
  /** null beim Anlegen. */
  p: Pruefmittel | null
}) {
  const darf = useDarf()
  const klasseFest = p !== null && !darf('pruefmittel.pruefmittel.freigeben')
  const [plaetze, setPlaetze] = useState<Arbeitsplatz[]>([])
  useEffect(() => {
    const ctrl = new AbortController()
    getArbeitsplaetze(ctrl.signal).then(setPlaetze, () => undefined)
    return () => ctrl.abort()
  }, [])
  /** Anderer Messbereich, andere Messpunkte. Einem vorhandenen Prüfmittel ohne Punkte schreibt niemand ungefragt welche hinein. */
  const nachziehen = (f: Stammform, neu: Stammform) => ((f.messbereichVon === neu.messbereichVon && f.messbereichBis === neu.messbereichBis) || (p !== null && f.plan.punkte.length === 0) ? neu : mitPunkten(f, neu, typen.find((t) => t.schluessel === f.typ)))
  const setze = (feld: Stammfeld) => (e: { target: { value: string } }) => { const w = e.target.value; setForm((f) => nachziehen(f, { ...f, [feld]: w })); setFehler((f) => ({ ...f, [feld]: undefined })) }
  const waehleTyp = (e: { target: { value: string } }) => {
    const wert = e.target.value
    const neu = typen.find((t) => t.schluessel === wert)
    setForm((f) => {
      const mit = mitTyp(f, neu, typen.find((t) => t.schluessel === f.typ))
      // Wer die Klasse nicht ändern darf, bekommt sie auch nicht über den Typ.
      return klasseFest ? { ...mit, klasse: f.klasse } : mit
    })
    setFehler(() => ({}))
  }
  const feld = (name: Stammfeld, label: string, x: Angaben = {}) => {
    const zahl = x.unit !== undefined
    return (
      <Field id={`pm-${name}`} label={label} error={fehler[name]} hint={x.hint} required={x.required} wide={x.wide} number={zahl} unit={x.unit || undefined}>
        <input id={`pm-${name}`} className={['tw-input', zahl ? 'tw-input-end' : '', x.mono ? 'tw-mono' : ''].filter(Boolean).join(' ')} type={x.typ} inputMode={zahl ? 'decimal' : undefined} maxLength={x.max ?? 80} autoComplete="off" aria-required={x.required || undefined} value={form[name]} onChange={setze(name)} {...fieldAria(`pm-${name}`, fehler[name], x.hint)} />
      </Field>
    )
  }
  const hilfsmittel = form.klasse === 'Hilfsmittel'
  const einheit = form.einheit
  const typ = typen.find((t) => t.schluessel === form.typ)
  const vorschlag = punktvorschlag(typ, form.messbereichVon, form.messbereichBis)
  const imHaus = form.weg === 'Intern' || form.weg === 'NurZwischenpruefung'
  const platz = plaetze.find((x) => x.nummer === form.arbeitsplatz)
  return (
    <>
      <Card title="Prüfmittel" id="card-pm-grund">
        <div className="tw-form-grid">
          <Field id="pm-typ" label="Typ" required error={fehler.typ} hint={typ?.messgroesse ? `Misst: ${typ.messgroesse}` : 'Belegt Messbereich, Fehlergrenze und Intervall vor'}>
            <Auswahlliste id="pm-typ" filter leer={form.typ ? undefined : 'Bitte wählen'} keineTreffer="Keinen Typ gefunden." aria-required="true" value={form.typ} onChange={waehleTyp}
              eintraege={typen.filter((t) => !t.gesperrt || t.schluessel === form.typ).map((t) => ({ wert: t.schluessel, text: t.bezeichnung, suche: t.messgroesse }))} {...fieldAria('pm-typ', fehler.typ, 'hint')} />
          </Field>
          {feld('seriennummer', 'Seriennummer', { mono: true, hint: 'Steht auf dem Gerät' })}
          {feld('bezeichnung', 'Bezeichnung', { required: true, max: 120, wide: true })}
          {feld('hersteller', 'Hersteller')}
          {feld('modell', 'Modell')}
          <Field id="pm-klasse" label="Wofür" required error={fehler.klasse} hint={klasseFest ? 'Ändern darf es, wer Prüfmittel freigibt' : hilfsmittel ? 'Keine Frist; das Etikett sagt „nicht für Abnahme“' : undefined}>
            <Auswahlliste id="pm-klasse" disabled={klasseFest} aria-required="true" value={form.klasse} onChange={setze('klasse')} eintraege={KLASSEN} {...fieldAria('pm-klasse', fehler.klasse, klasseFest || hilfsmittel ? 'hint' : undefined)} />
          </Field>
        </div>
      </Card>
      <Card title="Messbereich und Fehlergrenze" id="card-pm-mass">
        <div className="tw-form-grid">
          {feld('messbereichVon', 'Messbereich von', { unit: einheit, max: 15 })}
          {feld('messbereichBis', 'Messbereich bis', { unit: einheit, max: 15 })}
          <Field id="pm-einheit" label="Einheit" error={fehler.einheit}><Auswahlliste id="pm-einheit" leer="–" value={form.einheit} onChange={setze('einheit')} eintraege={einheiten.map((x) => ({ wert: x, text: x }))} {...fieldAria('pm-einheit', fehler.einheit)} /></Field>
          {feld('aufloesung', 'Ablesbar auf', { unit: einheit, max: 15 })}
          {feld('fehlergrenzeFest', 'Erlaubte Abweichung ±', { unit: einheit, max: 15, hint: typ && (typ.fehlergrenzeFest !== null) && typ.version === 0 ? 'Richtwert, bitte mit dem Datenblatt vergleichen' : undefined })}
          {feld('fehlergrenzeJeLaenge', 'dazu je Einheit der Länge', { unit: '', max: 15, hint: 'Nur bei Angaben wie 0,02 mm + 0,0005 · L' })}
          {feld('einschraenkung', 'Einschränkung', { wide: true, hint: 'z. B. „nur 0–100 mm“; steht auf dem Etikett' })}
        </div>
      </Card>
      {hilfsmittel ? null : (
        <Card title="Kalibrierung" id="card-pm-plan">
          <div className="tw-form-grid">
            <Field id="pm-weg" label="Wo" required error={fehler.weg}><Auswahlliste id="pm-weg" aria-required="true" value={form.weg} onChange={setze('weg')} eintraege={WEGE} {...fieldAria('pm-weg', fehler.weg)} /></Field>
            {feld('intervallMonate', 'Alle', { unit: 'Monate', required: !p?.umgezogen || p.intervallMonate !== null, max: 3, hint: 'Fällig ist es am Ende des Monats' })}
            {ausserHaus(form.weg) ? feld('labor', 'Labor oder Hersteller', { wide: true }) : null}
          </div>
          <Planfelder id="pm" plan={form.plan} einheit={einheit} fehler={fehler} normaltypen={typen.filter((t) => t.klasse === 'Normal')}
            setPlan={(f) => { setForm((alt) => ({ ...alt, plan: f(alt.plan) })); setFehler((alt) => Object.fromEntries(Object.entries(alt).filter(([k]) => !PLANFEHLER.test(k)))) }}
            vorschlag={belegtePunkte(form.plan).length === 0 ? vorschlag.length : 0} onVorschlag={() => setForm((alt) => ({ ...alt, plan: { ...alt.plan, punkte: vorschlag } }))}
            hinweis={imHaus ? 'Für das Messprotokoll (PM11). Ohne eigene Grenze gilt die erlaubte Abweichung von oben.' : 'Nur nötig, wenn zwischendurch auch im Haus geprüft wird.'} />
        </Card>
      )}
      <Card title="Ort und Eigentum" id="card-pm-ort">
        <div className="tw-form-grid">
          {darf('ressourcen.arbeitsplatz.sehen') ? (
            <Field id="pm-arbeitsplatz" label="Arbeitsplatz" error={fehler.arbeitsplatz} hint={platz ? platz.bezeichnung : 'Nur wenn es fest dort liegt'}>
              <Auswahlliste id="pm-arbeitsplatz" filter leer="Keiner" keineTreffer="Kein Arbeitsplatz gefunden." value={form.arbeitsplatz} onChange={setze('arbeitsplatz')} spalten={PLATZSPALTEN}
                eintraege={plaetze.map((x) => ({ wert: x.nummer, text: `${x.nummer} · ${x.bezeichnung}`, zellen: [x.nummer, x.bezeichnung] }))} {...fieldAria('pm-arbeitsplatz', fehler.arbeitsplatz, 'hint')} />
            </Field>
          ) : null}
          {feld('standort', 'Lagerort', { hint: 'z. B. Messraum, Schublade 3' })}
          <Field id="pm-eigentum" label="Gehört" error={fehler.eigentum}><Auswahlliste id="pm-eigentum" value={form.eigentum} onChange={setze('eigentum')} eintraege={EIGENTUM} {...fieldAria('pm-eigentum', fehler.eigentum)} /></Field>
          {form.eigentum === 'Kunde' ? (
            <Field id="pm-kunde" label="Kunde" required error={fehler.kunde} extra={<Partnermarke nummer={form.partner} text={form.kunde} />}>
              <Kundenname id="pm-kunde" value={form.kunde} maxLength={80} aria-required="true" onChange={(e, partner) => { setze('kunde')(e); setForm((f) => ({ ...f, partner: partner ?? '' })) }} {...fieldAria('pm-kunde', fehler.kunde)} />
            </Field>
          ) : null}
          {form.eigentum === 'Mitarbeiter' ? feld('mitarbeiter', 'Mitarbeiter', { required: true }) : null}
          {form.eigentum === 'Eigen' ? null : feld('fremdkennzeichnung', 'Kennzeichnung des Eigentümers', { mono: true })}
          {feld('angeschafftAm', 'Angeschafft am', { typ: 'date' })}
          {darf('pruefmittel.kosten.sehen') ? feld('anschaffungswertEuro', 'Anschaffungswert', { unit: '€', max: 15 }) : null}
          {feld('bemerkung', 'Bemerkung', { max: 500, wide: true })}
        </div>
      </Card>
    </>
  )
}

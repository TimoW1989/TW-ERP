import type { ReactNode } from 'react'
import { useDarf } from '../../lib/berechtigungen'
import { STANDGROESSE, mass, mitKlasse, stueck, type Feldfehler, type Klasse, type Komponente, type Komponentenfeld, type Komponentenform, type Lagerort } from '../../lib/werkzeuge'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { Kundenname } from '../partner/Kundenname'
import { Partnermarke } from '../partner/Partnermarke'

interface Angaben { hint?: string; required?: boolean; max?: number; wide?: boolean; /** Zahlenfeld; '' = ohne Einheit. */ unit?: string; mono?: boolean; extra?: ReactNode }

/** Stamm einer Werkzeugkomponente: Die Klasse bestimmt, welche Merkmale gefragt werden. */
export function Komponentenfelder({ form, setForm, fehler, setFehler, klassen, orte, k }: {
  form: Komponentenform
  setForm: (f: (alt: Komponentenform) => Komponentenform) => void
  fehler: Feldfehler
  setFehler: (f: (alt: Feldfehler) => Feldfehler) => void
  klassen: readonly Klasse[]
  /** Beim Anlegen: Plätze für den ersten Bestand; null = nicht fragen. */
  orte: readonly Lagerort[] | null
  /** null beim Anlegen. */
  k: Komponente | null
}) {
  const darf = useDarf()
  const klasse = klassen.find((x) => x.schluessel === form.klasse)
  const setze = (feld: Komponentenfeld) => (e: { target: { value: string } }) => { const w = e.target.value; setForm((f) => ({ ...f, [feld]: w })); setFehler((f) => ({ ...f, [feld]: undefined })) }
  const feld = (name: Komponentenfeld, label: string, x: Angaben = {}) => {
    const zahl = x.unit !== undefined
    return (
      <Field id={`wz-${name}`} label={label} error={fehler[name]} hint={x.hint} required={x.required} wide={x.wide} number={zahl} unit={x.unit || undefined} extra={x.extra}>
        <input id={`wz-${name}`} className={['tw-input', zahl ? 'tw-input-end' : '', x.mono ? 'tw-mono' : ''].filter(Boolean).join(' ')} inputMode={zahl ? 'decimal' : undefined} maxLength={x.max ?? (zahl ? 15 : 80)} autoComplete="off" aria-required={x.required || undefined} value={form[name]} onChange={setze(name)} {...fieldAria(`wz-${name}`, fehler[name], x.hint)} />
      </Field>
    )
  }
  const art = klasse?.standgroessenart ? STANDGROESSE[klasse.standgroessenart] : null
  const vorschlag = k?.meldebestandVorschlag
  const schneidet = klasse !== undefined && klasse.standgroessenart !== null
  return (
    <>
      <Card title="Werkzeug" id="card-wz-grund">
        <div className="tw-form-grid">
          <Field id="wz-klasse" label="Klasse" required error={fehler.klasse} hint={klasse ? undefined : 'Bestimmt, welche Maße gefragt werden'}>
            <Auswahlliste id="wz-klasse" filter leer={form.klasse ? undefined : 'Bitte wählen'} keineTreffer="Keine Klasse gefunden." aria-required="true" value={form.klasse}
              onChange={(e) => { const wert = e.target.value; const neu = klassen.find((x) => x.schluessel === wert); setForm((f) => mitKlasse(f, neu, klassen.find((x) => x.schluessel === f.klasse))); setFehler(() => ({})) }}
              eintraege={klassen.filter((x) => !x.gesperrt || x.schluessel === form.klasse).map((x) => ({ wert: x.schluessel, text: x.bezeichnung }))} {...fieldAria('wz-klasse', fehler.klasse, klasse ? undefined : 'hint')} />
          </Field>
          {feld('bezeichnung', 'Bezeichnung', { required: true, max: 200, hint: 'Die Maße stehen von selbst dabei' })}
          {(klasse?.merkmale ?? []).map((m) => {
            const name = `merkmale.${m.kuerzel}`
            const id = `wz-m-${m.kuerzel}`
            return (
              <Field key={m.kuerzel} id={id} label={m.bezeichnung} error={fehler[name]} hint={`Im Katalog: ${m.kuerzel}`} number={!m.istText} unit={m.einheit ?? undefined}>
                <input id={id} className={m.istText ? 'tw-input' : 'tw-input tw-input-end'} inputMode={m.istText ? undefined : 'decimal'} maxLength={m.istText ? 60 : 15} autoComplete="off" value={form.merkmale[m.kuerzel] ?? ''}
                  onChange={(e) => { const w = e.target.value; setForm((f) => ({ ...f, merkmale: { ...f.merkmale, [m.kuerzel]: w } })); setFehler((f) => ({ ...f, [name]: undefined })) }} {...fieldAria(id, fehler[name], 'hint')} />
              </Field>
            )
          })}
          {schneidet || form.schneiden || form.schneidstoff ? <>{feld('schneiden', 'Schneiden', { unit: '', max: 3 })}{feld('schneidstoff', 'Schneidstoff', { max: 40, hint: 'z. B. VHM TiAlN, HSS-E' })}</> : null}
        </div>
      </Card>
      <Card title="Einkauf" id="card-wz-einkauf">
        <div className="tw-form-grid">
          {feld('hersteller', 'Hersteller')}
          {feld('bestellnummer', 'Bestellnummer', { mono: true })}
          {darf('werkzeuge.preis.sehen') ? <Field id="wz-lieferant" label="Lieferant" error={fehler.lieferant} hint="Darunter sammelt WZ51 die Bestellvorschläge" extra={<Partnermarke nummer={form.partner} text={form.lieferant} />}>
            <Kundenname id="wz-lieferant" rolle="Lieferant" value={form.lieferant} maxLength={80} onChange={(e, partner) => { setze('lieferant')(e); setForm((f) => ({ ...f, partner: partner ?? '' })) }} {...fieldAria('wz-lieferant', fehler.lieferant, 'hint')} />
          </Field> : null}
          {darf('werkzeuge.preis.sehen') ? feld('preisEuro', 'Preis je Stück', { unit: '€' }) : null}
          {feld('packung', 'Stück je Packung', { unit: '', max: 7, hint: 'Bestellt wird in vollen Packungen' })}
          {feld('lieferzeitTage', 'Lieferzeit', { unit: 'Arbeitstage', max: 3, hint: 'Leer: die Vorgabe aus OWZ1' })}
        </div>
      </Card>
      <Card title="Nachbestellen" id="card-wz-melden">
        <div className="tw-form-grid">
          {feld('meldebestand', 'Meldebestand', { unit: 'Stück', max: 7, hint: 'Bei so vielen neuen Stücken oder weniger wird nachbestellt',
            extra: vorschlag && String(vorschlag.meldebestand) !== form.meldebestand ? (
              <p className="tw-caption">{`Vorschlag ${vorschlag.meldebestand}: ${vorschlag.verbrauch} verbraucht in ${vorschlag.arbeitstage} Arbeitstagen, ${vorschlag.lieferzeitTage} Tage Lieferzeit und ${vorschlag.sicherheitTage} Tage Sicherheit. `}<button type="button" className="tw-link" onClick={() => setze('meldebestand')({ target: { value: String(vorschlag.meldebestand) } })}>Übernehmen</button></p>
            ) : undefined })}
          {feld('hoechstbestand', 'Auffüllen bis', { unit: 'Stück', max: 7, hint: 'Höchstens so viele sollen im Schrank liegen' })}
          {feld('bestellmenge', 'Bestellmenge', { unit: 'Stück', max: 7, hint: 'Gilt nur ohne „Auffüllen bis“' })}
        </div>
      </Card>
      {schneidet || form.standgroesse || form.standgroesseNachSchliff || form.hoechsteNachschliffe ? (
        <Card title="Wie lange es hält" id="card-wz-stand">
          <div className="tw-form-grid">
            {feld('standgroesse', art?.text ?? 'Standgröße', { unit: art?.einheit ?? '', hint: k?.klasse === form.klasse || !klasse?.standgroesse ? (klasse?.standgroesse ? `Leer: ${mass(klasse.standgroesse, art?.einheit)} der Klasse${klasse.standgroesseAbWerk ? ', ein Richtwert' : ''}` : 'Eigene Erfahrung oder Angabe des Herstellers') : `Leer: ${mass(klasse.standgroesse, art?.einheit)} der Klasse${klasse.standgroesseAbWerk ? ', ein Richtwert' : ''}` })}
            {feld('hoechsteNachschliffe', 'Nachschleifen höchstens', { unit: 'mal', max: 2 })}
            {feld('standgroesseNachSchliff', `${art?.text ?? 'Standgröße'} nach dem Schleifen`, { unit: art?.einheit ?? '' })}
          </div>
        </Card>
      ) : null}
      {orte ? (
        <Card title="Liegt schon da" id="card-wz-anfang">
          <div className="tw-form-grid">
            {feld('bestand', 'Menge', { unit: 'Stück', max: 7, hint: 'Neue Stücke, die gleich eingelagert werden' })}
            <Field id="wz-lagerortId" label="Platz" error={fehler.lagerort} hint={orte.length === 0 ? 'Es gibt noch keinen Lagerort. Anlegen unter OWZ1.' : undefined}>
              <Auswahlliste id="wz-lagerortId" filter leer="–" keineTreffer="Kein Platz gefunden." value={form.lagerortId} onChange={(e) => { setze('lagerortId')(e); setFehler((f) => ({ ...f, lagerort: undefined })) }} eintraege={orte.filter((l) => !l.gesperrt).map((l) => ({ wert: l.id, text: l.pfad }))} {...fieldAria('wz-lagerortId', fehler.lagerort, orte.length === 0 ? 'hint' : undefined)} />
            </Field>
          </div>
        </Card>
      ) : null}
      <Card title="Sonstiges" id="card-wz-sonst">
        <div className="tw-form-grid">{feld('bemerkung', 'Bemerkung', { max: 500, wide: true })}</div>
        {k ? <label className="tw-check"><input type="checkbox" checked={form.gesperrt} onChange={(e) => { const w = e.target.checked; setForm((f) => ({ ...f, gesperrt: w })) }} />{`Nicht mehr verwenden${k.bestandNeu > 0 ? ` (${stueck(k.bestandNeu)} neue sind noch da)` : ''}`}</label> : null}
      </Card>
    </>
  )
}

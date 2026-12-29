import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip } from '../components/MessageStrip'
import { Dublettenhinweis } from '../components/partner/Dublettenhinweis'
import { ApiError, anfrage, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { mitFehlerfokus } from '../lib/fokus'
import { gleicherPartner, ortText, PARTNERROLLEN, sucheDubletten, type Feldfehler, type Partner } from '../lib/partner'
import { bestaetige } from '../lib/rueckfrage'
import { usePartnerstamm } from '../lib/partnerstamm'
import type { Route } from '../lib/router'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { useFormular, useUngesichert } from '../lib/ungesichert'

const leer = () => ({ name: '', ort: '', telefon: '', eMail: '', ansprechpartner: '', land: 'DE', ustIdNr: '', dublettengrund: '', rolle: 'Kunde' })

/**
 * Partner anlegen (BP01): Pflicht ist nur der Name; Name, Ort und Telefon reichen nach einem Anruf. Alles Weitere fragt der Partner selbst ab,
 * wenn ein Beleg es braucht. Während der Eingabe steht daneben, was es schon gibt.
 */
export function PartnerAnlegenPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const stamm = usePartnerstamm()
  const { form: f, setForm, geaendert } = useFormular(leer)
  const freigeben = useUngesichert(geaendert)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [sichert, setSichert] = useState(false)
  const kontakte = darf('partner.ansprechpartner.sehen')

  const sichern = useCallback(async () => {
    if (sichert) return
    if (!f.name.trim()) {
      mitFehlerfokus(() => setFehler({ name: 'Der Name fehlt.' }))
      return
    }
    setSichert(true)
    // Ohne Antwort geht das Anlegen auch so; der Hinweis daneben zeigt dieselben Treffer.
    const gleicher = (await sucheDubletten({ name: f.name, ort: f.ort, land: f.land }).catch(() => [])).find((d) => gleicherPartner(f, d))
    if (gleicher && !(await bestaetige({ titel: `Gibt es schon: ${gleicher.name}`, text: `${gleicher.nummer} ${gleicher.name}, ${ortText(gleicher)}${gleicher.gesperrt ? ', gesperrt' : ''}. Meist genügt es, dort die Rolle zu ergänzen. Wirklich ein zweites Mal anlegen?`, aktion: 'Trotzdem anlegen', ton: 'normal' }))) {
      setSichert(false)
      return
    }
    try {
      const { rolle, ...rest } = f
      const p = await anfrage<Partner>('POST', '/api/partner', { ...rest, rollen: [rolle] })
      freigeben()
      meldeNachWechsel(`Partner ${p.nummer} angelegt.`)
      onOpen({ page: 'partner', nummer: p.nummer })
    } catch (e) {
      setSichert(false)
      const felder = e instanceof ApiError ? e.fields : {}
      mitFehlerfokus(() => setFehler(felder))
      setMeldung(fehlertext(e))
    }
  }, [f, freigeben, onOpen, sichert])

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void sichern() }
    else if (e.key === 'F3') { e.preventDefault(); onOpen({ page: 'partnerliste' }) }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const setze = (feld: keyof ReturnType<typeof leer>) => (e: { target: { value: string } }) => {
    const wert = e.target.value
    setForm((x) => ({ ...x, [feld]: wert }))
    if (fehler[feld]) setFehler((x) => ({ ...x, [feld]: undefined }))
  }
  const feld = (name: 'name' | 'ort' | 'telefon' | 'eMail' | 'ansprechpartner' | 'ustIdNr' | 'dublettengrund', label: string, max: number, mehr: { hint?: string; wide?: boolean; required?: boolean } = {}) => (
    <Field id={`bn-${name}`} label={label} wide={mehr.wide} required={mehr.required} error={fehler[name]} hint={mehr.hint}>
      <input id={`bn-${name}`} className="tw-input" value={f[name]} maxLength={max} autoComplete="off" aria-required={mehr.required || undefined} onChange={setze(name)} {...fieldAria(`bn-${name}`, fehler[name], mehr.hint)} />
    </Field>
  )
  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Partner anlegen</h1>
          <p className="tw-objhead-sub">Ein Name genügt; die Nummer vergibt das System und sie bleibt, auch wenn aus dem Interessenten ein Kunde wird</p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            <button type="button" className="tw-btn tw-btn-emphasized" disabled={sichert} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'partnerliste' })}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
      </header>
      <div className="tw-objbody">
        <div className="tw-col-main">
          {meldung ? <MessageStrip tone="negative" title="Nicht gesichert." onClose={() => setMeldung(null)}>{meldung}</MessageStrip> : null}
          <form className="tw-form" aria-label="Neuer Partner" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}
            // Nach dem Namen kommt der Ort: Enter dort legt noch nichts an.
            onKeyDown={(e) => { if (e.key === 'Enter' && e.target instanceof HTMLElement && e.target.id === 'bn-name') { e.preventDefault(); document.getElementById('bn-ort')?.focus() } }}>
            <Card title="Firma" id="card-bn-firma">
              <div className="tw-form-grid">
                {feld('name', 'Name', 80, { wide: true, required: true })}
                {feld('ort', 'PLZ und Ort', 60, { hint: 'z. B. 12345 Musterstadt' })}
                {kontakte ? feld('telefon', 'Telefon', 40) : null}
                {kontakte ? feld('ansprechpartner', 'Ansprechpartner', 80, { hint: 'Telefon und E-Mail gehören dann zur Person' }) : null}
                {kontakte ? feld('eMail', 'E-Mail', 120) : null}
              </div>
            </Card>
            <Card title="Einordnung" id="card-bn-einordnung">
              <div className="tw-form-grid">
                <Field id="bn-rolle" label="Rolle" hint={f.rolle === 'Kunde' ? 'Beginnt als Interessent' : 'Beginnt als angefragt'}>
                  <Auswahlliste id="bn-rolle" value={f.rolle} onChange={setze('rolle')} eintraege={PARTNERROLLEN.map((r) => ({ wert: r, text: r === 'Kunde' ? 'Kunde (Interessent)' : r }))} {...fieldAria('bn-rolle', null, 'hint')} />
                </Field>
                <Field id="bn-land" label="Land" error={fehler.land}>
                  <Auswahlliste id="bn-land" filter value={f.land} onChange={setze('land')} eintraege={stamm?.laender ?? [{ wert: 'DE', text: 'Deutschland' }]} {...fieldAria('bn-land', fehler.land)} />
                </Field>
                {darf('partner.konditionen.sehen') ? feld('ustIdNr', 'USt-IdNr.', 20, { hint: 'Aufbau und, wo eindeutig, Prüfziffer werden geprüft, ohne Abfrage nach außen' }) : null}
                {fehler.dublettengrund || f.dublettengrund ? feld('dublettengrund', 'Grund für einen zweiten Satz', 200, { wide: true }) : null}
              </div>
            </Card>
            {/* Enter in den übrigen Feldern sichert; der sichtbare Knopf steht im Kopf. */}
            <button type="submit" hidden aria-hidden="true" tabIndex={-1} />
          </form>
        </div>
        <div className="tw-col-side">
          <Dublettenhinweis anfrage={{ name: f.name, ort: f.ort, land: f.land, ustIdNr: f.ustIdNr, eMail: f.eMail, telefon: f.telefon }} />
          <p className="tw-caption">Gibt es die Firma schon in anderer Rolle, dort öffnen und die Rolle ergänzen, statt sie ein zweites Mal anzulegen.</p>
        </div>
      </div>
    </div>
  )
}

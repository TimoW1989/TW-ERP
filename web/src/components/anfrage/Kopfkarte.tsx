import { useState, type KeyboardEvent } from 'react'
import type { SchemaAuswahl } from '../../lib/api'
import type { Kopfformular, Zustaendiger } from '../../lib/anfragen'
import { formatNumber } from '../../lib/format'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { Kundenname } from '../partner/Kundenname'
import { Partnermarke } from '../partner/Partnermarke'
import type { Kopffeld, Kopflagen } from '../../lib/anfragetext'
import { naechstesAngebot, zuPruefen } from '../../lib/zeichnungen'
import { Referenzhinweis } from './Referenzhinweis'
import { Textangebot } from './Textangebot'

const HAUPTFELDER = ['kunde', 'kundenreferenz', 'angebotsfrist'] as const
const WEITERE = ['eingang', 'ansprechpartner', 'wunschtermin', 'vertriebId', 'kalkulatorId', 'bemerkung', 'kalkulationsschema'] as const

/** Kopf der Anfrage: was jede braucht, der Rest auf Wunsch, darunter die Mengen für alle Teile, solange an einem nichts anderes steht. */
export function Kopfkarte({ form, aendern, onKunde, fehler, lagen, mitAnsprechpartner, personen, preiseinheiten, schemata, kundeFest, nurLesen, hinweis, zugeklappt, anfrage }: {
  form: Kopfformular
  aendern: (teil: Partial<Kopfformular>) => void
  /** Kunde fertig eingetragen (Feld verlassen): Vorgaben seiner letzten Anfrage holen. */
  onKunde: () => void
  fehler: Readonly<Record<string, string>>
  /** Was eine Nachricht zu den Feldern sagt. */
  lagen: Kopflagen
  /** Darf Ansprechpartner sehen. */
  mitAnsprechpartner: boolean
  personen: readonly Zustaendiger[]
  preiseinheiten: readonly number[]
  schemata: readonly SchemaAuswahl[]
  /** Mit Positionen steht der Kunde fest: Er gehört zum Schlüssel jedes Vorartikels. */
  kundeFest: boolean
  nurLesen: boolean
  /** Herkunft der Vorbelegung, z. B. „Mengen wie in Anfrage 1000012“. */
  hinweis: string | null
  /** Kopfdaten einklappen: Sie stehen schon unter der Überschrift, die Positionen sind wichtiger. */
  zugeklappt: boolean
  /** Kennung der offenen Anfrage; null beim Anlegen. */
  anfrage: string | null
}) {
  const [auf, setAuf] = useState(false)
  const [mehr, setMehr] = useState(false)
  const [sperre, setSperre] = useState<string | null>(null)
  // Was einen Blick braucht, darf nicht zugeklappt sein.
  const weitere = mehr || WEITERE.some((k) => fehler[k] || ((k === 'eingang' || k === 'wunschtermin' || k === 'ansprechpartner') && zuPruefen(lagen[k], form[k])))
  const offen = !zugeklappt || auf || weitere || HAUPTFELDER.some((k) => fehler[k])

  const nimm = (feld: Kopffeld, wert: string) => aendern(feld === 'kunde' ? { kunde: wert, partner: lagen.kunde?.partner?.[wert] ?? null } : { [feld]: wert })
  const angebot = (feld: Kopffeld, name: string) => (nurLesen ? null : <Textangebot feld={feld} name={name} lage={lagen[feld]} wert={form[feld]} onWahl={(w) => nimm(feld, w)} />)
  /** F4 geht wie in der Tabelle der Reihe nach durch alles, was zur Wahl steht. */
  const f4 = (feld: Kopffeld) => ({
    'data-pruefen': (!nurLesen && zuPruefen(lagen[feld], form[feld])) || undefined,
    onKeyDown: (e: KeyboardEvent) => {
      if (e.key !== 'F4' || e.defaultPrevented) return
      const naechstes = naechstesAngebot(lagen[feld], form[feld])
      if (naechstes !== null) { e.preventDefault(); e.stopPropagation(); nimm(feld, naechstes) }
    },
  })
  // F4 öffnet sonst die Liste der Kunden; ein Angebot aus der Nachricht geht vor, Alt+↓ öffnet die Liste weiterhin.
  const kundeF4 = f4('kunde')
  const text = (feld: 'ansprechpartner' | 'kundenreferenz' | 'bemerkung' | 'staffel' | 'hauptmenge' | 'eingang' | 'angebotsfrist' | 'wunschtermin', schluessel: string = feld, hint?: string) => ({
    id: `an-${feld}`, value: form[feld], onChange: (e: { target: { value: string } }) => aendern({ [feld]: e.target.value }), ...fieldAria(`an-${feld}`, fehler[schluessel], hint), ...(feld in lagen ? { 'aria-describedby': [fehler[schluessel] || hint ? `an-${feld}-msg` : null, `an-${feld}-lage`].filter(Boolean).join(' '), ...f4(feld as Kopffeld) } : {}),
  })
  const wahl = (feld: 'vertriebId' | 'kalkulatorId', art: 'vertrieb' | 'kalkulation', name: string) => (
    <Field id={`an-${feld}`} label={name} error={fehler[feld]}>
      <Auswahlliste id={`an-${feld}`} filter leer="Niemand" value={form[feld]} onChange={(e) => aendern({ [feld]: e.target.value })} keineTreffer="Niemand mit diesem Namen."
        eintraege={personen.filter((p) => p[art] || p.id === form[feld]).map((p) => ({ wert: p.id, text: p.name }))} />
    </Field>
  )
  /** Was zugeklappt trotzdem gilt. */
  const ausgefuellt = [mitAnsprechpartner && form.ansprechpartner && 'Ansprechpartner', form.wunschtermin && 'Wunschtermin', form.vertriebId && 'Vertrieb', form.kalkulatorId && 'Kalkulation', form.schema && 'Kalkulationsschema', form.bemerkung.trim() && 'Bemerkung'].filter(Boolean)
  const schemaTexte = schemata.map((s) => ({ wert: `${s.kennung}/${s.schemaVersion}`, text: `${s.kennung} ${s.schemaVersion} – ${s.bezeichnung}` }))
  return (
      <Card title="Anfrage" id="card-an-kopf" actions={zugeklappt ? <button type="button" className="tw-btn tw-btn-transparent" aria-expanded={offen} onClick={() => { setAuf(!offen); setMehr(false) }}>{offen ? 'Kopfdaten zuklappen' : `Kopfdaten ${nurLesen ? 'ansehen' : 'bearbeiten'}`}</button> : undefined}>
        <fieldset className={nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain'} disabled={nurLesen}>
          {offen ? (
          <div className="tw-form-grid tw-form-grid-4 tw-an-kopffelder">
            <div className="tw-field-span-2">
              <Field id="an-kunde" label="Kunde" required error={fehler.kunde ?? sperre} hint={kundeFest ? 'Steht fest, sobald Teile erfasst sind' : null} extra={<>{sperre ? null : <Partnermarke nummer={form.partner} text={form.kunde} ohneSperre />}{kundeFest ? null : angebot('kunde', 'Kunde')}</>}>
                {kundeFest
                  ? <input id="an-kunde" className="tw-input" readOnly value={form.kunde} {...fieldAria('an-kunde', fehler.kunde, 'x')} />
                  : (
                    <div className="tw-an-kunde" onBlur={onKunde} data-pruefen={kundeF4['data-pruefen']} onKeyDownCapture={kundeF4.onKeyDown}>
                      <Kundenname id="an-kunde" maxLength={80} value={form.kunde} onChange={(e, partner) => aendern({ kunde: e.target.value, partner })} onSperre={setSperre} aria-required="true"
                        {...fieldAria('an-kunde', fehler.kunde ?? sperre)} />
                    </div>
                  )}
              </Field>
            </div>
            <Field id="an-kundenreferenz" label="Kundenreferenz" error={fehler.kundenreferenz} extra={nurLesen ? null : <>{angebot('kundenreferenz', 'Kundenreferenz')}<Referenzhinweis kunde={form.kunde} partner={form.partner} referenz={form.kundenreferenz} ausser={anfrage} /></>}>
              <input className="tw-input" maxLength={100} autoComplete="off" {...text('kundenreferenz')} />
            </Field>
            <Field id="an-angebotsfrist" label="Angebot bis" error={fehler.angebotsfrist} extra={angebot('angebotsfrist', 'Angebot bis')}>
              <input className="tw-input" type="date" {...text('angebotsfrist')} />
            </Field>
            {weitere ? <>
            <Field id="an-eingang" label="Eingang" error={fehler.eingang} extra={angebot('eingang', 'Eingang')}>
              <input className="tw-input" type="date" {...text('eingang')} />
            </Field>
            <Field id="an-wunschtermin" label="Wunschtermin" error={fehler.wunschtermin} extra={angebot('wunschtermin', 'Wunschtermin')}>
              <input className="tw-input" type="date" {...text('wunschtermin')} />
            </Field>
            {mitAnsprechpartner ? (
              <Field id="an-ansprechpartner" label="Ansprechpartner" error={fehler.ansprechpartner} extra={angebot('ansprechpartner', 'Ansprechpartner')}>
                <input className="tw-input" maxLength={100} autoComplete="off" {...text('ansprechpartner')} />
              </Field>
            ) : null}
            {wahl('vertriebId', 'vertrieb', 'Vertrieb')}
            {wahl('kalkulatorId', 'kalkulation', 'Kalkulation')}
            <Field id="an-schema" label="Kalkulationsschema" error={fehler.kalkulationsschema}>
              <Auswahlliste id="an-schema" leer="Vorgabe" value={form.schema} onChange={(e) => aendern({ schema: e.target.value })}
                eintraege={form.schema && !schemaTexte.some((s) => s.wert === form.schema) ? [...schemaTexte, { wert: form.schema, text: form.schema.replace('/', ' ') }] : schemaTexte} />
            </Field>
            <div className="tw-field-wide">
              <Field id="an-bemerkung" label="Bemerkung" error={fehler.bemerkung}>
                <input className="tw-input" maxLength={1000} autoComplete="off" {...text('bemerkung')} />
              </Field>
            </div>
            </> : null}
          </div>
          ) : null}
          <div className="tw-an-mengen">
            <Field id="an-staffel" label="Mengen für alle Teile" unit="Stk" error={fehler.staffelmengen} hint={hinweis} extra={angebot('staffel', 'Mengen für alle Teile')}>
              <input className="tw-input" autoComplete="off" placeholder="z. B. 10 50 200" {...text('staffel', 'staffelmengen', hinweis ?? undefined)} />
            </Field>
            <Field id="an-hauptmenge" label="Preis in der Liste bei" unit="Stk" error={fehler.hauptmenge}>
              <input className="tw-input tw-input-end" inputMode="numeric" data-gruppiert autoComplete="off" placeholder="kleinste" {...text('hauptmenge')} />
            </Field>
            <Field id="an-preiseinheit" label="Preis je" unit="Stk" error={fehler.preiseinheit}>
              <Auswahlliste id="an-preiseinheit" value={String(form.preiseinheit)} onChange={(e) => aendern({ preiseinheit: Number(e.target.value) })} eintraege={preiseinheiten.map((n) => ({ wert: String(n), text: formatNumber(n, 0) }))} />
            </Field>
          </div>
        </fieldset>
        {offen ? <button type="button" id="an-weitere-kopfdaten" className="tw-btn tw-btn-transparent" aria-expanded={weitere} onClick={() => setMehr(!weitere)}>{weitere ? 'Weitere Kopfdaten zuklappen' : 'Weitere Kopfdaten'}</button> : null}
        {offen && !weitere && ausgefuellt.length > 0 ? <span className="tw-caption">{`ausgefüllt: ${ausgefuellt.join(', ')}`}</span> : null}
      </Card>
  )
}

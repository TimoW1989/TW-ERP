import { useState } from 'react'
import { useDarf } from '../../lib/berechtigungen'
import { betrag, statusText, type Bedingung, type Feldfehler, type Partnerstamm, type Rolle, type RolleFormular } from '../../lib/partner'
import { parseNumber } from '../../lib/format'
import { hrefFor } from '../../lib/router'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { StatusBadge } from '../StatusBadge'
import { Partnerwahl } from './Partnerwahl'

/** Mindestauftragswert: zeigt ohne eigenen Wert den Standard. Tippen macht daraus einen eigenen, Leeren oder der Knopf führt zurück. */
function Mindestwertfeld({ id, wert, standard, fehler, nurLesen, onAendern }: { id: string; wert: string; standard: number | undefined; fehler: string | undefined; nurLesen: boolean; onAendern: (wert: string) => void }) {
  // Beim Tippen darf das Feld kurz leer sein; erst beim Verlassen steht dann wieder der Standard da.
  const [leer, setLeer] = useState(false)
  const eigener = wert.trim() !== ''
  const hint = `${eigener ? 'eigener Wert' : 'Standard'}${parseNumber(wert) === 0 || (!eigener && standard === 0) ? ' · kein Mindestauftragswert' : eigener ? ` · Standard ${betrag(standard)} €` : ''}`
  return (
    <Field id={id} label="Mindestauftragswert (netto)" unit="€" number error={fehler} hint={hint}
      extra={eigener && !nurLesen ? <button type="button" className="tw-link tw-caption" onClick={() => { setLeer(false); onAendern('') }}>Auf Standard zurücksetzen</button> : undefined}>
      <input id={id} className="tw-input tw-input-end" inputMode="decimal" maxLength={15} autoComplete="off" value={eigener || leer ? wert : betrag(standard)}
        onChange={(e) => { setLeer(e.target.value.trim() === ''); onAendern(e.target.value) }} onBlur={() => setLeer(false)} {...fieldAria(id, fehler, 'h')} />
    </Field>
  )
}

/** Eine Rolle des Partners: Status mit „fehlt noch“, Bedingungen und Angaben, die nur zu ihr gehören. */
export function Rollenkarte({ index, form, rolle, stamm, bedingungen, mindestwertStandard, fehler, ungesichert, nurLesen, onAendern, onEntfernen, onAktivieren }: {
  index: number
  form: RolleFormular
  /** Gesicherter Stand; undefined = gerade hinzugefügt. */
  rolle: Rolle | undefined
  stamm: Partnerstamm | null
  bedingungen: readonly Bedingung[]
  /** Mindestauftragswert für Kunden ohne eigenen Wert; fehlt ohne das Feldrecht Konditionen. */
  mindestwertStandard: number | undefined
  fehler: Feldfehler
  /** Offene Eingaben: aktivieren erst nach dem Sichern. */
  ungesichert: boolean
  nurLesen: boolean
  onAendern: (teil: Partial<RolleFormular>) => void
  onEntfernen: () => void
  onAktivieren: () => void
}) {
  const darf = useDarf()
  const konditionen = darf('partner.konditionen.sehen')
  const id = `bp-${form.rolle}`
  const f = (feld: string) => fehler[`rollen[${index}].${feld}`]
  const kunde = form.rolle === 'Kunde'
  const aktiv = rolle?.status === 'Aktiv'
  const wahl = (art: Bedingung['art'], jetzt: string) => bedingungen.filter((b) => b.art === art && (!b.gesperrt || b.schluessel === jetzt)).map((b) => ({ wert: b.schluessel, text: `${b.schluessel} · ${b.bezeichnung}` }))
  const text = (feld: 'unsereKundennummer' | 'mindestbestellwertEuro' | 'regelLieferzeitTage', label: string, mehr: { unit?: string; max?: number } = {}) => (
    <Field id={`${id}-${feld}`} label={label} unit={mehr.unit} number={mehr.unit !== undefined} error={f(feld)}>
      <input id={`${id}-${feld}`} className={mehr.unit ? 'tw-input tw-input-end' : 'tw-input'} inputMode={mehr.unit ? 'decimal' : undefined} value={form[feld]} maxLength={mehr.max ?? 15} autoComplete="off" onChange={(e) => onAendern({ [feld]: e.target.value })} {...fieldAria(`${id}-${feld}`, f(feld))} />
    </Field>
  )
  return (
    <Card title={form.rolle} id={`card-${id}`} actions={(
      <span className="tw-nowrap">
        {rolle ? <StatusBadge tone={aktiv ? 'positive' : 'information'}>{statusText(rolle.status)}</StatusBadge> : <StatusBadge tone="information">neu, noch nicht gesichert</StatusBadge>}
        {rolle && !aktiv && !nurLesen ? <button type="button" className="tw-btn tw-btn-transparent" disabled={ungesichert} title={ungesichert ? 'Erst sichern' : undefined} onClick={onAktivieren}>{kunde ? 'Zum Kunden machen' : 'Aktiv setzen'}</button> : null}
        {!aktiv && !nurLesen ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Rolle ${form.rolle} entfernen`} onClick={onEntfernen}>Entfernen</button> : null}
      </span>
    )}>
      {rolle && !aktiv && rolle.fehlt && rolle.fehlt.length > 0 ? <p className="tw-caption tw-bp-fehlt">{`${kunde ? 'Zum Kunden' : 'Zum Status „aktiv“'} fehlt noch: ${rolle.fehlt.join('; ')}.`}</p> : null}
      <div className="tw-form-grid">
        {konditionen ? (
          <>
            <Field id={`${id}-zahlungsbedingung`} label="Zahlungsbedingung" error={f('zahlungsbedingung')}>
              <Auswahlliste id={`${id}-zahlungsbedingung`} leer="–" value={form.zahlungsbedingung} onChange={(e) => onAendern({ zahlungsbedingung: e.target.value })} eintraege={wahl('Zahlung', form.zahlungsbedingung)} {...fieldAria(`${id}-zahlungsbedingung`, f('zahlungsbedingung'))} />
            </Field>
            <Field id={`${id}-lieferbedingung`} label="Lieferbedingung" error={f('lieferbedingung')}
              extra={kunde && darf('partner.bedingung.aendern') ? <a className="tw-link tw-caption" href={hrefFor({ page: 'bedingungen' })}>Bedingungen pflegen</a> : undefined}>
              <Auswahlliste id={`${id}-lieferbedingung`} leer="–" value={form.lieferbedingung} onChange={(e) => onAendern({ lieferbedingung: e.target.value })} eintraege={wahl('Lieferung', form.lieferbedingung)} {...fieldAria(`${id}-lieferbedingung`, f('lieferbedingung'))} />
            </Field>
          </>
        ) : null}
        {kunde ? (
          <>
            {konditionen ? <Mindestwertfeld id={`${id}-mindestauftragswertEuro`} wert={form.mindestauftragswertEuro} standard={mindestwertStandard} fehler={f('mindestauftragswertEuro')} nurLesen={nurLesen} onAendern={(w) => onAendern({ mindestauftragswertEuro: w })} /> : null}
            <Field id={`${id}-versandart`} label="Versandart" error={f('versandart')}>
              <Auswahlliste id={`${id}-versandart`} leer="–" value={form.versandart} onChange={(e) => onAendern({ versandart: e.target.value })} eintraege={stamm?.versandarten ?? []} {...fieldAria(`${id}-versandart`, f('versandart'))} />
            </Field>
            {form.versandart === 'Spedition' || form.regelspediteur
              ? <Partnerwahl id={`${id}-regelspediteur`} label="Regelspediteur" rolle="Spediteur" value={form.regelspediteur} error={f('regelspediteur')} disabled={nurLesen} onChange={(n) => onAendern({ regelspediteur: n })} />
              : null}
          </>
        ) : (
          <>
            {konditionen ? text('unsereKundennummer', 'Unsere Kundennummer dort', { max: 30 }) : null}
            {konditionen && form.rolle !== 'Spediteur' ? text('mindestbestellwertEuro', 'Mindestbestellwert', { unit: '€' }) : null}
            {text('regelLieferzeitTage', form.rolle === 'Fremdbearbeiter' ? 'Regel-Durchlaufzeit' : 'Regel-Lieferzeit', { unit: 'AT', max: 3 })}
          </>
        )}
        {form.rolle === 'Fremdbearbeiter' ? (
          <fieldset className="tw-fieldset tw-field-wide">
            <legend className="tw-label">Verfahren</legend>
            <div className="tw-checks">
              {(stamm?.verfahren ?? []).map((v) => (
                <label key={v.wert} className="tw-check">
                  <input type="checkbox" checked={form.verfahren.includes(v.wert)} onChange={(e) => onAendern({ verfahren: e.target.checked ? [...form.verfahren, v.wert] : form.verfahren.filter((x) => x !== v.wert) })} />{v.text}
                </label>
              ))}
            </div>
          </fieldset>
        ) : null}
      </div>
    </Card>
  )
}

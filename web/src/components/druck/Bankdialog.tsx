import { useState } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import { bankunterschiede, ibanLesbar, sichereBank, type Bankangaben, type Bankverbindung, type Druckstamm } from '../../lib/druck'
import { mitFehlerfokus } from '../../lib/fokus'
import { bestaetige } from '../../lib/rueckfrage'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'

const LEER: Bankangaben = { iban: '', bic: null, bank: '', inhaber: null, waehrung: 'EUR', standard: false, immerNennen: false, gueltigAb: null, gueltigBis: null, belegarten: [] }

/** Bankverbindung anlegen oder ändern. Vor dem Ändern stehen alt und neu nebeneinander in einer Rückfrage. */
export function Bankdialog({ b, stamm, erste, onFertig, onAbbruch }: { b: Bankverbindung | null; stamm: Druckstamm; erste: boolean; onFertig: (b: Bankverbindung) => void; onAbbruch: () => void }) {
  const [f, setF] = useState<Bankangaben>(() => (b ? { ...b, iban: ibanLesbar(b.iban) } : { ...LEER, standard: erste }))
  const [fehler, setFehler] = useState<Readonly<Record<string, string | undefined>>>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [sichert, setSichert] = useState(false)
  const setze = (neu: Partial<Bankangaben>) => { setF((x) => ({ ...x, ...neu })); setFehler((x) => ({ ...x, ...Object.fromEntries(Object.keys(neu).map((k) => [k, undefined])) })) }
  const sichern = async () => {
    if (sichert) return
    const { iban, bic, bank, inhaber, waehrung, standard, immerNennen, gueltigAb, gueltigBis, belegarten } = f
    const neu: Bankangaben = { iban, bic: bic || null, bank, inhaber: inhaber || null, waehrung, standard, immerNennen, gueltigAb: gueltigAb || null, gueltigBis: gueltigBis || null, belegarten }
    const zeilen = b ? bankunterschiede(b, neu) : []
    if (b && zeilen.length > 0 && !(await bestaetige({ titel: `Bankverbindung ${b.bank} ändern?`, text: 'Neue Belege nennen ab dem Sichern die neuen Angaben. Bitte Ziffer für Ziffer mit der Mitteilung der Bank vergleichen.', liste: { titel: 'Alt → neu', zeilen }, aktion: 'Ändern' }))) return
    setSichert(true)
    try {
      onFertig(await sichereBank(b?.id ?? null, neu, b?.version ?? 0))
    } catch (e) {
      mitFehlerfokus(() => setFehler(e instanceof ApiError ? e.fields : {}))
      setMeldung(fehlertext(e))
      setSichert(false)
    }
  }
  const text = (feld: 'iban' | 'bic' | 'bank' | 'inhaber' | 'waehrung', label: string, max: number, zusatz: { required?: boolean; hint?: string; mono?: boolean; start?: boolean } = {}) => (
    <Field id={`bk-${feld}`} label={label} required={zusatz.required} error={fehler[feld]} hint={zusatz.hint}>
      <input id={`bk-${feld}`} className={`tw-input${zusatz.mono ? ' tw-mono' : ''}`} maxLength={max} autoComplete="off" spellCheck={false} value={f[feld] ?? ''} data-startfokus={zusatz.start ? true : undefined} aria-required={zusatz.required ? 'true' : undefined}
        onChange={(e) => setze({ [feld]: e.target.value })} {...fieldAria(`bk-${feld}`, fehler[feld], zusatz.hint)} />
    </Field>
  )
  const datum = (feld: 'gueltigAb' | 'gueltigBis', label: string) => (
    <Field id={`bk-${feld}`} label={label} error={fehler[feld]} hint="Leer: unbegrenzt">
      <input id={`bk-${feld}`} className="tw-input" type="date" value={f[feld] ?? ''} onChange={(e) => setze({ [feld]: e.target.value })} {...fieldAria(`bk-${feld}`, fehler[feld], 'x')} />
    </Field>
  )
  return (
    <Dialog id="bankverbindung" formular titel={b ? `Bankverbindung ${b.bank} ändern` : 'Bankverbindung hinzufügen'} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht gesichert.">{meldung}</MessageStrip> : null}
        <div className="tw-form-grid">
          {text('iban', 'IBAN', 45, { required: true, mono: true, start: true, hint: 'Länge und Prüfziffer werden geprüft' })}
          {text('bank', 'Bank', 70, { required: true })}
          {text('bic', 'BIC', 14, { mono: true, hint: 'Wahlweise' })}
          {text('inhaber', 'Inhaber', 70, { hint: 'Leer: die Firma selbst' })}
          {text('waehrung', 'Währung', 3, { required: true, mono: true })}
          {datum('gueltigAb', 'Gültig ab')}
          {datum('gueltigBis', 'Gültig bis')}
        </div>
        <div className="tw-checks">
          <label className="tw-check"><input type="checkbox" checked={f.standard} disabled={b?.standard ?? erste} onChange={(e) => setze({ standard: e.target.checked })} />Standard: gilt, wenn für den Beleg nichts anderes passt, und löst den bisherigen ab</label>
          <label className="tw-check"><input type="checkbox" checked={f.immerNennen} onChange={(e) => setze({ immerNennen: e.target.checked })} />Immer im Seitenfuß nennen, auch neben einer anderen</label>
        </div>
        {fehler.standard ?? fehler.immerNennen ? <p className="tw-msg tw-msg-error" role="alert">{fehler.standard ?? fehler.immerNennen}</p> : null}
        <fieldset className="tw-fieldset">
          <legend className="tw-label">Vorbelegt für Belegarten</legend>
          <div className="tw-fd-belegarten">
            {stamm.belegarten.map((a) => (
              <label key={a.wert} className="tw-check"><input type="checkbox" checked={f.belegarten.includes(a.wert)} onChange={(e) => setze({ belegarten: e.target.checked ? [...f.belegarten, a.wert] : f.belegarten.filter((x) => x !== a.wert) })} />{a.text}</label>
            ))}
          </div>
          {fehler.belegarten ? <p className="tw-msg tw-msg-error" role="alert">{fehler.belegarten}</p> : null}
        </fieldset>
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={sichert}>Sichern</button>
        </div>
      </form>
    </Dialog>
  )
}

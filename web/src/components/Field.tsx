import { useState, type ReactNode } from 'react'
import { Feldmeldung } from '../lib/offeneEingabe'

/**
 * Formularfeld wie design/components/Field: Beschriftung darüber, Einheit im Feld rechts, Meldung darunter.
 * Das Steuerelement (input/select) kommt als children und braucht id={id}; aria-Attribute setzt der Aufrufer
 * über fieldAria().
 */
export function Field({ id, label, unit, error: vonAussen, hint, required, number, wide, short, extra, children }: {
  id: string
  label: string
  unit?: string
  error?: string | null
  hint?: string | null
  required?: boolean
  number?: boolean
  wide?: boolean
  /** Kurzes Feld (96 px, z. B. Mandant, Index): die Breite sitzt am Rahmen .tw-control, nicht am input. */
  short?: boolean
  /** Zusatz unter der Meldung, z. B. der Feststelltasten-Hinweis am Passwort. */
  extra?: ReactNode
  children: ReactNode
}) {
  const [eigene, setEigene] = useState<string | null>(null)
  const error = vonAussen ?? eigene
  const meldung = error ?? hint
  const cls = ['tw-field', number ? 'tw-field-number' : '', wide ? 'tw-field-wide' : '', short ? 'tw-field-short' : '', error ? 'tw-field-error' : ''].filter(Boolean).join(' ')
  return (
    <div className={cls}>
      <label htmlFor={id} className="tw-label">
        {label}
        {required ? <span className="tw-required" aria-hidden="true"> *</span> : null}
      </label>
      <div className="tw-control">
        <Feldmeldung value={setEigene}>{children}</Feldmeldung>
        {unit ? <span className="tw-unit">{unit}</span> : null}
      </div>
      {meldung ? (
        <p id={`${id}-msg`} className="tw-msg" role={error ? 'alert' : undefined}>
          {meldung}
        </p>
      ) : null}
      {extra}
    </div>
  )
}

/** aria-Attribute für das Steuerelement eines Field. */
export function fieldAria(id: string, error?: string | null, hint?: string | null) {
  return {
    'aria-invalid': error ? true : undefined,
    'aria-describedby': error || hint ? `${id}-msg` : undefined,
  } as const
}

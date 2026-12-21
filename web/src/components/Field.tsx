import type { ReactNode } from 'react'

/**
 * Formularfeld wie design/components/Field: Beschriftung darüber, Einheit im Feld rechts, Meldung darunter.
 * Das Steuerelement (input/select) kommt als children und braucht id={id}; aria-Attribute setzt der Aufrufer
 * über fieldAria().
 */
export function Field({ id, label, unit, error, hint, required, number, wide, children }: {
  id: string
  label: string
  unit?: string
  error?: string | null
  hint?: string | null
  required?: boolean
  number?: boolean
  wide?: boolean
  children: ReactNode
}) {
  const meldung = error ?? hint
  const cls = ['tw-field', number ? 'tw-field-number' : '', wide ? 'tw-field-wide' : '', error ? 'tw-field-error' : ''].filter(Boolean).join(' ')
  return (
    <div className={cls}>
      <label htmlFor={id} className="tw-label">
        {label}
        {required ? <span className="tw-required" aria-hidden="true"> *</span> : null}
      </label>
      <div className="tw-control">
        {children}
        {unit ? <span className="tw-unit">{unit}</span> : null}
      </div>
      {meldung ? (
        <p id={`${id}-msg`} className="tw-msg" role={error ? 'alert' : undefined}>
          {meldung}
        </p>
      ) : null}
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

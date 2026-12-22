import type { ReactNode } from 'react'

/**
 * Knopf, der auch im gesperrten Formular geht (Aufklappen, Detail ansehen): ein `fieldset disabled` sperrt jedes button-Element
 * mit, deshalb ist er bei `nurLesen` ein Element mit role="button". Mit Schreibrecht ein gewöhnlicher button; `ohneTab` nimmt ihn
 * dort aus der Tab-Reihenfolge, wenn es für dieselbe Funktion eine Taste gibt.
 */
export function Anzeigeknopf({ nurLesen, ohneTab, className, title, onKlick, offen, label, children }: {
  nurLesen: boolean
  ohneTab?: boolean
  className: string
  title?: string
  onKlick: () => void
  /** Aufklappknopf: Zustand für aria-expanded. */
  offen?: boolean
  label?: string
  children: ReactNode
}) {
  const gemeinsam = { className, title, onClick: onKlick, 'aria-expanded': offen, 'aria-label': label }
  if (!nurLesen) return <button type="button" tabIndex={ohneTab ? -1 : undefined} {...gemeinsam}>{children}</button>
  return (
    <a role="button" tabIndex={0} {...gemeinsam} onKeyDown={(e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onKlick() } }}>
      {children}
    </a>
  )
}

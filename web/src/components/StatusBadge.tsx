import type { ReactNode } from 'react'

export type BadgeTone = 'neutral' | 'information' | 'positive' | 'warning' | 'negative'

/** Status als kurzes Wort mit Farbpunkt (design/components/StatusBadge); nie nur Farbe. */
export function StatusBadge({ tone, children }: { tone: BadgeTone; children: ReactNode }) {
  return (
    <span className={`tw-badge tw-badge-${tone}`}>
      <span className="tw-badge-dot" aria-hidden="true" />
      {children}
    </span>
  )
}

/** Status eines Arbeitsplatzes: gesperrt (negative) oder freigegeben (positive). */
export function ArbeitsplatzStatus({ gesperrt }: { gesperrt: boolean }) {
  return gesperrt ? <StatusBadge tone="negative">Gesperrt</StatusBadge> : <StatusBadge tone="positive">Freigegeben</StatusBadge>
}

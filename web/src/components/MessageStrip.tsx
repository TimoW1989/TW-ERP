import type { ReactNode } from 'react'

export type Tone = 'information' | 'positive' | 'warning' | 'negative'

const ICON: Record<Tone, string> = { information: 'i', positive: '✓', warning: '!', negative: '×' }

/**
 * Meldung oben in einem Bereich wie design/components/MessageStrip: erst die Sache, dann was zu tun ist.
 * negative meldet sich sofort (role="alert"), die übrigen höflich (role="status").
 */
export function MessageStrip({ tone, title, children, actions, onClose }: {
  tone: Tone
  title?: string
  children: ReactNode
  actions?: ReactNode
  onClose?: () => void
}) {
  return (
    <div role={tone === 'negative' ? 'alert' : 'status'} className={`tw-message tw-message-${tone}`}>
      <span className="tw-message-icon" aria-hidden="true">{ICON[tone]}</span>
      <div className="tw-message-body">
        {title ? <span className="tw-message-title">{title}</span> : null}
        {children}
      </div>
      {actions}
      {onClose ? (
        <button type="button" className="tw-message-close" aria-label="Meldung schließen" onClick={onClose}>
          ×
        </button>
      ) : null}
    </div>
  )
}

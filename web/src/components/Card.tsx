import type { ReactNode } from 'react'

/** Karte mit Kopf (title-m) auf surface. */
export function Card({ title, id, actions, children, className }: { title: string; id: string; actions?: ReactNode; children: ReactNode; className?: string }) {
  return (
    <section className={`tw-card${className ? ` ${className}` : ''}`} aria-labelledby={id}>
      <header className="tw-card-head">
        <h2 id={id} className="tw-card-title">{title}</h2>
        {actions}
      </header>
      <div className="tw-card-body">{children}</div>
    </section>
  )
}

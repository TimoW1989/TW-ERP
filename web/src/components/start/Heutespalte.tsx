import type { ReactNode } from 'react'
import type { Geladen } from '../../lib/geladen'

/** So viele Zeilen hat jede Spalte unter „Heute“; der Platz steht schon beim Laden, nichts springt. */
export const HEUTE_ZEILEN = 3

/** Spalte der Fläche „Heute“: Überschrift, Zeilen oder ein Satz, warum keine da sind. */
export function Heutespalte<T>({ id, titel, als: Element = 'nav', klasse, geladen, leer, kopf, children }: {
  id: string
  titel: string
  als?: 'nav' | 'section'
  klasse?: string
  geladen: Geladen<T>
  /** Text ohne Zeilen; null, wenn es welche gibt. */
  leer: (wert: T) => string | null
  kopf?: (wert: T) => ReactNode
  children: (wert: T) => ReactNode
}) {
  const { wert, fehler, neu } = geladen
  const satz = wert === null ? null : leer(wert)
  return (
    <Element className={`tw-heute-spalte${klasse ? ` ${klasse}` : ''}`} aria-labelledby={id} aria-busy={wert === null && !fehler ? true : undefined}>
      <div className="tw-heute-kopf">
        <h2 id={id} className="tw-label">{titel}</h2>
        {wert !== null && kopf ? kopf(wert) : null}
      </div>
      <div className="tw-heute-inhalt">
        {fehler ? <p className="tw-heute-satz" role="status">Nicht geladen. <button type="button" className="tw-link" onClick={neu} aria-label={`${titel} erneut laden`}>Erneut laden</button></p>
          : wert === null ? null
            : satz !== null ? <p className="tw-heute-satz tw-muted">{satz}</p>
              : <ul>{children(wert)}</ul>}
      </div>
    </Element>
  )
}

import { SCHRITTE, type Schritt } from '../../../lib/artikelanlage'

/** Schritte der geführten Anlage: erledigte sind anklickbar und nennen ihr Ergebnis, ein entfallener bleibt gesperrt. */
export function Schrittleiste({ schritt, erreicht, entfaellt, werte, onSchritt }: {
  schritt: Schritt
  /** Weitester Schritt, der schon offen war. */
  erreicht: Schritt
  entfaellt: (s: Schritt) => boolean
  werte: readonly string[]
  onSchritt: (s: Schritt) => void
}) {
  return (
    <nav className="tw-schritte" aria-label="Schritte der Anlage">
      <ol>
        {SCHRITTE.map((titel, i) => {
          const s = i as Schritt
          const fertig = s < erreicht && s !== schritt && !entfaellt(s)
          return (
            <li key={titel}>
              <button type="button" className={`tw-schritt${fertig ? ' tw-schritt-fertig' : ''}`} disabled={s > erreicht || entfaellt(s)} aria-current={s === schritt ? 'step' : undefined} onClick={() => onSchritt(s)}>
                <span className="tw-schritt-nr" aria-hidden="true">{fertig ? '✓' : s + 1}</span>
                <span className="tw-schritt-text">
                  <span className="tw-schritt-titel"><span className="tw-visually-hidden">{`Schritt ${s + 1}: `}</span>{titel}</span>
                  <span className="tw-schritt-wert">{fertig ? <span className="tw-visually-hidden">erledigt, </span> : null}{werte[i]}</span>
                </span>
              </button>
            </li>
          )
        })}
      </ol>
    </nav>
  )
}

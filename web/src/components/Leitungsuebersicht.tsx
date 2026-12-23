import { useEffect, useState } from 'react'
import type { Ich } from '../lib/api'
import { hatLeitung, ladeUebersicht, type Fristlink, type Uebersichtszeile } from '../lib/leitung'

const Zahl = ({ link }: { link: Fristlink }) => (
  <a className={link.dringend ? 'tw-link tw-leitung-dringend' : 'tw-link'} href={link.href} aria-label={link.name}>{link.text}</a>
)

/** Startseite für die Leitung: je Bereich, was überfällig ist, was diese Woche ansteht und bei wem es liegt; jede Zahl öffnet ihre Liste. */
export function Leitungsuebersicht({ ich }: { ich: Ich }) {
  const [zeilen, setZeilen] = useState<Uebersichtszeile[] | null>(null)
  useEffect(() => {
    if (!hatLeitung(ich)) return
    const ctrl = new AbortController()
    ladeUebersicht(ich, ctrl.signal).then((z) => { if (!ctrl.signal.aborted) setZeilen(z) }, () => undefined)
    return () => ctrl.abort()
  }, [ich])
  if (!zeilen) return null
  return (
    <section className="tw-leitung" aria-labelledby="leitung-titel">
      <h2 id="leitung-titel" className="tw-label">Fristen im Betrieb</h2>
      {zeilen.length === 0 ? <p className="tw-muted">Nichts überfällig, diese Woche läuft nichts ab.</p> : (
        <ul>
          {zeilen.map((z) => (
            <li key={z.bezeichnung}>
              <h3>{z.bezeichnung}</h3>
              <p className="tw-leitung-zahlen">{z.zahlen.map((l) => <Zahl key={l.name} link={l} />)}</p>
              {z.bei.length > 0 ? (
                <p className="tw-leitung-bei"><span className="tw-muted">bei</span>{z.bei.map((l) => <Zahl key={l.name} link={l} />)}{z.weitere > 0 ? <span className="tw-muted">{`und ${z.weitere} weiteren`}</span> : null}</p>
              ) : null}
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

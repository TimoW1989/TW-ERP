import type { Funktion } from '../../lib/funktionen'
import { hrefFor } from '../../lib/router'
import { Anlegen } from './Anlegen'
import type { Zaehlerstand } from './zaehlerstand'

/** Kacheln für den Alltag der Rolle in einer Reihe. Was nicht in die Breite passt, fehlt hier und steht im Verzeichnis. */
export function Haeufig({ funktionen, zaehler }: { funktionen: readonly Funktion[]; zaehler: Zaehlerstand }) {
  return (
    <section className="tw-haeufig" aria-labelledby="haeufig-titel">
      <div className="tw-start-kopf">
        <h2 id="haeufig-titel" className="tw-group-title">Häufig</h2>
        {zaehler.fehler ? <p className="tw-start-hinweis" role="status">Nicht alle Zahlen geladen. <button type="button" className="tw-link" onClick={zaehler.neu} aria-label="Zahlen erneut laden">Erneut laden</button></p> : null}
      </div>
      <ul className="tw-tiles">
        {funktionen.map((f) => {
          const z = zaehler.von(f.tcode)
          return (
            <li key={f.tcode} className="tw-tile" data-tcode={f.tcode}>
              <a className="tw-tile-haupt tw-tile-title" href={hrefFor(f.route)} aria-describedby={`kachel-${f.tcode}`}>{f.titel}</a>
              <span id={`kachel-${f.tcode}`} className="tw-tile-mehr">
                <span className="tw-tile-sub">{f.text}</span>
                <span className="tw-tile-foot">
                  {z ? <span className={z.dringend ? 'tw-tile-zaehler tw-dringend' : 'tw-tile-zaehler'}>{z.text}</span> : null}
                  <span className="tw-tile-tcode">{f.tcode}</span>
                </span>
              </span>
              <Anlegen funktion={f} />
            </li>
          )
        })}
      </ul>
    </section>
  )
}

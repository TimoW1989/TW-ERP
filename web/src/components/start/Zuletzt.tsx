import type { Ich } from '../../lib/api'
import { useGeladen } from '../../lib/geladen'
import { hrefFor } from '../../lib/router'
import { ladeZuletzt } from '../../lib/zuletzt'
import { Heutespalte } from './Heutespalte'

const lade = (signal: AbortSignal, ich: Ich) => ladeZuletzt(window.localStorage, ich, signal)

/** „Zuletzt bearbeitet“ (lib/zuletzt): zurück zu dem, was man gerade offen hatte. */
export function Zuletzt({ ich }: { ich: Ich }) {
  return (
    <Heutespalte id="zuletzt-titel" titel="Zuletzt bearbeitet" klasse="tw-heute-zuletzt" geladen={useGeladen(lade, ich)}
      leer={(l) => (l.length === 0 ? 'Hier steht, was Sie zuletzt geöffnet haben.' : null)}>
      {(l) => l.map((e) => (
        <li key={`${e.verweis.art}-${e.verweis.nummer}`}>
          <a className="tw-zeile" href={hrefFor(e.route)} title={`${e.verweis.nummer} ${e.text}`}>
            <span className="tw-zeile-vorn tw-mono">{e.tcode}</span>
            <span className="tw-zeile-text">{`${e.verweis.nummer} ${e.text}`}</span>
          </a>
        </li>
      ))}
    </Heutespalte>
  )
}

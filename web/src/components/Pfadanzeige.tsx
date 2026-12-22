import { Fragment } from 'react'
import { useIch, useDarf } from '../lib/berechtigungen'
import { useGemeldeterName } from '../lib/objektname'
import { pfad } from '../lib/pfad'
import { hrefFor, type Route } from '../lib/router'

/** Pfadanzeige über jeder Seite unterhalb der Startseite; steht einmal in App.tsx (Regeln in lib/pfad). */
export function Pfadanzeige({ route }: { route: Route }) {
  const ich = useIch()
  const darf = useDarf()
  const name = useGemeldeterName()
  const teile = pfad(route, ich?.transaktionen ?? [], darf, name)
  if (teile.length === 0) return null
  return (
    <nav className="tw-pfad" aria-label="Pfad">
      <ol>
        {teile.map((t, i) => {
          const inhalt = <Fragment>{t.text}{t.tcode ? <> <span className="tw-mono">{t.tcode}</span></> : null}</Fragment>
          return (
            <li key={`${i}-${t.text}`}>
              {t.ziel ? <a className="tw-link" href={hrefFor(t.ziel)}>{inhalt}</a> : <span aria-current={i === teile.length - 1 ? 'page' : undefined}>{inhalt}</span>}
            </li>
          )
        })}
      </ol>
    </nav>
  )
}

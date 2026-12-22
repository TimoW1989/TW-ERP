import { useEffect, useState, type ReactNode } from 'react'
import { TIPPPAUSE_MS } from '../../lib/listen'
import { ortText, rollenText, sucheDubletten, type Dublette, type Dublettenanfrage } from '../../lib/partner'
import { hrefFor } from '../../lib/router'
import { MessageStrip } from '../MessageStrip'

/**
 * Hinweis „Gibt es schon?“ während der Eingabe; verbietet nichts. `anfrage` darf bei jedem Rendern neu sein, verglichen wird der Inhalt.
 * `aktion` ergänzt je Treffer einen Knopf (z. B. „Diesen nehmen“), sonst führt die Nummer zum Partner.
 */
export function Dublettenhinweis({ anfrage, aktion }: { anfrage: Dublettenanfrage; aktion?: (d: Dublette) => ReactNode }) {
  const schluessel = JSON.stringify(anfrage)
  const [stand, setStand] = useState<{ schluessel: string; treffer: Dublette[] }>({ schluessel: '', treffer: [] })
  useEffect(() => {
    const a = JSON.parse(schluessel) as Dublettenanfrage
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      // Ohne Antwort kein Hinweis: das Anlegen geht auch so, und die USt-IdNr. prüft der Server beim Sichern.
      sucheDubletten(a, ctrl.signal).then((treffer) => { if (!ctrl.signal.aborted) setStand({ schluessel, treffer }) }, () => undefined)
    }, TIPPPAUSE_MS)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [schluessel])
  if (stand.treffer.length === 0 || !anfrage.name.trim()) return null
  const sicher = stand.treffer.some((d) => d.stufe === 'Sicher')
  return (
    <MessageStrip tone={sicher ? 'warning' : 'information'} title="Gibt es schon?">
      <ul className="tw-punkte">
        {stand.treffer.map((d) => (
          <li key={d.nummer}>
            <a className="tw-link" href={hrefFor({ page: 'partner', nummer: d.nummer })}><span className="tw-mono">{d.nummer}</span> {d.name}</a>
            {`, ${ortText(d)} · ${rollenText(d.rollen)}${d.gesperrt ? ' · gesperrt' : ''} · ${d.gruende.join(', ')} `}
            {aktion?.(d)}
          </li>
        ))}
      </ul>
    </MessageStrip>
  )
}

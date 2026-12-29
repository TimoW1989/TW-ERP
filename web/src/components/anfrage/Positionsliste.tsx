import { useEffect, useRef } from 'react'
import { istFremd, POSITIONSSTATUS, zeitenText, zeichnungText, type Anfragemappe } from '../../lib/anfragen'
import { istOhneZeichnung } from '../../lib/vorartikel'
import { hrefFor } from '../../lib/router'
import { Fortschrittsbalken } from './Fortschrittsbalken'

/** Schmale Positionsliste neben der Kalkulation: Stand auf einen Blick, ein Klick öffnet die Position; mit der Tastatur Alt+↑/↓. */
export function Positionsliste({ mappe, position, ich }: { mappe: Anfragemappe; position: number; ich: string | undefined }) {
  const liste = useRef<HTMLUListElement>(null)
  // Beim Blättern bleibt die aktuelle Zeile im Blick; die Seite selbst rührt sich nicht.
  useEffect(() => {
    const l = liste.current
    const z = l?.querySelector<HTMLElement>('[aria-current]')
    if (!l || !z) return
    const [oben, unten] = [z.offsetTop - l.offsetTop, z.offsetTop - l.offsetTop + z.offsetHeight]
    if (oben < l.scrollTop) l.scrollTop = oben
    else if (unten > l.scrollTop + l.clientHeight) l.scrollTop = unten - l.clientHeight
  }, [position])
  const f = mappe.fortschritt
  return (
    <nav className="tw-pos" aria-label={`Positionen der Anfrage ${mappe.nummer}`}>
      <div className="tw-pos-kopf">
        <h2 className="tw-card-title">Positionen</h2>
        <span className="tw-caption">{`${f.fertig} / ${f.gesamt}`}</span>
        <Fortschrittsbalken fortschritt={f} />
      </div>
      <ul ref={liste} className="tw-pos-liste">
        {mappe.positionen.map((p) => {
          const zeiten = zeitenText(p.zeiten)
          const stand = [POSITIONSSTATUS[p.status], p.nachkalkulation?.stand === 'Angefragt' ? 'Nachkalkulation angefragt' : null, istFremd(p, ich) ? p.bearbeiter : null, zeiten].filter(Boolean).join(', ')
          return (
            <li key={p.id}>
              <a className="tw-pos-zeile" href={hrefFor({ page: 'anfrage-position', nummer: mappe.nummer, position: p.position })} aria-current={p.position === position ? 'page' : undefined} data-status={p.status} data-fremd={istFremd(p, ich) || undefined}
                title={`${zeichnungText(p)} ${p.bezeichnung}: ${stand}`}>
                <span className="tw-pos-nr">{p.position}</span>
                <span className="tw-pos-text">
                  <span className="tw-mono">{istOhneZeichnung(p.index) ? p.zeichnungsnummer : `${p.zeichnungsnummer} ${p.indexOffen ? '?' : p.index}`}</span>
                  <span className="tw-caption">{p.bezeichnung}</span>
                </span>
                <span className="tw-pos-punkt" aria-hidden="true" />
                <span className="tw-visually-hidden">{stand}</span>
              </a>
            </li>
          )
        })}
      </ul>
    </nav>
  )
}

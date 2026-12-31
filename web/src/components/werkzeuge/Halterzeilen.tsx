import { orttext, resttext, type Halterzeile } from '../../lib/ruesten'
import { StatusBadge } from '../StatusBadge'

/** Halter als große Zeilen. */
export function Halterzeilen({ zeilen, onHalter }: { zeilen: readonly Halterzeile[]; onHalter: (kennzeichen: string) => void }) {
  return (
    <ul className="tw-list-plain tw-rm-vorrat">
      {zeilen.map((h) => (
        <li key={h.kennzeichen}>
          <button type="button" className="tw-rm-zeile" onClick={() => onHalter(h.kennzeichen)}>
            <span className="tw-rm-zeilentitel"><strong>{h.komplettwerkzeug ? `${h.komplettwerkzeug} ${h.bezeichnung ?? ''}`.trim() : 'Leerer Halter'}</strong><span>{[h.kennzeichen, h.zustand === 'Zerlegt' ? null : orttext(h)].filter(Boolean).join(' · ')}</span></span>
            {h.fest ? <StatusBadge tone="neutral">bleibt stecken</StatusBadge> : null}
            {h.gesperrt ? <StatusBadge tone="warning">nicht mehr verwenden</StatusBadge> : null}
            {h.zustand === 'Verschlissen' ? <StatusBadge tone="negative">verbraucht</StatusBadge> : h.zustand === 'Zerlegt' ? null : <span className="tw-rm-zeilenende">{resttext(h)}</span>}
          </button>
        </li>
      ))}
    </ul>
  )
}

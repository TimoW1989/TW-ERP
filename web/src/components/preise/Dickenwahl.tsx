import { feldwert } from '../../lib/format'
import { geldText } from '../../lib/preise'

/** Aus welcher Platte ein Zuschnitt mit anderer Dickentoleranz gehobelt wird. */
export interface Dickenmoeglichkeit { dickeMm: number; preis: number | null; gewaehlt: boolean }

/** Die Hobelzugabe kennt das Programm nicht: Es nennt die infrage kommenden Platten mit Preis, entscheiden muss der Mensch. */
export function Dickenwahl({ dicken, offen, waehrung, je, name, onWaehlen }: { dicken: readonly Dickenmoeglichkeit[]; offen: boolean; waehrung: string; je: string; name?: string; onWaehlen?: (dickeMm: number) => void }) {
  return (
    <div className={offen ? 'tw-va-hinweis' : 'tw-va-vorschlag'}>
      <p className="tw-dicke-titel">{offen ? <><strong>Andere Toleranz: Ausgangsdicke prüfen.</strong> Reicht die übliche Platte zum Hobeln?</> : 'Andere Toleranz als üblich, gehobelt aus:'}{dicken.length < 2 ? ' Eine dickere gibt es im Artikelstamm nicht; ihre Dicke lässt sich unter „Dicke der Platte“ eintragen.' : ''}</p>
      <div className="tw-dicke-wahl" role="group" aria-label={`Dicke der Platte wählen${name ? `, ${name}` : ''}`}>
        {dicken.map((d) => {
          const text = <>Platte {feldwert(d.dickeMm)} mm: {d.preis === null ? 'kein Preis' : `${geldText(d.preis, waehrung)} ${je}`}</>
          return onWaehlen ? <button key={d.dickeMm} type="button" className="tw-btn" aria-pressed={d.gewaehlt} onClick={() => onWaehlen(d.dickeMm)}>{text}</button> : <span key={d.dickeMm}>{text}{d.gewaehlt ? ' (gewählt)' : ''}</span>
        })}
      </div>
    </div>
  )
}

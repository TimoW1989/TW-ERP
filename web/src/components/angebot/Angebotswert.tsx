import type { AngebotZeile } from '../../lib/angebot'
import { geldText } from '../../lib/preise'

/** Wert in den Listen (VA22, VA25): „bis“ steht vor dem Höchstwert einer Staffel, „–“ bei einem leeren Angebot, darunter nach einer Teilabsage der Rest. */
export function Angebotswert({ a }: { a: Pick<AngebotZeile, 'netto' | 'angebotswert' | 'waehrung' | 'offenerWert'> }) {
  return (
    <>
      {a.netto === null && a.angebotswert === 0 ? '–' : `${a.netto === null ? 'bis ' : ''}${geldText(a.angebotswert, a.waehrung)}`}
      {a.offenerWert === null ? null : <span className="tw-caption tw-va-offenwert">{`noch offen ${geldText(a.offenerWert, a.waehrung)}`}</span>}
    </>
  )
}

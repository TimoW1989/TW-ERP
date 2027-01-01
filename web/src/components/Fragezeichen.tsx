import { zeichentext, type Fragezeichen as Zeichen } from '../lib/objektfragen'
import { StatusBadge } from './StatusBadge'

/** Zeichen in einer Listenzeile: offene Rückfrage oder neue Antwort; ohne beides nichts. */
export function Fragezeichen({ z }: { z: Zeichen | undefined }) {
  return z ? <> <StatusBadge tone={z.neu > 0 ? 'positive' : 'information'}>{zeichentext(z)}</StatusBadge></> : null
}

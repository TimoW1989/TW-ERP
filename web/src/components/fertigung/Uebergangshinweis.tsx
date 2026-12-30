import { useDarf } from '../../lib/berechtigungen'
import { formatDate, isoDate } from '../../lib/datum'
import { resttage } from '../../lib/fertigung'
import { hrefFor } from '../../lib/router'
import { MessageStrip } from '../MessageStrip'

/** Ab hier drängt es; so früh kommt auch die Aufgabe. */
const DRAENGT_TAGE = 30

/** Bis wann sich ohne Charge melden lässt und was vorher zu tun ist. In CO05 führt er zur Einstellung, in OCO1 steht er bei ihr. */
export function Uebergangshinweis({ bis, zurEinstellung = false }: { bis: string; zurEinstellung?: boolean }) {
  const pflegen = useDarf()('fertigung.einstellung.aendern')
  const tage = resttage(bis, isoDate(new Date()))
  if (tage < 0) return <MessageStrip tone="information" title={`Die Frist ist am ${formatDate(bis)} abgelaufen.`}>Vor der ersten Stückmeldung verlangt das Gerät jetzt eine Charge.</MessageStrip>
  return (
    <MessageStrip tone={tage <= DRAENGT_TAGE ? 'warning' : 'information'} title={`Melden ohne Charge geht noch bis ${formatDate(bis)} (${tage === 0 ? 'letzter Tag' : tage === 1 ? 'noch 1 Tag' : `noch ${tage} Tage`}).`}
      actions={zurEinstellung && pflegen ? <a className="tw-btn" href={hrefFor({ page: 'fertigung-einstellen' })}>Frist ändern</a> : undefined}>
      Bitte vorher jedes chargenpflichtige Material in <span className="tw-mono">MSC1</span> anlegen und bekleben. Danach verlangt das Gerät vor der ersten Stückmeldung eine Charge.
    </MessageStrip>
  )
}

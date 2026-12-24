import type { Angebot } from '../../lib/angebot'
import { formatDate } from '../../lib/datum'

/** Ein Termin nach dem Ablauf kommt meist zu spät; verboten ist er nicht. */
export const nachAblauf = (a: Pick<Angebot, 'gueltigBis'>): string => `erst nach dem Ablauf am ${formatDate(a.gueltigBis)}`

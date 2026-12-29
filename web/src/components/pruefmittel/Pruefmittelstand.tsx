import { formatDate } from '../../lib/datum'
import { STATUS, type Pruefmittelzeile } from '../../lib/pruefmittel'
import { StatusBadge } from '../StatusBadge'

type Stand = Pick<Pruefmittelzeile, 'status' | 'einsetzbar' | 'faelligAm' | 'frist' | 'klasse' | 'uebersteuertBis'>

/** Status als Badge; frei, aber überfällig heißt „Überfällig“. */
export function Pruefmittelstatus({ p }: { p: Stand }) {
  if (p.status === 'Frei' && !p.einsetzbar) return <StatusBadge tone="negative">Überfällig</StatusBadge>
  if (p.status === 'Frei' && p.frist === 'Ueberfaellig') return <StatusBadge tone="warning">{`Übersteuert bis ${formatDate(p.uebersteuertBis ?? '')}`}</StatusBadge>
  return <StatusBadge tone={STATUS[p.status].tone}>{STATUS[p.status].text}</StatusBadge>
}

export function Faelligkeit({ p }: { p: Stand }) {
  if (!p.faelligAm) return <span className="tw-muted">{p.klasse === 'Hilfsmittel' ? 'ohne Frist' : '–'}</span>
  const datum = formatDate(p.faelligAm)
  if (p.status === 'Ausgemustert') return <span className="tw-muted">{datum}</span>
  if (p.frist === 'Ueberfaellig') return <StatusBadge tone="negative">{datum}</StatusBadge>
  return p.frist === 'BaldFaellig' ? <StatusBadge tone="warning">{datum}</StatusBadge> : <span>{datum}</span>
}

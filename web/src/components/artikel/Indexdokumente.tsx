import { indexbezug } from '../../lib/dokumente'
import { INDEXSTATUS, type Artikel } from '../../lib/material'
import { Auswahlliste } from '../Auswahlliste'
import { Dokumentekarte } from '../dokumente/Dokumentekarte'

/**
 * Dokumente zum Zeichnungsindex. Ohne Wahl der aktuelle Index (er gilt für die Fertigung), sonst der jüngste. Mit `offenerZuerst` der Index
 * in Arbeit: Wer Indizes freigibt, kommt aus seiner Aufgabe hierher und braucht genau dessen Zeichnung.
 */
export function Indexdokumente({ artikel, index, onIndex, nurLesen = false, offenerZuerst = false }: {
  artikel: Artikel; index: string | null; onIndex: (index: string) => void; nurLesen?: boolean; offenerZuerst?: boolean
}) {
  const wahl = artikel.indizes.find((i) => i.index === index) ?? (offenerZuerst ? artikel.indizes.find((i) => i.status === 'InArbeit') : undefined)
    ?? artikel.indizes.find((i) => i.aktuell) ?? artikel.indizes[0]
  if (!wahl) return null
  return (
    <Dokumentekarte objekt={indexbezug(artikel.nummer, wahl.index)} titel={`Dokumente zu Index ${wahl.index}`} nurLesen={nurLesen} stand={wahl.status}
      actions={artikel.indizes.length > 1 ? (
        <div className="tw-control tw-control-select">
          <Auswahlliste aria-label="Index der Dokumente" value={wahl.index} onChange={(e) => onIndex(e.target.value)}
            eintraege={artikel.indizes.map((i) => ({ wert: i.index, text: `${i.index} · ${i.aktuell ? 'aktuell' : INDEXSTATUS[i.status]}` }))} />
        </div>
      ) : undefined} />
  )
}

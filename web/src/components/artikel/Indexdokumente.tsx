import { indexbezug } from '../../lib/dokumente'
import { INDEXSTATUS, type Artikel } from '../../lib/material'
import { Auswahlliste } from '../Auswahlliste'
import { Dokumentekarte } from '../dokumente/Dokumentekarte'

/** Dokumente zum Zeichnungsindex. Ohne Wahl der aktuelle Index (er gilt für die Fertigung), sonst der jüngste. */
export function Indexdokumente({ artikel, index, onIndex, nurLesen = false }: { artikel: Artikel; index: string | null; onIndex: (index: string) => void; nurLesen?: boolean }) {
  const wahl = artikel.indizes.find((i) => i.index === index) ?? artikel.indizes.find((i) => i.aktuell) ?? artikel.indizes[0]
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

import type { Auftrag } from '../../lib/auftrag'
import { formatDate, formatTag } from '../../lib/datum'
import { Card } from '../Card'

/** Jeder verschobene Wunsch und jede geänderte Zusage. Die erste Zusage allein ist noch kein Verlauf. */
export function Terminverlauf({ a }: { a: Auftrag }) {
  if (!a.terminhistorie.some((t) => t.alt)) return null
  const tag = (t: string | null) => (t ? formatDate(t) : '–')
  const geteilt = new Set(a.terminhistorie.flatMap((t) => (t.einteilung > 1 ? [t.position] : [])))
  return (
    <Card title="Terminverlauf" id="card-vo-verlauf">
      <div className="tw-tabelle-region">
        <table className="tw-table tw-vo-verlauf" aria-labelledby="card-vo-verlauf">
          <thead><tr><th scope="col">Wann</th><th scope="col">Position</th><th scope="col">Was</th><th scope="col">Bisher</th><th scope="col">Neu</th><th scope="col">Von und Grund</th></tr></thead>
          <tbody>
            {a.terminhistorie.map((t, i) => (
              <tr key={`${t.am}${t.position}${t.einteilung}${t.art}${i}`}>
                <td data-tag>{formatTag(t.am)}</td><td>{geteilt.has(t.position) ? `${t.position}, ${t.einteilung}. Lieferung` : t.position}</td><td>{t.art === 'Wunsch' ? 'Wunsch des Kunden' : 'Zusage'}</td>
                <td data-tag>{tag(t.alt)}</td><td data-tag>{tag(t.neu)}</td><td className="tw-cell-wrap">{`${t.von}${t.grund ? `: ${t.grund}` : ''}`}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  )
}

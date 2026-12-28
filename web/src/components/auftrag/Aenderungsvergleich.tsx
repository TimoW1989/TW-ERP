import type { Aenderungszeile } from '../../lib/auftrag'
import { AENDERUNGSMERKMAL, vergleichswert } from '../../lib/auftragAenderung'

/** Bisher und neu nebeneinander, dieselben Zeilen wie im Beleg. */
export function Aenderungsvergleich({ zeilen, waehrung, einheit, titel }: { zeilen: readonly Aenderungszeile[]; waehrung: string; einheit: (kennung: string) => string; titel: string }) {
  return (
    <div className="tw-tabelle-region">
      <table className="tw-table tw-vo-vergleich" aria-label={titel}>
        <thead><tr><th scope="col">Was</th><th scope="col">Bisher</th><th scope="col">Neu</th></tr></thead>
        <tbody>
          {zeilen.map((z, i) => (
            <tr key={`${z.position ?? ''}${z.merkmal}${i}`}>
              <th scope="row">{`${z.position === null ? '' : `Position ${z.position}: `}${z.merkmal === 'Zuschlag' && z.bezeichnung ? z.bezeichnung : AENDERUNGSMERKMAL[z.merkmal]}`}</th>
              <td>{vergleichswert(z.alt, waehrung, einheit)}</td>
              <td><strong>{vergleichswert(z.neu, waehrung, einheit)}</strong></td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

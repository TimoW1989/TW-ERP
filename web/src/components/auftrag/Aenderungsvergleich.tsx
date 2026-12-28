import type { Aenderungszeile } from '../../lib/auftrag'
import { AENDERUNGSMERKMAL, vergleichswert } from '../../lib/auftragAenderung'

const was = (z: Aenderungszeile) => `${z.position === null ? '' : `Position ${z.position}: `}${z.merkmal === 'Zuschlag' && z.bezeichnung ? z.bezeichnung : AENDERUNGSMERKMAL[z.merkmal]}`

/** Dasselbe für die schmale Spalte. */
export function Aenderungsliste({ zeilen, waehrung, einheit, titel }: { zeilen: readonly Aenderungszeile[]; waehrung: string; einheit: (kennung: string) => string; titel: string }) {
  return (
    <ul className="tw-list-plain tw-vo-aenderungsliste" aria-label={titel}>
      {zeilen.map((z, i) => (
        <li key={`${z.position ?? ''}${z.merkmal}${i}`}><span className="tw-caption">{was(z)}</span><br /><strong>{z.neu ? vergleichswert(z.neu, waehrung, einheit) : 'entfällt'}</strong>{z.alt ? ` statt ${vergleichswert(z.alt, waehrung, einheit)}` : ''}</li>
      ))}
    </ul>
  )
}

/** Bisher und neu nebeneinander, dieselben Zeilen wie im Beleg. */
export function Aenderungsvergleich({ zeilen, waehrung, einheit, titel }: { zeilen: readonly Aenderungszeile[]; waehrung: string; einheit: (kennung: string) => string; titel: string }) {
  return (
    <div className="tw-tabelle-region">
      <table className="tw-table tw-vo-vergleich" aria-label={titel}>
        <thead><tr><th scope="col">Was</th><th scope="col">Bisher</th><th scope="col">Neu</th></tr></thead>
        <tbody>
          {zeilen.map((z, i) => (
            <tr key={`${z.position ?? ''}${z.merkmal}${i}`}>
              <th scope="row">{was(z)}</th>
              <td>{vergleichswert(z.alt, waehrung, einheit)}</td>
              <td><strong>{vergleichswert(z.neu, waehrung, einheit)}</strong></td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

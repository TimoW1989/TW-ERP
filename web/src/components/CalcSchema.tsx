import type { SchemaZeile } from '../lib/api'
import { formatCurrency, formatPercent } from '../lib/format'

const ROW_CLASS: Record<SchemaZeile['art'], string> = {
  Position: '',
  Zwischensumme: 'tw-calc-subtotal',
  Ergebnis: 'tw-calc-total',
}

/**
 * Kalkulationsschema (Zuschlagskalkulation) wie design/components/CalcSchema:
 * Zeile, Position mit Rechenweg, Basis (€), Satz (%), Betrag je Stück (€). Zeigt nur an, rundet nicht nach.
 */
export function CalcSchema({ rows, caption = 'Kalkulationsschema' }: { rows: SchemaZeile[]; caption?: string }) {
  return (
    <table className="tw-calc" aria-label={caption}>
      <thead>
        <tr>
          <th scope="col">Zeile</th>
          <th scope="col">Position</th>
          <th scope="col" className="tw-end">Basis</th>
          <th scope="col" className="tw-end">Satz</th>
          <th scope="col" className="tw-end">Betrag je Stück</th>
        </tr>
      </thead>
      <tbody>
        {rows.map((r) => (
          <tr key={r.zeile} className={ROW_CLASS[r.art] || undefined} data-art={r.art}>
            <td className="tw-calc-key">{r.zeile}</td>
            <td className="tw-calc-pos">
              {r.bezeichnung}
              {r.rechenweg ? <span className="tw-calc-note">{r.rechenweg}</span> : null}
            </td>
            <td className="tw-end tw-calc-base">{r.basis != null ? formatCurrency(r.basis) : ''}</td>
            <td className="tw-end tw-calc-rate">{r.satzProzent != null ? formatPercent(r.satzProzent) : ''}</td>
            <td className="tw-end tw-calc-amount">{formatCurrency(r.betrag)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

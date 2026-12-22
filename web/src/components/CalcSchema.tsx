import type { SchemaZeile } from '../lib/api'
import { formatCurrency, formatNumber, formatPercent } from '../lib/format'
import { kurzfassung, teile } from '../lib/rechenweg'

const ROW_CLASS: Record<SchemaZeile['art'], string> = {
  Position: '',
  Zwischensumme: 'tw-calc-subtotal',
  Ergebnis: 'tw-calc-total',
}

/** Betrag mit 4 Nachkommastellen („genau“, ungerundet) oder auf Cent. */
const euro = (n: number, genau: boolean) => (genau ? `${formatNumber(n, 4)}\u00A0€` : formatCurrency(n))

/**
 * Kalkulationsschema (Zuschlagskalkulation) wie design/components/CalcSchema:
 * Zeile, Position mit Rechenweg, Basis (€), Satz (%), Betrag je Staffelmenge und je Preiseinheit (€).
 * Der Rechenkern rechnet ungerundet; „genau“ zeigt die ungerundeten Werte, sonst ist die Anzeige auf Cent gerundet und
 * Summenzeilen nennen die Rundungsdifferenz. In der Kalkulation übersteuerte Sätze sind gekennzeichnet. Ohne Preiseinheit (Schnappschuss Regelwerk 1) nur „Betrag je Stück“.
 * Lange Rechenwege stehen als Kurzfassung da; „Rechenweg“ klappt den vollen Weg auf, je Arbeitsgang eine Zeile.
 */
export function CalcSchema({ rows, caption = 'Kalkulationsschema', preiseinheit, genau = false }: { rows: SchemaZeile[]; caption?: string; preiseinheit?: number; genau?: boolean }) {
  const jePe = preiseinheit !== undefined
  return (
    <table className="tw-calc" aria-label={caption}>
      <thead>
        <tr>
          <th scope="col">Zeile</th>
          <th scope="col">Position</th>
          <th scope="col" className="tw-end">Basis</th>
          <th scope="col" className="tw-end">Satz</th>
          <th scope="col" className="tw-end">{jePe ? 'Betrag' : 'Betrag je Stück'}</th>
          {jePe ? <th scope="col" className="tw-end">{preiseinheit === 1 ? 'je Stück' : `je ${formatNumber(preiseinheit, 0)} Stk`}</th> : null}
        </tr>
      </thead>
      <tbody>
        {rows.map((r) => (
          <tr key={r.zeile} className={ROW_CLASS[r.art] || undefined} data-art={r.art}>
            <td className="tw-calc-key">{r.zeile}</td>
            <td className="tw-calc-pos">
              {r.bezeichnung}
              {r.rechenweg ? <Rechenweg weg={r.rechenweg} zeile={r.zeile} /> : null}
              {!genau && r.rundungsdifferenz ? <span className="tw-calc-note">{`Rundungsdifferenz ${formatCurrency(r.rundungsdifferenz)} zur Summe der Zeilen`}</span> : null}
            </td>
            <td className="tw-end tw-calc-base">{r.basis != null ? euro(r.basis, genau) : ''}</td>
            <td className="tw-end tw-calc-rate">
              {r.satzProzent != null ? formatPercent(r.satzProzent) : ''}
              {r.herkunft === 'Uebersteuert' ? <span className="tw-calc-note">übersteuert</span> : null}
            </td>
            <td className="tw-end tw-calc-amount">{euro(genau && r.exakt !== undefined ? r.exakt : r.betrag, genau)}</td>
            {jePe ? <td className="tw-end tw-calc-amount">{r.jePreiseinheit !== undefined ? euro(r.jePreiseinheit, genau) : ''}</td> : null}
          </tr>
        ))}
      </tbody>
    </table>
  )
}

function Rechenweg({ weg, zeile }: { weg: string; zeile: string }) {
  const kurz = kurzfassung(weg)
  if (kurz === null) return <span className="tw-calc-note">{weg}</span>
  return (
    <>
      <span className="tw-calc-note">{kurz}</span>
      <details className="tw-calc-weg">
        <summary>Rechenweg<span className="tw-visually-hidden">{` Zeile ${zeile}`}</span></summary>
        {teile(weg).map((t, i) => <span key={i} className="tw-calc-note">{t}</span>)}
      </details>
    </>
  )
}

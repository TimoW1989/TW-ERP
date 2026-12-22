import type { ReactNode } from 'react'
import { anzeigeEinheit, mengeText, type ArtikelFormular, type ArtikelStamm, type Umrechnungszeile } from '../../lib/material'
import { Card } from '../Card'
import { StatusBadge } from '../StatusBadge'

/** Wofür eine Einheit am Artikel steht: Basis, Lager, Einkauf, Verkauf. */
export function rollen(f: Pick<ArtikelFormular, 'basiseinheit' | 'lagereinheit' | 'einkaufseinheit' | 'verkaufseinheit'>, einheit: string): string {
  return [
    f.basiseinheit === einheit ? 'Basis' : '',
    f.lagereinheit === einheit ? 'Lager' : '',
    f.einkaufseinheit === einheit ? 'Einkauf' : '',
    f.verkaufseinheit === einheit ? 'Verkauf' : '',
  ].filter(Boolean).join(', ')
}

/** Umrechnungstabelle eines Artikels mit Herkunft und Rechenweg je Zeile. */
export function Umrechnungskarte({ form, basis, tabelle, stamm, children }: {
  form: ArtikelFormular
  basis: string
  tabelle: readonly Umrechnungszeile[]
  stamm: ArtikelStamm | null
  /** Text oder offene Punkte unter der Tabelle. */
  children?: ReactNode
}) {
  const basisAnzeige = anzeigeEinheit(stamm, basis)
  return (
    <Card title="Umrechnungstabelle" id="card-mm-umrechnung">
      <table className="tw-table" aria-labelledby="card-mm-umrechnung">
        <thead>
          <tr>
            <th scope="col">Einheit</th>
            <th scope="col" className="tw-end">1 Einheit in {basisAnzeige}</th>
            <th scope="col" className="tw-end">1 {basisAnzeige} in Einheit</th>
            <th scope="col">Herkunft</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>{basisAnzeige} <span className="tw-muted">· {rollen(form, basis) || 'Basis'}</span></td>
            <td className="tw-end">1</td>
            <td className="tw-end">1</td>
            <td>–</td>
          </tr>
          {tabelle.map((z) => (
            <tr key={z.einheit}>
              <td>
                {z.anzeige}
                {rollen(form, z.einheit) ? <span className="tw-muted"> · {rollen(form, z.einheit)}</span> : null}
                {z.rechenweg ? <span className="tw-caption tw-rechenweg">{z.rechenweg}</span> : null}
              </td>
              <td className="tw-end">{mengeText(z.einsInBasis, 6)}</td>
              <td className="tw-end">{mengeText(z.basisInEinheit, 6)}</td>
              <td>{z.herkunft === 'Berechnet' ? <StatusBadge tone="information">berechnet</StatusBadge> : <StatusBadge tone="neutral">von Hand</StatusBadge>}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {children}
    </Card>
  )
}

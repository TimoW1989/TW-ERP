// @vitest-environment jsdom
import { cleanup, render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import type { SchemaZeile } from '../lib/api'
import { CalcSchema } from './CalcSchema'

afterEach(cleanup)

const rows: SchemaZeile[] = [
  { zeile: '10', bezeichnung: 'Materialeinzelkosten', betrag: 4.64, art: 'Position', basis: null, satzProzent: null, rechenweg: 'S235JR 3 mm' },
  { zeile: '20', bezeichnung: 'Materialgemeinkosten', betrag: 0.37, art: 'Position', basis: 4.64, satzProzent: 8, rechenweg: null },
  { zeile: '30', bezeichnung: 'Materialkosten', betrag: 5.01, art: 'Zwischensumme' },
  { zeile: '140', bezeichnung: 'Verkaufspreis je Stück', betrag: 1251.5, art: 'Ergebnis' },
]

describe('CalcSchema', () => {
  it('zeigt den Kopf wie das Designsystem und eine Zeile je Position', () => {
    render(<CalcSchema rows={rows} />)
    const table = screen.getByRole('table', { name: 'Kalkulationsschema' })
    expect(within(table).getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Zeile', 'Position', 'Basis', 'Satz', 'Betrag je Stück'])
    expect(within(table).getAllByRole('row')).toHaveLength(rows.length + 1)
  })
  it('formatiert Basis und Betrag mit €, Satz mit % (geschütztes Leerzeichen)', () => {
    render(<CalcSchema rows={rows} />)
    const cells = within(screen.getByRole('row', { name: /Materialgemeinkosten/ })).getAllByRole('cell').map((c) => c.textContent)
    expect(cells).toEqual(['20', 'Materialgemeinkosten', '4,64\u00A0€', '8,0\u00A0%', '0,37\u00A0€'])
  })
  it('zeigt den Rechenweg unter der Position', () => {
    render(<CalcSchema rows={rows} />)
    const note = screen.getByText('S235JR 3 mm')
    expect(note.className).toBe('tw-calc-note')
    expect(note.closest('td')?.textContent).toBe('MaterialeinzelkostenS235JR 3 mm')
  })
  it('langer Rechenweg: Kurzfassung, voller Weg zugeklappt mit einer Zeile je Arbeitsgang', () => {
    const weg = '0010: 15 min / 60 × (110,00 + 0,00 + 35,00) €/h; 0020: 5 min / 60 × (18,00 + 0,00 + 40,00) €/h'
    render(<CalcSchema rows={[{ zeile: '40', bezeichnung: 'Rüstkosten', betrag: 41.08, art: 'Position', rechenweg: weg }]} preiseinheit={1} />)
    expect(screen.getByText('2 Arbeitsgänge · 20 min').className).toBe('tw-calc-note')
    const details = screen.getByText('Rechenweg').closest('details')
    expect(details?.open).toBe(false)
    expect([...(details?.querySelectorAll('.tw-calc-note') ?? [])].map((n) => n.textContent).join('; ')).toBe(weg)
  })
  it('leere Basis und Satz bleiben leer', () => {
    render(<CalcSchema rows={rows} />)
    const cells = within(screen.getByRole('row', { name: /^30 Materialkosten/ })).getAllByRole('cell')
    expect(cells[2]?.textContent).toBe('')
    expect(cells[3]?.textContent).toBe('')
  })
  it('Zwischensumme und Ergebnis tragen ihre Klassen', () => {
    render(<CalcSchema rows={rows} />)
    expect(screen.getByRole('row', { name: /^30 Materialkosten/ }).className).toBe('tw-calc-subtotal')
    const total = screen.getByRole('row', { name: /Verkaufspreis/ })
    expect(total.className).toBe('tw-calc-total')
    expect(within(total).getAllByRole('cell')[4]?.textContent).toBe('1.251,50\u00A0€')
    expect(screen.getByRole('row', { name: /^10 Materialeinzel/ }).getAttribute('class')).toBeNull()
  })
  it('Zeilennummer, Basis und Satz tragen ihre Klassen', () => {
    render(<CalcSchema rows={rows} />)
    const cells = within(screen.getByRole('row', { name: /Materialgemeinkosten/ })).getAllByRole('cell')
    expect(cells[0]?.className).toBe('tw-calc-key')
    expect(cells[2]?.className).toBe('tw-end tw-calc-base')
    expect(cells[3]?.className).toBe('tw-end tw-calc-rate')
    expect(cells[4]?.className).toBe('tw-end tw-calc-amount')
  })
  it('mit Preiseinheit: Betrag je Staffelmenge und je Preiseinheit; Rundungsdifferenz an der Summe', () => {
    const neu: SchemaZeile[] = [
      { zeile: '40', bezeichnung: 'Rüsten', betrag: 92.67, exakt: 92.666_667, jePreiseinheit: 185.333_333, art: 'Position' },
      { zeile: '60', bezeichnung: 'Fertigungskosten', betrag: 437.33, exakt: 437.333_333, jePreiseinheit: 874.666_667, art: 'Zwischensumme', rundungsdifferenz: -0.01 },
    ]
    render(<CalcSchema rows={neu} preiseinheit={100} />)
    const table = screen.getByRole('table', { name: 'Kalkulationsschema' })
    expect(within(table).getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Zeile', 'Position', 'Basis', 'Satz', 'Betrag', 'je 100 Stk'])
    const summe = within(screen.getByRole('row', { name: /Fertigungskosten/ })).getAllByRole('cell').map((c) => c.textContent)
    expect(summe[1]).toBe('FertigungskostenRundungsdifferenz -0,01\u00A0€ zur Summe der Zeilen')
    expect(summe.slice(4)).toEqual(['437,33\u00A0€', '874,67\u00A0€'])
  })
  it('genau: ungerundet mit vier Nachkommastellen, ohne Rundungsdifferenz', () => {
    render(<CalcSchema rows={[{ zeile: '60', bezeichnung: 'Fertigungskosten', betrag: 437.33, exakt: 437.333_333, jePreiseinheit: 8.746_667, art: 'Zwischensumme', rundungsdifferenz: -0.01 }]} preiseinheit={1} genau />)
    const cells = within(screen.getByRole('row', { name: /Fertigungskosten/ })).getAllByRole('cell').map((c) => c.textContent)
    expect(cells).toEqual(['60', 'Fertigungskosten', '', '', '437,3333\u00A0€', '8,7467\u00A0€'])
  })
  it('eigene Beschriftung', () => {
    render(<CalcSchema rows={[]} caption="Vorkalkulation" />)
    expect(screen.getByRole('table', { name: 'Vorkalkulation' })).toBeTruthy()
  })
  it('kennzeichnet in der Kalkulation übersteuerte Sätze, Schemasätze nicht', () => {
    render(<CalcSchema rows={[{ ...rows[1]!, herkunft: 'Uebersteuert', satzProzent: 9 }, { zeile: '90', bezeichnung: 'VwGK', betrag: 1, art: 'Position', basis: 10, satzProzent: 9, herkunft: 'Schema' }]} />)
    expect(within(screen.getByRole('row', { name: /Materialgemeinkosten/ })).getAllByRole('cell')[3]?.textContent).toBe('9,0\u00A0%übersteuert')
    expect(within(screen.getByRole('row', { name: /VwGK/ })).getAllByRole('cell')[3]?.textContent).toBe('9,0\u00A0%')
  })
})

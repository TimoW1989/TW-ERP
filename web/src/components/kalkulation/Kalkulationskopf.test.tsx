// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { leeresKalkulationsFormular } from '../../lib/kalkulationFormular'
import { Kalkulationskopf, type Kopffehler } from './Kalkulationskopf'

afterEach(cleanup)

const kopf = (mehr: Partial<ReturnType<typeof leeresKalkulationsFormular>> = {}, fehler: Kopffehler = {}, details = true) => (
  <Kalkulationskopf form={{ ...leeresKalkulationsFormular(), ...mehr }} aendern={vi.fn()} fehler={fehler} details={details} nurLesen={false} vorschlag={null} teil={null} onArtikel={vi.fn()} />
)
const weitere = () => screen.getByText('Weitere Angaben').closest('details')!

describe('Kalkulationskopf', () => {
  it('„Weitere Angaben“ zugeklappt; die Zusammenfassung nennt abweichende Werte', () => {
    const { rerender } = render(kopf())
    expect(weitere().open).toBe(false)
    expect(screen.getByText(/alle Standard/)).toBeTruthy()
    rerender(kopf({ fertiggewicht: '0,59', ausschuss: '3' }))
    expect(weitere().open).toBe(false)
    expect(screen.getByText('Fertiggewicht 0,59 kg · Ausschuss 3 %')).toBeTruthy()
  })

  it('ein Fehler darin klappt auf und lässt sich danach wieder zuklappen', () => {
    const { rerender } = render(kopf())
    rerender(kopf({ ausschuss: 'viel' }, { ausschuss: 'Ausschuss: keine Zahl.' }))
    expect(weitere().open).toBe(true)
    expect(screen.getByRole('alert').textContent).toBe('Ausschuss: keine Zahl.')
    // Behoben: bleibt offen, der Benutzer arbeitet noch darin.
    rerender(kopf({ ausschuss: '3' }))
    expect(weitere().open).toBe(true)
  })

  it('Material nur mit Recht auf Kosten', () => {
    render(kopf({}, {}, false))
    expect(screen.queryByLabelText('Material je Stück')).toBeNull()
    expect(screen.queryByLabelText('Material (Rechenweg)')).toBeNull()
  })
})

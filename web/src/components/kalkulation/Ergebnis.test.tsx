// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import type { Kalkulation } from '../../lib/api'
import { Schemaergebnis } from './Ergebnis'

const ergebnis = (materialwarnungen?: string[]) => ({ losgroesse: 10, preiseinheit: 1, preisJePreiseinheit: 1, positionswert: 10, hinweise: [], einmalkostenSeparat: [], materialwarnungen }) as unknown as Kalkulation

afterEach(cleanup)

describe('Schemaergebnis', () => {
  const zeige = (e: Kalkulation) => render(<Schemaergebnis ergebnis={e} fehler={null} stand={null} vergleichen={false} platzhalter="–" />)

  it('warnt, wenn das Material nicht zur Detailkalkulation passt', () => {
    zeige(ergebnis(['Arbeitsgang 0010 Drehen: Der Ausgangs-Ø 50 mm ist größer als das Material „Rund 30“ (Ø 30 mm).']))
    expect(screen.getByText('Material passt nicht zur Detailkalkulation.')).toBeTruthy()
    expect(screen.getByText(/Ausgangs-Ø 50 mm/)).toBeTruthy()
  })

  it('zeigt ohne Befund nichts', () => {
    zeige(ergebnis())
    expect(screen.queryByText('Material passt nicht zur Detailkalkulation.')).toBeNull()
  })
})

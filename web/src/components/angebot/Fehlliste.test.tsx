// @vitest-environment jsdom
import { render, screen } from '@testing-library/react'
import { expect, test } from 'vitest'
import { Fehlliste } from './Fehlliste'

test('jede fehlende Angabe einzeln, Link nur in die eigene Oberfläche', () => {
  render(<Fehlliste angaben={[{ text: 'Es fehlt: Registergericht', sprungziel: '#/t/OX02?feld=registergericht' }, { text: 'Es fehlt: Leistungszeitpunkt', sprungziel: null }, { text: 'Fremdes Ziel', sprungziel: 'https://example.com' }]} />)
  expect(screen.getAllByRole('listitem')).toHaveLength(3)
  expect(screen.getAllByRole('link').map((l) => l.getAttribute('href'))).toEqual(['#/t/OX02?feld=registergericht'])
})

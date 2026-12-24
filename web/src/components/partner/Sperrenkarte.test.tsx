// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, expect, it } from 'vitest'
import type { Partner } from '../../lib/partner'
import { mitRechten } from '../../testdaten/ich'
import { Sperrenkarte } from './Sperrenkarte'

afterEach(() => cleanup())

it('sagt, was die Sperre heute schon bewirkt', () => {
  const p = { id: 'p', kurzname: 'Demo', rollen: [], sperren: [], wirkungen: [{ vorhaben: 'Angebot', zulaessigkeit: 'Gesperrt', meldung: 'Der Stammsatz ist gesperrt; neue Belege sind nicht möglich.' }], ersetztDurch: null, version: 1 } as unknown as Partner
  render(mitRechten([], <Sperrenkarte partner={p} stamm={null} nurLesen onPartner={() => undefined} onFehler={() => undefined} />))
  expect(screen.getByText(/^Das Angebot prüft das bereits\./).textContent).not.toMatch(/Angebot.*sobald es sie gibt \(/)
})

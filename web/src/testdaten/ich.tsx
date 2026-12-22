// Angemeldeter Benutzer für Komponententests: Seiten fragen Berechtigungen über den Provider ab.
import type { ReactNode } from 'react'
import type { Ich } from '../lib/api'
import { BerechtigungenProvider } from '../lib/berechtigungen'

export function testIch(berechtigungen: string[], systemverwalter = false): Ich {
  const mandant = { nummer: '900', name: 'Demo', istDemo: true }
  return {
    benutzer: { id: 'u1', anmeldename: 'test', name: 'Test', demo: true, systemverwalter, passwortWechselNoetig: false },
    mandant,
    mandanten: [mandant],
    art: 'buero',
    berechtigungen,
    module: [],
    transaktionen: [],
    sitzungEndet: null,
  }
}

export function mitRechten(berechtigungen: string[], kind: ReactNode) {
  return <BerechtigungenProvider ich={testIch(berechtigungen)}>{kind}</BerechtigungenProvider>
}

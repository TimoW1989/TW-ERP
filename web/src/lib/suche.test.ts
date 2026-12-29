import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import suchfaelle from '../../../tests/suchfaelle.json'
import { normalisiere, schreibweisen, sucher, suchwoerter } from './suche'

// Dieselben Fälle prüft der Server (SuchtextTests, SucheDatenbankTests).
const faelle = suchfaelle as { suche: string; felder: (string | null)[]; trifft: boolean }[]

describe('Suche', () => {
  it.each(faelle)('„$suche“ in $felder: $trifft', ({ suche, felder, trifft }) => {
    expect(sucher(suche)(...felder)).toBe(trifft)
  })
  it('zerlegt in Wörter, Maße bleiben zusammen', () => {
    expect(suchwoerter('Rund  Ø 40 x 60,3; C45, rund')).toEqual(['rund', '40x60.3', 'c45'])
  })
  it.each([['fraeser', 2], ['muellerstrasse', 4], ['stahl', 1], ['oelfuellstueck', 8], ['schluesselfuehrungsgehaeuse', 4], ['schluesselgroesse', 8], ['schlüsselgroesse', 8], ['ssaesseuesseoessaess', 8]])('Schreibweisen von %s: %i, wie getippt zuerst', (wort, anzahl) => {
    const formen = schreibweisen(wort)
    expect([formen[0], formen.length]).toEqual([wort, anzahl])
  })
  it('jeder Text findet sich selbst, in jeder Schreibung und Wortreihenfolge', async () => {
    // Ohne x: „1 x 2“ ist ein Maß und bleibt absichtlich in dieser Reihenfolge ein Wort.
    const wort = fc.stringMatching(/^[A-WYZa-wyz0-9äöüÄÖÜ.-]{1,8}$/)
    await fc.assert(fc.property(fc.array(wort, { minLength: 1, maxLength: 5 }), (w) => {
      const text = w.join(' ')
      expect(sucher([...w].reverse().join('  ').toUpperCase())(text)).toBe(true)
      expect(normalisiere(normalisiere(text))).toBe(normalisiere(text))
    }), { numRuns: 500 })
  })
})

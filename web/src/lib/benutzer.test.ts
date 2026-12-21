import { describe, expect, it } from 'vitest'
import { berechtigungsbaum, darf, schalte, type BerechtigungInfo } from './benutzer'

const b = (schluessel: string, voraussetzt: string[] = [], gruppe = 'G'): BerechtigungInfo => ({
  schluessel, bezeichnung: schluessel, gruppe, modul: schluessel.split('.')[0] ?? '', modulName: 'M', feld: false, terminal: false, voraussetzt,
})
const KATALOG = [b('m.a.sehen'), b('m.a.aendern', ['m.a.sehen']), b('m.a.loeschen', ['m.a.aendern']), b('n.b.sehen', [], 'H')]

describe('darf', () => {
  it('prüft den Schlüssel in den wirksamen Berechtigungen', () => {
    expect(darf({ berechtigungen: ['m.a.sehen'] }, 'm.a.sehen')).toBe(true)
    expect(darf({ berechtigungen: ['m.a.sehen'] }, 'm.a.aendern')).toBe(false)
    expect(darf(null, 'm.a.sehen')).toBe(false)
  })

  it('„systemverwalter“ ist das Kennzeichen am Benutzer, kein Katalogschlüssel', () => {
    expect(darf({ berechtigungen: ['systemverwalter'], benutzer: { systemverwalter: false } }, 'systemverwalter')).toBe(false)
    expect(darf({ berechtigungen: [], benutzer: { systemverwalter: true } }, 'systemverwalter')).toBe(true)
  })
})

describe('schalte', () => {
  it('Einschalten nimmt die Voraussetzungen mit', () => {
    expect([...schalte(new Set(), 'm.a.loeschen', true, KATALOG)].sort()).toEqual(['m.a.aendern', 'm.a.loeschen', 'm.a.sehen'])
  })
  it('Ausschalten nimmt alles mit, was den Schlüssel voraussetzt', () => {
    const alle = new Set(KATALOG.map((x) => x.schluessel))
    expect([...schalte(alle, 'm.a.sehen', false, KATALOG)]).toEqual(['n.b.sehen'])
  })
})

describe('berechtigungsbaum', () => {
  it('gruppiert nach Modul und Gruppe in Katalogreihenfolge', () => {
    const baum = berechtigungsbaum(KATALOG)
    expect(baum.map((m) => m.modul)).toEqual(['m', 'n'])
    expect(baum[0]?.gruppen[0]?.eintraege).toHaveLength(3)
    expect(baum[1]?.gruppen[0]?.gruppe).toBe('H')
  })
})

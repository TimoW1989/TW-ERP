import { describe, expect, it } from 'vitest'
import { testIch } from '../testdaten/ich'
import { gehoertAnderem, merkeTabstand } from './tabstand'

const speicher = () => { const m = new Map<string, string>(); return { getItem: (k: string) => m.get(k) ?? null, setItem: (k: string, v: string) => void m.set(k, v) } }
const ich = testIch([])
const anderer = { ...ich, benutzer: { ...ich.benutzer, id: 'u2' } }
const andereFirma = { ...ich, mandant: { ...ich.mandant, nummer: '100' } }

describe('Offene Seite nach einem Wechsel der Anmeldung', () => {
  it('derselbe Benutzer behält sie, der nächste beginnt von vorn', () => {
    const s = speicher()
    merkeTabstand(s, ich, { page: 'artikel', nummer: '50000005' })
    expect(gehoertAnderem(s, ich, { page: 'artikel', nummer: '50000005' })).toBe(false)
    expect(gehoertAnderem(s, anderer, { page: 'artikel', nummer: '50000005' })).toBe(true)
    merkeTabstand(s, ich, { page: 'benutzer' })
    expect(gehoertAnderem(s, anderer, { page: 'benutzer' })).toBe(true)
  })

  it('andere Firma: Listen bleiben offen, ein Beleg nicht, dort trägt dieselbe Nummer etwas anderes', () => {
    const s = speicher()
    merkeTabstand(s, ich, { page: 'artikelliste' })
    expect(gehoertAnderem(s, andereFirma, { page: 'artikelliste' })).toBe(false)
    for (const r of [{ page: 'artikel', nummer: '1' }, { page: 'kalkulation', artikel: '1' }, { page: 'rolle', id: 'x' }, { page: 'charge-anlegen', eltern: '1' }] as const) {
      merkeTabstand(s, ich, r)
      expect(gehoertAnderem(s, andereFirma, r), r.page).toBe(true)
    }
  })

  it('ein Link, der erst nach dem Abmelden kam, gilt; ebenso die Startseite und ein neuer Tab', () => {
    const s = speicher()
    expect(gehoertAnderem(s, ich, { page: 'artikel', nummer: '1' })).toBe(false)
    merkeTabstand(s, ich, { page: 'artikel', nummer: '1' })
    expect(gehoertAnderem(s, anderer, { page: 'artikel', nummer: '2' })).toBe(false)
    merkeTabstand(s, ich, { page: 'launchpad' })
    expect(gehoertAnderem(s, anderer, { page: 'launchpad' })).toBe(false)
  })

  it('gesperrter oder kaputter Speicher stört nicht', () => {
    expect(gehoertAnderem({ getItem: () => '{kaputt', setItem: () => undefined }, ich, { page: 'benutzer' })).toBe(false)
    expect(gehoertAnderem({ getItem: () => { throw new Error('gesperrt') }, setItem: () => undefined }, ich, { page: 'benutzer' })).toBe(false)
    expect(() => merkeTabstand({ getItem: () => null, setItem: () => { throw new Error('voll') } }, ich, { page: 'benutzer' })).not.toThrow()
  })
})

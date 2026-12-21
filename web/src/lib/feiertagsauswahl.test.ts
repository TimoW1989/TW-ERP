import { describe, expect, it } from 'vitest'
import { FEIERTAGE_KEY, ladeFeiertagsauswahl, speichereFeiertagsauswahl, STANDARD_AUSWAHL } from './feiertagsauswahl'

const speicher = (start: Record<string, string> = {}) => {
  const daten = new Map(Object.entries(start))
  return { getItem: (k: string) => daten.get(k) ?? null, setItem: (k: string, v: string) => void daten.set(k, v), daten }
}

describe('Feiertagsauswahl merken', () => {
  it('ohne Eintrag nur bundesweit', () => {
    expect(ladeFeiertagsauswahl(speicher())).toEqual(STANDARD_AUSWAHL)
    expect(ladeFeiertagsauswahl(undefined)).toEqual(STANDARD_AUSWAHL)
  })
  it('Rundreise Bayern mit 24./31.12.', () => {
    const s = speicher()
    speichereFeiertagsauswahl(s, { bundesland: 'BY', heiligabendSilvester: true })
    expect(s.daten.get(FEIERTAGE_KEY)).toBe('{"bundesland":"BY","heiligabendSilvester":true}')
    expect(ladeFeiertagsauswahl(s)).toEqual({ bundesland: 'BY', heiligabendSilvester: true })
  })
  it.each(['kein json', '42', 'null', '{"bundesland":"Bayern","heiligabendSilvester":"ja"}'])('ungültig %s → Standard', (roh) => {
    expect(ladeFeiertagsauswahl(speicher({ [FEIERTAGE_KEY]: roh }))).toEqual(STANDARD_AUSWAHL)
  })
  it('gesperrter Speicher wirft nicht', () => {
    const kaputt = { getItem: () => { throw new Error('gesperrt') }, setItem: () => { throw new Error('gesperrt') } }
    expect(ladeFeiertagsauswahl(kaputt)).toEqual(STANDARD_AUSWAHL)
    expect(() => speichereFeiertagsauswahl(kaputt, STANDARD_AUSWAHL)).not.toThrow()
  })
})

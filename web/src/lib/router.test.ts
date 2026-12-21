import { describe, expect, it } from 'vitest'
import { hrefFor, parseHash, routeForTcode } from './router'

describe('parseHash', () => {
  it.each([
    ['', 'launchpad'],
    ['#', 'launchpad'],
    ['#/', 'launchpad'],
    ['#/kalkulation', 'kalkulation'],
    ['#/kalkulation/', 'kalkulation'],
    ['#/Kalkulation', 'kalkulation'],
    ['#/unbekannt', 'launchpad'],
    ['#/kalkulationen', 'launchpad'],
  ])('%s → %s', (hash, page) => {
    expect(parseHash(hash).page).toBe(page)
  })
})

describe('hrefFor', () => {
  it('ist die Umkehrung von parseHash', () => {
    for (const page of ['launchpad', 'kalkulation'] as const) expect(parseHash(hrefFor({ page })).page).toBe(page)
    expect(hrefFor({ page: 'kalkulation' })).toBe('#/kalkulation')
    expect(hrefFor({ page: 'launchpad' })).toBe('#/')
  })
})

describe('routeForTcode', () => {
  it.each(['/nKA01', '/NKA01', '/nka01', '  /nKA01  ', 'KA01', 'ka01'])('%s öffnet die Kalkulation', (code) => {
    expect(routeForTcode(code)).toEqual({ page: 'kalkulation' })
  })
  it('/n allein führt zum Launchpad', () => {
    expect(routeForTcode('/n')).toEqual({ page: 'launchpad' })
    expect(routeForTcode(' /N ')).toEqual({ page: 'launchpad' })
  })
  it.each(['', '/nKA99', 'KA0', '/nKA01X', 'nKA01', '/n KA01'])('%s ist unbekannt', (code) => {
    expect(routeForTcode(code)).toBeNull()
  })
})

describe('Arbeitsplätze', () => {
  it.each([
    ['#/arbeitsplaetze', { page: 'arbeitsplaetze' }],
    ['#/arbeitsplaetze/3101', { page: 'arbeitsplatz', nummer: '3101' }],
    ['#/arbeitsplaetze/AB%2F1', { page: 'arbeitsplatz', nummer: 'AB/1' }],
    ['#/arbeitsplatz-anlegen', { page: 'arbeitsplatz-anlegen' }],
    ['#/arbeitsplatz-anlegen/3201', { page: 'arbeitsplatz-anlegen', vorlage: '3201' }],
    ['#/arbeitsplatz-aendern', { page: 'arbeitsplatz-einstieg' }],
    ['#/betriebskalender', { page: 'betriebskalender' }],
    ['#/schichtmodelle', { page: 'schichtmodelle' }],
  ] as const)('%s', (hash, route) => {
    expect(parseHash(hash)).toEqual(route)
    expect(parseHash(hrefFor(route))).toEqual(route)
  })
  it.each([
    ['/nCR01', { page: 'arbeitsplaetze' }],
    ['cr01', { page: 'arbeitsplaetze' }],
    ['/nCR02', { page: 'arbeitsplatz-einstieg' }],
    ['/nCR02 3101', { page: 'arbeitsplatz', nummer: '3101' }],
    ['/ncr02  abc-1', { page: 'arbeitsplatz', nummer: 'abc-1' }],
    ['/nSCAL', { page: 'betriebskalender' }],
    ['/nOP4A', { page: 'schichtmodelle' }],
  ] as const)('Transaktion %s', (code, route) => {
    expect(routeForTcode(code)).toEqual(route)
  })
  it('CR01 mit Nummer gibt es nicht', () => {
    expect(routeForTcode('/nCR01 3101')).toBeNull()
  })
})

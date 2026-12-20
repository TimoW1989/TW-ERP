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

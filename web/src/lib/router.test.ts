import { describe, expect, it } from 'vitest'
import { hrefFor, parseHash, routeForTcode, startRoute } from './router'

describe('parseHash', () => {
  it.each([
    ['', 'launchpad'],
    ['#', 'launchpad'],
    ['#/', 'launchpad'],
    ['#/kalkulation', 'kalkulation'],
    ['#/kalkulation/', 'kalkulation'],
    ['#/Kalkulation', 'kalkulation'],
    ['#/unbekannt', 'launchpad'],
    ['#/kalkulationenx', 'launchpad'],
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

describe('Kalkulation: Routen, Transaktionscodes und Links', () => {
  it.each([
    ['#/kalkulationen', { page: 'kalkulationen' }],
    ['#/kalkulationen/12', { page: 'kalkulation-bearbeiten', nummer: 12 }],
    ['#/kalkulation/vorlage/12', { page: 'kalkulation', vorlage: '12' }],
    ['#/kalkulation/beispiel', { page: 'kalkulation', vorlage: 'beispiel' }],
    ['#/t/KA03', { page: 'kalkulationen' }],
    ['#/t/ka02/7', { page: 'kalkulation-bearbeiten', nummer: 7 }],
    ['#/t/CR02%203101', { page: 'arbeitsplatz', nummer: '3101' }],
    ['#/t/XX99', { page: 'launchpad' }],
  ] as const)('%s', (hash, route) => {
    expect(parseHash(hash)).toEqual(route)
  })
  it('hrefFor ist die Umkehrung von parseHash', () => {
    for (const r of [{ page: 'kalkulationen' }, { page: 'kalkulation-bearbeiten', nummer: 12 }, { page: 'kalkulation', vorlage: '3' }, { page: 'kalkulation', vorlage: 'beispiel' }, { page: 'kalkulation' }] as const) {
      expect(parseHash(hrefFor(r))).toEqual(r)
    }
  })
  it('/nKA02 12, KA02 ohne Nummer und KA03', () => {
    expect(routeForTcode('/nKA02 12')).toEqual({ page: 'kalkulation-bearbeiten', nummer: 12 })
    expect(routeForTcode('/nka02')).toEqual({ page: 'kalkulationen' })
    expect(routeForTcode('KA03')).toEqual({ page: 'kalkulationen' })
  })
  it('?t=KA03 hat Vorrang vor dem Hash und wird umgeschrieben', () => {
    expect(startRoute('?t=KA03', '#/arbeitsplaetze')).toEqual({ route: { page: 'kalkulationen' }, umschreiben: true })
    expect(startRoute('?t=KA02%2012', '')).toEqual({ route: { page: 'kalkulation-bearbeiten', nummer: 12 }, umschreiben: true })
    expect(startRoute('?t=XX', '#/arbeitsplaetze')).toEqual({ route: { page: 'arbeitsplaetze' }, umschreiben: false })
    expect(startRoute('', '#/kalkulationen')).toEqual({ route: { page: 'kalkulationen' }, umschreiben: false })
  })
})

describe('Schnittwerte (KA11)', () => {
  it('öffnet die Pflege über Hash und Transaktionscode', () => {
    expect(parseHash('#/schnittwerte')).toEqual({ page: 'schnittwerte' })
    expect(routeForTcode('/nka11')).toEqual({ page: 'schnittwerte' })
    expect(hrefFor({ page: 'schnittwerte' })).toBe('#/schnittwerte')
  })
})

describe('Kapazitätsübersicht CM01', () => {
  it.each(['/nCM01', 'cm01', '/NCM01'])('%s öffnet die Kapazitätsübersicht', (code) => {
    expect(routeForTcode(code)).toEqual({ page: 'kapazitaet' })
  })
  it('#/kapazitaet und #/t/CM01, Rundreise über hrefFor', () => {
    expect(parseHash('#/kapazitaet')).toEqual({ page: 'kapazitaet' })
    expect(parseHash('#/t/CM01')).toEqual({ page: 'kapazitaet' })
    expect(hrefFor({ page: 'kapazitaet' })).toBe('#/kapazitaet')
    expect(startRoute('?t=CM01', '')).toEqual({ route: { page: 'kapazitaet' }, umschreiben: true })
  })
})

describe('Benutzerverwaltung', () => {
  it.each([
    [{ page: 'benutzer' }, '#/benutzer'],
    [{ page: 'benutzer-detail', id: 'neu' }, '#/benutzer/neu'],
    [{ page: 'rollen' }, '#/rollen'],
    [{ page: 'rolle', id: 'a1' }, '#/rollen/a1'],
    [{ page: 'rolle', id: 'neu', vorlage: 'a1' }, '#/rollen/neu/a1'],
    [{ page: 'passwort' }, '#/passwort'],
  ] as const)('%o ↔ %s', (route, hash) => {
    expect(hrefFor(route)).toBe(hash)
    expect(parseHash(hash)).toEqual(route)
  })
  it('SU01, SU3, PFCG und EX', () => {
    expect(routeForTcode('/nSU01')).toEqual({ page: 'benutzer' })
    expect(routeForTcode('su3')).toEqual({ page: 'passwort' })
    expect(routeForTcode('/nPFCG')).toEqual({ page: 'rollen' })
    expect(routeForTcode('/nEX')).toEqual({ page: 'abmelden' })
  })
})

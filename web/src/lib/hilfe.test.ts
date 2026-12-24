import { describe, expect, it } from 'vitest'
import { HILFE, STARTHILFE, sucheHilfe, type Hilfe } from './hilfe'
import { seitencode } from './pfad'
import { hrefFor, parseHash, TCODES } from './router'

const CODES = Object.keys(TCODES)
const finde = (eingabe: string) => sucheHilfe(eingabe, CODES).map((t) => t.code)

describe('Hilfetexte', () => {
  it('jeder Transaktionscode hat eine Hilfe, und keine Hilfe gehört zu einem Code, den es nicht gibt', () => {
    expect(CODES.filter((c) => !HILFE[c])).toEqual([])
    expect(Object.keys(HILFE).filter((c) => !TCODES[c])).toEqual([])
  })

  it.each(Object.entries({ START: STARTHILFE, ...HILFE }))('%s: kurz und vollständig', (code, h: Hilfe) => {
    expect(h.titel.length).toBeGreaterThan(2)
    expect(h.wozu.length).toBeGreaterThan(20)
    expect(h.wozu.length).toBeLessThanOrEqual(170)
    expect(h.schritte.length).toBeGreaterThanOrEqual(3)
    expect(h.schritte.length).toBeLessThanOrEqual(5)
    for (const s of h.schritte) { expect(s.length).toBeLessThanOrEqual(130); expect(s).toMatch(/[.?]$/) }
    expect(h.verwandt.length).toBeGreaterThan(0)
    expect(h.verwandt.filter((v) => !TCODES[v] || v === code)).toEqual([])
    expect(new Set(h.verwandt).size).toBe(h.verwandt.length)
    expect(h.suche.length).toBeGreaterThan(1)
  })

  it('jede Seite außer der Startseite führt zu einer Hilfe', () => {
    const adressen = [...Object.values(TCODES).filter((r) => r.page !== 'abmelden').map(hrefFor), '#/anfragen/1/2', '#/anfragen/1/staffel', '#/kalkulationen/12', '#/benutzer/neu', '#/rollen/neu', '#/vorartikel/5', '#/arbeitsplaetze/3101', '#/arbeitsplatz-anlegen']
    expect(adressen.filter((a) => !HILFE[seitencode(parseHash(a), () => true) ?? ''])).toEqual([])
  })
})

describe('Suche in Alltagssprache', () => {
  it.each([
    ['Angebot schreiben', 'VA21'], ['Preis für Platte', 'VK33'], ['neuer Kunde', 'BP01'], ['Passwort vergessen', 'SU01'], ['was ist zu tun', 'SBWP'], ['Maschine', 'CR01'],
    ['ka21', 'KA21'], ['Wie schreibe ich ein Angebot?', 'VA21'], ['Feiertag', 'SCAL'], ['Strompreis', 'OP4E'], ['Zeugnis suchen', 'MSC3'],
    ['Pressform', 'CF02'], ['Säge', 'CR02'], ['Klemmrand', 'CR02'], ['Presse', 'CR02'],
  ])('%s', (eingabe, code) => {
    expect(finde(eingabe)[0]).toBe(code)
  })

  it('leer zeigt alle, Unbekanntes nichts, und es erscheinen nur die übergebenen Codes', () => {
    expect(finde('')).toHaveLength(CODES.length)
    expect(finde('qqqq')).toEqual([])
    expect(sucheHilfe('Angebot', ['KA21']).map((t) => t.code)).not.toContain('VA21')
  })
})

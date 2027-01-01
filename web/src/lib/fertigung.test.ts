import { describe, expect, it, vi } from 'vitest'
import { fertigungsauftrag, gang } from '../testdaten/fertigung'
import { abweichungstext, dauer, eingabeZu, formularZu, mengentext, neuerSchluessel, resttage, wunschtext, zeilentext } from './fertigung'
import { parseNumber } from './format'

const glatt = (t: string) => t.replace(/\u00A0/g, ' ')

describe('Anzeige der Fertigung', () => {
  it('zählt die Tage bis zum letzten Tag einer Frist, auch über die Zeitumstellung', () => {
    expect([resttage('2027-03-30', '2027-03-20'), resttage('2027-03-30', '2027-03-30'), resttage('2027-03-30', '2027-03-31')]).toEqual([10, 0, -1])
  })
  it.each([[0, '0 min'], [1.5, '1,5 min'], [45, '45 min'], [59.9, '60 min'], [60, '1 h'], [105.4, '1 h 45 min'], [-90, '-1 h 30 min']])('%s Minuten sind %s', (min, text) => expect(glatt(dauer(min))).toBe(text))
  it('nennt nur Mengen, die es gibt, und Gründe mit ihrem Namen', () => {
    expect(mengentext({ gut: 98, ausschuss: 2, nacharbeit: 0, klaerung: 1 })).toBe('98 gut, 2 Ausschuss, 1 in Klärung')
    expect(zeilentext([{ topf: 'Gut', menge: 5 }, { topf: 'Ausschuss', menge: 1, grund: 'X' }, { topf: 'Nacharbeit', menge: 2, grund: 'WEG' }], new Map([['X', 'Kratzer']]))).toBe('5 gut, 1 Ausschuss (Kratzer), 2 Nacharbeit (WEG)')
  })
  it('sagt, was der Kunde will', () => {
    expect(wunschtext({ storno: true })).toBe('Der Kunde hat storniert.')
    expect(wunschtext({ menge: 0 })).toBe('Der Kunde braucht davon nichts mehr.')
    expect(glatt(wunschtext({ menge: 130, bestellt: 130 }))).toBe('Der Kunde will jetzt 130 St.')
    expect(glatt(wunschtext({ menge: 70, bestellt: 130 }))).toBe('Bestellt sind jetzt 130 St. Dieser Auftrag braucht davon 70 St.')
    expect(glatt(wunschtext({ menge: 0, bestellt: 50 }))).toBe('Bestellt sind jetzt 50 St. Von diesem Auftrag ist nichts mehr nötig.')
    expect(glatt(wunschtext({ menge: 80, artikel: '50000001', index: 'C' }))).toBe('Der Kunde will jetzt 80 St und Teil 50000001/C.')
  })
  it('nennt, wie viel mehr oder weniger eingeplant ist', () => expect([15, -5, 0].map((n) => glatt(abweichungstext(n)))).toEqual(['15 St mehr eingeplant als bestellt', '5 St weniger eingeplant als bestellt', '']))
  it('bildet auch ohne randomUUID gültige Schlüssel', () => {
    vi.stubGlobal('crypto', { getRandomValues: <T extends Uint8Array>(b: T) => b.fill(255) as T })
    expect(neuerSchluessel()).toBe('ffffffff-ffff-4fff-bfff-ffffffffffff')
    vi.unstubAllGlobals()
  })
})

describe('Formular CO02', () => {
  const a = fertigungsauftrag({ arbeitsgaenge: [gang({ stueckzeitMin: 1.25, bedienanteil: 0.5 })] })
  it('schickt unverändert, was geladen ist', () => {
    const { eingabe, fehler } = eingabeZu(formularZu(a), a, '', true, parseNumber)
    expect(fehler).toEqual({})
    expect(eingabe).toMatchObject({ version: 5, menge: 100, endtermin: '2027-03-15', arbeitsgaenge: [{ id: 'g1', ruestzeitMin: 45, stueckzeitMin: 1.25, bedienanteil: 0.5, programm: 'O1001', entfaellt: false }] })
  })
  it('lässt Vorgabezeiten weg, die der Benutzer nicht sieht, statt sie zu löschen', () => {
    const { eingabe } = eingabeZu(formularZu(a), a, '', false, parseNumber)
    expect(JSON.stringify(eingabe)).not.toMatch(/ruestzeitMin|stueckzeitMin/)
  })
  it('beim Zuschnitt zählen die Teile je Zuschnitt, sonst die Menge je Teil', () => {
    const zeile = { id: 'm1', zeile: 1, bezeichnung: 'Platte', artikel: null, index: null, werkstoff: null, masse: null, teileJeZuschnitt: 4, kgJeZuschnitt: 2.5, mengeJeTeil: 0, einheit: 'STK', verschnittProzent: 5, beigestellt: false, unterteil: null, bedarf: 25, bedarfKg: 65.6, chargenpflichtig: false, zuschnitte: true, bedarfseinheit: 'STK', zugeordnetKg: 0, offen: 25, mehrKg: null, mehrProzent: null, einsaetze: [] }
    const b = fertigungsauftrag({ material: [zeile, { ...zeile, id: 'm2', teileJeZuschnitt: null, kgJeZuschnitt: null, mengeJeTeil: 2 }] })
    const f = formularZu(b)
    const { eingabe } = eingabeZu({ ...f, material: f.material.map((m) => (m.teileJeZuschnitt === null ? m : { ...m, teileJeZuschnitt: '6' })) }, b, '', true, parseNumber)
    expect(eingabe).toMatchObject({ material: [{ teileJeZuschnitt: 6, kgJeZuschnitt: 2.5 }, { teileJeZuschnitt: null, mengeJeTeil: 2 }] })
    expect(Object.keys(eingabeZu({ ...f, material: f.material.map((m) => ({ ...m, teileJeZuschnitt: '1,5' })) }, b, '', true, parseNumber).fehler)).toContain('material[0].teileJeZuschnitt')
  })
  it('meldet falsche Zahlen am Feld', () => {
    const f = formularZu(a)
    const { fehler } = eingabeZu({ ...f, menge: '2,5', ausschussProzent: 'viel', gaenge: f.gaenge.map((g) => ({ ...g, stueckzeitMin: 'x' })) }, a, '', true, parseNumber)
    expect(Object.keys(fehler).sort()).toEqual(['arbeitsgaenge[0].stueckzeitMin', 'ausschussProzent', 'menge'])
    expect(eingabeZu({ ...f, ausschussProzent: '12.5' }, a, '', true, parseNumber).fehler).toEqual({ ausschussProzent: 'Bitte Komma verwenden: 12,5.' })
  })
})

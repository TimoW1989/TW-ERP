import { describe, expect, it } from 'vitest'
import { bereichstext, leerePressenfrage, leeresPresszeitformular, lueckentext, pressenfrageAus, presszeitformularAus, presszeitformularZuEingabe, presszeitname, rohdickentext, type Presszeit } from './pressen'
import { formatAusPresse, leeresFormat, pressformatHinweise, pressformatText, type Pressformat } from './verschnitt'

const Z: Presszeit = {
  id: 'a', werkstoff: 'PE1000', werkstoffBezeichnung: 'PE', presse: null, presseBezeichnung: null, dickeVonMm: 10, dickeBisMm: 50.5, vorbereitungMin: 15, heizenMin: 22, haltenMin: 11,
  kuehlenMin: 33, entnahmeMin: 15, zyklusMin: 81, vorbereitungBestimmt: false, jePlatte: [], bemerkung: null, version: 3, geaendertAm: '2026-12-24T08:00:00Z',
}
const GROSS: Pressformat = { form: 'BM-1', bezeichnung: 'Form 12×2', laengeMm: 12250, breiteMm: 2080, presse: 'Presse 12×2', dickeVonMm: 10, dickeBisMm: 100, besaeumrandMm: 15 }

describe('Presszeiten (OP4P)', () => {
  it('Formular und Eingabe passen zusammen', () => {
    const { eingabe, fehler } = presszeitformularZuEingabe(presszeitformularAus(Z), Z.version)
    expect(fehler).toEqual({})
    expect(eingabe).toEqual({ werkstoff: 'PE1000', presse: null, dickeVonMm: 10, dickeBisMm: 50.5, vorbereitungMin: 15, heizenMin: 22, haltenMin: 11, kuehlenMin: 33, entnahmeMin: 15, bemerkung: null, version: 3 })
  })
  it('meldet am Feld, was keine Zahl ist; Pflichtfelder prüft der Server', () => {
    const { eingabe, fehler } = presszeitformularZuEingabe({ ...leeresPresszeitformular(), heizenMin: 'x', haltenMin: '4.5' }, 0)
    expect(Object.keys(fehler)).toEqual(['heizenMin', 'haltenMin'])
    expect(eingabe).toMatchObject({ werkstoff: null, dickeVonMm: null })
  })
  it('Texte', () => {
    expect(bereichstext({ vonMm: 20, bisMm: 20 })).toBe('20 mm')
    expect(presszeitname(Z)).toBe('PE1000, 10 bis 50,5 mm, alle Pressen')
    expect(lueckentext({ werkstoff: 'PE1000', presse: '5101', bezeichnung: 'Presse 12×2', bereiche: [{ vonMm: 10, bisMm: 19.9 }, { vonMm: 80.1, bisMm: 100 }] })).toBe('PE1000 auf 5101 Presse 12×2: 10 bis 19,9 mm und 80,1 bis 100 mm')
    expect(lueckentext({ werkstoff: 'PE1000', presse: null, bezeichnung: null, bereiche: [{ vonMm: 10, bisMm: 19.9 }] })).toBe('PE1000: 10 bis 19,9 mm')
    expect(rohdickentext({ rohdickeMm: 22, rohdickeBisMm: null, hobelzugabeMm: 2, pressen: [] })).toBe('Rohdicke mindestens 22 mm: Fertigdicke und 2 mm Hobelzugabe insgesamt.')
    expect(rohdickentext({ rohdickeMm: 20, rohdickeBisMm: 24, hobelzugabeMm: null, pressen: [] })).toBe('Rohdicke 20 mm, pressblank: Die gelieferte Platte darf 20 bis 24 mm dick sein (Toleranz −0/+4 mm). Geprüft wird jede Presse mit 20 mm.')
  })
  it('Auskunft: Zahlen mit Komma gehen als Punkt hinaus, leere Felder fehlen', () => {
    expect(pressenfrageAus({ ...leerePressenfrage(), werkstoff: 'PE1000', dicke: '100,1', gehobelt: true })).toEqual({ frage: 'werkstoff=PE1000&dicke=100.1&gehobelt=true', fehler: {} })
    expect(pressenfrageAus({ ...leerePressenfrage(), dicke: 'x' }).fehler).toHaveProperty('dicke')
  })
})

describe('Pressformate im Verschnittplan (KA31)', () => {
  it('füllt eine Zeile und nennt Presse und Dicke', () => {
    expect(formatAusPresse(2, GROSS)).toMatchObject({ key: 2, laenge: '12.250', breite: '2.080', anzahl: '' })
    expect(pressformatText(GROSS)).toContain('10 bis 100 mm dick')
    expect(pressformatText({ ...GROSS, dickeVonMm: null, dickeBisMm: null })).not.toContain('dick')
  })
  it('warnt ab 100,1 mm auf der 12×2, bei genau 100 mm nicht', () => {
    const f = [formatAusPresse(1, GROSS)]
    expect(pressformatHinweise(f, [GROSS], 100)).toEqual([])
    expect(pressformatHinweise(f, [GROSS], 100.1)).toHaveLength(1)
    expect(pressformatHinweise(f, [GROSS], 100.1)[0]).toContain('10 bis 100 mm, dieser Plan braucht 100,1 mm')
    // Kann eine zweite Presse mit demselben Format die Dicke, gibt es nichts zu melden.
    expect(pressformatHinweise(f, [GROSS, { ...GROSS, form: 'BM-2', dickeBisMm: 200 }], 100.1)).toEqual([])
    expect(pressformatHinweise([leeresFormat(1), { ...leeresFormat(2), laenge: '3000', breite: '1000' }], [GROSS], 200)).toEqual([])
  })
})

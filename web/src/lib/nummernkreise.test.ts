import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import { freiText, fuellgradText, kreisformularAus, kreisformularZuEingabe, type Nummernkreis } from './nummernkreise'

const kreis = (x: Partial<Nummernkreis> = {}): Nummernkreis => ({
  kreis: 'material.artikel.eigenhalbzeug', modul: 'Material', bezeichnung: 'Artikel Eigenhalbzeug', format: '{N}', jahr: null, von: 30_000_001, bis: 39_999_999,
  letzteNummer: '30000005', naechsteNummer: '30000006', frei: 9_999_994, fuellgradProzent: 0.00005, warnschwelleProzent: 90, warnung: false, erschoepft: false,
  uebersteuert: false, benutzt: true, version: 2, ...x,
})

describe('Nummernkreise (SNRO)', () => {
  it('Formular hin und zurück für beliebige Bereiche', () => {
    fc.assert(fc.property(fc.integer({ min: 1, max: 999_999_999 }), fc.integer({ min: 1, max: 999_999_999 }), fc.integer({ min: 50, max: 99 }), (von, bis, warnschwelleProzent) => {
      const { eingabe, fehler } = kreisformularZuEingabe(kreisformularAus(kreis({ von, bis, warnschwelleProzent })), 2)
      expect(fehler).toEqual({})
      expect(eingabe).toEqual({ von, bis, warnschwelleProzent, version: 2 })
    }))
  })
  it('Leerzeichen zum Gliedern erlaubt, Buchstaben und Kommas nicht; ohne Bereich leer', () => {
    expect(kreisformularZuEingabe({ von: '30 000 001', bis: '39 999 999', warnschwelle: '90' }, 0).eingabe).toMatchObject({ von: 30_000_001, bis: 39_999_999 })
    expect(Object.keys(kreisformularZuEingabe({ von: 'abc', bis: '1,5', warnschwelle: '' }, 0).fehler)).toEqual(['von', 'bis', 'warnschwelleProzent'])
    expect(kreisformularZuEingabe(kreisformularAus(kreis({ von: null, bis: null })), 0).eingabe).toMatchObject({ von: null, bis: null })
  })
  it('Füllgrad und freie Nummern zum Lesen', () => {
    expect(fuellgradText(kreis())).toBe('unter 0,1 %')
    expect(fuellgradText(kreis({ fuellgradProzent: 92.34 }))).toBe('92,3 %')
    expect(fuellgradText(kreis({ benutzt: false, fuellgradProzent: 0 }))).toBe('0 %')
    expect(fuellgradText(kreis({ fuellgradProzent: null }))).toBe('–')
    expect([freiText(kreis()), freiText(kreis({ frei: null }))]).toEqual(['9.999.994', 'unbegrenzt'])
  })
})

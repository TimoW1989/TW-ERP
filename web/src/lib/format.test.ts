import { describe, expect, it } from 'vitest'
import * as fc from 'fast-check'
import { formatCurrency, formatNumber, formatPercent, formatQuantity, gruppiert, parseNumber, zahlmeldung } from './format'

const NBSP = '\u00A0'

describe('formatNumber', () => {
  it('deutsches Format mit Tausenderpunkt und Komma', () => {
    expect(formatNumber(1234.56)).toBe('1.234,56')
    expect(formatNumber(1251.5)).toBe('1.251,50')
    expect(formatNumber(0)).toBe('0,00')
    // Rundet auf null: kein „−0,00“.
    expect([formatNumber(-0.001), formatNumber(-0), formatNumber(-0.01)]).toEqual(['0,00', '0,00', '-0,01'])
    expect(formatNumber(-3.5)).toBe('-3,50')
  })
  it('Nachkommastellen wählbar', () => {
    expect(formatNumber(12, 1)).toBe('12,0')
    expect(formatNumber(10890, 0)).toBe('10.890')
    expect(formatNumber(0.925, 3)).toBe('0,925')
  })
})

describe('formatCurrency, formatPercent, formatQuantity', () => {
  it('Betrag mit geschütztem Leerzeichen vor €', () => {
    expect(formatCurrency(25.03)).toBe(`25,03${NBSP}€`)
    expect(formatCurrency(1251.5)).toBe(`1.251,50${NBSP}€`)
  })
  it('Satz mit einer Nachkommastelle', () => {
    expect(formatPercent(8)).toBe(`8,0${NBSP}%`)
  })
  it('Menge ganzzahlig mit Einheit', () => {
    expect(formatQuantity(50)).toBe(`50${NBSP}Stk`)
    expect(formatQuantity(1500, 'kg')).toBe(`1.500${NBSP}kg`)
  })
})

describe('parseNumber', () => {
  it.each([
    ['50', 50],
    ['1.234,56', 1234.56],
    ['1234,5', 1234.5],
    ['-3,5', -3.5],
    [' 1 000 ', 1000],
    ['0', 0],
    ['12.345.678', 12345678],
  ])('%s → %d', (text, value) => {
    expect(parseNumber(text)).toBe(value)
  })
  it.each(['', 'abc', '1,2,3', '1.23,4', '12.3456', ',5', '5,', '1e3', '--1', '0x10', '0.016', '0.125', '-0.500', '00.125', '012.345', '0.125,5', '2.5', '1.5000', '1.000.00', '10 50', '1 5', '1.000 000'])('%s → NaN', (text) => {
    expect(parseNumber(text)).toBeNaN()
  })
})

describe('zahlmeldung', () => {
  it.each([
    ['0.016', 'Bitte Komma verwenden: 0,016.'], ['0.125', 'Bitte Komma verwenden: 0,125.'], ['2.5', 'Bitte Komma verwenden: 2,5.'], ['-12.3456', 'Bitte Komma verwenden: -12,3456.'], ['1,234.56', 'Bitte Komma verwenden: 1.234,56.'],
    ['abc', 'Keine Zahl.'], ['1.2.3', 'Keine Zahl.'], ['5,', 'Keine Zahl.'],
  ])('%s → %s', (text, meldung) => {
    expect(zahlmeldung(text, 'Keine Zahl.')).toBe(meldung)
  })
})

describe('gruppiert', () => {
  it.each([['1500', '1.500'], ['1.500', '1.500'], ['1500,50', '1.500,50'], [' 1 000 ', '1.000'], ['-1234567,1', '-1.234.567,1'], ['12', '12'], ['0,016', '0,016'], ['0.016', '0.016'], ['abc', 'abc'], ['', '']])('%s → %s', (text, value) => {
    expect(gruppiert(text)).toBe(value)
  })
})

describe('Eigenschaften', () => {
  it('Ein Punkt zählt genau dann, wenn er Tausender trennt: 1 bis 3 Ziffern (erste nicht 0), dann Gruppen zu drei', () => {
    // Unabhängig vom Regelausdruck beschrieben: Gruppen zerlegen und einzeln prüfen.
    const gruppen = fc.array(fc.string({ unit: fc.constantFrom(...'0123456789'), minLength: 1, maxLength: 5 }), { minLength: 2, maxLength: 4 })
    return fc.assert(
      fc.property(gruppen, fc.option(fc.string({ unit: fc.constantFrom(...'0123456789'), minLength: 1, maxLength: 4 })), (g, nach) => {
        const [erste = '', ...rest] = g
        const echt = erste.length <= 3 && !erste.startsWith('0') && rest.every((x) => x.length === 3)
        const text = g.join('.') + (nach === null ? '' : `,${nach}`)
        const n = parseNumber(text)
        if (echt) {
          expect(n).toBe(Number(g.join('') + (nach === null ? '' : `.${nach}`)))
          expect(gruppiert(text)).toBe(text)
        } else {
          expect(n).toBeNaN()
          expect(gruppiert(text)).toBe(text)
        }
      }),
      { numRuns: 500 },
    )
  })
  it('Gruppieren ändert nie den Wert', () => {
    return fc.assert(fc.property(fc.stringMatching(/^-?\d{1,12}(,\d{1,4})?$/), (t) => { expect(parseNumber(gruppiert(t))).toBe(parseNumber(t)) }))
  })
  it('parse(format(x)) == x für Beträge mit zwei Nachkommastellen', () => {
    fc.assert(
      fc.property(fc.integer({ min: -1e12, max: 1e12 }), (cents) => {
        const x = cents / 100
        expect(parseNumber(formatNumber(x))).toBe(x)
      }),
    )
  })
  it('format liefert immer genau zwei Nachkommastellen', () => {
    fc.assert(
      fc.property(fc.double({ min: -1e9, max: 1e9, noNaN: true }), (x) => {
        expect(formatNumber(x)).toMatch(/^-?\d{1,3}(?:\.\d{3})*,\d{2}$/)
      }),
    )
  })
})

import { describe, expect, it } from 'vitest'
import * as fc from 'fast-check'
import { formatCurrency, formatNumber, formatPercent, formatQuantity, parseNumber } from './format'

const NBSP = '\u00A0'

describe('formatNumber', () => {
  it('deutsches Format mit Tausenderpunkt und Komma', () => {
    expect(formatNumber(1234.56)).toBe('1.234,56')
    expect(formatNumber(1251.5)).toBe('1.251,50')
    expect(formatNumber(0)).toBe('0,00')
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
  it.each(['', 'abc', '1,2,3', '1.23,4', '12.3456', ',5', '5,', '1e3', '--1', '0x10'])('%s → NaN', (text) => {
    expect(parseNumber(text)).toBeNaN()
  })
})

describe('Eigenschaften', () => {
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

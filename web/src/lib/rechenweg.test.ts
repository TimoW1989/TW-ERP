import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import { kurzfassung, teile } from './rechenweg'

const RUESTEN = '0010: 15 min / 60 × (110,00 + 0,00 + 35,00) €/h; 0020: 5 min / 60 × (18,00 + 0,00 + 40,00) €/h; 0030: 25 min / 60 × (58,00 + 0,00 + 37,00) €/h; 0040: 10 min / 60 × (30,00 + 0,00 + 42,00) €/h'

describe('Rechenweg im Kalkulationsschema', () => {
  it('kurze Rechenwege bleiben stehen', () => {
    expect(kurzfassung('8 % von Zeile 10')).toBeNull()
    expect(kurzfassung('30 + 40 + 41 + 42 + 50 + 60 + 70')).toBeNull()
    expect(kurzfassung('0010: 45 min / 60 × (52,00 + 0,60 + 36,00) €/h')).toBeNull()
  })
  it('Rüsten und Laufen: Zahl der Arbeitsgänge und Summe der Zeiten', () => {
    expect(kurzfassung(RUESTEN)).toBe('4 Arbeitsgänge · 55 min')
    // 0,62 + 0,8 = 1,42 min je Stück
    expect(kurzfassung('0010: 50 × 0,62 min / 60 × (110,00) €/h; 0020: 50 × 0,8 min / 60 × (18,00) €/h')).toBe('2 Arbeitsgänge · 50 × 1,42 min')
    // Zwei Lose; Tausenderpunkt; Rüsten und Laufen in einer Zeile: 15 + 50 × 0,5 = 40
    expect(kurzfassung('0010: 2 × 15 min / 60 × 1 €/h; 0020: 2 × 5 min / 60 × 1 €/h')).toBe('2 Arbeitsgänge · 2 × 20 min')
    expect(kurzfassung('0010: 1.000 × 0,5 min / 60 × 1 €/h; 0020: 1.000 × 0,25 min / 60 × 1 €/h')).toBe('2 Arbeitsgänge · 1.000 × 0,75 min')
    expect(kurzfassung('0010: 15 min / 60 × 1 €/h; 0010: 50 × 0,5 min / 60 × 1 €/h')).toBe('1 Arbeitsgang · 40 min')
  })
  it('getrennt nach Maschine und Lohn zählt jede Zeit einmal', () => {
    expect(kurzfassung('0010: 15 min / 60 × 110,00 €/h; 0020: 5 min / 60 × 18,00 €/h; 0010: 15 min / 60 × 35,00 €/h; 0020: 5 min / 60 × 40,00 €/h')).toBe('2 Arbeitsgänge · 20 min')
  })
  it('Fremdleistung und Einmalkosten nennen die Bezeichnung, viele nur die Anzahl', () => {
    const fremd = '0050 Pulverbeschichten RAL 7016: max(50 Stk × 3,99 € = 199,50 €; 0,00 €) + 0,00 € mit Aufschlag'
    expect(teile(fremd)).toHaveLength(1)
    expect(kurzfassung(fremd)).toBe('0050 Pulverbeschichten RAL 7016')
    expect(kurzfassung('Programm: 45,00 €; Muster: 10,00 €')).toBe('Programm · Muster')
    expect(kurzfassung(Array.from({ length: 6 }, (_, i) => `Vorrichtung Nummer ${i}: 1,00 €`).join('; '))).toBe('6 Posten')
  })
  it('langer Freitext wird gekürzt, nie leer', () => {
    fc.assert(fc.property(fc.string({ minLength: 81, maxLength: 300 }).filter((s) => s.trim().length > 80), (s) => {
      const k = kurzfassung(s)
      return k === null || k.length > 0
    }))
  })
  it('teile verliert nichts', () => {
    expect(teile(RUESTEN).join('; ')).toBe(RUESTEN)
  })
})

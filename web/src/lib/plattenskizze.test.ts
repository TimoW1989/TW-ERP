import { describe, expect, it } from 'vitest'
import { ohneNummer, schrift, streifenmarken } from './plattenskizze'
import type { Planteil } from './verschnitt'

const s = (nr: number, x: number, y: number, laenge: number, breite: number) => ({ nr, x, y, laenge, breite })
const teil = (nr: number, kennung: string, x: number, y: number, laenge: number, breite: number): Planteil => ({ nr, kennung, x, y, laenge, breite, gedreht: false, lager: false })

describe('Beschriftung der Plattenzeichnung', () => {
  it('dreht den Text, wenn er so größer wird, und lässt weg, was zu klein wäre', () => {
    expect(schrift('1: 505 × 305', 200, 100)).toMatchObject({ hoch: false })
    expect(schrift('1: 505 × 305', 20, 200)).toEqual({ groesse: 16, hoch: true })
    expect(schrift('4', 25, 4)).toBeNull()
  })
  it('nennt Teile ohne Platz für ihre Nummer unter der Zeichnung mit ihrem Streifen', () => {
    const plan = { streifen: [s(1, 0, 0, 4000, 2000), s(2, 0, 0, 300, 2000)], teile: [teil(1, '4', 0, 0, 300, 50), teil(2, '4', 0, 55, 300, 50), teil(3, '1', 400, 0, 1000, 500), teil(4, '5', 5000, 0, 60, 40)] }
    expect(ohneNummer(plan, 0.08)).toEqual(['Platte: 1 × Zuschnitt 5 (60 × 40)', 'Streifen 2: 2 × Zuschnitt 4 (300 × 50)'])
    expect(ohneNummer(plan, 1)).toEqual([])
    const viele = { streifen: [s(1, 0, 0, 385, 2000), ...Array.from({ length: 5 }, (_, i) => s(i === 4 ? 9 : i + 2, 0, i * 65, 385, 60))], teile: Array.from({ length: 5 }, (_, i) => [teil(i, '1', 0, i * 65, 190, 60), teil(i, '1', 195, i * 65, 190, 60)]).flat() }
    expect(ohneNummer(viele, 0.05)).toEqual(['Streifen 2 bis 5, 9: je 2 × Zuschnitt 1 (190 × 60)'])
  })
  it('nennt schmale Streifen ohne Platz für ihre Nummer mit Maß', () => {
    expect(ohneNummer({ streifen: [s(1, 0, 0, 4000, 1000), s(2, 0, 0, 300, 30)], teile: [] }, 0.24)).toEqual(['Streifen 2: 300 × 30'])
  })
  it('setzt die Nummern der ersten Teilung an den Rand, dichte in mehrere Reihen, tiefere in ihre Ecke', () => {
    const m = streifenmarken({ streifen: [s(1, 0, 0, 1000, 2000), s(2, 1005, 0, 100, 2000), s(3, 1110, 0, 100, 2000), s(4, 0, 0, 1000, 500), s(5, 0, 0, 400, 500)] }, 0.1)
    expect(m.oben.map((x) => [x.nr, x.reihe])).toEqual([[1, 0], [2, 0], [3, 1]])
    expect(m.links).toEqual([])
    expect(m.reihenOben).toBe(2)
    expect(m.innen.map((x) => x.nr)).toEqual([4, 5])
    expect(m.innen[1]!.x).toBeGreaterThan(m.innen[0]!.x + 15)
    expect(m.ohnePlatz).toEqual([])
    const eng = streifenmarken({ streifen: [s(1, 0, 0, 4000, 420), s(2, 0, 425, 4000, 420), s(3, 1000, 0, 50, 420), s(4, 1055, 0, 50, 420), s(5, 2000, 0, 300, 40)] }, 0.24)
    expect(eng.innen.map((x) => [x.nr, x.hoch])).toEqual([[3, true], [4, true]])
    expect(eng.ohnePlatz).toEqual([5])
    expect(streifenmarken({ streifen: [s(1, 0, 0, 2000, 300), s(2, 0, 305, 2000, 300)] }, 0.1).links.map((x) => x.nr)).toEqual([1, 2])
  })
})

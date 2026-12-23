import { afterEach, describe, expect, it, vi } from 'vitest'
import { testIch } from '../testdaten/ich'
import { angebotszeile, faelligwert, hatLeitung, ladeUebersicht, uebersichtszeile } from './leitung'

afterEach(() => { vi.unstubAllGlobals() })
const z = (bei: string | null, ueberfaellig: number, heute: number, woche: number) => ({ bei, ueberfaellig, heute, woche })

describe('Zeile der Leitungsübersicht', () => {
  it('summiert, nennt die Zuständigen mit dem meisten Überfälligen und verlinkt jede Zahl auf ihre Zeilen', () => {
    const u = uebersichtszeile({ bezeichnung: 'Aufgaben', transaktion: 'SBWP', bei: [z('Vertrieb', 0, 1, 4), z('Kim & Co', 2, 0, 1), z('Kalkulator', 5, 0, 0), z('AV', 0, 0, 1)] })
    expect(u?.zahlen.map((l) => [l.text, l.href])).toEqual([
      ['7 überfällig', '#/aufgaben?sicht=Alle&faellig=Ueberfaellig'], ['1 heute', '#/aufgaben?sicht=Alle&faellig=Heute'], ['6 diese Woche', '#/aufgaben?sicht=Alle&faellig=Woche'],
    ])
    expect(u?.bei.map((l) => [l.name, l.href])).toEqual([
      ['Aufgaben, Kalkulator: 5 überfällig', '#/aufgaben?sicht=Alle&faellig=Ueberfaellig&bei=Kalkulator'],
      ['Aufgaben, Kim & Co: 2 überfällig', '#/aufgaben?sicht=Alle&faellig=Ueberfaellig&bei=Kim+%26+Co'],
      ['Aufgaben, Vertrieb: 4 diese Woche', '#/aufgaben?sicht=Alle&faellig=Woche&bei=Vertrieb'],
    ])
    expect(u?.weitere).toBe(1)
  })
  it('ohne Zuständigen führt der Link zu den nicht zugeordneten; ohne Fristen fehlt die Zeile', () => {
    expect(uebersichtszeile({ bezeichnung: 'Anfragen', transaktion: 'KA22', bei: [z(null, 1, 0, 0)] })?.bei[0]).toMatchObject({ text: 'niemandem zugeordnet 1', href: '#/anfragen?faellig=Ueberfaellig&bei=-' })
    expect(uebersichtszeile({ bezeichnung: 'Anfragen', transaktion: 'KA22', bei: [] })).toBeNull()
  })
})

describe('Angebote nach Gültigkeit', () => {
  const g = (...tage: string[]) => tage.map((gueltigBis) => ({ gueltigBis }))
  it('der letzte gültige Tag zählt noch, Sonntag gehört zur Woche, Montag nicht', () => {
    expect(angebotszeile(g('2026-12-22', '2026-12-23', '2026-12-27', '2026-12-28'), true, '2026-12-23', '2026-12-27')?.zahlen.map((l) => l.text)).toEqual(['1 abgelaufen', '1 gültig bis heute', '2 laufen diese Woche ab'])
    expect(angebotszeile(g('2026-12-28'), true, '2026-12-23', '2026-12-27')).toBeNull()
  })
  it('mehr als eine Seite steht als „+“ an der Zahl, die weitergeht', () => {
    expect(angebotszeile(g('2026-12-01', '2026-12-02'), false, '2026-12-23', '2026-12-27')?.zahlen.map((l) => l.text)).toEqual(['2+ abgelaufen'])
    expect(angebotszeile(g('2026-12-01', '2026-12-26'), false, '2026-12-23', '2026-12-27')?.zahlen.map((l) => l.text)).toEqual(['1 abgelaufen', '1+ laufen diese Woche ab'])
  })
})

describe('Rechte', () => {
  it('nur mit eigenem Recht, nicht als Gast; Angebote fragt sie nur mit deren Leserecht ab', async () => {
    expect(hatLeitung(testIch(['vorgang.alle.sehen']))).toBe(false)
    expect(hatLeitung(testIch(['vorgang.leitung.sehen']))).toBe(true)
    const gelesen: string[] = []
    vi.stubGlobal('fetch', vi.fn(async (url: string) => { gelesen.push(url); return new Response(JSON.stringify({ heute: '2026-12-23', wochenende: '2026-12-27', zeilen: [] }), { status: 200, headers: { 'Content-Type': 'application/json' } }) }))
    expect(await ladeUebersicht(testIch(['vorgang.leitung.sehen']), new AbortController().signal)).toEqual([])
    expect(gelesen).toEqual(['/api/vorgang/leitung'])
  })
  it('unbekannte Filterwerte zählen nicht', () => {
    expect([faelligwert('Heute'), faelligwert('heute'), faelligwert('toString')]).toEqual(['Heute', '', ''])
  })
})

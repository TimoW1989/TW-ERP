import { describe, expect, it } from 'vitest'
import { UEBERSICHT } from '../testdaten/kapazitaet'
import { tabellenzeilen, wochenkopf } from './kapazitaet'

describe('Kapazitätsübersicht', () => {
  it('zugeklappt nur Gruppen mit Anzahl', () => {
    expect(tabellenzeilen(UEBERSICHT, new Set()).map((z) => `${z.art} ${z.nummer}`)).toEqual(['gruppe BLE', 'gruppe NAC'])
    expect(tabellenzeilen(UEBERSICHT, new Set())[0]).toMatchObject({ anzahl: 2, offen: false })
  })
  it('aufgeklappte Gruppe zeigt ihre Arbeitsplätze direkt darunter', () => {
    expect(tabellenzeilen(UEBERSICHT, new Set(['BLE'])).map((z) => `${z.art} ${z.nummer}`)).toEqual(['gruppe BLE', 'platz 3101', 'platz 3201', 'gruppe NAC'])
  })
  it('Wochenkopf mit KW, Zeitraum und freien Tagen', () => {
    expect(wochenkopf(UEBERSICHT.wochen[0]!)).toEqual({ titel: 'KW 52', zeitraum: '21.12.–27.12.2026', frei: '25.12. 1. Weihnachtstag, 26.12. 2. Weihnachtstag' })
    expect(wochenkopf(UEBERSICHT.wochen[1]!)).toEqual({ titel: 'KW 53', zeitraum: '28.12.2026–03.01.2027', frei: '' })
  })
})

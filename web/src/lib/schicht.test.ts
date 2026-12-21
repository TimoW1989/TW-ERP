import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import { pruefeSchichtzeilen, stundenJeWoche, zeilenAusSchichten, type Schichtzeile } from './schicht'

const z = (wochentag: number, beginn: string, ende: string, pause = ''): Schichtzeile => ({ wochentag, beginn, ende, pause })

describe('Schichtmodell ändern (Editorzeilen)', () => {
  it('gespeicherte Schichten → Zeilen, sortiert nach Tag und Beginn', () => {
    expect(zeilenAusSchichten([
      { wochentag: 2, beginn: '06:00', ende: '14:00', pauseMinuten: 30 },
      { wochentag: 1, beginn: '14:00', ende: '22:00', pauseMinuten: 30 },
      { wochentag: 1, beginn: '06:00', ende: '14:00', pauseMinuten: 0 },
    ])).toEqual([z(1, '06:00', '14:00', '0'), z(1, '14:00', '22:00', '30'), z(2, '06:00', '14:00', '30')])
  })
  it('normalisiert Uhrzeiten, überspringt leere Zeilen, sortiert', () => {
    expect(pruefeSchichtzeilen([z(6, '6', '12', '15'), z(1, '', ''), z(1, '6:00', '14:30', '30')])).toEqual({
      schichten: [{ wochentag: 1, beginn: '06:00', ende: '14:30', pauseMinuten: 30 }, { wochentag: 6, beginn: '06:00', ende: '12:00', pauseMinuten: 15 }],
      fehler: null,
    })
  })
  it('ohne Schichten erlaubt (Modell vorübergehend ohne Arbeitszeit)', () => {
    expect(pruefeSchichtzeilen([])).toEqual({ schichten: [], fehler: null })
  })
  it.each([
    [[z(1, '06:00', '')], 'Zeile 1: Beginn und Ende als Uhrzeit eintragen, z. B. 06:00.'],
    [[z(1, '06:00', '14:00'), z(2, '25:00', '14:00')], 'Zeile 2: Beginn und Ende als Uhrzeit eintragen, z. B. 06:00.'],
    [[z(1, '06:00', '14:00', '-5')], 'Zeile 1: Pause in ganzen Minuten eintragen.'],
    [[z(1, '06:00', '14:00', '7,5')], 'Zeile 1: Pause in ganzen Minuten eintragen.'],
    [[z(8, '06:00', '14:00')], 'Zeile 1: Wochentag wählen.'],
  ])('Fehler nennt die Zeile: %j', (zeilen, fehler) => {
    expect(pruefeSchichtzeilen(zeilen)).toEqual({ schichten: [], fehler })
  })
  it('h je Woche: 5 × (8 h − 30 min) = 37,5; Nachtschicht über Mitternacht', () => {
    const { schichten } = pruefeSchichtzeilen([1, 2, 3, 4, 5].map((t) => z(t, '06:00', '14:00', '30')))
    expect(stundenJeWoche(schichten)).toBe(37.5)
    expect(stundenJeWoche([{ wochentag: 1, beginn: '22:00', ende: '06:00', pauseMinuten: 30 }])).toBe(7.5)
  })
  it('Rundreise: Zeilen aus Schichten ergeben dieselben Schichten (fast-check)', () => {
    const uhr = fc.tuple(fc.integer({ min: 0, max: 23 }), fc.integer({ min: 0, max: 59 })).map(([h, m]) => `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`)
    const schicht = fc.record({ wochentag: fc.integer({ min: 1, max: 7 }), beginn: uhr, ende: uhr, pauseMinuten: fc.integer({ min: 0, max: 120 }) })
    fc.assert(fc.property(fc.array(schicht, { maxLength: 12 }), (liste) => {
      const sortiert = [...liste].sort((a, b) => a.wochentag - b.wochentag || a.beginn.localeCompare(b.beginn))
      expect(pruefeSchichtzeilen(zeilenAusSchichten(liste)).schichten).toEqual(sortiert)
    }))
  })
})

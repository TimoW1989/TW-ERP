import { describe, expect, it } from 'vitest'
import type { Kalendertag } from './api'
import { gruppiereKalender } from './kalender'
import { baueSchichten, nettoMinuten, normalisiereUhrzeit } from './schicht'

const t = (datum: string, bezeichnung: string, art: Kalendertag['art'] = 'Betriebsurlaub'): Kalendertag => ({ id: datum, datum, bezeichnung, art, version: 1 })

describe('gruppiereKalender', () => {
  it('fasst aufeinanderfolgende Tage gleicher Bezeichnung zusammen, Feiertage bleiben einzeln', () => {
    const z = gruppiereKalender([t('2027-08-03', 'Urlaub'), t('2027-08-02', 'Urlaub'), t('2027-08-04', 'Urlaub'), t('2027-08-06', 'Urlaub'), t('2027-01-01', 'Neujahr', 'Feiertag')])
    expect(z.map((x) => [x.von, x.bis, x.tage.length])).toEqual([['2027-01-01', '2027-01-01', 1], ['2027-08-02', '2027-08-04', 3], ['2027-08-06', '2027-08-06', 1]])
  })
  it('über den Monatswechsel', () => {
    expect(gruppiereKalender([t('2027-07-31', 'U'), t('2027-08-01', 'U')])).toHaveLength(1)
  })
})

describe('Schichten', () => {
  it('normalisiert Uhrzeiten', () => {
    expect(['6', '6:00', '06:00', '23:59', '24:00', '6:5', 'x'].map(normalisiereUhrzeit)).toEqual(['06:00', '06:00', '06:00', '23:59', null, null, null])
  })
  it('Nettominuten über Mitternacht', () => {
    expect(nettoMinuten('22:00', '06:00', 30)).toBe(450)
    expect(nettoMinuten('00:00', '00:00', 0)).toBe(1440)
  })
  it('baut gleiche Schichten für alle gewählten Tage', () => {
    const { schichten, fehler } = baueSchichten([5, 1], [{ beginn: '6', ende: '14', pause: '30' }, { beginn: '', ende: '', pause: '' }])
    expect(fehler).toBeNull()
    expect(schichten).toEqual([{ wochentag: 1, beginn: '06:00', ende: '14:00', pauseMinuten: 30 }, { wochentag: 5, beginn: '06:00', ende: '14:00', pauseMinuten: 30 }])
  })
  it('meldet fehlende Tage, Schichten und falsche Uhrzeiten', () => {
    expect(baueSchichten([], [{ beginn: '6', ende: '14', pause: '' }]).fehler).toBe('Mindestens einen Wochentag wählen.')
    expect(baueSchichten([1], [{ beginn: '', ende: '', pause: '' }]).fehler).toBe('Mindestens eine Schicht mit Beginn und Ende eintragen.')
    expect(baueSchichten([1], [{ beginn: '6 Uhr', ende: '14', pause: '' }]).fehler).toBe('Schicht 1: Beginn und Ende als Uhrzeit eintragen, z. B. 06:00.')
    expect(baueSchichten([1], [{ beginn: '6', ende: '14', pause: '-5' }]).fehler).toBe('Schicht 1: Pause in ganzen Minuten eintragen.')
  })
})

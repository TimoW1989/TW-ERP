import { describe, expect, it } from 'vitest'
import * as fc from 'fast-check'
import { addDays, describeSchichtmodell, formatDate, formatHours, formatRange, isoDate, mondayOf, parseIsoDate, wochenAb, formatTag } from './datum'

const tag = fc.date({ min: new Date(1990, 0, 1), max: new Date(2090, 11, 31), noInvalidDate: true })

describe('Datum', () => {
  it('isoDate und parseIsoDate sind zueinander umkehrbar', () => {
    fc.assert(fc.property(tag, (d) => {
      const iso = isoDate(d)
      expect(isoDate(parseIsoDate(iso)!)).toBe(iso)
    }))
  })
  it('parseIsoDate lehnt Unsinn ab', () => {
    expect(parseIsoDate('2027-02-30')).toBeNull()
    expect(parseIsoDate('22.03.2027')).toBeNull()
  })
  it('mondayOf liefert einen Montag bis 6 Tage vorher', () => {
    fc.assert(fc.property(tag, (d) => {
      const m = mondayOf(d)
      const abstand = Math.round((new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime() - m.getTime()) / 86_400_000)
      expect(m.getDay()).toBe(1)
      expect(abstand).toBeGreaterThanOrEqual(0)
      expect(abstand).toBeLessThanOrEqual(6)
    }))
  })
  it('wochenAb: vier Wochen ab Montag, auch über Sommerzeit und Jahreswechsel', () => {
    expect(wochenAb(new Date(2027, 2, 24))).toEqual({ von: '2027-03-22', bis: '2027-04-18' })
    expect(wochenAb(new Date(2026, 11, 31))).toEqual({ von: '2026-12-28', bis: '2027-01-24' })
    expect(addDays('2027-03-27', 2)).toBe('2027-03-29')
  })
  it('formatiert deutsch', () => {
    expect(formatDate('2027-03-22')).toBe('22.03.2027')
    expect(formatRange('2027-03-22', '2027-03-28')).toBe('22.03.–28.03.2027')
    expect(formatRange('2026-12-28', '2027-01-03')).toBe('28.12.2026–03.01.2027')
    expect(formatRange('2027-01-01', '2027-01-01')).toBe('01.01.2027')
    expect(formatHours(63.75)).toBe('63,75')
    expect(formatHours(1234.5)).toBe('1.234,50')
  })
  it('beschreibt Schichtmodelle kurz', () => {
    const zwei = [1, 2, 3, 4, 5].flatMap((t) => [{ wochentag: t, beginn: '06:00', ende: '14:00', pauseMinuten: 30 }, { wochentag: t, beginn: '14:00', ende: '22:00', pauseMinuten: 30 }])
    expect(describeSchichtmodell({ schichten: zwei, stundenJeWoche: 75 })).toBe('Mo–Fr · 2 Schichten · 75,00 h je Woche')
    expect(describeSchichtmodell({ schichten: [{ wochentag: 1, beginn: '07:00', ende: '15:30', pauseMinuten: 30 }, { wochentag: 3, beginn: '07:00', ende: '15:30', pauseMinuten: 30 }], stundenJeWoche: 16 })).toBe('Mo, Mi · 1 Schicht · 16,00 h je Woche')
    expect(describeSchichtmodell({ schichten: [], stundenJeWoche: 0 })).toBe('keine Schichten · 0,00 h je Woche')
  })
})

describe('formatTag', () => {
  it('Zeitpunkt (UTC) als Tag am Ort: kurz nach Mitternacht nicht der Vortag', () => {
    expect(formatTag('2026-12-21T23:30:00Z')).toBe('22.12.2026')
    expect(formatTag('2026-07-01T22:15:00+00:00')).toBe('02.07.2026')
    expect(formatTag('2026-12-21T12:00:00Z')).toBe('21.12.2026')
    expect(formatTag('kein Datum')).toBe('kein Datum')
  })
})

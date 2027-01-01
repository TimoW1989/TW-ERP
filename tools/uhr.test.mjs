import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'
import { beginn, TAGE, umgebung, umgebungHier, versatz } from './uhr.mjs'

const wurzel = path.dirname(path.dirname(fileURLToPath(import.meta.url)))
const berlin = (d) => new Intl.DateTimeFormat('de-DE', { timeZone: 'Europe/Berlin', weekday: 'short', dateStyle: undefined, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' }).format(d)

describe('Uhr', () => {
  const heute = new Date('2026-12-29T05:00:00Z')
  it.each([
    ['silvester', 'Do., 31.12.2026, 10:00'],
    ['neujahr', 'Sa., 02.01.2027, 10:00'],
    ['schalttag', 'Di., 29.02.2028, 10:00'],
    ['samstag', 'Sa., 02.01.2027, 10:00'],
    ['sommerzeit', 'So., 28.03.2027, 01:55'],
    ['mitternacht', 'Do., 31.12.2026, 00:05'],
  ])('%s', (name, soll) => expect(berlin(beginn(name, heute))).toBe(soll))

  it('die Umstellung liegt fünf Minuten nach dem Beginn', () => expect(berlin(new Date(beginn('sommerzeit', heute).getTime() + 5 * 60_000))).toBe('So., 28.03.2027, 03:00'))

  it.each([
    ['2027-01-15T12:00:00Z', 'So., 17.01.2027, 00:05', '2027-01-16'],
    ['2027-07-15T12:00:00Z', 'Sa., 17.07.2027, 00:05', '2027-07-16'],
    // Nächte der Umstellung: In beiden beginnt der Lauf vor ihr.
    ['2027-03-26T12:00:00Z', 'So., 28.03.2027, 00:05', '2027-03-27'],
    ['2027-10-29T12:00:00Z', 'So., 31.10.2027, 00:05', '2027-10-30'],
  ])('mitternacht im Winter und im Sommer, vom %s aus: in UTC ist noch gestern', (jetzt, soll, tagUtc) => {
    const start = beginn('mitternacht', new Date(jetzt))
    expect(berlin(start)).toBe(soll)
    // Auch nach 50 Minuten noch; länger dauern die Tests nicht.
    for (const minuten of [0, 50]) expect(new Date(start.getTime() + minuten * 60_000).toISOString().slice(0, 10)).toBe(tagUtc)
  })

  it('immer in der Zukunft, auch am Tag selbst', () => {
    for (const name of Object.keys(TAGE)) {
      const start = beginn(name, heute)
      expect(versatz(name, heute)).toBeGreaterThan(0)
      expect(beginn(name, start) > start).toBe(true)
    }
    expect(umgebung(120).FAKETIME).toBe('+120')
  })

  it('auf dem Läufer mit Berichtigung vor libfaketime und ohne MSBuild, in der Datenbank ohne beides', () => {
    expect(umgebungHier(120)).toMatchObject({ FAKETIME: '+120', TW_UHR_VERSATZ: '120', TW_OHNE_MSBUILD: '1' })
    expect(umgebungHier(120).LD_PRELOAD).toMatch(/libuhrwarten\.so:.*libfaketimeMT\.so\.1$/)
    expect(umgebung(120)).not.toHaveProperty('TW_OHNE_MSBUILD')
  })

  it('unbekannter Tag', () => expect(() => beginn('ostern')).toThrow('Es gibt: silvester'))

  it('der Workflow läuft an allen Tagen', () => {
    const yml = fs.readFileSync(path.join(wurzel, '.github', 'workflows', 'uhr.yml'), 'utf8')
    expect(/tag: \[(.*)\]/.exec(yml)[1].split(', ')).toEqual(Object.keys(TAGE))
    // Was zuerst läuft, läuft nicht noch einmal, und nichts fällt weg.
    const [zuerst, alle] = [...yml.matchAll(/teil: \[(.*)\]/g)].map((t) => t[1].split(', '))
    expect([...yml.matchAll(/\{ tag: silvester, teil: (.*) \}/g)].map((t) => t[1])).toEqual(zuerst)
    expect(alle).toEqual(expect.arrayContaining(zuerst))
  })
})

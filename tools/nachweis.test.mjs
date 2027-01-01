import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { afterAll, beforeEach, describe, expect, it } from 'vitest'
import { BETRIEB_WINDOWS, pruefe, pruefeWindows, schreibe } from './nachweis.mjs'
import { zahlen } from './test-all.mjs'

const ordner = fs.mkdtempSync(path.join(os.tmpdir(), 'tw-nachweis-'))
const datei = path.join(ordner, 'n.json')
const A = { commit: 'a'.repeat(40), sauber: true }, B = { commit: 'b'.repeat(40), sauber: true }
const gruen = { ok: 5, rot: 0, uebersprungen: 0 }
beforeEach(() => fs.rmSync(datei, { force: true }))
afterAll(() => fs.rmSync(ordner, { recursive: true, force: true }))

describe('Nachweis aus test:all', () => {
  it('gilt für denselben unveränderten Commit', () => {
    expect(schreibe(A, gruen, datei, A)).toBe(true)
    expect(pruefe('test-all', A, { datei })).toMatch(/^5 Tests grün in test:all, .*Commit aaaaaaa$/)
    expect(() => pruefe('test-all', B, { datei })).toThrow(/Kein grüner Lauf/)
    expect(() => pruefe('test-all', { ...A, sauber: false }, { datei })).toThrow(/Änderungen/)
  })
  it.each([
    ['Änderungen vorher', { ...A, sauber: false }, gruen, A],
    ['Änderungen nachher', A, gruen, { ...A, sauber: false }],
    ['anderer Commit nachher', A, gruen, B],
    ['roter Test', A, { ...gruen, rot: 1 }, A],
    ['übersprungener Test', A, { ...gruen, uebersprungen: 1 }, A],
    ['kein Test', A, { ...gruen, ok: 0 }, A],
  ])('entsteht nicht und löscht den alten: %s', (_, vorher, z, nachher) => {
    schreibe(A, gruen, datei, A)
    expect(schreibe(vorher, z, datei, nachher)).toBe(false)
    expect(() => pruefe('test-all', A, { datei })).toThrow()
  })
  it('zählt übersprungene in beiden Sprachen', () => {
    expect(zahlen('dotnet', 'Bestanden!   : Fehler:     0, erfolgreich:    13, übersprungen:   568, gesamt:   581\nPassed!  - Failed:     1, Passed:   2, Skipped:     3, Total:   6')).toEqual({ ok: 15, rot: 1, wackler: 0, uebersprungen: 571 })
  })
})

describe('Nachweis von GitHub', () => {
  const lauf = (conclusion, headSha = A.commit) => ({ headSha, status: conclusion ? 'completed' : 'in_progress', conclusion, url: 'u' })
  const mit = (...l) => () => pruefe('github', A, { laeufe: () => l })
  it('nur der neueste Lauf dieses Commits zählt', () => {
    expect(mit(lauf('success'))()).toMatch(/grün auf GitHub/)
    expect(mit(lauf('failure'), lauf('success'))).toThrow(/nicht grün \(failure\)/)
    expect(mit(lauf(''), lauf('success'))).toThrow(/in_progress/)
    expect(mit(lauf('success', B.commit))).toThrow(/nicht gelaufen/)
    expect(mit()).toThrow(/nicht gelaufen/)
  })
  it('ohne Windows-Rechner: nach Änderungen am Betriebswerkzeug zählt auch dessen Auftrag mit PostgreSQL 18', () => {
    const windows = (betrieb, ergebnis, l = lauf('success')) => () => pruefeWindows(A, { laeufe: () => [l], betrieb: () => betrieb, auftrag: () => ergebnis })
    expect(windows(false, '')()).toMatch(/^Windows-Teile grün auf GitHub/)
    expect(windows(true, 'success')()).toContain(BETRIEB_WINDOWS)
    expect(windows(true, '')).toThrow(/nicht grün \(nicht gelaufen\)/)
    expect(windows(true, 'failure')).toThrow(/pruefung\/mac-/)
    expect(windows(true, 'success', lauf('failure'))).toThrow(/nicht grün \(failure\)/)
  })
  it('den Auftrag gibt es unter genau diesem Namen, und er führt die Tests mit PostgreSQL aus', () => {
    const auftrag = fs.readFileSync('.github/workflows/mac.yml', 'utf8').replaceAll('\r\n', '\n').split(/\n {2}(?=[\w-]+:\n {4}name:)/).find((t) => t.includes(`name: ${BETRIEB_WINDOWS}\n`))
    expect(auftrag).toMatch(/runs-on: windows-latest/)
    expect(auftrag).toContain('~PostgresEchtTests')
  })
})

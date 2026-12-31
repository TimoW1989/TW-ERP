import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import { umfang, verlangtWindows } from './push-umfang.mjs'

const A = 'a'.repeat(40)
const B = 'b'.repeat(40)
const NULL = '0'.repeat(40)
const zeile = (ziel, commit = A) => `refs/x ${commit} ${ziel} ${NULL}`
const gruen = { commit: (c) => (c === NULL ? null : c), jetzt: () => ({ commit: A, sauber: true }), nachweis: () => 'grün auf GitHub', windows: () => true, betrieb: () => false, windowsRechner: () => true }
const art = (eingabe, dazu = {}) => umfang(eingabe, { ...gruen, ...dazu })[0]
const rot = { nachweis: () => { throw new Error('nicht grün') } }

describe('Umfang der Prüfung vor dem Push', () => {
  it('baut Prüfzweige nur', () => {
    expect(art(zeile('refs/heads/pruefung/x'), rot)).toBe('bauen')
    expect(art([zeile('refs/heads/pruefung/x'), zeile('refs/heads/pruefung/y', B)].join('\n'), rot)).toBe('bauen')
  })
  it('hält nichts anderes für einen Prüfzweig', () => {
    for (const z of ['refs/heads/pruefung', 'refs/heads/pruefung/', 'refs/heads/main', 'refs/tags/pruefung/x', 'refs/heads/x/pruefung/y', 'refs/heads/pruefungen/x']) expect(art(zeile(z), rot)).toBe('voll')
  })
  it('testet voll, sobald ein anderes Ziel dabei ist', () => {
    expect(art([zeile('refs/heads/pruefung/x'), zeile('refs/heads/main')].join('\n'), rot)).toBe('voll')
  })
  it('baut main und Tag nur, wenn genau dieser Commit auf GitHub grün war', () => {
    expect(art([zeile('refs/heads/main'), zeile('refs/tags/v1')].join('\n'))).toBe('bauen')
    expect(art([zeile('refs/heads/main'), zeile('refs/tags/v1', B)].join('\n'))).toBe('voll')
    expect(art([zeile('refs/heads/main'), zeile('refs/tags/v1', B)].join('\n'), { commit: () => A })).toBe('bauen')
  })
  it('verlangt die Windows-Tests, wenn die Prüfung des Commits sie nicht enthält', () => {
    expect(art(zeile('refs/heads/main'), { windows: () => false })).toBe('windows')
    expect(art(zeile('refs/heads/main'), { windows: () => { throw new Error('nicht lesbar') } })).toBe('voll')
  })
  it('verlangt nach Änderungen am Betriebswerkzeug dessen Tests mit PostgreSQL 18', () => {
    expect(art(zeile('refs/heads/main'), { betrieb: () => true })).toBe('betrieb')
    expect(fs.readFileSync('.githooks/pre-push', 'utf8')).toContain('~PostgresEchtTests')
    expect(fs.readdirSync('tests/TwErp.Betrieb.Tests').some((d) => d.endsWith('.cs') && fs.readFileSync(`tests/TwErp.Betrieb.Tests/${d}`, 'utf8').includes('class PostgresEchtTests'))).toBe(true)
  })
  it('verlangt ohne Windows-Rechner stattdessen den Nachweis von GitHub und sperrt den Push, wenn er fehlt', () => {
    const mac = { betrieb: () => true, windowsRechner: () => false }
    expect(umfang(zeile('refs/heads/main'), { ...gruen, ...mac, windowsNachweis: () => 'Windows-Teile grün' })).toEqual(['bauen', 'Windows-Teile grün'])
    expect(art(zeile('refs/heads/main'), { ...mac, windowsNachweis: () => { throw new Error('nicht grün') } })).toBe('gesperrt')
    expect(art(zeile('refs/heads/main'), { windowsRechner: () => false })).toBe('bauen')
    expect(fs.readFileSync('.githooks/pre-push', 'utf8')).toMatch(/= gesperrt \]; then[\s\S]*?exit 1/)
  })
  it('lässt ohne Windows-Rechner nichts ungeprüft nach main oder als Tag hinaus: Dort überspringen sich die Windows-Tests', () => {
    const mac = { windowsRechner: () => false }
    const zweifel = [rot, { windows: () => false }, { windows: () => { throw new Error('nicht lesbar') } }, { jetzt: () => { throw new Error('kein git') } }, { commit: () => B }]
    for (const ziel of ['refs/heads/main', 'refs/tags/v1']) for (const z of zweifel) {
      expect(art(zeile(ziel), { ...z, ...mac })).toBe('gesperrt')
      expect(art([zeile('refs/heads/pruefung/x'), zeile(ziel)].join('\n'), { ...z, ...mac })).toBe('gesperrt')
      expect(art(zeile(ziel), z)).not.toBe('gesperrt')
    }
    expect(art('unsinn', mac)).toBe('gesperrt')
    // Andere Zweige und das Löschen sind kein Release.
    expect(art(zeile('refs/heads/betrieb/x'), { ...rot, ...mac })).toBe('voll')
    expect(art(zeile('refs/tags/v1', NULL), mac)).toBe('voll')
    expect(art(zeile('refs/heads/pruefung/x'), { ...rot, ...mac })).toBe('bauen')
  })
  it('erkennt, ob der Workflow den Windows-Teil verlangt', () => {
    const echt = fs.readFileSync('.github/workflows/pruefung.yml', 'utf8').replaceAll('\r\n', '\n')
    expect(verlangtWindows(echt)).toBe(true)
    expect(verlangtWindows(echt.replace(/(needs: \[[^\]]*)windows, /, '$1'))).toBe(false)
    expect(verlangtWindows('')).toBe(false)
  })
  it('testet bei jedem Zweifel voll', () => {
    expect(art('')).toBe('voll')
    expect(art('unsinn')).toBe('voll')
    expect(art(zeile('refs/heads/main', NULL))).toBe('voll')
    expect(art(zeile('refs/heads/main'), { jetzt: () => { throw new Error('kein git') } })).toBe('voll')
    expect(umfang(zeile('refs/heads/main'), { ...gruen, ...rot })).toEqual(['voll', 'nicht grün'])
  })
})

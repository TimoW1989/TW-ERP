import { describe, expect, it } from 'vitest'
import { umfang } from './push-umfang.mjs'

const A = 'a'.repeat(40)
const B = 'b'.repeat(40)
const NULL = '0'.repeat(40)
const zeile = (ziel, commit = A) => `refs/x ${commit} ${ziel} ${NULL}`
const gruen = { commit: (c) => (c === NULL ? null : c), jetzt: () => ({ commit: A, sauber: true }), nachweis: () => 'grün auf GitHub' }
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
  it('testet main und Tag nur mit den Windows-Tests, wenn genau dieser Commit auf GitHub grün war', () => {
    expect(art([zeile('refs/heads/main'), zeile('refs/tags/v1')].join('\n'))).toBe('windows')
    expect(art([zeile('refs/heads/main'), zeile('refs/tags/v1', B)].join('\n'))).toBe('voll')
    expect(art([zeile('refs/heads/main'), zeile('refs/tags/v1', B)].join('\n'), { commit: () => A })).toBe('windows')
  })
  it('testet bei jedem Zweifel voll', () => {
    expect(art('')).toBe('voll')
    expect(art('unsinn')).toBe('voll')
    expect(art(zeile('refs/heads/main', NULL))).toBe('voll')
    expect(art(zeile('refs/heads/main'), { jetzt: () => { throw new Error('kein git') } })).toBe('voll')
    expect(umfang(zeile('refs/heads/main'), { ...gruen, ...rot })).toEqual(['voll', 'nicht grün'])
  })
})

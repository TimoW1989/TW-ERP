import { describe, expect, it } from 'vitest'
import { check, pairs, parseHex, ratio } from './contrast.mjs'
import { readTokens } from './tokens-css.mjs'

describe('contrast', () => {
  it('rechnet WCAG-Verhältnisse', () => {
    expect(ratio('#000000', '#ffffff')).toBeCloseTo(21, 5)
    expect(ratio('#ffffff', '#ffffff')).toBeCloseTo(1, 5)
    expect(ratio('#777777', '#ffffff')).toBeCloseTo(4.48, 2)
    expect(parseHex('#abc')).toEqual([0xaa, 0xbb, 0xcc])
    expect(() => parseHex('rot')).toThrow()
  })
  it('prüft die vereinbarten Paare mit Schwellen', () => {
    const p = pairs()
    expect(p).toHaveLength(30)
    expect(p).toContainEqual(['control-line', 'surface', 3])
    expect(p).toContainEqual(['on-warning', 'warning', 4.5])
  })
  it('alle Paare der Tokens bestehen in hell und dunkel', () => {
    const rows = check(readTokens())
    expect(rows).toHaveLength(60)
    expect(rows.filter((r) => !r.ok)).toEqual([])
  })
  it('meldet zu schwache und fehlende Paare', () => {
    const t = readTokens()
    const kaputt = structuredClone(t)
    kaputt.color.tokens.find((x) => x.name === 'ink-muted').value.light = '#cccccc'
    kaputt.color.tokens = kaputt.color.tokens.filter((x) => x.name !== 'on-neutral')
    const bad = check(kaputt).filter((r) => !r.ok)
    expect(bad.some((r) => r.fg === 'ink-muted' && r.theme === 'light')).toBe(true)
    expect(bad.some((r) => r.fg === 'on-neutral' && r.fehlt)).toBe(true)
  })
})

import { describe, expect, it } from 'vitest'
import { checkDeclaration, lintCss, lintTsx, run } from './lint-design.mjs'
import { tokensCss, readTokens } from './tokens-css.mjs'

const msgs = (css, known) => lintCss(css, known).map((p) => p.meldung)

describe('lint-design CSS', () => {
  it('feste Farben werden gemeldet', () => {
    expect(msgs('.a { color: #fff; }')).toHaveLength(1)
    expect(msgs('.a { background: rgb(0, 0, 0); }')).toHaveLength(1)
    expect(msgs('.a { border: 1px solid hsl(0 0% 0%); }')).toHaveLength(1)
    expect(msgs('.a { color: red; }')[0]).toMatch(/Benannte Farbe/)
    expect(msgs('.a { --x: #123456; }')).toHaveLength(1)
  })
  it('erlaubte Farbwörter und Tokens', () => {
    expect(msgs('.a { color: currentColor; background: transparent; border-color: inherit; outline: 2px solid var(--focus); }')).toEqual([])
  })
  it('Abstände, Radien, Schriftgrößen nur über Tokens oder 0', () => {
    expect(msgs('.a { padding: 4px; }')[0]).toMatch(/padding „4px“/)
    expect(msgs('.a { margin: 0 auto; gap: var(--space-2); }')).toEqual([])
    expect(msgs('.a { padding: var(--space-1) 3px; }')).toHaveLength(1)
    expect(msgs('.a { border-radius: 50%; }')).toHaveLength(1)
    expect(msgs('.a { border-radius: var(--radius-sm); }')).toEqual([])
    expect(msgs('.a { font-size: 13px; }')).toHaveLength(1)
    expect(msgs('.a { font-size: var(--text-body-size); }')).toEqual([])
    expect(msgs('.a { font: 14px sans-serif; }')).toHaveLength(1)
    expect(msgs('.a { font: inherit; }')).toEqual([])
  })
  it('Selektoren und Medienabfragen sind keine Deklarationen', () => {
    expect(msgs('a:hover { color: var(--accent); }\n@media (max-width: 900px) { .a { gap: 0; } }')).toEqual([])
  })
  it('unbekannte Tokens und Zeilennummern', () => {
    const p = lintCss('.a {\n  color: var(--gibts-nicht);\n}', new Set(['--accent']))
    expect(p).toEqual([{ zeile: 2, meldung: 'Unbekanntes Token --gibts-nicht' }])
    expect(lintCss('.a { color: var(--sapTextColor); }', new Set(['--accent']))).toEqual([])
  })
  it('Kommentare werden ignoriert', () => {
    expect(msgs('/* color: #fff; */ .a { color: var(--ink); }')).toEqual([])
  })
  it('checkDeclaration ignoriert font-family', () => {
    expect(checkDeclaration('font-family', '"Tan Sans", sans-serif')).toEqual([])
  })
})

describe('lint-design TSX', () => {
  it('style-Attribute mit festen Werten', () => {
    const p = lintTsx(`<div style={{ color: '#fff', padding: 8, marginTop: 0, fontSize: '12px', gap: 'var(--space-2)' }} />`)
    expect(p.map((x) => x.meldung)).toEqual([
      expect.stringMatching(/Feste Farbe/),
      expect.stringMatching(/padding „8px“/),
      expect.stringMatching(/font-size „12px“/),
    ])
  })
  it('Ausdrücke werden nicht geprüft', () => {
    expect(lintTsx('<div style={{ width: breite, color: farbe }} />')).toEqual([])
  })
})

describe('Projekt', () => {
  it('die eigenen Stile sind sauber', () => {
    expect(run().problems).toEqual([])
  })
  it('tokens.css entsteht aus tokens.json', () => {
    const css = tokensCss(readTokens())
    expect(css).toContain(':root,\n[data-theme="light"] {')
    expect(css).toContain('[data-theme="dark"] {')
    expect(css).toContain('--accent: #1f6fb2;')
    expect(css).toContain('--accent: #5aa3e6;')
    expect(css).toContain('--space-4: 16px;')
    expect(css).toContain('--text-body-size: 14px;')
    expect(css).toContain('--font-mono: "IBM Plex Mono"')
  })
})

import { readFileSync, readdirSync } from 'node:fs'
import path from 'node:path'
import { describe, expect, it } from 'vitest'
import { SCHRIFTEN, ausPaket, woffNachTtf, ziel } from './belegschriften.mjs'

describe('Schriften der Belege', () => {
  it('liegen vollständig und ohne Fremdes im Modul druck', () => {
    expect(readdirSync(ziel).sort()).toEqual(SCHRIFTEN.map((s) => `${s}.ttf`).sort())
  })

  it.each(SCHRIFTEN)('%s stammt unverändert aus dem npm-Paket (sonst: node tools/belegschriften.mjs)', (name) => {
    expect(ausPaket(name).equals(readFileSync(path.join(ziel, `${name}.ttf`)))).toBe(true)
  })

  it('nimmt nur WOFF an', () => {
    expect(() => woffNachTtf(Buffer.from('kein Font, nur Text'))).toThrow('Keine WOFF-Datei')
  })
})

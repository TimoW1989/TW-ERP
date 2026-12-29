import fs from 'node:fs'
import { createRequire } from 'node:module'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { afterAll, beforeAll, describe, expect, it } from 'vitest'
import { ABBILD, gegenueber, umgestellt, unterschied } from './bilder.mjs'

const wurzel = path.dirname(path.dirname(fileURLToPath(import.meta.url)))
const { PNG } = createRequire(import.meta.url)('playwright-core/lib/utilsBundle')
const ordner = fs.mkdtempSync(path.join(os.tmpdir(), 'tw-bilder-'))
afterAll(() => fs.rmSync(ordner, { recursive: true, force: true }))

/** 20 × 20 weiß; `punkte` sind [Stelle, Grauwert]. */
function schreibe(name, punkte = [], breite = 20) {
  const png = new PNG({ width: breite, height: 20 })
  png.data.fill(255)
  for (const [i, grau] of punkte) png.data.fill(grau, i * 4, i * 4 + 3)
  const datei = path.join(ordner, name)
  fs.mkdirSync(path.dirname(datei), { recursive: true })
  fs.writeFileSync(datei, PNG.sync.write(png))
  return datei
}

describe('Bilder', () => {
  beforeAll(() => {
    schreibe('alt/gleich-win32.png')
    schreibe('neu/gleich-container.png')
    schreibe('alt/anders-win32.png')
    schreibe('neu/anders-container.png', [[210, 0], [215, 254]])
    schreibe('alt/weg-win32.png')
    schreibe('neu/dazu-container.png')
  })

  it('jede Abweichung wird gezählt, getrennt davon die der Prüfung', () => {
    expect(unterschied(path.join(ordner, 'alt/gleich-win32.png'), path.join(ordner, 'neu/gleich-container.png'))).toMatchObject({ punkte: 0, gezaehlt: 0 })
    expect(unterschied(path.join(ordner, 'alt/anders-win32.png'), path.join(ordner, 'neu/anders-container.png'))).toMatchObject({ punkte: 2, gezaehlt: 1 })
    expect(unterschied(path.join(ordner, 'alt/gleich-win32.png'), schreibe('breit.png', [], 21)).punkte).toBe(Infinity)
  })

  it('fehlende und neue Bilder stehen in der Übersicht, die Bilder liegen daneben', () => {
    const aus = path.join(ordner, 'aus')
    const zeilen = gegenueber(path.join(ordner, 'alt'), path.join(ordner, 'neu'), aus)
    expect(zeilen.map((z) => [z.name, z.fehlt ?? z.punkte])).toEqual([['anders', 2], ['dazu', true], ['gleich', 0], ['weg', true]])
    const seite = fs.readFileSync(path.join(aus, 'uebersicht.html'), 'utf8')
    for (const [, datei] of seite.matchAll(/src="([^"]+)"/g)) expect(fs.existsSync(path.join(aus, datei)), datei).toBe(true)
    expect(seite).toContain('dazu: neu hinzugekommen')
    expect(seite).toContain('weg: fehlt neu')
  })

  it('umgestellt erst mit Vorlagen aus dem Container; dann gilt die, auch neben der alten', () => {
    expect(umgestellt(path.join(ordner, 'alt'))).toBe(false)
    expect(umgestellt(path.join(ordner, 'neu'))).toBe(true)
    schreibe('beide/x-container.png')
    schreibe('beide/x-win32.png', [[1, 0]])
    schreibe('eins/x-container.png')
    expect(gegenueber(path.join(ordner, 'beide'), path.join(ordner, 'eins'), path.join(ordner, 'aus2'))).toMatchObject([{ punkte: 0 }])
  })

  it('Abbild und Playwright haben dieselbe Fassung', () => {
    const { devDependencies } = JSON.parse(fs.readFileSync(path.join(wurzel, 'package.json'), 'utf8'))
    expect(ABBILD).toMatch(new RegExp(`:v${devDependencies['@playwright/test'].replaceAll('.', '\\.')}-noble@sha256:[0-9a-f]{64}$`))
  })
})

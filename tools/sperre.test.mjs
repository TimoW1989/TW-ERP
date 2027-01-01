import { spawn, spawnSync } from 'node:child_process'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { afterAll, beforeEach, describe, expect, it } from 'vitest'
import { BELEGT, gibFrei, hole, nachfahren, sperrort, verwaist } from '../tools-dotnet/sperre.mjs'
import { befehl, projekte } from '../tools-dotnet/testen.mjs'

const wurzel = path.dirname(path.dirname(fileURLToPath(import.meta.url)))
const ordner = fs.mkdtempSync(path.join(os.tmpdir(), 'tw-sperre-'))
const ort = path.join(ordner, '.db-test')
const wer = () => fs.readFileSync(path.join(ort, 'wer'), 'utf8')
const fremd = (text) => { fs.mkdirSync(ort); fs.writeFileSync(path.join(ort, 'wer'), text) }
const skript = path.join(wurzel, 'tools-dotnet', 'sperre.mjs')
const env = { ...process.env, TW_SPERRE_ORT: ort, TW_SPERRE_WARTEN: '0' }
const starte = (...args) => spawnSync(process.execPath, [skript, ...args], { env, encoding: 'utf8' })
const node = (code) => ['test', process.execPath, '-e', code]
/** Nummer eines Prozesses, den es sicher nicht mehr gibt. */
const tot = () => spawnSync(process.execPath, ['-e', '0']).pid

beforeEach(() => fs.rmSync(ort, { recursive: true, force: true }))
afterAll(() => fs.rmSync(ordner, { recursive: true, force: true }))

describe('Sperre für schwere Läufe', () => {
  it('liegt für alle Arbeitskopien am selben Ort', () => {
    expect(path.basename(sperrort(wurzel))).toBe('.db-test')
  })

  it('hält während des Laufs, reicht Argumente und Ergebnis durch und ist danach frei, auch bei rotem Lauf', () => {
    const r = starte(...node(`console.log(require('fs').readFileSync(${JSON.stringify(path.join(ort, 'wer'))}, 'utf8'), process.argv[1]); process.exit(3)`), 'a b|c')
    expect([r.status, fs.existsSync(ort)]).toEqual([3, false])
    expect(r.stdout).toMatch(/Paket: test\nSeit: .*\nProzesse \(sperre\.mjs\): \d+/)
    expect(r.stdout).toContain('a b|c')
    expect(starte('test', 'gibt-es-nicht').status).toBe(127)
    expect(fs.existsSync(ort)).toBe(false)
  })

  it('lässt eine fremde Sperre in Ruhe, ob mit lebendem Prozess oder von Hand angelegt', () => {
    for (const text of [`Paket: anderes\nProzesse (sperre.mjs): ${tot()} ${process.pid}\n`, 'anderes 20:15', '']) {
      fremd(text)
      const r = starte(...node('console.log("lief")'))
      expect([r.status, r.stdout, wer()]).toEqual([BELEGT, '', text])
      fs.rmSync(ort, { recursive: true })
    }
  })

  it('übernimmt eine Sperre von anderer Hand auch dann nicht, wenn ihre Nummer keinem Prozess gehört, und meldet das beim Warten', () => {
    const text = `Paket: release\nProzesse: ${tot()}\n`
    fremd(text)
    const r = spawnSync(process.execPath, [skript, ...node('console.log("lief")')], { env: { ...env, TW_SPERRE_WARTEN: '1' }, encoding: 'utf8' })
    expect([r.status, r.stdout, wer()]).toEqual([BELEGT, '', text])
    expect(r.stderr).toMatch(/warte:\nPaket: release[\s\S]*Nicht von sperre\.mjs angelegt/)
  })

  it('übernimmt eine verwaiste Sperre', () => {
    fremd(`Paket: abgebrochen\nProzesse (sperre.mjs): ${tot()}\n`)
    const r = starte(...node('console.log("lief")'))
    expect([r.status, r.stdout.trim(), fs.existsSync(ort)]).toEqual([0, 'lief', false])
    expect(r.stderr).toContain('abgebrochen')
  })

  it('ein hart beendeter Lauf hinterlässt eine Sperre, die als verwaist gilt, sobald auch sein Befehl endet', async () => {
    const p = spawn(process.execPath, [skript, ...node('setTimeout(() => {}, 60000)')], { env, stdio: 'ignore' })
    await expect.poll(() => fs.existsSync(ort) && /Prozesse \(sperre\.mjs\): \d+ \d+/.test(wer()), { timeout: 10_000 }).toBe(true)
    const kind = Number(/Prozesse \(sperre\.mjs\): \d+ (\d+)/.exec(wer())[1])
    const ende = new Promise((r) => { p.on('exit', r) })
    p.kill('SIGKILL')
    await ende
    try { process.kill(kind, 'SIGKILL') } catch { /* endet unter Windows mit seinem Starter */ }
    await expect.poll(() => verwaist(wer()), { timeout: 10_000 }).toBe(true)
  })

  it.skipIf(process.platform === 'win32')('ein beendeter Lauf nimmt seine Kinder und Enkel mit, bevor die Sperre frei ist', async () => {
    expect(nachfahren(10, ' 10 1\n 11 10\n 12 11\n 13 1\n')).toEqual([12, 11, 10])
    const enkel = path.join(ordner, 'enkel')
    const kind = `const k = require('child_process').spawn(process.execPath, ['-e', 'setTimeout(() => {}, 60000)']); require('fs').writeFileSync(${JSON.stringify(enkel)}, String(k.pid)); setTimeout(() => {}, 60000)`
    const p = spawn(process.execPath, [skript, ...node(kind)], { env, stdio: 'ignore' })
    await expect.poll(() => fs.existsSync(enkel) && fs.readFileSync(enkel, 'utf8'), { timeout: 10_000 }).toMatch(/\d/)
    const ende = new Promise((r) => { p.on('exit', r) })
    p.kill('SIGTERM')
    await ende
    expect(fs.existsSync(ort)).toBe(false)
    await expect.poll(() => { try { process.kill(Number(fs.readFileSync(enkel, 'utf8')), 0); return 'läuft' } catch { return 'beendet' } }, { timeout: 10_000 }).toBe('beendet')
  })

  it('gibt nur die eigene frei; von zweien bekommt sie einer', () => {
    const { sperre } = hole(ort, 'eins')
    expect(hole(ort, 'zwei').sperre).toBeNull()
    fs.writeFileSync(path.join(ort, 'wer'), 'jemand anderes')
    gibFrei(sperre)
    expect(wer()).toBe('jemand anderes')
    fs.rmSync(ort, { recursive: true })
    gibFrei(sperre)
    expect(fs.existsSync(ort)).toBe(false)
  })
})

describe('Gezielt testen', () => {
  it('findet ein Projekt unter seinem kurzen und langen Namen und als Pfad', () => {
    for (const n of ['Preise', 'preise', 'TwErp.Preise.Tests', 'tests/TwErp.Preise.Tests', 'tests\\TwErp.Preise.Tests\\TwErp.Preise.Tests.csproj']) expect(path.basename(befehl([n])[1])).toBe('TwErp.Preise.Tests.csproj')
    expect(projekte().size).toBeGreaterThan(10)
    expect(befehl(['Architecture', '--filter', 'A~B']).slice(4)).toEqual(['--filter', 'A~B', '--', 'RunConfiguration.TreatNoTestsAsError=true'])
  })

  it('lehnt leere und unbekannte Namen, leere Filter und ein zweites Projekt ab', () => {
    for (const a of [[], [''], ['  '], ['Preis'], ['tests'], ['.'], ['TwErp.slnx'], ['--filter', 'x']]) expect(() => befehl(a), JSON.stringify(a)).toThrow(/Unbekanntes Testprojekt.*Preise/)
    for (const a of [['--filter'], ['--filter', ''], ['--filter', '--no-build'], ['--filter=']]) expect(() => befehl(['Preise', ...a])).toThrow(/Filter ist leer/)
    expect(() => befehl(['Preise', 'Partner'])).toThrow(/ein Projekt/)
  })
})

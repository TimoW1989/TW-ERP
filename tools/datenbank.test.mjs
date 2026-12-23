import { afterAll, afterEach, describe, expect, it, vi } from 'vitest'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { pruefeArbeitskopie, pruefePraefix } from './datenbank.mjs'

afterEach(() => { vi.unstubAllEnvs(); vi.restoreAllMocks(); vi.resetModules() })

describe('Schemapräfix einer Arbeitskopie', () => {
  it('nimmt nur eindeutige Präfixe an; leer, t_ und Sonderzeichen träfen fremde Schemas', () => {
    for (const p of ['w2_', 'lasttest_', 'artikel7b_']) expect(pruefePraefix(p)).toBe(p)
    for (const p of [undefined, '', 't_', '_', 'w2', 'W2_', '2w_', 'w_2_', "w'; drop_", '.*_']) expect(() => pruefePraefix(p)).toThrow(/Schemapräfix/)
  })
})

describe('Schutz der gemeinsamen Schemas', () => {
  const ordner = fs.mkdtempSync(path.join(os.tmpdir(), 'tw-kopie-'))
  const [haupt, worktree, ohne] = ['haupt', 'worktree', 'ohne'].map((n) => path.join(ordner, n))
  fs.mkdirSync(path.join(haupt, '.git'), { recursive: true })
  fs.mkdirSync(worktree)
  fs.writeFileSync(path.join(worktree, '.git'), 'gitdir: ../haupt/.git/worktrees/worktree\n')
  fs.mkdirSync(ohne)
  afterAll(() => fs.rmSync(ordner, { recursive: true }))

  it('ein Worktree ohne eigenes Präfix bricht ab, Hauptkopie, CI und Quellarchiv nicht', () => {
    expect(() => pruefeArbeitskopie(worktree, {})).toThrow(/TW_E2E_SCHEMA und TW_E2E_PORT setzen.*nicht berührt/)
    expect(() => pruefeArbeitskopie(worktree, { TW_E2E_SCHEMA: '' })).toThrow(/Worktree/)
    for (const [kopie, env] of [[worktree, { TW_E2E_SCHEMA: 'w2_' }], [worktree, { CI: 'true' }], [haupt, {}], [ohne, {}]]) expect(() => pruefeArbeitskopie(kopie, env)).not.toThrow()
  })
  it('Playwright und npm run host prüfen es beim Laden, also vor dem Start des Hosts', async () => {
    vi.stubEnv('TW_E2E_SCHEMA', '')
    vi.stubEnv('CI', '')
    vi.spyOn(fs, 'statSync').mockReturnValue(/** @type {any} */ ({ isFile: () => true }))
    await expect(import('../playwright.shared.ts')).rejects.toThrow(/Worktree/)
  })
})

describe('Host der E2E-Tests je Arbeitskopie', () => {
  const lade = () => import('../playwright.shared.ts')
  it('ohne Angabe wie bisher: Port 5080, kein Präfix', async () => {
    vi.stubEnv('TW_E2E_PORT', '')
    vi.stubEnv('TW_E2E_SCHEMA', '')
    // Auch diese Prüfung läuft in Worktrees.
    vi.stubEnv('CI', 'true')
    const { BASE_URL, webServer } = await lade()
    expect(BASE_URL).toBe('http://localhost:5080')
    expect(webServer.env).not.toHaveProperty('Datenbank__SchemaPraefix')
  })
  it('eigener Port und eigenes Präfix; ein Präfix ohne Port träfe den Host einer anderen Arbeitskopie', async () => {
    vi.stubEnv('TW_E2E_PORT', '5082')
    vi.stubEnv('TW_E2E_SCHEMA', 'w2_')
    const { webServer } = await lade()
    expect(webServer.env).toMatchObject({ ASPNETCORE_URLS: 'http://localhost:5082', Datenbank__SchemaPraefix: 'w2_' })
    vi.resetModules()
    vi.stubEnv('TW_E2E_PORT', '')
    await expect(lade()).rejects.toThrow(/TW_E2E_PORT/)
  })
})

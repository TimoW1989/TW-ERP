import { afterEach, describe, expect, it, vi } from 'vitest'
import { pruefePraefix } from './datenbank.mjs'

afterEach(() => { vi.unstubAllEnvs(); vi.resetModules() })

describe('Schemapräfix einer Arbeitskopie', () => {
  it('nimmt nur eindeutige Präfixe an; leer, t_ und Sonderzeichen träfen fremde Schemas', () => {
    for (const p of ['w2_', 'lasttest_', 'artikel7b_']) expect(pruefePraefix(p)).toBe(p)
    for (const p of [undefined, '', 't_', '_', 'w2', 'W2_', '2w_', 'w_2_', "w'; drop_", '.*_']) expect(() => pruefePraefix(p)).toThrow(/Schemapräfix/)
  })
})

describe('Host der E2E-Tests je Arbeitskopie', () => {
  const lade = () => import('../playwright.shared.ts')
  it('ohne Angabe wie bisher: Port 5080, kein Präfix', async () => {
    vi.stubEnv('TW_E2E_PORT', '')
    vi.stubEnv('TW_E2E_SCHEMA', '')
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

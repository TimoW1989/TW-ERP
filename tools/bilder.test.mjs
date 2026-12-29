import { describe, expect, it } from 'vitest'
import { haelften } from './bilder.mjs'
import { pruefePraefix } from './datenbank.mjs'

describe('Bildvergleich in zwei Hälften', () => {
  it('nie derselbe Host, dieselben Schemas oder der Port einer Installation', () => {
    for (const [port, praefix] of [['', ''], ['5080', ''], ['5084', 'w16z_'], ['5099', 'w2_']]) {
      const [a, b] = haelften({ TW_E2E_PORT: port, TW_E2E_SCHEMA: praefix })
      expect(a).toEqual({ TW_E2E_PORT: port || '5080', TW_E2E_SCHEMA: praefix })
      expect(b.TW_E2E_PORT).not.toBe(a.TW_E2E_PORT)
      expect(['5091', '5099', '5100', '5200']).not.toContain(b.TW_E2E_PORT)
      expect(b.TW_E2E_SCHEMA).not.toBe(praefix)
      expect(() => pruefePraefix(b.TW_E2E_SCHEMA)).not.toThrow()
    }
  })
})

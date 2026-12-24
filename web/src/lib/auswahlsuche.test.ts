import { afterEach, expect, it, vi } from 'vitest'
import { sucheArtikelMitVorartikeln } from './auswahlsuche'

afterEach(() => vi.unstubAllGlobals())

it('zeigt gesperrte Artikel gekennzeichnet und nicht wählbar, statt sie wegzulassen', async () => {
  const fragen: string[] = []
  vi.stubGlobal('fetch', vi.fn((url: string) => {
    fragen.push(url)
    return Promise.resolve(new Response(JSON.stringify({ treffer: 2, zeilen: [{ nummer: '99990001', bezeichnung: 'Zylinder', zeichnungsnummer: null, gesperrt: true }, { nummer: '10', bezeichnung: 'Zu 99990001', zeichnungsnummer: 'Z-1', gesperrt: false }] }), { headers: { 'Content-Type': 'application/json' } }))
  }))
  const r = await sucheArtikelMitVorartikeln('99990001', new AbortController().signal)
  expect(fragen[0]).not.toContain('gesperrt')
  expect(r.eintraege.map((e) => [e.wert, e.gesperrt, e.zellen?.[1]])).toEqual([['99990001', true, 'Zylinder (gesperrt)'], ['10', false, 'Zu 99990001']])
})

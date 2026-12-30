import { afterEach, describe, expect, it, vi } from 'vitest'
import { testIch } from '../testdaten/ich'
import { gemerkte, ladeZuletzt, merke } from './zuletzt'

const speicher = () => {
  const m = new Map<string, string>()
  return { getItem: (k: string) => m.get(k) ?? null, setItem: (k: string, v: string) => void m.set(k, v), alles: () => [...m.entries()].flat().join('\n') }
}
const ich = testIch(['material.artikel.sehen', 'ressourcen.arbeitsplatz.sehen'])
/** Große Bestände antworten seitenweise, kleine Stämme als Array. */
const antwort = (url: string, zeilen: unknown[]) => (/artikel|chargen|kalkulation/.test(url) ? { zeilen, treffer: zeilen.length, gesamt: zeilen.length, seite: 1, groesse: 100 } : zeilen)
const antworte = (daten: Record<string, unknown[]>) =>
  vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(new Response(JSON.stringify(antwort(url, Object.entries(daten).find(([k]) => url.includes(k))?.[1] ?? [])), { status: 200, headers: { 'Content-Type': 'application/json' } }))))
const lade = (s: ReturnType<typeof speicher>) => ladeZuletzt(s, ich, new AbortController().signal)

afterEach(() => vi.unstubAllGlobals())

describe('Zuletzt bearbeitet', () => {
  it('neueste zuerst, ohne Doppel, nur Objektseiten, je Benutzer und Mandant', () => {
    const s = speicher()
    merke(s, ich, { page: 'artikel', nummer: '1' })
    merke(s, ich, { page: 'arbeitsplatz', nummer: '3101' })
    merke(s, ich, { page: 'artikel', nummer: '1', nurAnzeigen: true })
    merke(s, ich, { page: 'artikelliste' })
    merke(s, ich, { page: 'artikel-anlegen' })
    expect(gemerkte(s, ich)).toEqual([{ art: 'artikel', nummer: '1' }, { art: 'arbeitsplatz', nummer: '3101' }])
    expect(gemerkte(s, { ...ich, mandant: { ...ich.mandant, nummer: '100' } })).toEqual([])
    expect(gemerkte(s, { ...ich, benutzer: { ...ich.benutzer, id: 'u2' } })).toEqual([])
  })

  it('im Browser liegen keine Bezeichnungen; angezeigt wird, was der Server noch kennt', async () => {
    const s = speicher()
    antworte({ artikel: [{ nummer: '30000001', bezeichnung: 'Platte geheim' }], arbeitsplaetze: [{ nummer: '3101', bezeichnung: 'Laser' }] })
    for (const n of ['weg', '30000001']) merke(s, ich, { page: 'artikel', nummer: n })
    merke(s, ich, { page: 'arbeitsplatz', nummer: '3101' })
    expect((await lade(s)).map((e) => `${e.tcode} ${e.verweis.nummer} ${e.text}`)).toEqual(['CR02 3101 Laser', 'MM03 30000001 Platte geheim'])
    expect(s.alles()).not.toContain('geheim')
    // Gefragt wird nur nach den gemerkten Nummern.
    expect(vi.mocked(fetch).mock.calls.map(([url]) => String(url)).sort()).toEqual(['/api/material/artikel?nummern=30000001&nummern=weg', '/api/ressourcen/arbeitsplaetze?nummern=3101'])
  })

  it('fällt eine Liste aus, bleiben die anderen; fallen alle aus, ist es ein Fehler und nicht „leer“', async () => {
    const s = speicher()
    merke(s, ich, { page: 'artikel', nummer: '1' })
    merke(s, ich, { page: 'arbeitsplatz', nummer: '3101' })
    const antworten = (ausfall: RegExp) => vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(ausfall.test(url) ? new Response('', { status: 500 }) : new Response(JSON.stringify([{ nummer: '3101', bezeichnung: 'Laser' }]), { status: 200, headers: { 'Content-Type': 'application/json' } }))))
    antworten(/artikel/)
    expect((await lade(s)).map((e) => e.verweis.nummer)).toEqual(['3101'])
    antworten(/./)
    await expect(lade(s)).rejects.toThrow()
  })

  it('ohne Recht auf die Art wird nichts gefragt und nichts gezeigt', async () => {
    const s = speicher()
    antworte({ kalkulation: [{ nummer: 1, bezeichnung: 'Konsole' }] })
    merke(s, ich, { page: 'kalkulation-bearbeiten', nummer: 1 })
    expect(await lade(s)).toEqual([])
    expect(fetch).not.toHaveBeenCalled()
  })

  it('höchstens sechs (schmale Karte zeigt drei); kaputter oder voller Speicher stört nicht', async () => {
    const s = speicher()
    antworte({ artikel: Array.from({ length: 20 }, (_, i) => ({ nummer: String(i), bezeichnung: `A${i}` })) })
    for (let i = 0; i < 20; i++) merke(s, ich, { page: 'artikel', nummer: String(i) })
    expect((await lade(s)).map((e) => e.verweis.nummer)).toEqual(['19', '18', '17', '16', '15', '14'])
    expect(gemerkte({ getItem: () => '{kaputt', setItem: () => undefined }, ich)).toEqual([])
    expect(() => merke({ getItem: () => null, setItem: () => { throw new Error('voll') } }, ich, { page: 'artikel', nummer: '1' })).not.toThrow()
  })
})

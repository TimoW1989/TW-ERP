// @vitest-environment jsdom
import { act, cleanup, renderHook, waitFor } from '@testing-library/react'
import * as fc from 'fast-check'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ausAdresse, inAdresse, letzteSeite, useListe, useListenzustand, type Listenseite } from './listen'
import { listenUrl } from './listenseite'
import { parseHash } from './router'

const VORGABE = { filter: { suche: '', status: 'Alle' }, sortierung: 'nummer', seite: 1 }

beforeEach(() => { window.history.replaceState({ tw: 7 }, '', '#/artikel') })
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

describe('Adresse einer Liste', () => {
  it('Endpunkt: leere Angaben fallen weg, Listen wiederholen den Namen', () => {
    expect(listenUrl('/api/x', { suche: '  ', art: '', nummern: ['1', '2'], seite: undefined, gesperrt: false, form: null })).toBe('/api/x?nummern=1&nummern=2&gesperrt=false')
    expect(listenUrl('/api/x', { suche: ' 40 × 40 & „ab“ ' })).toBe(`/api/x?${new URLSearchParams({ suche: '40 × 40 & „ab“' }).toString()}`)
  })

  it('nur Abweichungen von der Vorgabe stehen darin, auch ein geleertes vorbelegtes Feld', () => {
    expect(inAdresse('#/artikel', VORGABE, VORGABE)).toBe('#/artikel')
    expect(inAdresse('#/artikel?suche=alt', VORGABE, { filter: { suche: 'Ø 40', status: 'Frei' }, sortierung: '-nummer', seite: 3 })).toBe('#/artikel?suche=%C3%98+40&status=Frei&sortierung=-nummer&seite=3')
    expect(inAdresse('#/artikel', VORGABE, { ...VORGABE, filter: { suche: '', status: '' } })).toBe('#/artikel?status=')
  })

  it('hin und zurück gleich, die Seite bleibt dieselbe Route', () => {
    fc.assert(fc.property(fc.string({ unit: 'grapheme' }), fc.string(), fc.constantFrom('nummer', '-nummer', 'bezeichnung'), fc.integer({ min: 1, max: 999_999 }), (suche, status, sortierung, seite) => {
      const z = { filter: { suche, status }, sortierung, seite }
      const hash = inAdresse('#/artikel', VORGABE, z)
      expect(ausAdresse(hash, VORGABE)).toEqual(z)
      expect(parseHash(hash)).toEqual({ page: 'artikelliste' })
    }))
  })

  it('Unbekanntes und kaputte Seitenzahlen zählen nicht', () => {
    for (const s of ['0', '-1', '1.5', 'x', '', '99999999']) expect(ausAdresse(`#/artikel?fremd=1&seite=${s}`, VORGABE)).toEqual(VORGABE)
  })

  it('letzte Seite', () => {
    expect([0, 1, 100, 101, 50_026].map((treffer) => letzteSeite({ treffer, groesse: 100 }))).toEqual([1, 1, 1, 2, 501])
  })
})

describe('useListenzustand', () => {
  const start = () => renderHook(() => useListenzustand({ suche: '', status: 'Alle' }, 'nummer'))

  it('hält Suche, Filter, Sortierung und Seite in der Adresse, ohne neuen Schritt im Verlauf', () => {
    const vorher = window.history.length
    const { result } = start()
    act(() => { result.current.setze({ suche: 'rund' }); result.current.setze({ status: 'Frei' }) })
    act(() => result.current.blaettere(3))
    expect(window.location.hash).toBe('#/artikel?suche=rund&status=Frei&seite=3')
    // Neuer Filter oder neue Sortierung beginnt vorn.
    act(() => result.current.sortiere('-nummer'))
    expect(result.current).toMatchObject({ filter: { suche: 'rund', status: 'Frei' }, sortierung: '-nummer', seite: 1 })
    act(() => result.current.zuruecksetzen({ status: 'Frei' }))
    expect(window.location.hash).toBe('#/artikel?status=Frei&sortierung=-nummer')
    expect(window.history.length).toBe(vorher)
    // Die Nummer des Verlaufseintrags (useRoute) bleibt erhalten.
    expect(window.history.state).toEqual({ tw: 7 })
  })

  it('übernimmt die Adresse beim Öffnen („Zurück“) und beim erneuten Aufruf derselben Liste; andere Seiten gehen sie nichts an', async () => {
    window.history.replaceState(null, '', '#/artikel?suche=rund&seite=2')
    const { result } = start()
    expect(result.current).toMatchObject({ filter: { suche: 'rund', status: 'Alle' }, seite: 2 })
    act(() => { window.location.hash = '#/artikel' })
    await waitFor(() => expect(result.current).toMatchObject({ filter: { suche: '' }, seite: 1 }))
    act(() => { window.location.hash = '#/artikel/1?suche=x' })
    act(() => result.current.setze({ suche: 'spät' }))
    expect(window.location.hash).toBe('#/artikel/1?suche=x')
  })
})

describe('useListe', () => {
  const seite = (x: Partial<Listenseite<string>>): Listenseite<string> => ({ zeilen: ['a'], treffer: 1, gesamt: 1, seite: 1, groesse: 100, ...x })
  const antworte = (f: (url: string) => Listenseite<string>) => vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(new Response(JSON.stringify(f(url)), { status: 200, headers: { 'Content-Type': 'application/json' } }))))

  it('alte Zeilen bleiben stehen, gelten aber nicht als aktuell; schnelles Tippen fragt nur einmal', async () => {
    antworte((url) => seite({ zeilen: [url] }))
    const { result, rerender } = renderHook(({ url }) => useListe<Listenseite<string>>(url, vi.fn()), { initialProps: { url: '/x' } })
    expect(result.current).toEqual({ liste: null, aktuell: false, fehler: null })
    await waitFor(() => expect(result.current.aktuell).toBe(true))
    for (const s of ['r', 'ru', 'rund']) rerender({ url: `/x?suche=${s}` })
    expect(result.current).toMatchObject({ aktuell: false, liste: { zeilen: ['/x'] } })
    await waitFor(() => expect(result.current).toMatchObject({ aktuell: true, liste: { zeilen: ['/x?suche=rund'] } }))
    expect(fetch).toHaveBeenCalledTimes(2)
  })

  it('hinter dem Ende geht es auf die letzte Seite, eine leere Liste bleibt auf Seite 1', async () => {
    antworte((url) => (url.includes('leer') ? seite({ zeilen: [], treffer: 0 }) : seite({ zeilen: [], treffer: 250, seite: 9 })))
    const blaettere = vi.fn()
    renderHook(() => useListe('/x?seite=9', blaettere))
    await waitFor(() => expect(blaettere).toHaveBeenCalledExactlyOnceWith(3))
    const { result } = renderHook(() => useListe('/x?leer=1', blaettere))
    await waitFor(() => expect(result.current.liste?.treffer).toBe(0))
    expect(blaettere).toHaveBeenCalledOnce()
  })

  it('andere Ansicht: alte Zeilen sofort weg; Fehler des Servers wird gemeldet', async () => {
    antworte(() => seite({}))
    const { result, rerender } = renderHook(({ a }) => useListe('/x', vi.fn(), { ansicht: a }), { initialProps: { a: 'offen' } })
    await waitFor(() => expect(result.current.liste).not.toBeNull())
    rerender({ a: 'archiv' })
    expect(result.current.liste).toBeNull()
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(JSON.stringify({ detail: 'Eine Seite hat 1 bis 200 Zeilen.' }), { status: 400 }))))
    const f = renderHook(() => useListe('/x?groesse=0', vi.fn()))
    await waitFor(() => expect(f.result.current.fehler).toContain('Eine Seite hat 1 bis 200 Zeilen.'))
  })
})

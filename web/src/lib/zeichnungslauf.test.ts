// @vitest-environment jsdom
import { act, cleanup, renderHook, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { kennung, useZeichnungslauf } from './zeichnungslauf'
import type { Zeichnungsdatei } from './zeichnungen'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const LESUNG = { stand: 'Gelesen', meldung: null, seiten: 1, felder: [{ feld: 'Zeichnungsnummer', stand: 'NichtGefunden', vorschlag: null, weitere: [] }], gewichtKg: null, hinweise: [] }

/** Server im Kleinen; `antworte` bestimmt die Antwort auf das Auslesen je Dateiname. */
function server(antworte: (name: string) => Promise<Response> | Response) {
  const aufrufe: string[] = []
  const namen = new Map<string, string>()
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    aufrufe.push(`${init?.method ?? 'GET'} ${url.replace(/[0-9a-f-]{36}/, 'ID')}`)
    if (url.endsWith('/dokumente')) {
      const b = JSON.parse(await (init?.body as Blob).text()) as { dateiname: string }
      if (b.dateiname === 'abgelehnt.pdf') return new Response(JSON.stringify({ detail: 'Der Inhalt passt nicht.' }), { status: 400 })
      const id = `d-${b.dateiname}`
      namen.set(id, b.dateiname)
      return new Response(JSON.stringify({ befund: 'Angelegt', id, art: 'Zeichnung', version: 1, dateiname: b.dateiname }), { status: 201 })
    }
    const id = /dokumente\/([^/]+)\//.exec(url)?.[1]
    return id ? antworte(namen.get(id) ?? '') : new Response(null, { status: 204 })
  }))
  return aufrufe
}
const dateien = (...namen: string[]) => namen.map((n) => new File(['%PDF-'], n))

describe('Zeichnungslauf', () => {
  it('Fehler einer Datei hält die anderen nicht auf; auch die nicht gelesene kommt mit Meldung an', async () => {
    server((n) => (n === 'b.pdf' ? new Response(JSON.stringify({ detail: 'Kaputt.' }), { status: 500 }) : new Response(JSON.stringify(LESUNG), { status: 200 })))
    const gelesen: Zeichnungsdatei[] = []
    const { result } = renderHook(() => useZeichnungslauf((d) => { gelesen.push(d) }))
    act(() => result.current.nimm(dateien('a.pdf', 'b.pdf', 'abgelehnt.pdf', 'c.pdf'), 'K1'))
    await waitFor(() => expect(result.current.dateien.map((d) => d.stand)).toEqual(['fertig', 'fertig', 'fehler', 'fertig']))
    expect(gelesen.map((d) => d.datei.name).sort()).toEqual(['a.pdf', 'b.pdf', 'c.pdf'])
    expect(result.current.dateien[1]?.meldung).toContain('Kaputt.')
    expect(result.current.dateien[2]?.meldung).toContain('Der Inhalt passt nicht.')
  })
  it('liest höchstens zwei zugleich; eine weggelassene meldet sich nicht mehr und gibt ihren Platz im Eingang frei', async () => {
    const offen: ((r: Response) => void)[] = []
    const aufrufe = server(() => new Promise((f) => { offen.push(f) }))
    const gelesen: string[] = []
    const { result } = renderHook(() => useZeichnungslauf((d) => { gelesen.push(d.datei.name) }))
    act(() => result.current.nimm(dateien('a.pdf', 'b.pdf', 'c.pdf'), null))
    await waitFor(() => expect(offen).toHaveLength(2))
    expect(result.current.dateien.map((d) => d.stand)).toEqual(['liest', 'liest', 'wartet'])
    act(() => result.current.entferne([result.current.dateien[0]?.id ?? '']))
    expect(aufrufe).toContain('DELETE /api/dms/eingang/ID')
    await act(async () => { offen.forEach((f) => f(new Response(JSON.stringify(LESUNG), { status: 200 }))); await Promise.resolve() })
    await waitFor(() => expect(offen).toHaveLength(3))
    await act(async () => { offen[2]?.(new Response(JSON.stringify(LESUNG), { status: 200 })); await Promise.resolve() })
    await waitFor(() => expect(gelesen).toEqual(['b.pdf', 'c.pdf']))
  })
  it('übernommene bleiben beim Verlassen unangetastet, die übrigen räumt der Hook weg', async () => {
    const aufrufe = server(() => new Response(JSON.stringify(LESUNG), { status: 200 }))
    const { result, unmount } = renderHook(() => useZeichnungslauf(() => undefined))
    act(() => result.current.nimm(dateien('a.pdf', 'b.pdf'), null))
    await waitFor(() => expect(result.current.dateien.every((d) => d.stand === 'fertig')).toBe(true))
    act(() => result.current.entferne([result.current.dateien[0]?.id ?? ''], true))
    unmount()
    expect(aufrufe.filter((a) => a.startsWith('DELETE'))).toHaveLength(1)
  })
  it('Kennungen sind gültig und auch ohne HTTPS verfügbar', () => {
    vi.stubGlobal('crypto', { getRandomValues: crypto.getRandomValues.bind(crypto) })
    const k = Array.from({ length: 50 }, kennung)
    expect(new Set(k).size).toBe(50)
    for (const x of k) expect(x).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/)
  })
})

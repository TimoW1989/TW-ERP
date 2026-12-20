import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError, getKalkulation, getStaffel, getSystem } from './api'

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

afterEach(() => vi.unstubAllGlobals())

function mockFetch(impl: (url: string, init?: RequestInit) => Promise<Response>) {
  const f = vi.fn(impl)
  vi.stubGlobal('fetch', f)
  return f
}

describe('API-Client', () => {
  it('getSystem ruft /api/system und liefert JSON', async () => {
    const body = { produkt: 'TW-ERP', version: '0.1.0', mandant: { nummer: '900', name: 'Demo', istDemo: true }, module: [] }
    const f = mockFetch(async () => json(body))
    await expect(getSystem()).resolves.toEqual(body)
    expect(f).toHaveBeenCalledTimes(1)
    expect(f.mock.calls[0]?.[0]).toBe('/api/system')
    expect((f.mock.calls[0]?.[1]?.headers as Record<string, string>).Accept).toBe('application/json')
  })
  it('getKalkulation übergibt die Losgröße', async () => {
    const f = mockFetch(async () => json({ losgroesse: 50, verkaufspreisJeStueck: 25.03 }))
    const k = await getKalkulation(50)
    expect(k.verkaufspreisJeStueck).toBe(25.03)
    expect(f.mock.calls[0]?.[0]).toBe('/api/kalkulation/beispiel?losgroesse=50')
  })
  it('getStaffel ruft die Staffel', async () => {
    const f = mockFetch(async () => json([{ losgroesse: 1 }]))
    await expect(getStaffel()).resolves.toEqual([{ losgroesse: 1 }])
    expect(f.mock.calls[0]?.[0]).toBe('/api/kalkulation/beispiel/staffel')
  })
  it('ProblemDetails: detail wird zur Meldung', async () => {
    mockFetch(async () => json({ title: 'Kalkulation nicht möglich', status: 400, detail: 'Losgröße muss größer 0 sein.' }, 400))
    const err = await getKalkulation(0).catch((e: unknown) => e)
    expect(err).toBeInstanceOf(ApiError)
    expect((err as ApiError).message).toBe('Losgröße muss größer 0 sein.')
    expect((err as ApiError).status).toBe(400)
    expect((err as ApiError).name).toBe('ApiError')
  })
  it('ProblemDetails ohne detail: title wird zur Meldung', async () => {
    mockFetch(async () => json({ title: 'Nicht gefunden', status: 404 }, 404))
    await expect(getSystem()).rejects.toThrow('Nicht gefunden')
  })
  it('leeres detail: title wird zur Meldung', async () => {
    mockFetch(async () => json({ title: 'Fehler', detail: '' }, 400))
    await expect(getSystem()).rejects.toThrow(/^Fehler$/)
  })
  it('Fehler ohne JSON: Standardmeldung mit Status', async () => {
    mockFetch(async () => new Response('kaputt', { status: 500 }))
    await expect(getSystem()).rejects.toThrow('Anfrage fehlgeschlagen (Status 500).')
  })
  it('JSON ohne Text-Felder: Standardmeldung', async () => {
    mockFetch(async () => json({ detail: 42, title: '' }, 502))
    await expect(getSystem()).rejects.toThrow('Anfrage fehlgeschlagen (Status 502).')
  })
  it('Netzwerkfehler: verständliche Meldung, Status 0', async () => {
    mockFetch(async () => { throw new TypeError('Failed to fetch') })
    const err = (await getSystem().catch((e: unknown) => e)) as ApiError
    expect(err).toBeInstanceOf(ApiError)
    expect(err.status).toBe(0)
    expect(err.message).toBe('Server nicht erreichbar. Verbindung prüfen.')
  })
  it('Abbruch wird nicht in eine Meldung verwandelt', async () => {
    mockFetch(async () => { throw new DOMException('abgebrochen', 'AbortError') })
    const err = await getSystem().catch((e: unknown) => e)
    expect(err).toBeInstanceOf(DOMException)
    expect((err as DOMException).name).toBe('AbortError')
  })
  it('reicht das AbortSignal weiter', async () => {
    const f = mockFetch(async () => json({}))
    const ctrl = new AbortController()
    await getKalkulation(10, ctrl.signal)
    expect(f.mock.calls[0]?.[1]?.signal).toBe(ctrl.signal)
  })
})

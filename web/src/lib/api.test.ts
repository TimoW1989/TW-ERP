import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError,
  fehlertext, beiAbmeldung, beiVerweigerung, getIch, getFeiertagsvorschlag, getKapazitaetsuebersicht, uebernehmeFeiertage, updateSchichtmodell, createArbeitsplatz, deleteArbeitsplatz, findArbeitsplatz, getKalkulation, getKapazitaet, getStaffel, getSystem, updateArbeitsplatz, type ArbeitsplatzEingabe } from './api'

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

afterEach(() => vi.unstubAllGlobals())

function mockFetch(impl: (url: string, init?: RequestInit) => Promise<Response>) {
  const f = vi.fn(impl)
  vi.stubGlobal('fetch', f)
  return f
}

describe('API-Client', () => {
  it('403 meldet sich, damit die Rechte neu geladen werden; andere Fehler und die Rechte selbst nicht', async () => {
    const hoerer = vi.fn()
    const ab = beiVerweigerung(hoerer)
    mockFetch(async () => json({}, 404))
    await getSystem().catch(() => undefined)
    expect(hoerer).toHaveBeenCalledTimes(0)
    mockFetch(async () => json({}, 403))
    await getIch().catch(() => undefined)
    expect(hoerer).toHaveBeenCalledTimes(0)
    await expect(getKalkulation(1)).rejects.toMatchObject({ status: 403 })
    expect(hoerer).toHaveBeenCalledTimes(1)
    ab()
    await getKalkulation(1).catch(() => undefined)
    expect(hoerer).toHaveBeenCalledTimes(1)
  })
  it('getSystem ruft /api/system und liefert JSON', async () => {
    const body = { produkt: 'TW-ERP', version: '0.1.0', anmeldung: 'normal', einrichtungNoetig: false }
    const f = mockFetch(async () => json(body))
    await expect(getSystem()).resolves.toEqual(body)
    expect(f).toHaveBeenCalledTimes(1)
    expect(f.mock.calls[0]?.[0]).toBe('/api/system')
    expect((f.mock.calls[0]?.[1]?.headers as Record<string, string>).Accept).toBe('application/json')
  })
  it('getKalkulation übergibt die Losgröße', async () => {
    const f = mockFetch(async () => json({ losgroesse: 50, preisJePreiseinheit: 25.03 }))
    const k = await getKalkulation(50)
    expect(k.preisJePreiseinheit).toBe(25.03)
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
  it('ausgelasteter Server: lesende Anfragen wiederholen sich zweimal, schreibende melden sofort', async () => {
    vi.useFakeTimers()
    try {
      const voll = () => new Response(JSON.stringify({ title: 'Server ausgelastet', detail: 'Der Server ist gerade ausgelastet.' }), { status: 503, headers: { 'Retry-After': '1' } })
      let frei = 2
      const f = mockFetch(async () => (frei-- > 0 ? voll() : json({ losgroesse: 5 })))
      const ergebnis = getKalkulation(5)
      await vi.advanceTimersByTimeAsync(2000)
      await expect(ergebnis).resolves.toEqual({ losgroesse: 5 })
      expect(f).toHaveBeenCalledTimes(3)

      const immer = mockFetch(async () => voll())
      const lesen = getKalkulation(5).catch((e: unknown) => e)
      await vi.advanceTimersByTimeAsync(2000)
      expect(((await lesen) as ApiError).message).toBe('Der Server ist gerade ausgelastet.')
      expect(immer).toHaveBeenCalledTimes(3)

      const schreiben = mockFetch(async () => voll())
      await expect(deleteArbeitsplatz('a', 1)).rejects.toMatchObject({ status: 503 })
      expect(schreiben).toHaveBeenCalledTimes(1)
    } finally {
      vi.useRealTimers()
    }
  })
  it('ohne Retry-After (keine Datenbank eingerichtet) wird nicht wiederholt', async () => {
    const f = mockFetch(async () => json({ detail: 'Keine Datenbank.' }, 503))
    await expect(getKalkulation(5)).rejects.toMatchObject({ status: 503 })
    expect(f).toHaveBeenCalledTimes(1)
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

describe('API-Client Ressourcen', () => {
  it('Feldfehler und aktuelle Version aus ProblemDetails', async () => {
    mockFetch(async () => json({ title: 'Arbeitsplatz ungültig', detail: 'Der Nutzungsgrad …', errors: { nutzungsgradProzent: ['Der Nutzungsgrad …'], plaetze: 'kein Array' } }, 400))
    const e = await createArbeitsplatz({ nummer: '1' } as ArbeitsplatzEingabe).catch((x: unknown) => x)
    expect(e).toBeInstanceOf(ApiError)
    expect((e as ApiError).fields).toEqual({ nutzungsgradProzent: 'Der Nutzungsgrad …', plaetze: 'kein Array' })
    mockFetch(async () => json({ detail: 'inzwischen geändert', aktuelleVersion: 4 }, 409))
    const k = (await updateArbeitsplatz('x', {} as ArbeitsplatzEingabe).catch((x: unknown) => x)) as ApiError
    expect([k.status, k.aktuelleVersion, k.message]).toEqual([409, 4, 'inzwischen geändert'])
  })
  it('PUT sendet JSON, DELETE mit Version liefert bei 204 nichts', async () => {
    const f = mockFetch(async () => json({ id: 'x' }))
    await updateArbeitsplatz('a b', { nummer: '1' } as ArbeitsplatzEingabe)
    const init = f.mock.calls[0]?.[1]
    expect(init?.method).toBe('PUT')
    expect(init?.body).toBe('{"nummer":"1"}')
    expect((init?.headers as Record<string, string>)['Content-Type']).toBe('application/json')
    const d = mockFetch(async () => new Response(null, { status: 204 }))
    await expect(deleteArbeitsplatz('id1', 2)).resolves.toBeUndefined()
    expect(d.mock.calls[0]?.[0]).toBe('/api/ressourcen/arbeitsplaetze/id1?version=2')
  })
  it('jede leere Antwort ist undefined, eine unlesbare ergibt eine deutsche Meldung', async () => {
    for (const status of [200, 201, 202, 204]) {
      mockFetch(async () => new Response(status === 204 ? null : '', { status }))
      await expect(deleteArbeitsplatz('id1', 2)).resolves.toBeUndefined()
    }
    for (const kaputt of ['{"a":', '<html>Proxy</html>']) {
      mockFetch(async () => new Response(kaputt, { status: 200 }))
      const e = await deleteArbeitsplatz('id1', 2).catch((x: unknown) => x)
      expect(e).toBeInstanceOf(ApiError)
      expect((e as ApiError).message).toBe('Die Antwort des Servers war nicht lesbar. Bitte die Seite neu laden.')
    }
  })
  it('fehlertext zeigt nie den technischen Text eines Programmfehlers', () => {
    const konsole = vi.spyOn(console, 'error').mockImplementation(() => undefined)
    expect(fehlertext(new ApiError(409, 'Inzwischen geändert.'))).toBe('Inzwischen geändert.')
    for (const e of [new SyntaxError('Unexpected end of JSON input'), new TypeError('x is undefined'), 'roh']) expect(fehlertext(e)).toMatch(/^Unerwarteter Fehler in der Oberfläche\./)
    expect(konsole).toHaveBeenCalledTimes(3)
    konsole.mockRestore()
  })
  it('findArbeitsplatz fragt nach der Nummer und liefert null, wenn es keinen gibt', async () => {
    const f = mockFetch(async () => json([]))
    await expect(findArbeitsplatz('31/01')).resolves.toBeNull()
    expect(f.mock.calls[0]?.[0]).toBe('/api/ressourcen/arbeitsplaetze?nummer=31%2F01')
  })
  it('Kapazität mit Zeitraum', async () => {
    const f = mockFetch(async () => json({ wochen: [] }))
    await getKapazitaet('id', '2027-03-22', '2027-04-18')
    expect(f.mock.calls[0]?.[0]).toBe('/api/ressourcen/arbeitsplaetze/id/kapazitaet?von=2027-03-22&bis=2027-04-18')
  })
})

describe('API Ressourcen: Feiertage, Schichtmodell ändern, Kapazitätsübersicht', () => {
  it('Feiertagsvorschlag mit und ohne Bundesland', async () => {
    const f = mockFetch(async () => json([]))
    await getFeiertagsvorschlag(2027, { bundesland: 'BY', heiligabendSilvester: true })
    await getFeiertagsvorschlag(2027, { bundesland: '', heiligabendSilvester: false })
    expect(f.mock.calls.map((c) => c[0])).toEqual([
      '/api/ressourcen/feiertage/vorschlag?jahr=2027&bundesland=BY&heiligabendSilvester=true',
      '/api/ressourcen/feiertage/vorschlag?jahr=2027',
    ])
  })
  it('Feiertage übernehmen per POST, Standard bundesweit', async () => {
    const f = mockFetch(async () => json({ angelegt: [], vorhanden: 9 }))
    await uebernehmeFeiertage(2027)
    await uebernehmeFeiertage(2027, { bundesland: 'SN', heiligabendSilvester: false })
    expect(f.mock.calls.map((c) => [c[1]?.method, c[0]])).toEqual([
      ['POST', '/api/ressourcen/kalender/feiertage?jahr=2027'],
      ['POST', '/api/ressourcen/kalender/feiertage?jahr=2027&bundesland=SN'],
    ])
  })
  it('Schichtmodell ändern: PUT mit Version, 409 mit aktueller Version', async () => {
    const f = mockFetch(async () => json({ title: 'Schichtmodell wurde inzwischen geändert', detail: 'Neu laden.', aktuelleVersion: 3 }, 409))
    const err = await updateSchichtmodell('m1', { name: 'X', schichten: [], version: 2 }).catch((e: unknown) => e)
    expect((err as ApiError).status).toBe(409)
    expect((err as ApiError).aktuelleVersion).toBe(3)
    expect(f.mock.calls[0]?.[0]).toBe('/api/ressourcen/schichtmodelle/m1')
    expect(f.mock.calls[0]?.[1]?.method).toBe('PUT')
    expect(JSON.parse(String(f.mock.calls[0]?.[1]?.body))).toEqual({ name: 'X', schichten: [], version: 2 })
  })
  it('Kapazitätsübersicht ab Montag für n Wochen', async () => {
    const f = mockFetch(async () => json({ wochen: [] }))
    await getKapazitaetsuebersicht('2027-01-04', 8)
    expect(f.mock.calls[0]?.[0]).toBe('/api/ressourcen/kapazitaet/uebersicht?ab=2027-01-04&wochen=8')
  })
  it('schreibende Anfragen senden den CSRF-Kopf, lesende nicht', async () => {
    const f = mockFetch(async () => json({ id: 'x' }))
    await createArbeitsplatz({} as ArbeitsplatzEingabe)
    await getSystem()
    expect((f.mock.calls[0]?.[1]?.headers as Record<string, string>)['X-TW-Anfrage']).toBe('1')
    expect((f.mock.calls[1]?.[1]?.headers as Record<string, string>)['X-TW-Anfrage']).toBeUndefined()
  })
  it('401 meldet „abgemeldet“, außer bei der Anmeldung selbst', async () => {
    const hoerer = vi.fn()
    const weg = beiAbmeldung(hoerer)
    mockFetch(async () => json({ title: 'Nicht angemeldet', detail: 'Bitte anmelden.' }, 401))
    await expect(getIch()).rejects.toMatchObject({ status: 401, message: 'Bitte anmelden.' })
    expect(hoerer).toHaveBeenCalledTimes(1)
    const { anmelden } = await import('./benutzer')
    await expect(anmelden('a', 'b')).rejects.toMatchObject({ status: 401 })
    expect(hoerer).toHaveBeenCalledTimes(1)
    weg()
    await getIch().catch(() => undefined)
    expect(hoerer).toHaveBeenCalledTimes(1)
  })
  it('ein 401 von vor der Anmeldung beendet die neue Sitzung nicht, die Anfrage läuft noch einmal', async () => {
    const hoerer = vi.fn()
    const weg = beiAbmeldung(hoerer)
    let alte: (r: Response) => void = () => undefined
    const { anmelden } = await import('./benutzer')
    mockFetch((url) => (url.includes('/anmeldung') ? Promise.resolve(json({})) : new Promise((f) => { alte = f })))
    const unterwegs = getSystem()
    await anmelden('a', 'b')
    mockFetch(async () => json({ produkt: 'neu' }))
    alte(json({ title: 'Nicht angemeldet' }, 401))
    await expect(unterwegs).resolves.toMatchObject({ produkt: 'neu' })
    expect(hoerer).not.toHaveBeenCalled()
    weg()
  })
  it('403 liefert die Meldung des Servers ohne Abmeldung', async () => {
    const hoerer = vi.fn()
    const weg = beiAbmeldung(hoerer)
    mockFetch(async () => json({ title: 'Keine Berechtigung', detail: 'Es fehlt: Arbeitsplätze ändern.', berechtigung: 'ressourcen.arbeitsplatz.aendern' }, 403))
    await expect(updateArbeitsplatz('1', {} as ArbeitsplatzEingabe)).rejects.toMatchObject({ status: 403, message: 'Es fehlt: Arbeitsplätze ändern.' })
    expect(hoerer).not.toHaveBeenCalled()
    weg()
  })
})

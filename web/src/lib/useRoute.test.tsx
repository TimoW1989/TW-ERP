// @vitest-environment jsdom
import { act, cleanup, renderHook } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { hrefFor, type Route } from './router'
import { useUngesichert, verwirfUngesichertes } from './ungesichert'
import { useRoute } from './useRoute'

afterEach(() => { cleanup(); verwirfUngesichertes(); window.location.hash = '' })

/** Router mit einer Seite, deren „ungesichert“ der Test steuert. */
function seite() {
  return renderHook(() => {
    const [route, navigate, frage, vorVerlassen, folge] = useRoute()
    const [geaendert, setGeaendert] = useState(false)
    useUngesichert(geaendert)
    return { route, navigate, frage, vorVerlassen, folge, setGeaendert }
  })
}

describe('Verlauf vor dem ersten Rendern', () => {
  it('nummeriert Einträge ab dem Laden des Skripts, damit „Zurück“ als Schritt zurück erkannt wird', async () => {
    vi.resetModules()
    const frisch = await import('./useRoute')
    window.history.replaceState(null, '', '#/')
    frisch.verfolgeVerlauf()
    expect(window.history.state).toEqual({ tw: 0 })
    // Adresswechsel, bevor useRoute steht (Texte und Thema laden noch).
    window.location.hash = '#/kalkulation'
    await vi.waitFor(() => expect(window.history.state).toEqual({ tw: 1 }))
    const { result } = renderHook(() => frisch.useRoute())
    act(() => window.history.back())
    await vi.waitFor(() => expect(result.current[0].page).toBe('launchpad'))
    expect(window.history.state).toEqual({ tw: 0 })
  })

  it('Adresse wechselt, während useRoute entsteht, und das hashchange steht noch aus: eigene Nummer, sonst ginge „Zurück“ ohne Rückfrage', async () => {
    vi.resetModules()
    const [frisch, ungesichert] = [await import('./useRoute'), await import('./ungesichert')]
    window.history.replaceState(null, '', '#/')
    frisch.verfolgeVerlauf()
    window.location.hash = '#/kalkulation'
    const { result } = renderHook(() => { ungesichert.useUngesichert(true); return frisch.useRoute() })
    expect(window.history.state).toEqual({ tw: 1 })
    await act(async () => { await new Promise((f) => setTimeout(f, 20)) })
    expect([result.current[2], window.history.state]).toEqual([null, { tw: 1 }])
    act(() => window.history.back())
    await vi.waitFor(() => expect(result.current[2]).not.toBeNull())
    expect(result.current[0].page).toBe('kalkulation')
    ungesichert.verwirfUngesichertes()
  })
})

describe('useRoute', () => {
  it('liest den Hash beim Start', () => {
    window.location.hash = '#/kalkulation'
    const { result } = renderHook(() => useRoute())
    expect(result.current[0].page).toBe('kalkulation')
  })
  it('navigate setzt den Hash', () => {
    const { result } = renderHook(() => useRoute())
    act(() => result.current[1]({ page: 'kalkulation' }))
    expect(window.location.hash).toBe('#/kalkulation')
    expect(result.current[0].page).toBe('kalkulation')
  })
  it('folgt hashchange (Zurück im Browser)', () => {
    window.location.hash = '#/kalkulation'
    const { result } = renderHook(() => useRoute())
    act(() => {
      window.location.hash = '#/'
      window.dispatchEvent(new HashChangeEvent('hashchange'))
    })
    expect(result.current[0].page).toBe('launchpad')
  })
})

describe('Seite neu aufbauen (Anlegen öffnet immer leer)', () => {
  const ANLEGEN: Route[] = [
    { page: 'kalkulation' }, { page: 'anfrage-anlegen' }, { page: 'arbeitsplatz-anlegen' }, { page: 'werkstoff-anlegen' }, { page: 'artikel-anlegen' }, { page: 'charge-anlegen' },
    { page: 'betriebsmittel-anlegen' }, { page: 'schema-anlegen' }, { page: 'preisliste-anlegen' }, { page: 'angebot-anlegen' }, { page: 'partner-anlegen' },
    { page: 'benutzer-detail', id: 'neu' }, { page: 'rolle', id: 'neu' },
  ]
  const folge = (r: { current: ReturnType<typeof useRoute> }) => r.current[4]

  it.each(ANLEGEN.map((r) => [hrefFor(r), r] as const))('%s: bei jedem Aufruf neu, auch bei derselben Adresse', async (href, r) => {
    const { result } = renderHook(() => useRoute())
    act(() => result.current[1](r))
    const erste = folge(result)
    // Das nachlaufende hashchange desselben Aufrufs baut nicht noch einmal auf (Eingaben gingen verloren).
    await act(async () => { await new Promise((f) => setTimeout(f, 20)) })
    expect([window.location.hash, folge(result)]).toEqual([href, erste])
    act(() => result.current[1](r))
    expect(folge(result)).toBe(erste + 1)
  })

  it('nach dem Anlegen bleibt die Seite stehen; erneutes Anlegen, Zurück und ein anderer Satz bauen neu auf', async () => {
    const { result } = renderHook(() => useRoute())
    act(() => result.current[1]({ page: 'anfrage-anlegen' }))
    const maske = folge(result)
    act(() => result.current[1]({ page: 'anfrage', nummer: 1 }, true))
    expect(folge(result)).toBe(maske)
    act(() => result.current[1]({ page: 'anfrage-anlegen' }))
    expect(folge(result)).toBe(maske + 1)
    await act(async () => { await new Promise((f) => setTimeout(f, 20)) })
    act(() => window.history.back())
    await vi.waitFor(() => expect(result.current[0]).toEqual({ page: 'anfrage', nummer: 1 }))
    expect(folge(result)).toBe(maske + 2)
    act(() => window.history.back())
    await vi.waitFor(() => expect(result.current[0]).toEqual({ page: 'anfrage-anlegen' }))
    expect(folge(result)).toBe(maske + 3)
    act(() => result.current[1]({ page: 'anfrage', nummer: 2 }))
    expect(folge(result)).toBe(maske + 4)
  })

  it('andere Version desselben Satzes und dieselbe Liste bauen nicht neu auf', () => {
    window.location.hash = '#/kalkulationen/12'
    const { result } = renderHook(() => useRoute())
    act(() => result.current[1]({ page: 'kalkulation-bearbeiten', nummer: 12, version: 1 }))
    expect(folge(result)).toBe(0)
  })

  it('ungesicherte Eingaben: erneutes Anlegen fragt, „bleiben“ behält sie', () => {
    window.location.hash = '#/anfrage-anlegen'
    const { result } = seite()
    act(() => result.current.setGeaendert(true))
    act(() => result.current.navigate({ page: 'anfrage-anlegen' }))
    expect([result.current.frage === null, result.current.folge]).toEqual([false, 0])
    act(() => result.current.frage?.bleiben())
    expect([result.current.frage, result.current.folge]).toEqual([null, 0])
    act(() => result.current.navigate({ page: 'anfrage-anlegen' }))
    act(() => result.current.frage?.verlassen())
    expect(result.current.folge).toBe(1)
  })
})

describe('Rückfrage bei ungesicherten Änderungen', () => {
  it('navigate fragt nur mit Änderung; „bleiben“ behält die Seite, „verlassen“ wechselt', async () => {
    window.location.hash = '#/artikel/1'
    const { result } = seite()
    act(() => result.current.setGeaendert(true))
    act(() => result.current.navigate({ page: 'artikelliste' }))
    expect(result.current.frage).not.toBeNull()
    expect(window.location.hash).toBe('#/artikel/1')
    act(() => result.current.frage?.bleiben())
    expect([result.current.frage, result.current.route.page]).toEqual([null, 'artikel'])
    act(() => result.current.navigate({ page: 'artikelliste' }))
    act(() => result.current.frage?.verlassen())
    expect([result.current.frage, result.current.route.page, window.location.hash]).toEqual([null, 'artikelliste', '#/artikel'])
  })

  it('Sichern und Weiterleiten im selben Schritt fragt nicht', () => {
    window.location.hash = '#/artikel-anlegen'
    const { result } = seite()
    act(() => result.current.setGeaendert(true))
    act(() => {
      result.current.setGeaendert(false)
      result.current.navigate({ page: 'artikel', nummer: '1' })
    })
    expect([result.current.frage, result.current.route.page]).toEqual([null, 'artikel'])
  })

  it('nach dem Anlegen noch offene Dateien: das nachlaufende hashchange fragt nicht, das Verlassen danach schon', async () => {
    window.location.hash = '#/anfrage-anlegen'
    const { result } = renderHook(() => {
      const [route, navigate, frage] = useRoute()
      const freigeben = useUngesichert(true, route.page === 'anfrage' ? route.nummer : null)
      return { route, navigate, frage, freigeben }
    })
    await act(async () => { await new Promise((f) => setTimeout(f, 20)) })
    act(() => { result.current.freigeben(); result.current.navigate({ page: 'anfrage', nummer: 1 }, true) })
    await vi.waitFor(() => expect(window.history.state).toHaveProperty('tw'))
    await act(async () => { await new Promise((f) => setTimeout(f, 20)) })
    expect([result.current.frage, result.current.route]).toEqual([null, { page: 'anfrage', nummer: 1 }])
    act(() => result.current.navigate({ page: 'anfragen' }))
    expect(result.current.frage).not.toBeNull()
  })

  it('Link oder Zurück im Browser: Adresse bleibt, bis „verlassen“ bestätigt ist', async () => {
    window.location.hash = '#/kalkulation'
    const { result } = seite()
    act(() => result.current.setGeaendert(true))
    act(() => { window.location.hash = '#/kalkulationen' })
    await vi.waitFor(() => expect(result.current.frage).not.toBeNull())
    await vi.waitFor(() => expect(window.location.hash).toBe('#/kalkulation'))
    expect(result.current.route.page).toBe('kalkulation')
    act(() => result.current.frage?.verlassen())
    await vi.waitFor(() => expect(result.current.route.page).toBe('kalkulationen'))
    expect(window.location.hash).toBe('#/kalkulationen')
  })

  it('andere Aktionen (Abmelden) fragen ebenso; Schließen des Tabs meldet der Browser', () => {
    const { result } = seite()
    const aktion = vi.fn()
    act(() => result.current.vorVerlassen(aktion))
    expect(aktion).toHaveBeenCalledTimes(1)
    const ohne = new Event('beforeunload', { cancelable: true })
    window.dispatchEvent(ohne)
    expect(ohne.defaultPrevented).toBe(false)
    act(() => result.current.setGeaendert(true))
    act(() => result.current.vorVerlassen(aktion))
    expect(aktion).toHaveBeenCalledTimes(1)
    const mit = new Event('beforeunload', { cancelable: true })
    window.dispatchEvent(mit)
    expect(mit.defaultPrevented).toBe(true)
    act(() => result.current.frage?.verlassen())
    expect(aktion).toHaveBeenCalledTimes(2)
  })
})

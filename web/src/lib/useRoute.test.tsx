// @vitest-environment jsdom
import { act, cleanup, renderHook } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { useUngesichert, verwirfUngesichertes } from './ungesichert'
import { useRoute } from './useRoute'

afterEach(() => { cleanup(); verwirfUngesichertes(); window.location.hash = '' })

/** Router mit einer Seite, deren „ungesichert“ der Test steuert. */
function seite() {
  return renderHook(() => {
    const [route, navigate, frage, vorVerlassen] = useRoute()
    const [geaendert, setGeaendert] = useState(false)
    useUngesichert(geaendert)
    return { route, navigate, frage, vorVerlassen, setGeaendert }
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

// @vitest-environment jsdom
import { act, renderHook } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { useRoute } from './useRoute'

afterEach(() => { window.location.hash = '' })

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

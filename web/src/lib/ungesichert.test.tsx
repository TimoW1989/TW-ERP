// @vitest-environment jsdom
import { act, renderHook } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { formularstand, hatUngesichertes, useFormular, useUngesichert, verwirfUngesichertes } from './ungesichert'

afterEach(verwirfUngesichertes)

describe('Ungesicherte Änderungen', () => {
  it('Seite meldet sich mit Änderung an und beim Verlassen ab', () => {
    const { rerender, unmount } = renderHook(({ g }) => useUngesichert(g), { initialProps: { g: false } })
    expect(hatUngesichertes()).toBe(false)
    rerender({ g: true })
    expect(hatUngesichertes()).toBe(true)
    rerender({ g: false })
    expect(hatUngesichertes()).toBe(false)
    rerender({ g: true })
    unmount()
    expect(hatUngesichertes()).toBe(false)
  })

  it('freigeben() nach dem Löschen: keine Rückfrage mehr', () => {
    const { result } = renderHook(() => useUngesichert(true))
    expect(hatUngesichertes()).toBe(true)
    act(() => result.current())
    expect(hatUngesichertes()).toBe(false)
  })

  it('Formular: ändern, zurückändern, laden und vorbelegen', () => {
    const { result } = renderHook(() => useFormular(() => ({ name: '', menge: '', zeilen: [{ key: 1, text: 'a' }] })))
    expect(result.current.geaendert).toBe(false)
    act(() => result.current.setForm((f) => ({ ...f, name: 'x' })))
    expect(result.current.geaendert).toBe(true)
    act(() => result.current.vorbelegen((f) => ({ ...f, menge: '1' })))
    expect(result.current.form).toEqual({ name: 'x', menge: '1', zeilen: [{ key: 1, text: 'a' }] })
    act(() => result.current.setForm((f) => ({ ...f, name: '' })))
    expect(result.current.geaendert).toBe(false)
    // Laufende Zeilenschlüssel zählen nicht, Inhalte schon.
    act(() => result.current.setForm((f) => ({ ...f, zeilen: [{ key: 9, text: 'a' }] })))
    expect(result.current.geaendert).toBe(false)
    act(() => result.current.setForm((f) => ({ ...f, zeilen: [] })))
    expect(result.current.geaendert).toBe(true)
    act(() => result.current.laden({ name: 'neu', menge: '', zeilen: [] }))
    expect(result.current.geaendert).toBe(false)
  })

  it('Mengen (Set) unabhängig von der Reihenfolge', () => {
    expect(formularstand(['a', new Set(['x', 'b'])])).toBe(formularstand(['a', new Set(['b', 'x'])]))
    expect(formularstand([new Set(['x'])])).not.toBe(formularstand([new Set(['y'])]))
  })
})

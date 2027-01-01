// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { gruppiereZahlenfelder } from './zahlenfeld'

const geaendert = vi.fn()
function Feld({ start = '', ...mehr }: { start?: string } & Record<string, unknown>) {
  const [wert, setWert] = useState(start)
  return <input aria-label="Zahl" value={wert} onChange={(e) => { setWert(e.target.value); geaendert(e.target.value) }} {...mehr} />
}
const feld = () => screen.getByLabelText<HTMLInputElement>('Zahl')
const tippe = (text: string) => { feld().focus(); fireEvent.change(feld(), { target: { value: text } }); feld().blur() }

let ab = () => {}
beforeEach(() => { ab = gruppiereZahlenfelder(); geaendert.mockClear() })
afterEach(() => { ab(); cleanup() })

describe('Zahlenfeld nach dem Verlassen', () => {
  it.each([['1500', '1.500'], ['1.500', '1.500'], ['12500,50', '12.500,50'], ['0.016', '0.016'], ['12', '12'], ['abc', 'abc']])('%s zeigt %s, auch im Formular', (text, danach) => {
    render(<Feld inputMode="decimal" />)
    tippe(text)
    expect(feld().value).toBe(danach)
    expect(geaendert).toHaveBeenLastCalledWith(danach)
  })
  it('durchlaufen ändert nichts', () => {
    render(<Feld start="1500" inputMode="decimal" />)
    feld().focus()
    feld().blur()
    expect(geaendert).not.toHaveBeenCalled()
  })
  it('ganze Zahlen nur, wenn das Feld es sagt; Nummern und lesende Felder bleiben', () => {
    const { rerender } = render(<Feld inputMode="numeric" />)
    tippe('1500')
    expect(feld().value).toBe('1500')
    rerender(<Feld inputMode="numeric" data-gruppiert />)
    tippe('2500')
    expect(feld().value).toBe('2.500')
    rerender(<Feld inputMode="decimal" data-ungruppiert />)
    tippe('4500')
    expect(feld().value).toBe('4500')
    rerender(<Feld inputMode="decimal" readOnly />)
    tippe('3500')
    expect(feld().value).toBe('3500')
  })
})

// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it } from 'vitest'
import type { SorteFormular } from '../../lib/material'
import { Sortenkarte } from './Sortenkarte'

afterEach(cleanup)

function Karte({ start = [] }: { start?: SorteFormular[] }) {
  const [sorten, setSorten] = useState(start)
  return <Sortenkarte sorten={sorten} setSorten={setSorten} fehler={{}} nurLesen={false} />
}
const haken = () => screen.getByRole<HTMLInputElement>('checkbox', { name: /ist Neuware$/ })
const name = (wert: string) => fireEvent.change(screen.getByRole('textbox', { name: 'Sorte 1 Name' }), { target: { value: wert } })

describe('Sortenkarte', () => {
  it('neue Zeile: der Haken folgt dem Namen, bis ihn jemand setzt', () => {
    render(<Karte />)
    fireEvent.click(screen.getByRole('button', { name: 'Sorte hinzufügen' }))
    expect(document.activeElement).toBe(screen.getByRole('textbox', { name: 'Sorte 1 Name' }))
    name('REIN')
    expect(haken().checked).toBe(true)
    name('Reinweiß')
    expect(haken().checked).toBe(false)
    fireEvent.click(haken())
    name('Weiß')
    expect(haken().checked).toBe(true)
  })
  it('gesicherte Sorte: Umbenennen ändert das Kennzeichen nicht', () => {
    render(<Karte start={[{ key: 'a', id: 'a', bezeichnung: 'Schwarz', neuware: false, farben: '', gesperrt: false, anzahlArtikel: 0 }]} />)
    name('REIN')
    expect(haken().checked).toBe(false)
  })
})

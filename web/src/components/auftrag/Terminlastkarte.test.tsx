// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, expect, test, vi } from 'vitest'
import { Terminlastkarte } from './Auftragskarten'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const antworte = (antwort: () => Promise<Response>) => vi.stubGlobal('fetch', vi.fn(antwort))
const NICHTS = 'In den nächsten Wochen ist noch nichts zugesagt.'

test('Vor der Antwort und nach einem Fehler behauptet die Karte nicht, es sei nichts zugesagt', async () => {
  let scheitert: (e: Error) => void = () => undefined
  antworte(() => new Promise((_, nein) => { scheitert = nein }))
  render(<Terminlastkarte stand={1} />)
  expect(screen.queryByText(NICHTS)).toBeNull()
  scheitert(new TypeError('keine Verbindung'))
  expect(await screen.findByText('Die zugesagten Termine lassen sich gerade nicht lesen.')).toBeTruthy()
  expect(screen.queryByText(NICHTS)).toBeNull()
})

test('Ohne Zusagen steht es da, sonst die Lieferungen je Woche', async () => {
  const woche = { woche: 3, montag: '2027-01-18', termine: 0 }
  antworte(() => Promise.resolve(Response.json([woche])))
  const { rerender } = render(<Terminlastkarte stand={1} />)
  expect(await screen.findByText(NICHTS)).toBeTruthy()
  antworte(() => Promise.resolve(Response.json([{ ...woche, termine: 2 }])))
  rerender(<Terminlastkarte stand={2} />)
  expect(await screen.findByText('2 Lieferungen')).toBeTruthy()
})

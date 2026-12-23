// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { Demozusatz } from './Demozusatz'

const json = (inhalt: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(inhalt), { status, headers: { 'Content-Type': 'application/json' } }))
const PAKET = { kennung: 'lagerplatten', bezeichnung: 'Lagerplatten', beschreibung: '377 Platten' }

/** Server mit einem Paket; jede Anlage liefert die nächste Antwort. */
function server(pakete: unknown[], ...antworten: [number, unknown][]) {
  const fetch = vi.fn((_url: string, init?: RequestInit) => {
    if (init?.method !== 'POST') return json(pakete)
    const [status, inhalt] = antworten.shift()!
    return json(inhalt, status)
  })
  vi.stubGlobal('fetch', fetch)
  return fetch
}
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

describe('Testdaten ergänzen (SCC4)', () => {
  it('legt an und nennt, wie viele neu und wie viele schon da waren', async () => {
    const fetch = server([PAKET], [200, { angelegt: 375, vorhanden: 2, hinweise: [] }], [200, { angelegt: 0, vorhanden: 377, hinweise: [] }])
    render(<Demozusatz />)
    const knopf = await screen.findByRole('button', { name: 'Lagerplatten anlegen' })
    fireEvent.click(knopf)
    expect(await screen.findByText('Lagerplatten: 375 angelegt, 2 schon vorhanden.')).toBeTruthy()
    expect(fetch).toHaveBeenCalledWith('/api/system/demo/zusatz/lagerplatten', expect.objectContaining({ method: 'POST' }))
    fireEvent.click(knopf)
    expect(await screen.findByText('Lagerplatten: Alle 377 waren schon vorhanden.')).toBeTruthy()
  })

  it('zeigt, was nicht ging', async () => {
    server([PAKET], [200, { angelegt: 1, vorhanden: 2, hinweise: ['PE1000 REIN blau: Die Sorte REIN ist gesperrt.'] }], [403, { title: 'Testdaten nicht verfügbar', detail: 'Nur im Demomandanten.' }])
    render(<Demozusatz />)
    const knopf = await screen.findByRole('button', { name: 'Lagerplatten anlegen' })
    fireEvent.click(knopf)
    expect(await screen.findByText(/Die Sorte REIN ist gesperrt/)).toBeTruthy()
    fireEvent.click(knopf)
    expect(await screen.findByText('Lagerplatten nicht angelegt.')).toBeTruthy()
  })

  it('ohne Angebot des Servers fehlt die Karte', async () => {
    const fetch = server([])
    const { container } = render(<Demozusatz />)
    await waitFor(() => expect(fetch).toHaveBeenCalled())
    expect(container.textContent).toBe('')
  })
})

// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { UEBERSICHT } from '../testdaten/kapazitaet'
import { KapazitaetsuebersichtPage } from '../pages/KapazitaetsuebersichtPage'

afterEach(() => {
  cleanup()
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('KapazitaetsuebersichtPage', () => {
  it('lädt 8 Wochen ab Montag, Gruppen aufklappbar, Summenzeile, Belastung leer', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-12-23T10:00:00'))
    const f = vi.fn((_url: string, _init?: RequestInit) => Promise.resolve(new Response(JSON.stringify(UEBERSICHT), { status: 200, headers: { 'Content-Type': 'application/json' } })))
    vi.stubGlobal('fetch', f)
    const onOpen = vi.fn()
    render(<KapazitaetsuebersichtPage onOpen={onOpen} />)

    const tabelle = await screen.findByRole('table', { name: 'Kapazität je Woche' })
    expect(f.mock.calls[0]).toEqual(['/api/fertigungsplanung/kapazitaet/uebersicht?ab=2026-12-21&wochen=8', expect.anything()])
    expect(within(tabelle).getAllByRole('columnheader').map((h) => h.textContent)).toEqual([
      'Gruppe / Arbeitsplatz', 'KW 5221.12.–27.12.20262 Tage frei', 'KW 5328.12.2026–03.01.2027', 'Summe h', 'Belastung h',
    ])
    expect(screen.getByText('2 Tage frei').getAttribute('title')).toBe('25.12. 1. Weihnachtstag, 26.12. 2. Weihnachtstag')
    expect(screen.getByText(/1 gesperrte nicht enthalten/)).toBeTruthy()

    const ble = screen.getByRole('button', { name: /BLE Blech/ })
    expect(ble.getAttribute('aria-expanded')).toBe('false')
    expect(screen.queryByRole('link', { name: '3101' })).toBeNull()
    fireEvent.click(ble)
    expect(ble.getAttribute('aria-expanded')).toBe('true')
    expect(screen.getByRole('row', { name: /3101 Platz 3101/ }).textContent).toBe('3101 Platz 310151,0063,75114,75–')
    fireEvent.click(screen.getByRole('link', { name: '3101' }))
    expect(onOpen).toHaveBeenCalledWith({ page: 'arbeitsplatz', nummer: '3101' })

    expect(within(tabelle).getByRole('row', { name: /^Summe/ }).textContent).toBe('Summe127,80159,75287,55–')
    fireEvent.click(screen.getByRole('button', { name: 'Alle aufklappen' }))
    expect(screen.getByRole('link', { name: '3301' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Alle zuklappen' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: /Spätere Wochen/ }))
    await vi.waitFor(() => expect(f).toHaveBeenCalledTimes(2))
    expect(f.mock.calls[1]?.[0]).toBe('/api/fertigungsplanung/kapazitaet/uebersicht?ab=2027-02-15&wochen=8')
  })
})

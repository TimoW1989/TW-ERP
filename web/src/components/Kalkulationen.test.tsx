// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { KalkulationUebersicht } from '../lib/api'
import { filterKalkulationen, KalkulationenPage } from '../pages/KalkulationenPage'
import { mitRechten } from '../testdaten/ich'

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

const liste: KalkulationUebersicht[] = [
  { id: 'b', nummer: 2, bezeichnung: 'Halter 5 mm S355', losgroesse: 200, herstellkostenJeStueck: 12.5, verkaufspreisJeStueck: 0.164, preiseinheit: 100, preisJePreiseinheit: 16.4, positionswert: 32.8, regelwerk: 2, version: 1, erstelltAm: '2026-12-21T08:00:00Z', geaendertAm: '2026-12-21T09:00:00Z', kalkulationsschema: 'FGK-PROVISION 1' },
  { id: 'a', nummer: 1, bezeichnung: 'Konsole 3 mm', losgroesse: 50, herstellkostenJeStueck: 19.05, verkaufspreisJeStueck: 25.0336, preiseinheit: 1, preisJePreiseinheit: 202.36, positionswert: 202.36, regelwerk: 1, version: 3, erstelltAm: '2026-12-20T08:00:00Z', geaendertAm: '2026-12-20T10:00:00Z' },
]

describe('filterKalkulationen', () => {
  it('sucht in Nummer und Bezeichnung, Groß-/Kleinschreibung egal', () => {
    expect(filterKalkulationen(liste, 'HALTER').map((k) => k.nummer)).toEqual([2])
    expect(filterKalkulationen(liste, ' 1 ').map((k) => k.nummer)).toEqual([1])
    expect(filterKalkulationen(liste, '')).toHaveLength(2)
  })
})

describe('KalkulationenPage', () => {
  it('zeigt Nummer, Bezeichnung, Schema, Losgröße, HK, Preis je PE, PE, Positionswert und Datum; Zeile öffnet KA02', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(JSON.stringify(liste), { status: 200, headers: { 'Content-Type': 'application/json' } }))))
    const onOpen = vi.fn()
    render(mitRechten(['kalkulation.kalkulation.sehen', 'kalkulation.kalkulation.anlegen', 'kalkulation.details.sehen'], <KalkulationenPage onOpen={onOpen} />))

    const zeile = await screen.findByRole('row', { name: /Halter 5 mm S355/ })
    expect(zeile.textContent).toContain('200')
    expect(zeile.textContent).toMatch(/12,50\s€/)
    expect(zeile.textContent).toMatch(/16,40\s€/)
    expect(zeile.textContent).toMatch(/32,80\s€/)
    expect(zeile.textContent).toContain('21.12.2026')
    expect(zeile.textContent).toContain('FGK-PROVISION 1')
    expect(screen.getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Nummer', 'Bezeichnung', 'Schema', 'Losgröße Stk', 'HK je Stk', 'Preis', 'PE Stk', 'Positionswert', 'Geändert am'])
    expect((await screen.findByRole('row', { name: /Konsole/ })).textContent).toContain('Regelwerk 1, Stand von damals')
    fireEvent.click(zeile)
    expect(onOpen).toHaveBeenCalledWith({ page: 'kalkulation-bearbeiten', nummer: 2 })

    fireEvent.change(screen.getByRole('searchbox', { name: 'Suche' }), { target: { value: 'konsole' } })
    await waitFor(() => expect(screen.getByText('1 von 2 Kalkulationen')).toBeTruthy())
  })

  it('ohne details.sehen und anlegen: keine HK-Spalte, kein Anlegen (Vertrieb)', async () => {
    const ohneHk = liste.map(({ herstellkostenJeStueck: _, ...k }) => k)
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(JSON.stringify(ohneHk), { status: 200, headers: { 'Content-Type': 'application/json' } }))))
    render(mitRechten(['kalkulation.kalkulation.sehen'], <KalkulationenPage onOpen={vi.fn()} />))
    const zeile = await screen.findByRole('row', { name: /Halter 5 mm S355/ })
    expect(zeile.textContent).toMatch(/16,40\s€/)
    expect(screen.queryByRole('columnheader', { name: 'HK je Stk' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Kalkulation anlegen' })).toBeNull()
  })

  it('meldet einen Fehler des Servers', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(JSON.stringify({ detail: 'Keine Datenbank konfiguriert' }), { status: 503 }))))
    render(<KalkulationenPage onOpen={vi.fn()} />)
    expect((await screen.findByRole('alert')).textContent).toContain('Keine Datenbank konfiguriert')
  })
})

// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { KalkulationUebersicht } from '../lib/api'
import { KalkulationenPage } from '../pages/KalkulationenPage'
import { mitRechten } from '../testdaten/ich'

beforeEach(() => window.history.replaceState(null, '', '#/kalkulationen'))
afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

const liste: KalkulationUebersicht[] = [
  { id: 'b', nummer: 2, bezeichnung: 'Halter 5 mm S355', losgroesse: 200, herstellkostenJeStueck: 12.5, verkaufspreisJeStueck: 0.164, preiseinheit: 100, preisJePreiseinheit: 16.4, positionswert: 32.8, regelwerk: 2, version: 1, erstelltAm: '2026-12-21T08:00:00Z', geaendertAm: '2026-12-21T09:00:00Z', kalkulationsschema: 'FGK-PROVISION 1', versionsnummer: 2, status: 'InArbeit', freigegebeneVersion: 1, artikel: '50000007', index: 'B', zeichnungsnummer: 'GL-7', kunde: 'Demokunde 10009' },
  { id: 'a', nummer: 1, bezeichnung: 'Konsole 3 mm', losgroesse: 50, herstellkostenJeStueck: 19.05, verkaufspreisJeStueck: 25.0336, preiseinheit: 1, preisJePreiseinheit: 202.36, positionswert: 202.36, regelwerk: 1, version: 3, erstelltAm: '2026-12-20T08:00:00Z', geaendertAm: '2026-12-20T10:00:00Z', versionsnummer: 1, status: 'Freigegeben', freigegebeneVersion: 1, artikel: null, index: null, zeichnungsnummer: null, kunde: null },
]

/** Server mit zwei Kalkulationen; „sucht“ nur nach dem Wort in der Bezeichnung. */
const server = (zeilen: object[]) => vi.stubGlobal('fetch', vi.fn((url: string) => {
  const suche = new URLSearchParams(url.split('?')[1]).get('suche') ?? ''
  const treffer = zeilen.filter((k) => JSON.stringify(k).toLowerCase().includes(suche))
  return Promise.resolve(new Response(JSON.stringify({ zeilen: treffer, treffer: treffer.length, gesamt: zeilen.length, seite: 1, groesse: 100, inArbeit: 1, freigegeben: 1 }), { status: 200, headers: { 'Content-Type': 'application/json' } }))
}))
const gefragt = () => String(vi.mocked(fetch).mock.lastCall?.[0])

describe('KalkulationenPage', () => {
  it('zeigt Nummer, Bezeichnung, Artikel, Kunde, Status, Schema, Losgröße, HK, Preis je PE, PE, Positionswert und Datum; Zeile öffnet KA02', async () => {
    server(liste)
    const onOpen = vi.fn()
    render(mitRechten(['kalkulation.kalkulation.sehen', 'kalkulation.kalkulation.anlegen', 'kalkulation.details.sehen'], <KalkulationenPage onOpen={onOpen} />))

    const zeile = await screen.findByRole('row', { name: /Halter 5 mm S355/ })
    expect(zeile.textContent).toContain('200')
    expect(zeile.textContent).toMatch(/12,50\s€/)
    expect(zeile.textContent).toMatch(/16,40\s€/)
    expect(zeile.textContent).toMatch(/32,80\s€/)
    expect(zeile.textContent).toContain('21.12.2026')
    expect(zeile.textContent).toContain('FGK-PROVISION 1')
    expect(zeile.textContent).toContain('50000007 B')
    expect(zeile.textContent).toContain('Demokunde 10009')
    expect(zeile.textContent).toContain('In Arbeit frei: /1')
    expect(screen.getByText('1 in Arbeit, 1 freigegeben')).toBeTruthy()
    expect(screen.getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Nummer', 'Bezeichnung', 'Artikel, Index', 'Kunde', 'Status', 'Schema', 'Losgröße Stk', 'HK je Stk', 'Preis', 'PE Stk', 'Positionswert', 'Geändert am'])
    expect((await screen.findByRole('row', { name: /Konsole/ })).textContent).toContain('Regelwerk 1, Stand von damals')
    fireEvent.click(zeile)
    expect(onOpen).toHaveBeenCalledWith({ page: 'kalkulation-bearbeiten', nummer: 2 })

    fireEvent.change(screen.getByRole('searchbox', { name: 'Suche' }), { target: { value: 'konsole' } })
    await waitFor(() => expect(screen.getByText('1 von 2 Kalkulationen')).toBeTruthy())
    expect(window.location.hash).toBe('#/kalkulationen?suche=konsole')

    // Sortieren: aufsteigend, dann absteigend; steht in der Adresse und am Spaltenkopf.
    fireEvent.click(screen.getByRole('button', { name: 'Positionswert' }))
    await waitFor(() => expect(gefragt()).toBe('/api/kalkulation?suche=konsole&sortierung=positionswert'))
    fireEvent.click(screen.getByRole('button', { name: 'Positionswert' }))
    await waitFor(() => expect(gefragt()).toContain('sortierung=-positionswert'))
    expect(screen.getByRole('columnheader', { name: 'Positionswert' }).getAttribute('aria-sort')).toBe('descending')
    expect(window.location.hash).toBe('#/kalkulationen?suche=konsole&sortierung=-positionswert')
  })

  it('ohne details.sehen und anlegen: keine HK-Spalte, kein Anlegen (Vertrieb)', async () => {
    const ohneHk = liste.map(({ herstellkostenJeStueck: _, ...k }) => k)
    server(ohneHk)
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

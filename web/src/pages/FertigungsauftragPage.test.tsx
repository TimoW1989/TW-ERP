// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Fertigungsauftrag } from '../lib/fertigung'
import { fertigungsauftrag, gang, GRUENDE } from '../testdaten/fertigung'
import { mitRechten } from '../testdaten/ich'
import { FertigungsauftragPage } from './FertigungsauftragPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const SEHEN = 'fertigung.auftrag.sehen'
const AV = [SEHEN, 'fertigung.vorgabezeit.sehen', 'fertigung.auftrag.aendern', 'fertigung.auftrag.freigeben', 'fertigung.halt.setzen', 'fertigung.rueckmeldung.korrigieren']

function server(a: Fertigungsauftrag) {
  const rufe: { url: string; methode: string; inhalt: unknown }[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    rufe.push({ url, methode: init?.method ?? 'GET', inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) : null })
    const inhalt = url.endsWith('/gruende') ? GRUENDE : url.endsWith('/freigeben') ? { freigegeben: [a.nummer], abgelehnt: [] } : /\/(meldungen|aenderungen)/.test(url) || url.includes('/arbeitsplatz') ? [] : a
    return Promise.resolve(new Response(JSON.stringify(inhalt), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  }))
  return rufe
}
const zeige = (rechte: string[], nurAnzeigen?: boolean) => render(<>{mitRechten(rechte, <FertigungsauftragPage nummer="4000001" nurAnzeigen={nurAnzeigen} onOpen={vi.fn()} />)}</>)

describe('Fertigungsauftrag (CO02/CO03)', () => {
  it('ein Klick gibt frei und öffnet die Karte', async () => {
    const rufe = server(fertigungsauftrag({ status: 'Angelegt', karten: [], pruefung: [{ merkmal: 'Material', text: 'Kein Material eingetragen.', sperrt: false }] }))
    const fenster = { location: { href: '' }, close: vi.fn() }
    vi.stubGlobal('open', vi.fn(() => fenster))
    zeige(AV)
    expect(await screen.findByText('Kein Material eingetragen.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Freigeben und Karte drucken' }))
    await screen.findByText('Freigegeben.')
    expect(rufe.find((r) => r.url.endsWith('/freigeben'))?.inhalt).toEqual({ auftraege: [{ nummer: '4000001', version: 5 }] })
    expect(fenster.location.href).toContain('/karten.pdf?nummern=4000001')
    // Nichts geändert: Es wird nicht nebenbei gesichert.
    expect(rufe.some((r) => r.methode === 'PUT')).toBe(false)
  })

  it('nach der Freigabe verlangt eine Änderung einen Grund', async () => {
    const rufe = server(fertigungsauftrag())
    zeige(AV)
    fireEvent.change(await screen.findByLabelText('Menge'), { target: { value: '80' } })
    fireEvent.click(screen.getByRole('button', { name: /^Sichern/ }))
    expect(await screen.findByText('Bitte kurz angeben, warum sich der Auftrag ändert.')).toBeTruthy()
    expect(rufe.some((r) => r.methode === 'PUT')).toBe(false)
    fireEvent.change(screen.getByLabelText(/Warum ändert sich/), { target: { value: 'Kunde braucht weniger' } })
    fireEvent.click(screen.getByRole('button', { name: /^Sichern/ }))
    await waitFor(() => expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toMatchObject({ version: 5, menge: 80, grund: 'Kunde braucht weniger' }))
  })

  it('Kundenwunsch: Übernehmen geht mit einem Klick', async () => {
    const rufe = server(fertigungsauftrag({ wunsch: { menge: 80 } }))
    zeige(AV)
    fireEvent.click(await screen.findByRole('button', { name: 'Übernehmen' }))
    await screen.findByText('Kundenänderung übernommen.')
    expect(rufe.find((r) => r.url.endsWith('/kundenaenderung'))?.inhalt).toEqual({ version: 5, uebernehmen: true })
  })

  it('nur Lesen: keine Aktion, keine Vorgabezeit', async () => {
    server(fertigungsauftrag({ sollGesamtMin: undefined, arbeitsgaenge: [gang({ ruestzeitMin: undefined, stueckzeitMin: undefined, sollMin: undefined })] }))
    zeige([SEHEN])
    await screen.findByRole('heading', { name: 'Arbeitsgänge' })
    for (const name of [/^Sichern/, /^Anhalten/, /^Abbrechen/, 'Neu drucken']) expect(screen.queryByRole('button', { name })).toBeNull()
    expect(screen.queryByText(/Rüst(zeit|en)/)).toBeNull()
  })
})

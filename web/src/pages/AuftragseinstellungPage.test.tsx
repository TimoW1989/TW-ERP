// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { mitRechten } from '../testdaten/ich'
import { AuftragseinstellungPage } from './AuftragseinstellungPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const ohneGrenzen = { selbstZuschnitt: true, selbstArtikel: true, endbetragAusweisen: false, lieferzeitZuschnitt: 5, lieferzeitArtikel: 5, lieferzeitFertigteil: null, steuersatz: 19, version: 2 }
function zeige(antwort: object) {
  const gesendet: Record<string, unknown>[] = []
  vi.stubGlobal('fetch', vi.fn((_: string, init?: RequestInit) => {
    if (typeof init?.body === 'string') gesendet.push(JSON.parse(init.body) as Record<string, unknown>)
    return Promise.resolve(new Response(JSON.stringify(antwort), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  }))
  render(<>{mitRechten(['auftrag.auftrag.sehen', 'auftrag.einstellung.aendern'], <AuftragseinstellungPage onOpen={() => undefined} />)}</>)
  return gesendet
}

describe('Aufträge einstellen (OVA1)', () => {
  it('Freigabegrenzen: angezeigt, geprüft und gesendet', async () => {
    const gesendet = zeige({ ...ohneGrenzen, freigabeProzent: 5, freigabeFreiEuro: 500 })
    const prozent = await screen.findByLabelText<HTMLInputElement>(/^Preis unter dem gefundenen um mehr als/)
    expect(prozent.value).toBe('5')
    fireEvent.change(prozent, { target: { value: 'x' } })
    fireEvent.click(screen.getByRole('button', { name: 'Einstellungen sichern' }))
    expect(await screen.findByText(/ist keine Zahl/)).toBeTruthy()
    expect(gesendet).toHaveLength(0)
    fireEvent.change(prozent, { target: { value: '3,5' } })
    fireEvent.click(screen.getByRole('button', { name: 'Einstellungen sichern' }))
    await waitFor(() => expect(gesendet[0]).toMatchObject({ freigabeProzent: 3.5, freigabeFreiEuro: 500, version: 2 }))
  })
  it('ohne das Recht auf Preise fehlen sie und bleiben beim Sichern, wie sie sind', async () => {
    const gesendet = zeige(ohneGrenzen)
    fireEvent.change(await screen.findByRole('textbox', { name: /^Zuschnitte/ }), { target: { value: '7' } })
    expect(screen.queryByText('Wann eine zweite Person freigibt')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Einstellungen sichern' }))
    await waitFor(() => expect(gesendet).toHaveLength(1))
    expect(gesendet[0]).not.toHaveProperty('freigabeProzent')
    expect(gesendet[0]).toMatchObject({ lieferzeitZuschnitt: 7 })
  })
})

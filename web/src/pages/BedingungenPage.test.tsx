// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mitRechten } from '../testdaten/ich'
import { BedingungenPage } from './BedingungenPage'

const json = (inhalt: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(inhalt), { status, headers: { 'Content-Type': 'application/json' } }))
let gesendet: unknown[] = []
let antwort: () => Promise<Response>

beforeEach(() => {
  gesendet = []
  antwort = () => json({ mindestauftragswertEuro: 300, version: 5 })
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    if (init?.method === 'PUT') { gesendet.push(JSON.parse(init.body as string)); return antwort() }
    return json(url.endsWith('/einstellung') ? { mindestauftragswertEuro: 250, version: 4 } : [])
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const SEHEN = ['partner.stamm.sehen', 'partner.konditionen.sehen']
const zeige = async () => {
  render(mitRechten([...SEHEN, 'partner.bedingung.aendern'], <BedingungenPage />))
  const feld = screen.getByRole<HTMLInputElement>('textbox', { name: 'Standard für Kunden (netto)' })
  await waitFor(() => expect(feld.value).toBe('250,00'))
  return { feld, sichern: screen.getByRole<HTMLButtonElement>('button', { name: 'Standard sichern' }) }
}

describe('Standard des Mindestauftragswerts (OBB8)', () => {
  it('sichert einen neuen Betrag mit der gelesenen Version', async () => {
    const { feld, sichern } = await zeige()
    expect(sichern.disabled).toBe(true)
    fireEvent.change(feld, { target: { value: '300' } })
    fireEvent.click(sichern)
    await screen.findByText('Standard gesichert.')
    expect(gesendet).toEqual([{ mindestauftragswertEuro: 300, version: 4 }])
    expect(feld.value).toBe('300,00')
  })
  it('behält, was vor der Antwort des Servers getippt ist', async () => {
    render(mitRechten([...SEHEN, 'partner.bedingung.aendern'], <BedingungenPage />))
    const feld = screen.getByRole<HTMLInputElement>('textbox', { name: 'Standard für Kunden (netto)' })
    fireEvent.change(feld, { target: { value: '300' } })
    const sichern = screen.getByRole<HTMLButtonElement>('button', { name: 'Standard sichern' })
    await waitFor(() => expect(sichern.disabled).toBe(false))
    expect(feld.value).toBe('300')
  })
  it('sendet weder Leeres noch Unsinn', async () => {
    const { feld, sichern } = await zeige()
    for (const value of ['', 'viel']) {
      fireEvent.change(feld, { target: { value } })
      fireEvent.click(sichern)
      expect(feld.getAttribute('aria-invalid')).toBe('true')
    }
    expect(gesendet).toEqual([])
  })
  it('meldet eine Änderung von anderer Seite', async () => {
    antwort = () => json({ title: 'Inzwischen geändert', detail: 'Die Einstellung wurde inzwischen geändert.', status: 409 }, 409)
    const { feld, sichern } = await zeige()
    fireEvent.change(feld, { target: { value: '300' } })
    fireEvent.click(sichern)
    await screen.findByText('Nicht gesichert.')
  })
  it('zeigt ihn ohne Pflegerecht nur an', async () => {
    render(mitRechten(SEHEN, <BedingungenPage />))
    await screen.findByText(/Standard für Kunden: 250,00/)
    expect(screen.queryByRole('textbox')).toBeNull()
  })
})

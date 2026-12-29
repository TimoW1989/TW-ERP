// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Zuschlagsregel } from '../lib/preise'
import { mitRechten } from '../testdaten/ich'
import { PreisregelnPage } from './PreisregelnPage'

const json = (inhalt: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(inhalt), { status, headers: { 'Content-Type': 'application/json' } }))
const EINSTELLUNG = { abgelaufenesKundenblatt: 'Standardpreis', freigabeDurchAndere: false, basisvorgabe: 'KG', vorwarnzeitTage: 30, freigabeProzent: 5, rundung: 'Cent', mindermenge: 'Auffuellen', mindermengenpauschale: null, version: 2 }
const REGEL: Zuschlagsregel = {
  id: 'r1', art: 'Materialteuerung', bezug: 'JeKg', wert: 0, kunde: '100001', kundenname: 'Demokunde', werkstoff: 'PE500', sorte: 'Schwarz-Bunt', form: null, farbe: null, oberflaeche: null, dickeVon: null, dickeBis: null, gueltigAb: '2026-01-01',
  gueltigBis: null, imBeleg: true, belegtext: null, bemerkung: null, geaendertAm: '2026-12-23T10:00:00Z', version: 3,
}
let gesendet: { url: string; methode: string; inhalt: unknown }[] = []
let antwort: (inhalt: unknown) => Promise<Response>

beforeEach(() => {
  // jsdom kennt keine modalen Dialoge.
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
  gesendet = []
  antwort = (inhalt) => json({ ...REGEL, ...(inhalt as object) })
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    if (init?.method === 'PUT' || init?.method === 'POST') { const inhalt = JSON.parse(init.body as string) as unknown; gesendet.push({ url, methode: init.method, inhalt }); return antwort(inhalt) }
    return json(url.endsWith('/einstellung') ? EINSTELLUNG : url.endsWith('/regeln') ? [REGEL] : url.includes('/stamm') ? { formen: [], einheiten: { feste: [] } } : [])
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const zeige = (rechte: string[]) => render(mitRechten(['preise.liste.sehen', ...rechte], <PreisregelnPage onOpen={() => undefined} />))

describe('Preisregeln (OVK1)', () => {
  it('zeigt ohne Änderungsrecht nur an und nennt die Ausnahme', async () => {
    zeige([])
    expect(await screen.findByText('kein Zuschlag')).toBeTruthy()
    expect(await screen.findByText('Preise runden auf 0,01')).toBeTruthy()
    for (const name of ['Zuschlag hinzufügen', /^Ändern/, /^Löschen/, 'Einstellungen sichern']) expect(screen.queryByRole('button', { name })).toBeNull()
    expect(screen.queryByRole('link', { name: 'Zahlungs- und Lieferbedingungen' })).toBeNull()
  })
  it('sendet einen Zuschlag mit deutscher Zahl und zeigt Fehler am Feld', async () => {
    zeige(['preise.regel.aendern'])
    fireEvent.click(await screen.findByRole('button', { name: 'Zuschlag hinzufügen' }))
    const dialog = within(screen.getByRole('dialog'))
    fireEvent.change(dialog.getByLabelText(/^Wert/), { target: { value: 'viel' } })
    fireEvent.click(dialog.getByRole('button', { name: 'Sichern' }))
    expect(dialog.getByLabelText(/^Wert/).getAttribute('aria-invalid')).toBe('true')
    expect(gesendet).toEqual([])
    fireEvent.change(dialog.getByLabelText(/^Wert/), { target: { value: '0,35' } })
    antwort = () => json({ title: 'Zuschlagsregel ungültig', detail: 'Doppelt.', status: 400, errors: { gueltigAb: ['Doppelt.'] } }, 400)
    fireEvent.click(dialog.getByRole('button', { name: 'Sichern' }))
    await waitFor(() => expect(dialog.getByLabelText(/^Gültig ab/).getAttribute('aria-invalid')).toBe('true'))
    expect(gesendet[0]).toMatchObject({ methode: 'POST', inhalt: { art: 'Materialteuerung', bezug: 'JeKg', wert: 0.35, kunde: null, werkstoff: null, imBeleg: true, version: 0 } })
  })
  it('sichert Einstellungen erst nach einer Änderung, mit gelesener Version', async () => {
    zeige(['preise.regel.aendern', 'partner.konditionen.sehen'])
    const sichern = await screen.findByRole<HTMLButtonElement>('button', { name: 'Einstellungen sichern' })
    expect(sichern.disabled).toBe(true)
    expect(screen.getByRole('link', { name: 'Zahlungs- und Lieferbedingungen' }).getAttribute('href')).toBe('#/bedingungen')
    fireEvent.click(screen.getByRole('checkbox', { name: /^Jede Preisliste muss jemand anderes/ }))
    antwort = (inhalt) => json({ ...(inhalt as object), version: 3 })
    fireEvent.click(sichern)
    await screen.findByText('Einstellungen gesichert.')
    expect(gesendet).toEqual([{ url: '/api/preise/einstellung', methode: 'PUT', inhalt: { ...EINSTELLUNG, freigabeDurchAndere: true } }])
    fireEvent.change(screen.getByLabelText(/^Ohne zweite Person/), { target: { value: '7,5' } })
    fireEvent.click(sichern)
    await waitFor(() => expect(gesendet[1]?.inhalt).toMatchObject({ freigabeProzent: 7.5, version: 3 }))
  })
})

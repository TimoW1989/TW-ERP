// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Dublettengruppe, Dublettenliste, Gruppenartikel, Verwendung } from '../lib/dubletten'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { DublettenPage } from './DublettenPage'

vi.mock('../lib/rueckfrage', async (original) => ({ ...(await original<object>()), bestaetige: vi.fn(), frageText: vi.fn() }))

const artikel = (nummer: string, x: Partial<Gruppenartikel> = {}): Gruppenartikel => ({
  id: `id-${nummer}`, nummer, bezeichnung: 'Sicherungsring', status: 'Freigegeben', gesperrt: false, artBezeichnung: 'Handelsware', werkstoff: null, sorte: null, farbe: null, masskurz: '', hersteller: null,
  herstellerTeilenummer: 'SR-20', zeichnungsnummer: null, zeichnungsindex: null, kunde: null, dublettengrund: null, erstelltAm: '2026-12-01T08:00:00Z', version: 3, ...x,
})
const paar = { a: '70000001', b: '70000002', sicher: true, grund: 'gleiche Hersteller-Teilenummer', entscheid: null, entscheidgrund: null, entschiedenVon: null, entschiedenAm: null }
let gruppen: Dublettengruppe[]
let verwendung: Verwendung
let gesendet: { method: string; url: string; body: unknown }[]

beforeEach(() => {
  gruppen = [{ nummer: '70000001', sicher: true, artikel: [artikel('70000001'), artikel('70000002', { version: 5 })], paare: [paar] }]
  verwendung = { nummer: '70000002', belege: ['Kalkulation 1000001'], weitereBelege: 0, chargen: 0, zuschnitte: [] }
  gesendet = []
  window.history.replaceState(null, '', '#/dubletten')
  vi.mocked(bestaetige).mockReset()
  vi.mocked(frageText).mockReset()
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (init?.method && init.method !== 'GET') {
      gesendet.push({ method: init.method, url, body: init.body ? JSON.parse(init.body as string) : null })
      return new Response(null, { status: 204 })
    }
    const x = url.includes('/verwendung') ? verwendung
      : { zeilen: gruppen, treffer: gruppen.length, gesamt: gruppen.length, seite: 1, groesse: 50, offenePaare: 1, keinDuplikat: 0, inArbeit: 0 } satisfies Dublettenliste
    return new Response(JSON.stringify(x), { status: 200, headers: { 'Content-Type': 'application/json' } })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

describe('Mögliche Dubletten (MM07)', () => {
  it('ersetzen zeigt vorher die Verwendung und sendet den Stand des gesperrten Artikels', async () => {
    vi.mocked(bestaetige).mockResolvedValue(true)
    render(<DublettenPage />)
    fireEvent.click(await screen.findByRole('button', { name: '70000001 gilt, 70000002 sperren' }))
    await screen.findByText('Artikel 70000002 ist gesperrt und durch 70000001 ersetzt.')
    expect(vi.mocked(bestaetige).mock.calls[0]?.[0].liste).toEqual({ titel: 'Hier wird 70000002 verwendet', zeilen: ['Kalkulation 1000001'] })
    expect(gesendet).toEqual([{ method: 'POST', url: '/api/material/dubletten/ersetzen/id-70000002', body: { durch: '70000001', version: 5 } }])
  })
  it('abgebrochen ändert nichts und gibt die Knöpfe wieder frei', async () => {
    vi.mocked(bestaetige).mockResolvedValue(false)
    render(<DublettenPage />)
    const knopf = await screen.findByRole<HTMLButtonElement>('button', { name: '70000002 gilt, 70000001 sperren' })
    fireEvent.click(knopf)
    await waitFor(() => expect(bestaetige).toHaveBeenCalledOnce())
    await waitFor(() => expect(knopf.disabled).toBe(false))
    expect(gesendet).toEqual([])
  })
  it('kein Duplikat verlangt den Grund und merkt ihn mit beiden Ständen', async () => {
    vi.mocked(frageText).mockResolvedValue('Form A und B')
    render(<DublettenPage />)
    fireEvent.click(await screen.findByRole('button', { name: '70000001 und 70000002 sind kein Duplikat' }))
    await waitFor(() => expect(gesendet).toEqual([{ method: 'POST', url: '/api/material/dubletten/kein-duplikat', body: { a: '70000001', versionA: 3, b: '70000002', versionB: 5, grund: 'Form A und B' } }]))
  })
  it('Entschiedenes zeigt Grund und Person und lässt sich zurücknehmen', async () => {
    gruppen = [{ ...(gruppen[0] as Dublettengruppe), paare: [{ ...paar, entscheid: 'e1', entscheidgrund: 'Form A und B', entschiedenVon: 'demo.av', entschiedenAm: '2026-12-02T08:00:00Z' }] }]
    render(<DublettenPage />)
    await screen.findByText(/Kein Duplikat: Form A und B \(demo\.av, 02\.12\.2026\)/)
    expect(screen.queryByRole('button', { name: /gilt, .* sperren/ })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: '70000001 und 70000002 wieder prüfen' }))
    await waitFor(() => expect(gesendet).toEqual([{ method: 'DELETE', url: '/api/material/dubletten/kein-duplikat/e1', body: null }]))
  })
})

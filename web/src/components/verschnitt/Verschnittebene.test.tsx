// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Planaufruf } from '../../lib/planaufruf'
import { leeresFormular, leereZeile } from '../../lib/verschnitt'
import { RueckfrageDialog } from '../RueckfrageDialog'
import { Verschnittebene } from './Verschnittebene'

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
const weg = (name: string, laengeMm: number, breiteMm: number, einsatz: number, abfall: number, empfohlen: boolean) => ({
  name, vonHand: false, laengeMm, breiteMm, besaeumrandMm: 0, anzahl: null, artikel: [], empfohlen, ausbeuteProzent: 90, abfallProzent: 1, verschnittProzent: 1, plattenmasseKg: null, meldungen: [], pressplatte: false, lagerProzent: 0, lager: [],
  ergebnis: { hindernis: null, plaene: [], platten: 1, mindestplatten: 1, bestmoeglich: true, fehlmenge: 0, schnitte: 4, flaechen: { einsatz, teile: 1, lager: 0, reste: 0, abfall, fugen: 0, rand: 0 }, jePlatte: null },
})
beforeEach(() => {
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => Promise.resolve(new Response(JSON.stringify(
    init?.method === 'POST' ? { plattendickeMm: 20, dickenwahl: 'Endstärke', hobeln: null, fugeMm: 4, fugenherkunft: 'Vorgabe', zuschnitte: [], hinweise: [], klemmrand: { mm: 150, herkunft: 'Vorgabe', vorgabeMm: 150 }, lagerformate: [], wege: [weg('2.050 × 1.020', 2050, 1020, 2_091_000, 48_093, true), weg('4.100 × 1.250', 4100, 1250, 5_125_000, 71_750, false)] }
      : url.includes('platten') ? [] : { vorgaben: { aufmassMm: null, teileabstandMm: null, drehen: true }, werkstoffe: [], saegen: [{ nummer: '1', bezeichnung: 'Säge', gepflegt: true }], pressformate: [] }),
  { status: 200, headers: { 'Content-Type': 'application/json' } }))))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const aufruf = (): Planaufruf => ({ herkunft: 'Angebot', zurueck: 'Zum Angebot', blaetter: [{ name: 'PE1000', hinweise: [], formular: { ...leeresFormular(), dicke: '20', werkstoff: 'PE1000', zeilen: [{ ...leereZeile(1), laenge: '505', breite: '305', menge: '10' }] } }] })
const zeige = () => {
  const zurueck = vi.fn()
  render(<><Verschnittebene aufruf={aufruf()} onZurueck={zurueck}><p>Angebot</p></Verschnittebene><RueckfrageDialog /></>)
  return zurueck
}

describe('Verschnittebene', () => {
  it('geht ohne Änderung mit F3 gleich zurück; Vorgaben des Servers sind keine', async () => {
    const zurueck = zeige()
    await screen.findByText('empfohlen')
    fireEvent.keyDown(window, { key: 'F3' })
    await waitFor(() => expect(zurueck).toHaveBeenCalledTimes(1))
  })
  it('fragt nach einer geänderten Menge, bevor sie verloren geht', async () => {
    const zurueck = zeige()
    fireEvent.change(await screen.findByLabelText('Menge, Zeile 1'), { target: { value: '12' } })
    fireEvent.keyDown(window, { key: 'F3' })
    fireEvent.click(await screen.findByRole('button', { name: 'Abbrechen' }))
    expect(zurueck).not.toHaveBeenCalled()
    expect(screen.getByLabelText<HTMLInputElement>('Menge, Zeile 1').value).toBe('12')
    fireEvent.click(screen.getByRole('button', { name: /^Zum Angebot/ }))
    fireEvent.click(await screen.findByRole('button', { name: 'Verwerfen' }))
    await waitFor(() => expect(zurueck).toHaveBeenCalledTimes(1))
  })
  // 48.093 von 2.091.000 mm² sind 2,3 %, 71.750 von 5.125.000 mm² nur 1,4 %, aber die größere Fläche.
  it('nennt die Abfallfläche, nach der empfohlen wird', async () => {
    zeige()
    await screen.findByText('empfohlen')
    const text = document.body.textContent?.replace(/\u00a0/g, ' ') ?? ''
    expect(text).toContain('2,3 %0,048 m²')
    expect(text).toContain('1,4 %0,072 m²')
    expect(text).toContain('Empfohlen ist die kleinste Abfallfläche in m²')
  })
})

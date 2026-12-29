// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Rueckmeldung, Scan } from '../lib/fertigung'
import { fertigungsauftrag, gang, GRUENDE, scan } from '../testdaten/fertigung'
import { mitRechten } from '../testdaten/ich'
import { RueckmeldenPage } from './RueckmeldenPage'

beforeEach(() => { localStorage.clear() })
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const LAEUFT = { status: 'Laeuft', phase: 'Fertigen', laeuftSeit: '2027-03-15T08:00:00Z' } as const
/** `melden` antwortet je Aufruf: Statuscode mit Inhalt oder ein Netzabbruch. */
function server(karte: () => Scan, melden: (() => { status: number; inhalt: unknown } | 'weg')[] = []) {
  const meldungen: Rueckmeldung[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const antworte = (inhalt: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(inhalt), { status, headers: { 'Content-Type': 'application/json' } }))
    if (url.includes('/scan/')) return antworte(karte())
    if (url.includes('/vorrat')) return antworte({ plaetze: [], zeilen: [] })
    if (url.endsWith('/gruende')) return antworte(GRUENDE)
    meldungen.push(JSON.parse(String(init?.body)) as Rueckmeldung)
    const a = melden[meldungen.length - 1]?.() ?? { status: 200, inhalt: { meldung: 'm1', stand: 4, schongebucht: false } }
    return a === 'weg' ? Promise.reject(new TypeError('Failed to fetch')) : antworte(a.inhalt, a.status)
  }))
  return meldungen
}
const zeige = () => render(<>{mitRechten(['fertigung.rueckmeldung.melden'], <RueckmeldenPage />)}</>)
const scanfeld = () => screen.getByLabelText<HTMLInputElement>('Karte scannen oder Nummer eintippen')
async function scanne(code = 'FA4000001-01') {
  fireEvent.change(scanfeld(), { target: { value: code } })
  fireEvent.submit(scanfeld())
  await screen.findByRole('heading', { name: 'Lagerbuchse' })
}

describe('Rückmelden (CO11)', () => {
  it('Scan und Enter: Start liegt unter dem Fokus, danach steht er wieder im Scanfeld', async () => {
    const meldungen = server(() => scan(fertigungsauftrag()))
    zeige()
    await scanne()
    const start = screen.getByRole('button', { name: 'Start' })
    await waitFor(() => expect(document.activeElement).toBe(start))
    fireEvent.click(start)
    await screen.findByText('4000001: Gestartet.')
    expect(meldungen).toHaveLength(1)
    expect(meldungen[0]).toMatchObject({ arbeitsgang: 'g1', stand: 3, art: 'Start', karte: 1 })
    await waitFor(() => expect(document.activeElement).toBe(scanfeld()))
  })

  it('Ausschuss: Grund antippen genügt, die Gutmenge rechnet sich', async () => {
    const meldungen = server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang(LAEUFT)] })))
    zeige()
    await scanne()
    fireEvent.click(screen.getByRole('button', { name: 'Abweichung' }))
    fireEvent.change(screen.getByLabelText('Stück'), { target: { value: '2' } })
    expect(screen.queryByRole('button', { name: 'Alter Grund' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Maß nicht erreicht' }))
    expect(screen.getByLabelText<HTMLInputElement>('Gut').value).toBe('98')
    fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
    await screen.findByText('4000001: Fertig gemeldet: 98 gut, 2 Ausschuss.')
    expect(meldungen[0]?.zeilen).toEqual([{ topf: 'Gut', menge: 98 }, { topf: 'Ausschuss', menge: 2, grund: 'AUS_MASS' }])
  })

  it('Netzabbruch: dieselbe Meldung geht mit demselben Schlüssel noch einmal hinaus, eine neue ist so lange gesperrt', async () => {
    const meldungen = server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang(LAEUFT)] })), [() => 'weg', () => ({ status: 200, inhalt: { meldung: 'm1', stand: 4, schongebucht: true } })])
    zeige()
    await scanne()
    fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
    const nochmal = await screen.findByRole('button', { name: 'Noch einmal senden' })
    await waitFor(() => expect(nochmal.hasAttribute('disabled')).toBe(false))
    expect(screen.getByRole('button', { name: 'Fertig' }).hasAttribute('disabled')).toBe(true)
    fireEvent.click(nochmal)
    await screen.findByText('Die Meldung war schon angekommen und zählt nur einmal.')
    expect(meldungen).toHaveLength(2)
    expect(meldungen[1]).toEqual(meldungen[0])
  })

  it('der nächste Scan landet im Scanfeld, auch wenn der Fokus auf „Fertig“ steht', async () => {
    server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang(LAEUFT)] })))
    zeige()
    await scanne()
    const fertig = screen.getByRole('button', { name: 'Fertig' })
    // Die Seite setzt den Fokus erst nach dem Zeichnen; vorher getippt, holte sie ihn sich zurück.
    await waitFor(() => expect(document.activeElement).toBe(fertig))
    fireEvent.keyDown(fertig, { key: 'F' })
    expect(document.activeElement).toBe(scanfeld())
    // Ziffern im Mengenfeld bleiben dort, der erste Buchstabe einer Karte nicht.
    const gut = screen.getByLabelText('Gut')
    gut.focus()
    fireEvent.keyDown(gut, { key: '5' })
    expect(document.activeElement).toBe(gut)
    fireEvent.keyDown(gut, { key: 'F' })
    expect(document.activeElement).toBe(scanfeld())
  })

  it('die Antwort zur vorigen Karte leert das Scanfeld nicht, während die nächste schon einläuft', async () => {
    server(() => scan(fertigungsauftrag()))
    zeige()
    await scanne()
    expect(scanfeld().value).toBe('')
    fireEvent.click(screen.getByRole('button', { name: 'Start' }))
    fireEvent.change(scanfeld(), { target: { value: 'FA400' } })
    await screen.findByText('4000001: Gestartet.')
    await waitFor(() => expect(vi.mocked(fetch).mock.calls.filter(([u]) => String(u).includes('/scan/'))).toHaveLength(2))
    await new Promise((f) => { setTimeout(f, 0) })
    expect(scanfeld().value).toBe('FA400')
  })

  it('ungültige Karte und Halt: Es gibt nichts zu buchen, der Grund steht da', async () => {
    let antwort = scan(fertigungsauftrag(), { kartenfehler: 'Es gibt eine neuere Karte.' })
    server(() => antwort)
    zeige()
    await scanne()
    expect(screen.getByText('Es gibt eine neuere Karte.')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Start' })).toBeNull()
    antwort = scan(fertigungsauftrag({ halte: [{ grund: 'Kunde prüft die Zeichnung', seit: '2027-03-15T08:00:00Z', vonHand: true }] }))
    await scanne()
    expect(await screen.findByText('Kunde prüft die Zeichnung')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Start' }).hasAttribute('disabled')).toBe(true)
  })

  it('gemeinsames Gerät: Der Name gilt nur für die eigene Meldung, und eine Karte im Namensfeld bucht nichts', async () => {
    const meldungen = server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang({ ...LAEUFT, personErfassen: true })] })))
    zeige()
    await scanne()
    fireEvent.change(screen.getByLabelText('Ihr Name'), { target: { value: 'Erika Beispiel' } })
    fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
    await screen.findByText(/Fertig gemeldet/)
    expect(meldungen[0]?.person).toBe('Erika Beispiel')
    await scanne()
    const name = screen.getByLabelText<HTMLInputElement>('Ihr Name')
    expect(name.value).toBe('')
    fireEvent.change(name, { target: { value: 'MaxFA4000002-01' } })
    fireEvent.submit(name)
    await waitFor(() => expect(vi.mocked(fetch).mock.calls.some(([u]) => String(u).includes('FA4000002-01'))).toBe(true))
    expect(meldungen).toHaveLength(1)
  })

  it('höchstens sechs Tasten je Schritt', async () => {
    server(() => scan(fertigungsauftrag({ status: 'InArbeit', zeichnung: { dokument: 'd1', version: 1, dateiname: 'z.pdf' }, arbeitsgaenge: [gang({ ...LAEUFT, phase: 'Ruesten' })] })))
    zeige()
    await scanne()
    const tasten = () => [...document.querySelectorAll('.tw-rm-knoepfe > *')].map((k) => k.textContent)
    expect(tasten()).toEqual(['Fertig', 'Abweichung', 'Rüsten fertig', 'Unterbrechen', 'Störung', 'Zeichnung'])
    fireEvent.change(screen.getByLabelText('Gut'), { target: { value: '40' } })
    expect(tasten()).toEqual(['Fertig', 'Abweichung', 'Teilmenge, läuft weiter', 'Unterbrechen', 'Störung', 'Zeichnung'])
  })

  it('mehr als offen verlangt einen Grund', async () => {
    const meldungen = server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang(LAEUFT)] })))
    zeige()
    await scanne()
    fireEvent.change(screen.getByLabelText('Gut'), { target: { value: '103' } })
    fireEvent.change(screen.getByLabelText(/Warum mehr\?/), { target: { value: 'Stange aufgebraucht' } })
    fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
    await waitFor(() => expect(meldungen[0]).toMatchObject({ mehrgrund: 'Stange aufgebraucht', zeilen: [{ topf: 'Gut', menge: 103 }] }))
  })
})

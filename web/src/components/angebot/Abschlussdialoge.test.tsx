// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { angebot } from '../../lib/angebot.test'
import type { Angebot, Freigabestand, Mengenzeile } from '../../lib/angebot'
import { Freigabehinweis } from './Abschlusskarten'
import { Annahmedialog } from './Abschlussdialoge'

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const zeile = (menge: number, preis: number): Mengenzeile => ({ id: `m${menge}`, menge, einheit: 'STK', einheitText: 'Stk', preiseinheit: 1, ausgangspreis: preis, nachlass: null, preis, stueckpreis: preis, wert: menge * preis, abweichung: null, hinweis: null })
/** Position 10 mit Staffel, 20 als Alternative dazu, 30 eigenständig. */
function offen(): Angebot {
  const a = angebot([zeile(50, 18.32), zeile(200, 15.5)])
  const p = a.positionen[0]
  if (!p) throw new Error('Position fehlt')
  return { ...a, status: 'Versendet', positionen: [p, { ...p, id: 'p2', nummer: 20, bezeichnung: 'Bolzen', zaehlweise: 'Alternative', bezug: 'p1', mengen: [zeile(50, 12)] }, { ...p, id: 'p3', nummer: 30, bezeichnung: 'Ring', mengen: [zeile(10, 4)] }] }
}
function server(warnungen: object[] = []) {
  const gesendet: unknown[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    if (init?.method === 'POST') gesendet.push(JSON.parse(String(init.body)))
    const antwort = url.endsWith('/absagegruende') ? [{ schluessel: 'Preis', text: 'Preis', textPflicht: false }] : url.endsWith('/annahme') && init?.method !== 'POST' ? { warnungen } : offen()
    return Promise.resolve(new Response(JSON.stringify(antwort), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  }))
  return gesendet
}

describe('Annahmedialog', () => {
  it('wählt die Alternative statt der Hauptposition und fragt nach dem Rest', async () => {
    const gesendet = server()
    const fertig = vi.fn()
    render(<Annahmedialog a={offen()} onAbbruch={() => undefined} onFertig={fertig} />)
    expect(screen.queryByLabelText(/Warum bestellt der Kunde den Rest nicht/)).toBeNull()
    fireEvent.click(screen.getByLabelText(/^20 Bolzen/))
    expect(screen.getByLabelText<HTMLInputElement>(/^10 Buchse/).checked).toBe(false)
    expect(screen.queryByLabelText(/Warum bestellt der Kunde den Rest nicht/)).toBeNull()
    fireEvent.click(screen.getByLabelText(/^30 Ring/))
    expect(await screen.findByLabelText(/Warum bestellt der Kunde den Rest nicht/)).toBeTruthy()
    fireEvent.click(screen.getByLabelText(/^30 Ring/))
    fireEvent.change(screen.getByLabelText(/^Bestellnummer/), { target: { value: ' 4500-1 ' } })
    fireEvent.click(screen.getByRole('button', { name: 'Bestellt' }))
    await waitFor(() => expect(fertig).toHaveBeenCalled())
    expect(gesendet[0]).toMatchObject({ version: 3, bestellnummer: '4500-1', telefonisch: false, positionen: [{ position: 20, menge: 50 }, { position: 30, menge: 10 }], restgrund: null })
  })
  it('zeigt nur Warnungen zu gewählten Positionen und schickt mit, was zu sehen war', async () => {
    const gesendet = server([{ schluessel: 'abgelaufen', text: 'Das Angebot galt nur bis gestern.', position: null }, { schluessel: 'preis:20:2', text: 'Neuer Preisstand.', position: 20 }])
    render(<Annahmedialog a={offen()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    expect(await screen.findByText(/galt nur bis gestern/)).toBeTruthy()
    expect(screen.queryByText(/Neuer Preisstand/)).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: /^200 zu 15,50/ }))
    fireEvent.change(screen.getByLabelText(/Warum trotzdem/), { target: { value: 'Kulanz' } })
    fireEvent.click(screen.getByRole('button', { name: 'Bestellt' }))
    await waitFor(() => expect(gesendet).toHaveLength(1))
    expect(gesendet[0]).toMatchObject({ entscheidung: 'Kulanz', geseheneWarnungen: ['abgelaufen'], positionen: [{ position: 10, menge: 200 }, { position: 30, menge: 10 }] })
  })
})

describe('Freigabehinweis', () => {
  const mit = (f: Partial<Freigabestand>) => { const a = angebot([]); return { ...a, freigabe: { ...a.freigabe, ...f } } }
  it.each([
    [{ sperrt: true, gruende: ['Preisabweichung'] }, 'Eine zweite Person muss freigeben.'],
    [{ sperrt: true, gruende: ['Preisabweichung'], status: 'Angefordert' as const, angefordertVon: 'demo.vertrieb' }, 'Wartet auf die Freigabe, angefordert von demo.vertrieb.'],
    [{ sperrt: true, status: 'Abgelehnt' as const, entschiedenVon: 'demo.admin', text: 'Zu billig' }, 'Zurückgegeben von demo.admin.'],
    [{ sperrt: true, status: 'Erteilt' as const, geaendert: ['Position 10: niedrigerer Preis'] }, 'Die Freigabe gilt nicht mehr.'],
    [{ status: 'Erteilt' as const, entschiedenVon: 'demo.admin' }, 'Freigegeben von demo.admin.'],
  ])('%o', (f, titel) => {
    render(<Freigabehinweis a={mit(f)} ungesichert={false} />)
    expect(screen.getByText(titel)).toBeTruthy()
  })
  it('schweigt ohne Grund', () => {
    const { container } = render(<Freigabehinweis a={mit({})} ungesichert={false} />)
    expect(container.textContent).toBe('')
  })
})

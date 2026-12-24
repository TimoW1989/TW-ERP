// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { RueckfrageDialog } from '../components/RueckfrageDialog'
import { mitRechten } from '../testdaten/ich'
import { PartnerAnlegenPage } from './PartnerAnlegenPage'

const json = (inhalt: unknown) => Promise.resolve(new Response(JSON.stringify(inhalt), { headers: { 'Content-Type': 'application/json' } }))
let angelegt: unknown[] = []
const vorhanden = { nummer: '100001', name: 'Muster GmbH', plz: '12345', ort: 'Musterstadt', rollen: [], gesperrt: false, stufe: 'Wahrscheinlich', gruende: ['gleicher Name'] }

beforeEach(() => {
  angelegt = []
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    if (url.endsWith('/dubletten')) return json([vorhanden])
    if (url === '/api/partner' && init?.method === 'POST') { angelegt.push(JSON.parse(String(init.body))); return json({ nummer: '100099' }) }
    return json({ laender: [{ wert: 'DE', text: 'Deutschland' }] })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

describe('Partner anlegen (BP01)', () => {
  const oeffne = (name: string, ort: string) => {
    render(mitRechten(['partner.stamm.sehen'], <><PartnerAnlegenPage onOpen={() => undefined} /><RueckfrageDialog /></>))
    fireEvent.change(screen.getByLabelText(/^Name/), { target: { value: name } })
    fireEvent.change(screen.getByLabelText(/^PLZ und Ort/), { target: { value: ort } })
  }
  const sichern = () => { fireEvent.click(screen.getByRole('button', { name: /^Sichern/ })) }

  it('fragt bei gleichem Namen und Ort nach und legt erst nach dem Ja an', async () => {
    oeffne('muster gmbh ', '12345 Musterstadt')
    sichern()
    expect(await screen.findByText('Gibt es schon: Muster GmbH')).toBeTruthy()
    expect(angelegt).toHaveLength(0)
    fireEvent.click(screen.getByRole('button', { name: 'Trotzdem anlegen' }))
    await waitFor(() => expect(angelegt).toHaveLength(1))
  })
  it('anderer Ort legt ohne Rückfrage an', async () => {
    oeffne('Muster GmbH', '54321 Anderswo')
    sichern()
    await waitFor(() => expect(angelegt).toHaveLength(1))
  })
  it('Enter im Namen legt nicht an, sondern geht ins nächste Feld', async () => {
    oeffne('Neue GmbH', '')
    const name = screen.getByLabelText(/^Name/)
    name.focus()
    if (fireEvent.keyDown(name, { key: 'Enter' })) fireEvent.submit(screen.getByRole('form', { name: 'Neuer Partner' }))
    await new Promise((r) => { setTimeout(r, 50) })
    expect(angelegt).toHaveLength(0)
    expect(document.activeElement).toBe(screen.getByLabelText(/^PLZ und Ort/))
  })
})

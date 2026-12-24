// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mitRechten } from '../../testdaten/ich'
import { Partnerwahl } from './Partnerwahl'

const partner = (nummer: string, kurzname: string) => ({ id: nummer, nummer, name: `${kurzname} GmbH`, name2: null, kurzname, plz: '00001', ort: 'Musterstadt', land: 'DE', rollen: [{ rolle: 'Kunde', status: 'Aktiv' }], sperren: [], betreuer: null, geaendertAm: '2026-12-22T10:00:00Z' })
const BESTAND = [partner('100001', 'Demokunde 10001'), partner('100002', 'Demokunde 10002')]
const json = (inhalt: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(inhalt), { status, headers: { 'Content-Type': 'application/json' } }))
let anfragen: { method: string; url: string; body: unknown }[] = []

beforeEach(() => {
  anfragen = []
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
  HTMLElement.prototype.showPopover = () => undefined
  HTMLElement.prototype.hidePopover = () => undefined
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    anfragen.push({ method, url, body: typeof init?.body === 'string' ? JSON.parse(init.body) : undefined })
    if (url.endsWith('/dubletten')) return json([{ nummer: '100002', name: 'Demokunde 10002 GmbH', plz: null, ort: null, rollen: [{ rolle: 'Kunde', status: 'Aktiv' }], gesperrt: false, stufe: 'Moeglich', gruende: ['ähnlicher Name'] }])
    if (method === 'POST') return json({ ...partner('100009', 'Muster Neu'), adressen: [] }, 201)
    const q = new URL(url, 'http://x').searchParams
    const zeilen = BESTAND.filter((p) => (q.getAll('nummern').length ? q.getAll('nummern').includes(p.nummer) : `${p.nummer} ${p.name}`.toLowerCase().includes((q.get('suche') ?? '').toLowerCase())))
    return json({ zeilen, treffer: zeilen.length, gesamt: 2, seite: 1, groesse: 20 })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

function Beleg({ start = '', onWahl }: { start?: string; onWahl: (n: string) => void }) {
  const [wert, setWert] = useState(start)
  return <Partnerwahl id="k" label="Kunde" rolle="Kunde" value={wert} onChange={(n) => { setWert(n); onWahl(n) }} />
}
const zeige = (start = '', rechte = ['partner.stamm.sehen', 'partner.stamm.anlegen', 'partner.ansprechpartner.sehen']) => {
  const onWahl = vi.fn()
  render(mitRechten(rechte, <Beleg start={start} onWahl={onWahl} />))
  return { onWahl, feld: screen.getByRole<HTMLInputElement>('combobox', { name: 'Kunde' }) }
}

const ALLE = BESTAND.slice()
const mitBestand = (...zeilen: unknown[]) => { BESTAND.splice(0, BESTAND.length, ...(zeilen as typeof BESTAND)) }

describe('gesperrte Partner und Treffer über das Telefon', () => {
  afterEach(() => mitBestand(...ALLE))
  const gesperrt = { ...partner('100011', 'Demo Gesperrt'), sperren: ['Stammsatzsperre'], sperrgrund: 'Zahlungsverzug' }
  // Der Name enthält hier die Ziffern, damit die Attrappe ihn wie der Server über das Telefon findet.
  const telefon = { ...partner('100001', 'Demokunde 1100011'), nurVorschlag: true }

  it.each(['Enter', 'Tab'])('die Nummer eines gesperrten Partners übernimmt mit %s keinen anderen', async (key) => {
    mitBestand(gesperrt, telefon)
    const { onWahl, feld } = zeige()
    fireEvent.click(feld)
    fireEvent.change(feld, { target: { value: '100011' } })
    const zeile = await screen.findByRole('option', { name: /100011.*gesperrt: Zahlungsverzug/, hidden: true })
    expect(zeile.getAttribute('aria-disabled')).toBe('true')
    fireEvent.click(zeile)
    fireEvent.keyDown(feld, { key })
    fireEvent.blur(feld)
    expect(onWahl).not.toHaveBeenCalled()
    expect((await screen.findByRole('alert')).textContent).toBe('100011 Demo Gesperrt ist gesperrt: Zahlungsverzug.')
    expect(screen.queryByRole('button', { name: /anlegen/ })).toBeNull()
  })

  it.each([['Enter', false], ['Tab', false], ['Enter', true], ['Tab', true]])('ein Treffer nur über das Telefon bleibt Vorschlag (%s, vor der Antwort: %s); ↓ wählt ihn', async (key, frueh) => {
    mitBestand(telefon)
    const { onWahl, feld } = zeige()
    fireEvent.click(feld)
    fireEvent.change(feld, { target: { value: '100011' } })
    if (!frueh) await screen.findByRole('option', { name: /100001/, hidden: true })
    fireEvent.keyDown(feld, { key })
    fireEvent.blur(feld)
    await screen.findByText('Noch kein Partner gewählt.')
    expect(onWahl).not.toHaveBeenCalled()
    fireEvent.click(feld)
    fireEvent.change(feld, { target: { value: '1100011' } })
    await screen.findByRole('option', { name: /100001/, hidden: true })
    fireEvent.keyDown(feld, { key: 'ArrowDown' })
    fireEvent.keyDown(feld, { key: 'Enter' })
    expect(onWahl).toHaveBeenLastCalledWith('100001')
  })
})

describe('Partnerwahl', () => {
  it('sucht am Server mit der Rolle und liefert die Nummer', async () => {
    const { onWahl, feld } = zeige()
    fireEvent.click(feld)
    fireEvent.change(feld, { target: { value: '10002' } })
    fireEvent.click(await screen.findByRole('option', { name: /100002/, hidden: true }))
    expect(onWahl).toHaveBeenLastCalledWith('100002')
    await waitFor(() => expect(feld.value).toBe('100002 Demokunde 10002'))
    expect(anfragen.some((a) => a.url.includes('suche=10002') && a.url.includes('rolle=Kunde'))).toBe(true)
  })

  it('eine ganz getippte Nummer gilt auch ohne Klick, sobald das Feld verlassen wird', async () => {
    const { onWahl, feld } = zeige()
    fireEvent.click(feld)
    await screen.findByRole('option', { name: /100001/, hidden: true })
    fireEvent.change(feld, { target: { value: '100003' } })
    fireEvent.blur(feld)
    expect(onWahl).not.toHaveBeenCalled()
    fireEvent.click(feld)
    fireEvent.change(feld, { target: { value: '100001 ' } })
    fireEvent.blur(feld)
    expect(onWahl).toHaveBeenLastCalledWith('100001')
  })

  it.each([[50, '100001'], [300, 'Demokunde 10001'], [1000, '100001'], [1000, 'demokunde 10001 gmbh']])('Antwort nach %i ms: „%s“ und gleich Tab wählt den Partner trotzdem', async (ms, eingabe) => {
    const sofort = fetch
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => { await new Promise((r) => { setTimeout(r, ms) }); return sofort(url, init) }))
    const { onWahl, feld } = zeige()
    act(() => feld.focus())
    fireEvent.change(feld, { target: { value: eingabe } })
    fireEvent.keyDown(feld, { key: 'Tab' })
    fireEvent.blur(feld)
    expect(await screen.findByText('Wird gesucht …')).toBeTruthy()
    await waitFor(() => expect(onWahl.mock.calls).toEqual([['100001']]), { timeout: 3000 })
    expect(feld.value).toBe('100001 Demokunde 10001')
  })

  it('zeigt zu einer gespeicherten Nummer den Namen', async () => {
    const { feld } = zeige('100001')
    await waitFor(() => expect(feld.value).toBe('100001 Demokunde 10001'))
  })

  it('Strg+S mit getipptem, nicht gewähltem Namen hält an und meldet es am Feld; eine ganz getippte Nummer gilt', async () => {
    const { onWahl, feld } = zeige()
    const sichern = vi.fn()
    const taste = (e: KeyboardEvent) => { if (e.ctrlKey && e.key === 's') sichern() }
    window.addEventListener('keydown', taste)
    try {
      fireEvent.click(feld)
      await screen.findByRole('option', { name: /100001/, hidden: true })
      fireEvent.change(feld, { target: { value: 'Unbekannt' } })
      fireEvent.keyDown(feld, { key: 's', ctrlKey: true })
      expect((await screen.findByRole('alert')).textContent).toContain('„Unbekannt“ ist kein gewählter Partner')
      expect(sichern).not.toHaveBeenCalled()
      expect(feld.value).toBe('Unbekannt')
      fireEvent.change(feld, { target: { value: '100001 ' } })
      fireEvent.keyDown(feld, { key: 's', ctrlKey: true })
      await waitFor(() => expect(sichern).toHaveBeenCalledOnce())
      expect(onWahl).toHaveBeenLastCalledWith('100001')
    } finally { window.removeEventListener('keydown', taste) }
  })

  it('getippter Text ist keine Wahl; die Schnellanlage übernimmt den Namen und wählt den neuen Partner', async () => {
    const { onWahl, feld } = zeige()
    fireEvent.click(feld)
    fireEvent.change(feld, { target: { value: 'Muster Neu' } })
    expect(onWahl).not.toHaveBeenCalled()
    fireEvent.click(await screen.findByRole('button', { name: '„Muster Neu“ als Interessent anlegen' }))
    expect(screen.getByRole<HTMLInputElement>('textbox', { name: /^Name/ }).value).toBe('Muster Neu')
    fireEvent.change(screen.getByRole('textbox', { name: 'PLZ und Ort' }), { target: { value: '00001 Musterstadt' } })
    expect(await screen.findByText(/ähnlicher Name/)).toBeTruthy()
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: 'Anlegen' })); await Promise.resolve() })
    await waitFor(() => expect(onWahl).toHaveBeenLastCalledWith('100009'))
    expect(anfragen.find((a) => a.method === 'POST' && a.url === '/api/partner')?.body).toEqual({ name: 'Muster Neu', ort: '00001 Musterstadt', telefon: '', rollen: ['Kunde'] })
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('ein Dublettentreffer lässt sich statt des neuen nehmen', async () => {
    const { onWahl, feld } = zeige()
    fireEvent.click(feld)
    fireEvent.change(feld, { target: { value: 'Demokunde' } })
    fireEvent.click(await screen.findByRole('button', { name: /als Interessent anlegen/ }))
    fireEvent.click(await screen.findByRole('button', { name: 'Diesen nehmen' }))
    expect(onWahl).toHaveBeenLastCalledWith('100002')
  })

  it('ohne Recht zum Anlegen gibt es keine Schnellanlage', async () => {
    const { feld } = zeige('', ['partner.stamm.sehen'])
    fireEvent.click(feld)
    fireEvent.change(feld, { target: { value: 'Muster Neu' } })
    expect(await screen.findByText('Noch kein Partner gewählt.')).toBeTruthy()
    expect(screen.queryByRole('button', { name: /anlegen/ })).toBeNull()
  })
})

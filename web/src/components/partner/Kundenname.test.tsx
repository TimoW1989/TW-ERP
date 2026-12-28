// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mitRechten } from '../../testdaten/ich'
import { Kundenname } from './Kundenname'

const partner = (nummer: string, kurzname: string) => ({ nummer, name: `${kurzname} GmbH`, kurzname, plz: '00001', ort: 'Musterstadt', sperren: [] as string[] })
const BEKANNT = ['Demokunde 10001', 'Probe Altkunde']
let antwortet = true

beforeEach(() => {
  antwortet = true
  HTMLElement.prototype.showPopover = () => undefined
  HTMLElement.prototype.hidePopover = () => undefined
  vi.stubGlobal('fetch', vi.fn((url: string) => {
    if (!antwortet) return Promise.resolve(new Response('{}', { status: 500 }))
    const suche = (new URL(url, 'http://x').searchParams.get('suche') ?? '').toLowerCase()
    const zeilen = [partner('100001', 'Demokunde 10001'), partner('100002', 'Demokunde 10002'), partner('100004', 'Muster Werk'), partner('100005', 'Muster Werk')].filter((p) => p.name.toLowerCase().includes(suche))
    return Promise.resolve(new Response(JSON.stringify({ zeilen, treffer: zeilen.length, gesamt: 2, seite: 1, groesse: 20 })))
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

function Beleg({ onWert, bekannt }: { onWert: (n: string, partner: string | null) => void; bekannt?: readonly string[] }) {
  const [wert, setWert] = useState('')
  return <label>Kunde <Kundenname id="k" maxLength={80} value={wert} bekannt={bekannt} onChange={(e, nummer) => { setWert(e.target.value); onWert(e.target.value, nummer) }} /></label>
}
const zeige = (rechte: string[], bekannt?: readonly string[]) => {
  const onWert = vi.fn()
  render(mitRechten(rechte, <Beleg onWert={onWert} bekannt={bekannt} />))
  return onWert
}

describe('Kundenname', () => {
  it('die genaue Nummer meint den Partner; ein gesperrter steht mit Grund da und ist nicht wählbar', async () => {
    const zeilen = [{ ...partner('100011', 'Demo Gesperrt'), sperren: ['Stammsatzsperre'], sperrgrund: 'Zahlungsverzug' }, partner('100002', 'Demokunde 10002')]
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(JSON.stringify({ zeilen, treffer: 2, gesamt: 2, seite: 1, groesse: 20 })))))
    const onWert = zeige(['partner.stamm.sehen'])
    const feld = screen.getByRole<HTMLInputElement>('combobox')
    fireEvent.click(feld)
    fireEvent.change(feld, { target: { value: '100011' } })
    const zeile = await screen.findByRole('option', { name: /100011 gesperrt: Zahlungsverzug/, hidden: true })
    fireEvent.click(zeile)
    fireEvent.keyDown(feld, { key: 'Enter' })
    expect(onWert).toHaveBeenLastCalledWith('100011', null)
    fireEvent.change(feld, { target: { value: '100002' } })
    fireEvent.keyDown(feld, { key: 'Enter' })
    await waitFor(() => expect(onWert).toHaveBeenLastCalledWith('Demokunde 10002', '100002'))
  })

  it('meldet den Grund, solange die Nummer eines gesperrten Partners im Feld steht, auch gleich nach dem Verlassen', async () => {
    const zeilen = [{ ...partner('100011', 'Demo Gesperrt'), sperren: ['Stammsatzsperre'], sperrgrund: 'Zahlungsverzug' }]
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(JSON.stringify({ zeilen, treffer: 1, gesamt: 1, seite: 1, groesse: 20 })))))
    const onSperre = vi.fn()
    const Seite = () => { const [wert, setWert] = useState(''); return <label>Kunde <Kundenname id="k" maxLength={80} value={wert} onChange={(e) => setWert(e.target.value)} onSperre={onSperre} /></label> }
    render(mitRechten(['partner.stamm.sehen'], <Seite />))
    const feld = screen.getByRole('combobox')
    fireEvent.change(feld, { target: { value: '100011' } })
    fireEvent.blur(feld)
    await waitFor(() => expect(onSperre).toHaveBeenLastCalledWith('100011 Demo Gesperrt ist gesperrt: Zahlungsverzug.'))
    fireEvent.change(feld, { target: { value: 'Neu GmbH' } })
    expect(onSperre).toHaveBeenLastCalledWith(null)
  })

  it('schlägt Kurznamen vor; jeder Name steht einmal, auch wenn Stamm und Seite ihn kennen', async () => {
    const onWert = zeige(['partner.stamm.sehen'], BEKANNT)
    const feld = screen.getByRole<HTMLInputElement>('combobox')
    fireEvent.click(feld)
    fireEvent.click(await screen.findByRole('option', { name: /100002/, hidden: true }))
    expect(onWert).toHaveBeenLastCalledWith('Demokunde 10002', '100002')
    fireEvent.click(feld)
    await screen.findByRole('option', { name: /Probe Altkunde/, hidden: true })
    expect(screen.getAllByRole('option', { name: /^Demokunde 10001/, hidden: true })).toHaveLength(1)
  })

  it('ein Teiltreffer ersetzt den getippten Namen nicht, weder mit Tab noch mit Enter; ↓ wählt ihn', async () => {
    const onWert = zeige(['partner.stamm.sehen'])
    const feld = screen.getByRole<HTMLInputElement>('combobox')
    for (const key of ['Tab', 'Enter']) {
      fireEvent.change(feld, { target: { value: 'Demo' } })
      await screen.findByRole('option', { name: /100001/, hidden: true })
      fireEvent.keyDown(feld, { key })
      expect(feld.value).toBe('Demo')
      expect(screen.queryByRole('option', { hidden: true })).toBeNull()
      fireEvent.change(feld, { target: { value: '' } })
    }
    fireEvent.change(feld, { target: { value: 'Demo' } })
    await screen.findByRole('option', { name: /100001/, hidden: true })
    fireEvent.keyDown(feld, { key: 'ArrowDown' })
    fireEvent.keyDown(feld, { key: 'Enter' })
    expect(onWert).toHaveBeenLastCalledWith('Demokunde 10001', '100001')
  })

  it('getippt und gleich verlassen: Die Nummer kommt nach, ohne dass eine Liste offen war', async () => {
    const onWert = zeige(['partner.stamm.sehen'])
    const feld = screen.getByRole<HTMLInputElement>('combobox')
    fireEvent.change(feld, { target: { value: 'Demokunde 10001' } })
    fireEvent.blur(feld)
    await vi.waitFor(() => expect(onWert).toHaveBeenLastCalledWith('Demokunde 10001', '100001'))
  })

  it('heißen zwei Partner gleich, wählt der Name allein keinen; die Auswahl nennt die Nummer', async () => {
    const onWert = zeige(['partner.stamm.sehen'])
    const feld = screen.getByRole<HTMLInputElement>('combobox')
    fireEvent.change(feld, { target: { value: 'Muster' } })
    await screen.findByRole('option', { name: /100005/, hidden: true })
    fireEvent.change(feld, { target: { value: 'Muster Werk' } })
    expect(onWert).toHaveBeenLastCalledWith('Muster Werk', null)
    fireEvent.click(await screen.findByRole('option', { name: /100005/, hidden: true }))
    expect(onWert).toHaveBeenLastCalledWith('Muster Werk (100005)', '100005')
  })

  it('schnell getippter Name bekommt die Nummer, sobald der Stamm antwortet; ein vorhandener Text nicht von selbst', async () => {
    const onWert = zeige(['partner.stamm.sehen'])
    const feld = screen.getByRole<HTMLInputElement>('combobox')
    fireEvent.change(feld, { target: { value: 'Demokunde 10002' } })
    expect(onWert).toHaveBeenLastCalledWith('Demokunde 10002', null)
    await vi.waitFor(() => expect(onWert).toHaveBeenLastCalledWith('Demokunde 10002', '100002'))
    expect(onWert).toHaveBeenCalledTimes(2)
    cleanup()
    const alt = vi.fn()
    render(mitRechten(['partner.stamm.sehen'], <label>Kunde <Kundenname id="k" maxLength={80} value="Demokunde 10002" onChange={alt} /></label>))
    fireEvent.click(screen.getByRole('combobox'))
    await screen.findByRole('option', { name: /100002/, hidden: true })
    expect(alt).not.toHaveBeenCalled()
  })

  it('ohne Antwort des Stamms bleiben die Namen der Seite', async () => {
    antwortet = false
    zeige(['partner.stamm.sehen'], BEKANNT)
    fireEvent.click(screen.getByRole('combobox'))
    expect(await screen.findByRole('option', { name: /Probe Altkunde/, hidden: true })).toBeTruthy()
  })

  it('ohne Recht auf Partner ein gewöhnliches Feld, keine Anfrage', () => {
    const onWert = zeige([])
    fireEvent.change(screen.getByRole('textbox'), { target: { value: 'Neu' } })
    expect(onWert).toHaveBeenLastCalledWith('Neu', null)
    expect(fetch).not.toHaveBeenCalled()
  })
})

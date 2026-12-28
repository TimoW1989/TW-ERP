// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { mitRechten } from '../../testdaten/ich'
import { KalkulationAnbieten } from './KalkulationAnbieten'
import { Kalkulationswahl, type GewaehlteKalkulation } from './Kalkulationswahl'

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const json = (x: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(x), { status, headers: { 'Content-Type': 'application/json' } }))
const zeile = (nummer: number, mehr: object = {}) => ({ id: `k${nummer}`, nummer, bezeichnung: `Teil ${nummer}`, status: 'Freigegeben', freigegebeneVersion: 1, versionsnummer: 1, artikel: '40000001', index: 'A', zeichnungsnummer: null, kunde: 'Demokunde', ...mehr })

describe('Kalkulationswahl', () => {
  const zeige = (gesendet = vi.fn()) => {
    const zeilen = [zeile(1000001), zeile(1000002, { status: 'InArbeit', freigegebeneVersion: null }), zeile(1000003, { status: 'InArbeit', freigegebeneVersion: null, artikel: null })]
    vi.stubGlobal('fetch', vi.fn((url: string) => { const s = new URL(url, 'http://x').searchParams.get('suche') ?? ''; const z = zeilen.filter((x) => String(x.nummer).includes(s) || x.bezeichnung.includes(s)); return json({ zeilen: z, treffer: z.length }) }))
    const Seite = () => {
      const [k, setK] = useState<GewaehlteKalkulation | null>(null)
      return <form onSubmit={(e) => { e.preventDefault(); gesendet(k?.nummer ?? null) }}><Kalkulationswahl id="k" label="Kalkulation" wert={k} onWahl={setK} /><button type="submit">Weiter</button></form>
    }
    render(<Seite />)
    return gesendet
  }
  const tippe = (text: string) => { const f = screen.getByRole('combobox', { name: 'Kalkulation' }); fireEvent.focus(f); fireEvent.change(f, { target: { value: text } }) }

  it('nennt bei nicht freigegebenen, was fehlt, und lässt sie nicht wählen', async () => {
    const gesendet = zeige()
    tippe('1000002')
    expect(await screen.findByText('Kalkulation 1000002 ist in Arbeit. Erst freigeben.')).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Kalkulation 1000002 öffnen' }).getAttribute('href')).toContain('kalkulationen/1000002')
    fireEvent.click(screen.getByRole('button', { name: 'Weiter' }))
    expect(gesendet).not.toHaveBeenCalled()
    tippe('1000003')
    expect(await screen.findByText(/Erst einen Artikel oder Vorartikel eintragen und freigeben/)).toBeTruthy()
  })

  it('übernimmt die gewählte und hält halb Getipptes an', async () => {
    const gesendet = zeige()
    tippe('Teil')
    fireEvent.click(await screen.findByRole('option', { name: /1000001/ }))
    expect(screen.getByRole<HTMLInputElement>('combobox', { name: 'Kalkulation' }).value).toBe('1000001 Teil 1000001')
    fireEvent.click(screen.getByRole('button', { name: 'Weiter' }))
    expect(gesendet).toHaveBeenCalledWith(1000001)
    tippe('Unbekannt')
    await screen.findByText('Noch keine Kalkulation gewählt.')
    fireEvent.click(screen.getByRole('button', { name: 'Weiter' }))
    expect(gesendet).toHaveBeenCalledTimes(1)
    expect(await screen.findByText(/„Unbekannt“ ist keine gewählte Kalkulation/)).toBeTruthy()
  })
})

describe('Angebot erstellen an der Kalkulation', () => {
  const RECHTE = ['angebot.angebot.anlegen', 'angebot.angebot.aendern', 'angebot.angebot.sehen']
  const zeige = (ziel: object, rechte = RECHTE) => {
    const gesendet: unknown[] = []
    vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
      if (url.includes('/ziele')) return json(ziel)
      if (init?.method === 'POST') { gesendet.push([url, JSON.parse(String(init.body))]); return json({ id: 'a1', nummer: '2000009', versionsnummer: 1 }, url.endsWith('/kalkulation') ? 200 : 201) }
      return json({ zeilen: [], treffer: 0 })
    }))
    const [onOpen, onFehler] = [vi.fn(), vi.fn()]
    render(<>{mitRechten(rechte, <KalkulationAnbieten nummer={1000001} gesperrt={false} onOpen={onOpen} onFehler={onFehler} />)}</>)
    return { gesendet, onOpen, onFehler }
  }
  const knopf = () => screen.getByRole('button', { name: 'Angebot erstellen' })

  it('legt bei bekanntem Kunden mit einem Klick an', async () => {
    const { gesendet, onOpen } = zeige({ grund: null, partner: '100001', kunde: 'Demokunde', entwuerfe: [] })
    fireEvent.click(knopf())
    fireEvent.click(knopf())
    await waitFor(() => expect(onOpen).toHaveBeenCalledTimes(1))
    expect(gesendet).toHaveLength(1)
    expect(gesendet[0]).toEqual([expect.stringMatching(/angebote$/), expect.objectContaining({ kalkulation: 1000001, positionen: [] })])
  })

  it('fragt nach, solange der Kunde nur ein Name ist; ohne Wahl gilt der Name', async () => {
    const { gesendet, onOpen } = zeige({ grund: null, partner: null, kunde: 'Freikunde', entwuerfe: [] })
    fireEvent.click(knopf())
    expect(await screen.findByText('Leer: „Freikunde“ aus der Kalkulation, ohne Stammsatz')).toBeTruthy()
    expect(gesendet).toHaveLength(0)
    fireEvent.submit(document.querySelector('dialog form') as HTMLFormElement)
    await waitFor(() => expect(onOpen).toHaveBeenCalledTimes(1))
    expect(gesendet[0]).toEqual([expect.stringMatching(/angebote$/), expect.objectContaining({ partner: null, kunde: null, kalkulation: 1000001 })])
  })

  it('übernimmt auf Wunsch in einen Entwurf des Kunden', async () => {
    const { gesendet, onOpen } = zeige({ grund: null, partner: '100001', kunde: 'Demokunde', entwuerfe: [{ id: 'e1', nummer: '2000005', versionsnummer: 1, version: 3, positionen: 2, kundenreferenz: null }] })
    fireEvent.click(knopf())
    fireEvent.click(await screen.findByRole('radio', { name: 'Entwurf 2000005/1, 2 Positionen' }))
    fireEvent.click(screen.getByRole('button', { name: 'In Angebot übernehmen' }))
    await waitFor(() => expect(onOpen).toHaveBeenCalledTimes(1))
    expect(gesendet).toEqual([[expect.stringContaining('/e1/kalkulation'), { version: 3, kalkulation: 1000001 }]])
  })

  it('nennt den Grund, wenn es nicht geht, und fehlt ohne Recht', async () => {
    const { onFehler } = zeige({ grund: 'Kalkulation 1000001 ist verworfen.', partner: null, kunde: null, entwuerfe: [] })
    fireEvent.click(knopf())
    await waitFor(() => expect(onFehler).toHaveBeenCalledWith('Kalkulation 1000001 ist verworfen.'))
    cleanup()
    zeige({}, ['angebot.angebot.sehen'])
    expect(screen.queryByRole('button', { name: 'Angebot erstellen' })).toBeNull()
  })
})

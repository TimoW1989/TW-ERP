// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { anfrageprotokoll, getAnfrageAenderungen } from '../lib/anfragen'
import type { Aenderung } from '../lib/api'
import { Aenderungen } from './Aenderungen'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const eintrag = (id: number, teil: Partial<Aenderung>): Aenderung => ({ id: String(id), zeit: '2026-12-24T08:00:00Z', modul: 'kalkulation', benutzer: 'demo', objektart: 'Anfrage', objektschluessel: '1000001', aktion: 'Geändert', felder: [], verborgen: 0, ...teil })
const zeilen = () => screen.getAllByRole('row').slice(1).map((r) => [...r.querySelectorAll('td')].slice(2).map((d) => d.textContent))

describe('Änderungen', () => {
  it('nennt in der Anfrage die Position und den Grund im Klartext', async () => {
    const antwort = [
      eintrag(2, { objektart: 'Anfrageposition', objektschluessel: '1000001/3', felder: [{ feld: 'Rueckfragegrund', alt: null, neu: 'Mass' }, { feld: 'Rueckfrage', alt: null, neu: 'Welche Passung?' }] }),
      eintrag(1, { aktion: 'Angelegt' }),
    ]
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(JSON.stringify(antwort), { headers: { 'content-type': 'application/json' } }))))
    const namen = anfrageprotokoll({ rueckfragegruende: [{ kennung: 'Mass', text: 'Maß oder Toleranz unklar', textPflicht: true }], ablehnungsgruende: [], abschlussgruende: [] })
    const laden = (s: AbortSignal) => getAnfrageAenderungen('a', s)
    render(<Aenderungen laden={laden} stand="1" namen={namen} />)
    await screen.findByRole('table')
    expect(zeilen()).toEqual([['Position 3: Geändert', 'Grund der Rückfrage', '–', 'Maß oder Toleranz unklar'], ['', 'Rückfrage', '–', 'Welche Passung?'], ['Angelegt', '–', '', '']])
  })
  it('zeigt bei vielen Einträgen zuerst die neuesten und nennt die Zahl', async () => {
    const viele = Array.from({ length: 60 }, (_, i) => eintrag(i, {}))
    const laden = () => Promise.resolve(viele)
    render(<Aenderungen laden={laden} stand="1" />)
    fireEvent.click(await screen.findByRole('button', { name: 'Alle 60 Einträge zeigen' }))
    expect(zeilen()).toHaveLength(60)
    expect(screen.queryByRole('button')).toBeNull()
  })
})

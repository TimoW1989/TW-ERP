// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Positionszeile } from '../../lib/anfragen'
import { Listenvorschau, vorschauzeilen } from './Listenvorschau'

/** Vorhandener Artikel zu Zeichnungen mit „alt“; mit der Schreibweise „ALT-1“ ist er gefunden. */
const VORHANDEN = { artikel: '50000001', bezeichnung: 'Buchse', grund: 'Zeichnung anders geschrieben', zeichnungsnummer: 'ALT-1', index: null }
let anfragen: { url: string; body: { zeilen: Positionszeile[] } }[]
beforeEach(() => {
  anfragen = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const body = JSON.parse(String(init?.body)) as { zeilen: Positionszeile[] }
    anfragen.push({ url, body })
    const zeilen = body.zeilen.map((z) => ({ befund: z.zeichnungsnummer ? 'Neu' : 'Fehler', fehler: z.zeichnungsnummer ? {} : { zeichnungsnummer: 'Zeichnungsnummer fehlt.' }, hinweise: [], aehnliche: z.zeichnungsnummer?.startsWith('alt') ? [VORHANDEN] : [], erste: null, index: 'A', indexOffen: false, bezeichnung: 'Buchse', verfahren: 'drehteil', verfahrenVorgeschlagen: false, artikel: null, bekannt: null }))
    const fehler = zeilen.filter((z) => z.befund === 'Fehler').length
    return new Response(JSON.stringify({ zeilen, neu: zeilen.length - fehler, nachgereicht: 0, uebersprungen: 0, fehler }), { status: 200, headers: { 'content-type': 'application/json' } })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const uebernehmen = () => screen.getByRole<HTMLButtonElement>('button', { name: /übernehmen/i })
const uebernommen = vi.fn()
function Probe({ zeilen }: { zeilen: Positionszeile[] }) {
  const [z, setZ] = useState(() => vorschauzeilen(zeilen))
  return <Listenvorschau tabelle={null} zeilen={z} setZeilen={setZ} anfrage={null} kunde="Kunde A" verfahren={[{ wert: 'drehteil', text: 'Drehteil' }]} sichert={false} onZuordnung={vi.fn()} onUebernehmen={uebernommen} onVerwerfen={vi.fn()} />
}

describe('Vorschau der Teileliste', () => {
  it('sperrt das Übernehmen, bis jede Zeile stimmt, und prüft nach der Korrektur neu', async () => {
    render(<Probe zeilen={[{ zeichnungsnummer: 'Z-1', bezeichnung: 'Buchse' }, { bezeichnung: 'Bolzen' }]} />)
    await screen.findByText('Zeichnungsnummer fehlt.')
    const knopf = uebernehmen()
    expect(knopf.disabled).toBe(true)
    fireEvent.change(screen.getByLabelText('Zeichnung, Zeile 2'), { target: { value: 'Z-2' } })
    await waitFor(() => expect(knopf.disabled).toBe(false))
    expect(anfragen.at(-1)?.body.zeilen[1]?.zeichnungsnummer).toBe('Z-2')
    expect(knopf.textContent).toContain('2 Positionen übernehmen')
    expect(screen.getByText('Es entstehen 2 Positionen: 2 neue Vorartikel.')).toBeTruthy()
    fireEvent.click(knopf)
    expect(uebernommen).toHaveBeenCalledOnce()
  })
  it('beim Anlegen hat sie keinen eigenen Knopf und meldet, wann alles stimmt', async () => {
    const bereit = vi.fn()
    const zeilen = vorschauzeilen([{ bezeichnung: 'Bolzen' }])
    const vorschau = (z: typeof zeilen) => <Listenvorschau tabelle={null} zeilen={z} setZeilen={vi.fn()} anfrage={null} kunde="Kunde A" verfahren={[]} sichert={false} onZuordnung={vi.fn()} onBereit={bereit} onVerwerfen={vi.fn()} />
    const { rerender } = render(vorschau(zeilen))
    await screen.findByText('Zeichnungsnummer fehlt.')
    expect(screen.queryByRole('button', { name: /übernehmen|anlegen/i })).toBeNull()
    expect(bereit).toHaveBeenLastCalledWith(false)
    rerender(vorschau(vorschauzeilen([{ zeichnungsnummer: 'Z-1' }])))
    await waitFor(() => expect(bereit).toHaveBeenLastCalledWith(true))
  })
  it('eine Zeile lässt sich weglassen', async () => {
    render(<Probe zeilen={[{ zeichnungsnummer: 'Z-1' }, { bezeichnung: 'Bolzen' }]} />)
    await screen.findByText('Zeichnungsnummer fehlt.')
    fireEvent.click(screen.getByRole('button', { name: /Zeile 2/ }))
    await waitFor(() => expect(uebernehmen().disabled).toBe(false))
    expect(screen.queryByLabelText('Zeichnung, Zeile 2')).toBeNull()
  })
  it('stellt eine Zeile oder alle auf den vorhandenen Artikel um', async () => {
    render(<Probe zeilen={[{ zeichnungsnummer: 'alt1' }, { zeichnungsnummer: 'Z-2' }, { zeichnungsnummer: 'alt 1' }]} />)
    await screen.findByText('2 Teile gibt es vermutlich schon.')
    fireEvent.click(screen.getByRole('button', { name: 'Artikel 50000001 verwenden, Zeile 1' }))
    await screen.findByText('Ein Teil gibt es vermutlich schon.')
    expect(anfragen.at(-1)?.body.zeilen.map((z) => z.zeichnungsnummer)).toEqual(['ALT-1', 'Z-2', 'alt 1'])
    fireEvent.click(screen.getByRole('button', { name: 'Vorhandenen Artikel verwenden' }))
    await waitFor(() => expect(anfragen.at(-1)?.body.zeilen.map((z) => z.zeichnungsnummer)).toEqual(['ALT-1', 'Z-2', 'ALT-1']))
    await waitFor(() => expect(screen.queryByText(/vermutlich schon/)).toBeNull())
  })
})

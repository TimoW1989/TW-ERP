// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Positionszeile } from '../../lib/anfragen'
import { Listenvorschau, vorschauzeilen } from './Listenvorschau'

let anfragen: { url: string; body: { zeilen: Positionszeile[] } }[]
beforeEach(() => {
  anfragen = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const body = JSON.parse(String(init?.body)) as { zeilen: Positionszeile[] }
    anfragen.push({ url, body })
    const zeilen = body.zeilen.map((z) => ({ befund: z.zeichnungsnummer ? 'Neu' : 'Fehler', fehler: z.zeichnungsnummer ? {} : { zeichnungsnummer: 'Zeichnungsnummer fehlt.' }, hinweise: [], erste: null, index: 'A', indexOffen: false, bezeichnung: 'Buchse', verfahren: 'drehteil', verfahrenVorgeschlagen: false, artikel: null, bekannt: null }))
    const fehler = zeilen.filter((z) => z.befund === 'Fehler').length
    return new Response(JSON.stringify({ zeilen, neu: zeilen.length - fehler, nachgereicht: 0, uebersprungen: 0, fehler }), { status: 200, headers: { 'content-type': 'application/json' } })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const uebernehmen = () => screen.getByRole<HTMLButtonElement>('button', { name: /^Übernehmen/ })
const uebernommen = vi.fn()
function Probe({ zeilen }: { zeilen: Positionszeile[] }) {
  const [z, setZ] = useState(() => vorschauzeilen(zeilen))
  return <Listenvorschau tabelle={null} zeilen={z} setZeilen={setZ} anfrage={null} kunde="Kunde A" verfahren={[{ wert: 'drehteil', text: 'Drehteil' }]} sichert={false} aktion="Übernehmen" onZuordnung={vi.fn()} onUebernehmen={uebernommen} onVerwerfen={vi.fn()} />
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
    fireEvent.click(knopf)
    expect(uebernommen).toHaveBeenCalledOnce()
  })
  it('eine Zeile lässt sich weglassen', async () => {
    render(<Probe zeilen={[{ zeichnungsnummer: 'Z-1' }, { bezeichnung: 'Bolzen' }]} />)
    await screen.findByText('Zeichnungsnummer fehlt.')
    fireEvent.click(screen.getByRole('button', { name: /Zeile 2/ }))
    await waitFor(() => expect(uebernehmen().disabled).toBe(false))
    expect(screen.queryByLabelText('Zeichnung, Zeile 2')).toBeNull()
  })
})

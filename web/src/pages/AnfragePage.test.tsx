// @vitest-environment jsdom
import { cleanup, createEvent, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Zeilenpruefung } from '../lib/anfragen'
import { mitRechten } from '../testdaten/ich'
import { AnfragePage } from './AnfragePage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const pruefung = (teil: Partial<Zeilenpruefung> = {}): Zeilenpruefung => ({ befund: 'Neu', erste: null, fehler: {}, hinweise: [], index: 'A', indexOffen: false, bezeichnung: 'Buchse', verfahren: 'drehteil', verfahrenVorgeschlagen: false, artikel: null, bekannt: null, ...teil })
function seite(zeilen: Zeilenpruefung[] = [pruefung()], hinweise: string[] = []) {
  const gelesen: string[] = []
  vi.stubGlobal('fetch', vi.fn((_url: string, init?: RequestInit) => {
    const inhalt = typeof init?.body === 'string' ? JSON.parse(init.body) as { text?: string } : {}
    let antwort: unknown = []
    if (inhalt.text !== undefined) {
      gelesen.push(inhalt.text)
      antwort = { trennung: 'Semikolon', mitKopf: false, spalten: [{ titel: null, feld: 'Zeichnungsnummer', beispiele: ['Z-1'] }], zeilen: zeilen.map((_, i) => ({ zeichnungsnummer: `Z-${i + 1}`, index: 'A' })), quellzeilen: zeilen.map((_, i) => i + 1), hinweise }
    } else if (init?.method === 'POST') antwort = { neu: zeilen.filter((z) => z.befund === 'Neu').length, nachgereicht: 0, uebersprungen: 0, fehler: 0, zeilen }
    return Promise.resolve(new Response(JSON.stringify(antwort), { headers: { 'Content-Type': 'application/json' } }))
  }))
  render(<>{mitRechten(['kalkulation.anfrage.sehen', 'kalkulation.anfrage.aendern'], <AnfragePage nummer={null} onOpen={() => undefined} />)}</>)
  return { gelesen, feld: screen.getByLabelText<HTMLTextAreaElement>('Zeilen eintippen oder aus Tabelle oder CSV einfügen') }
}

describe('Sammelerfassung', () => {
  it('Tippen bleibt im Feld; erst Strg+Enter liest es, danach ist das Feld leer', async () => {
    const { gelesen, feld } = seite()
    for (const text of ['Z', 'Z-1;A', 'Z-1;A\nZ-2']) fireEvent.change(feld, { target: { value: text } })
    fireEvent.keyDown(feld, { key: 'Enter' })
    expect(feld.value).toBe('Z-1;A\nZ-2')
    expect(gelesen).toEqual([])
    expect(screen.queryByRole('heading', { name: /^Vorschau/ })).toBeNull()
    fireEvent.keyDown(feld, { key: 'Enter', ctrlKey: true })
    await screen.findByRole('heading', { name: 'Vorschau: 1 Zeile' })
    expect(gelesen).toEqual(['Z-1;A\nZ-2'])
    expect(feld.value).toBe('')
  })

  it('der Knopf tut dasselbe und ist ohne Text gesperrt; was die Erkennung nicht versteht, bleibt stehen', async () => {
    const { gelesen, feld } = seite([])
    const knopf = screen.getByRole<HTMLButtonElement>('button', { name: /^Zeilen zur Vorschau/ })
    expect(knopf.disabled).toBe(true)
    fireEvent.change(feld, { target: { value: ';;' } })
    fireEvent.click(knopf)
    await screen.findByText('Keine Zeilen erkannt.')
    expect([gelesen, feld.value]).toEqual([[';;'], ';;'])
  })

  it('Einfügen geht wie bisher gleich in die Vorschau; sie sagt vorher, was entsteht', async () => {
    const { gelesen, feld } = seite([pruefung(), pruefung({ artikel: '50000001' })], ['Nur Zahlen'])
    const einfuegen = createEvent.paste(feld, { clipboardData: { getData: () => 'Z-1\tA\nZ-2\tA' } })
    fireEvent(feld, einfuegen)
    expect(einfuegen.defaultPrevented).toBe(true)
    expect(await screen.findByText('Es entstehen 2 Positionen: 1 neuer Vorartikel, 1 vorhandener Artikel.')).toBeTruthy()
    expect(screen.getByText('Nur Zahlen')).toBeTruthy()
    expect(gelesen).toHaveLength(1)
    await waitFor(() => expect(screen.getByRole<HTMLButtonElement>('button', { name: /^Anfrage anlegen/ }).disabled).toBe(false))
  })
})

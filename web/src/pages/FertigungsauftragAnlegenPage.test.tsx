// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Kundenposition } from '../lib/fertigung'
import { mitRechten } from '../testdaten/ich'
import { FertigungsauftragAnlegenPage } from './FertigungsauftragAnlegenPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const position = (teil: Partial<Kundenposition>): Kundenposition => ({ position: 10, bezeichnung: 'Distanzbuchse', artikel: '50000001', index: 'A', menge: 100, rest: 100, abweichung: 0, einheit: 'STK', termin: '2027-03-15', fertigbar: true, ohne: false, fertigungsauftraege: [], ...teil })

async function zeige(p: Partial<Kundenposition>, ablehnung?: { status: number; koerper: object; danach?: Partial<Kundenposition> }) {
  const gesendet: unknown[] = []
  const onOpen = vi.fn()
  vi.stubGlobal('fetch', vi.fn((_: string, init?: RequestInit) => {
    if (init?.method === 'POST') gesendet.push(JSON.parse(String(init.body)))
    if (init?.method === 'POST' && ablehnung) return Promise.resolve(new Response(JSON.stringify(ablehnung.koerper), { status: ablehnung.status, headers: { 'Content-Type': 'application/problem+json' } }))
    return Promise.resolve(new Response(JSON.stringify(init?.method === 'POST' ? { nummer: '4000009' } : { nummer: '3000001', positionen: [position(gesendet.length > 0 && ablehnung?.danach ? ablehnung.danach : p)] }), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  }))
  render(<>{mitRechten(['fertigung.auftrag.anlegen', 'auftrag.auftrag.sehen'], <FertigungsauftragAnlegenPage onOpen={onOpen} />)}</>)
  fireEvent.change(screen.getByLabelText('Nummer des Kundenauftrags'), { target: { value: '3000001' } })
  fireEvent.click(screen.getByRole('button', { name: 'Positionen zeigen' }))
  await screen.findByRole('table')
  return { gesendet, onOpen }
}
const feld = () => screen.getByLabelText<HTMLInputElement>(/^Menge für Position 10/)

describe('Fertigungsauftrag zu einem Kundenauftrag (CO01)', () => {
  it('der erste entsteht mit einem Klick, nur über das noch nicht Gelieferte', async () => {
    const { gesendet, onOpen } = await zeige({ rest: 70 })
    fireEvent.click(screen.getByRole('button', { name: 'Anlegen für Position 10' }))
    await waitFor(() => expect(onOpen).toHaveBeenCalledWith({ page: 'fertigungsauftrag', nummer: '4000009' }))
    expect(gesendet).toEqual([{ art: 'Kunde', auftrag: '3000001', position: 10, menge: 70, bekannt: [], bestellt: 100 }])
  })

  it('ein weiterer schlägt den offenen Rest vor', async () => {
    const { gesendet } = await zeige({ rest: 40, fertigungsauftraege: ['4000001'] })
    expect(screen.getByRole('button', { name: 'Alle fehlenden anlegen' })).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Weiteren anlegen für Position 10' }))
    expect(gesendet).toEqual([])
    expect(feld().value).toBe('40')
    expect(document.activeElement).toBe(feld())
    expect(screen.getByText('So viel fehlt noch neben 4000001.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Weiteren anlegen' }))
    await waitFor(() => expect(gesendet).toEqual([{ art: 'Kunde', auftrag: '3000001', position: 10, menge: 40, bekannt: ['4000001'], bestellt: 100 }]))
  })

  it('ist alles gedeckt, bleibt das Feld leer und nennt, was deckt; bewusst mehr geht', async () => {
    const { gesendet } = await zeige({ rest: 0, fertigungsauftraege: ['4000001', '4000002'] })
    expect(screen.queryByRole('button', { name: 'Alle fehlenden anlegen' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Weiteren anlegen für Position 10' }))
    expect(feld().value).toBe('')
    expect(screen.getByText('Schon gedeckt durch 4000001, 4000002. Nur ausfüllen, wenn Sie bewusst mehr fertigen.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Weiteren anlegen' }))
    expect(await screen.findByText('Bitte eine ganze Zahl ab 1.')).toBeTruthy()
    expect(gesendet).toEqual([])
    fireEvent.change(feld(), { target: { value: '5' } })
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    await waitFor(() => expect(gesendet).toMatchObject([{ position: 10, menge: 5 }]))
  })

  // Die Karte darüber hat auch ein Feld „Menge“; auf dem Handy steht die Meldung oben außerhalb des Bilds.
  it.each([
    { status: 400, koerper: { title: 'Fertigungsauftrag ungültig', status: 400, errors: { menge: ['Eine ganze Zahl von 1 bis 1000000.'] } }, text: 'Eine ganze Zahl von 1 bis 1000000.' },
    { status: 409, koerper: { title: 'Fertigungsauftrag nicht angelegt', status: 409, detail: 'Zu dieser Position gibt es inzwischen den Fertigungsauftrag 4000009.' }, text: 'Zu dieser Position gibt es inzwischen den Fertigungsauftrag 4000009.' },
  ])('eine Ablehnung ($status) steht an der Menge der Position', async ({ text, ...ablehnung }) => {
    await zeige({ rest: 0, fertigungsauftraege: ['4000001'] }, ablehnung)
    fireEvent.click(screen.getByRole('button', { name: 'Weiteren anlegen für Position 10' }))
    fireEvent.change(feld(), { target: { value: '5000000' } })
    fireEvent.click(screen.getByRole('button', { name: 'Weiteren anlegen' }))
    expect(await screen.findAllByText(new RegExp(text))).toHaveLength(1)
    expect(feld().getAttribute('aria-invalid')).toBe('true')
    expect(document.activeElement).toBe(feld())
  })

  // 100 waren offen, der Kunde will inzwischen 130.
  const GEAENDERT = { status: 409, koerper: { title: 'Fertigungsauftrag nicht angelegt', status: 409, detail: 'Der Kunde hat die Bestellung geändert: 130 statt 100 Stück. Es fehlen noch 70.' } }

  it('hat der Kunde inzwischen geändert, steht es am Feld, die getippte Menge bleibt und zählt erst nach einem zweiten Klick', async () => {
    const { gesendet } = await zeige({ rest: 40, fertigungsauftraege: ['4000001'] }, { ...GEAENDERT, danach: { menge: 130, rest: 70, fertigungsauftraege: ['4000001'] } })
    fireEvent.click(screen.getByRole('button', { name: 'Weiteren anlegen für Position 10' }))
    fireEvent.click(screen.getByRole('button', { name: 'Weiteren anlegen' }))
    expect(await screen.findByText(/130 statt 100 Stück\. Es fehlen noch 70\./)).toBeTruthy()
    expect(feld().value).toBe('40')
    expect(document.activeElement).toBe(feld())
    expect(screen.getByRole('cell', { name: '130' })).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Weiteren anlegen' }))
    await waitFor(() => expect(gesendet).toMatchObject([{ menge: 40, bestellt: 100 }, { menge: 40, bestellt: 130 }]))
  })

  it('auch beim ersten Auftrag: Das Feld geht mit dem neuen Rest auf', async () => {
    await zeige({ rest: 100 }, { ...GEAENDERT, danach: { menge: 130, rest: 130 } })
    fireEvent.click(screen.getByRole('button', { name: 'Anlegen für Position 10' }))
    expect(await screen.findByText(/130 statt 100 Stück/)).toBeTruthy()
    expect(feld().value).toBe('130')
    expect(document.activeElement).toBe(feld())
  })

  it('nennt an der Position, wie viel mehr eingeplant ist als bestellt', async () => {
    await zeige({ rest: 0, abweichung: 15, fertigungsauftraege: ['4000001'] })
    expect(screen.getByText(/^15 St mehr eingeplant als bestellt$/)).toBeTruthy()
  })

  it('Abbrechen schließt die Eingabe', async () => {
    await zeige({ rest: 0, fertigungsauftraege: ['4000001'] })
    fireEvent.click(screen.getByRole('button', { name: 'Weiteren anlegen für Position 10' }))
    fireEvent.click(screen.getByRole('button', { name: 'Abbrechen' }))
    expect(screen.queryByLabelText(/^Menge für Position 10/)).toBeNull()
  })
})

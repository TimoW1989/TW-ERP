// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { mitRechten } from '../testdaten/ich'
import { BelegangabenPage } from './BelegangabenPage'

const json = (inhalt: unknown) => Promise.resolve(new Response(JSON.stringify(inhalt), { headers: { 'Content-Type': 'application/json' } }))
const VORGABEN = { gehobelt: { minusMm: 0.2, plusMm: 0.2 }, pressblank: { minusMm: 0, plusMm: 4 }, platte: { duenn: { minusMm: 0.2, plusMm: 0.2 }, mittel: { minusMm: 0.3, plusMm: 0.3 }, dick: { minusMm: 0.5, plusMm: 0.5 }, duennBisMm: 30, mittelBisMm: 120 }, laengeBreite: 'DIN ISO 2768-m', version: 3 }
let gesendet: unknown[] = []
const zeige = (rechte: string[]) => {
  gesendet = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    if (init?.method === 'PUT') { const e = JSON.parse(init.body as string) as object; gesendet.push(e); return json({ ...e, version: 4 }) }
    return json(url.endsWith('/toleranzen') ? VORGABEN : url.endsWith('/belegangaben') ? { belegarten: [], stufen: [], vorlagen: [] } : [])
  }))
  render(mitRechten(rechte, <BelegangabenPage />))
}
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

it('OMB1: Toleranzen haben einen eigenen Knopf und gehen in beide Richtungen getrennt hinaus', async () => {
  zeige(['material.belegangabe.aendern'])
  expect(await screen.findByDisplayValue('−0/+4')).toBeTruthy()
  const knopf = screen.getByRole<HTMLButtonElement>('button', { name: 'Toleranzen sichern' })
  expect(knopf.disabled).toBe(true)
  const gehobelt = screen.getByLabelText(/^Dicke, gehobelt/)
  fireEvent.change(gehobelt, { target: { value: '-0,3' } })
  expect(knopf.disabled).toBe(true)
  fireEvent.change(gehobelt, { target: { value: '-0/+0,3' } })
  fireEvent.click(knopf)
  expect(await screen.findByText('Toleranzen gesichert.')).toBeTruthy()
  expect(gesendet).toEqual([{ ...VORGABEN, gehobelt: { minusMm: 0, plusMm: 0.3 } }])
  expect(screen.getByDisplayValue('−0/+0,3')).toBeTruthy()
})

it('OMB1: ohne Recht nur zum Lesen', async () => {
  zeige([])
  const felder = await screen.findAllByDisplayValue<HTMLInputElement>(/^± 0,[235]$/)
  expect(felder.map((f) => [f.value, f.readOnly])).toEqual([['± 0,2', true], ['± 0,2', true], ['± 0,3', true], ['± 0,5', true]])
  expect(screen.queryByRole('button', { name: 'Toleranzen sichern' })).toBeNull()
})

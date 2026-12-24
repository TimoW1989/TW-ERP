// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import type { Einlesevorschau, Einlesezeile } from '../lib/preispflege'
import { mitRechten } from '../testdaten/ich'
import { PreislisteEinlesenPage } from './PreislisteEinlesenPage'

const json = (inhalt: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(inhalt), { status, headers: { 'Content-Type': 'application/json' } }))
const zeile = (mehr: Partial<Einlesezeile>): Einlesezeile => ({ dateizeilen: [2], text: '40000001', artikel: '40000001', basis: 'STK', preismenge: 1, staffel: [{ abMenge: 0, preis: 15.2 }], mindestpreis: null, meldungen: [], ...mehr })
const VORSCHAU: Einlesevorschau = {
  spalten: [{ kopf: 'Artikel', feld: 'Artikel', beispiele: [] }], gemerkt: false, mitFehlern: 2, dateizeilenMitFehlern: 3, anzahlMehrdeutig: 0, mehrdeutig: [], hinweise: [], fehler: null,
  zeilen: [zeile({ mindestpreis: 45 }), zeile({ dateizeilen: [3], text: '40000003', basis: '', meldungen: ['Die Einheit „Liter“ ist unbekannt.'] }), zeile({ dateizeilen: [6, 7], text: '40000002', meldungen: ['Die Zeilen 6 und 7 …'] })],
}
let gesendet: Record<string, unknown>[] = []

beforeEach(() => {
  gesendet = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    if (url.endsWith('/einlesen/vorschau')) return json(VORSCHAU)
    if (url.endsWith('/einlesen')) { gesendet.push(JSON.parse(init?.body as string) as Record<string, unknown>); return json({ title: 'x', detail: 'x', status: 400 }, 400) }
    if (url.includes('/listen/nummer/')) return json({ nummer: '500003', versionsnummer: 2, bezeichnung: 'Blatt', kunde: null, kundenname: null, waehrung: 'CHF', gueltigAb: '2026-01-01', gueltigBis: '2099-12-31' })
    return json({ zeilen: [], gesamt: 0 })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const zeige = async (nummer?: string) => {
  render(mitRechten(['preise.liste.sehen', 'preise.liste.aendern'], <PreislisteEinlesenPage nummer={nummer} onOpen={() => undefined} />))
  fireEvent.change(screen.getByTestId('ve-datei'), { target: { files: [new File(['Artikel;Preis\n1;2'], 'p.csv', { type: 'text/csv' })] } })
  return within(await screen.findByRole('table'))
}

it('Vorschau zeigt den Mindestpreis, behauptet bei unbekannter Einheit kein „je kg“ und zählt die Zeilen der Datei', async () => {
  const tabelle = await zeige()
  // In eigener Zeile, sonst klebt es am Preis: „je Stkmindestens“.
  expect(getComputedStyle(tabelle.getByText(/^mindestens 45,00\s€ je Position$/)).display).toBe('block')
  const unbekannt = tabelle.getByText('40000003').closest('tr')
  expect(unbekannt?.textContent).toContain('(Einheit unbekannt)')
  expect(unbekannt?.textContent).not.toMatch(/je (kg|Stk)/)
  expect(screen.getByText('3 Zeilen haben Fehler: in der Datei berichtigen oder auslassen.')).toBeTruthy()
  expect(screen.getByRole('checkbox', { name: '3 Zeilen mit Fehlern auslassen' })).toBeTruthy()
})

it('eine neue Version fragt nach dem Beginn und übernimmt das alte Ende nicht', async () => {
  await zeige('500003')
  await screen.findByText('leer = unbefristet; Version 2 bis 31.12.2099')
  const ab = screen.getByLabelText<HTMLInputElement>(/^Gültig ab/)
  expect([ab.value, screen.getByLabelText<HTMLInputElement>(/^Gültig bis/).value]).toEqual(['', ''])
  fireEvent.click(screen.getByRole('checkbox', { name: /auslassen$/ }))
  fireEvent.click(screen.getByRole('button', { name: /^Entwurf mit/ }))
  expect(await screen.findByText('Ab wann gelten die neuen Preise?')).toBeTruthy()
  expect(gesendet).toEqual([])
  fireEvent.change(ab, { target: { value: '2027-02-01' } })
  fireEvent.click(screen.getByRole('button', { name: /^Entwurf mit/ }))
  await waitFor(() => expect(gesendet[0]).toMatchObject({ nummer: '500003', gueltigAb: '2027-02-01', gueltigBis: null }))
})

it('ein einziger Preis steht in der Einzahl da', async () => {
  vi.stubGlobal('fetch', vi.fn(() => json({ ...VORSCHAU, zeilen: [zeile({})], mitFehlern: 0, dateizeilenMitFehlern: 0 })))
  await zeige()
  expect(screen.getByText('Ein Preis gelesen')).toBeTruthy()
})

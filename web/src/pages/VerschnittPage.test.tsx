// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { RueckfrageDialog } from '../components/RueckfrageDialog'
import { mitRechten } from '../testdaten/ich'
import { VerschnittPage } from './VerschnittPage'

const json = (inhalt: unknown) => Promise.resolve(new Response(JSON.stringify(inhalt), { headers: { 'Content-Type': 'application/json' } }))
const FLAECHEN = { einsatz: 1000, teile: 900, lager: 0, reste: 50, abfall: 50, fugen: 0, rand: 0 }
const weg = (name: string, ...oberflaechen: string[]) => ({
  name, vonHand: false, laengeMm: 2050, breiteMm: 1020, besaeumrandMm: 0, anzahl: null, empfohlen: name === '2.050 × 1.020', ausbeuteProzent: 90, abfallProzent: 5, verschnittProzent: 5.5, plattenmasseKg: null, meldungen: [], pressplatte: false, lagerProzent: 0, lager: [],
  artikel: oberflaechen.map((oberflaeche, i) => ({ artikel: `2000000${i}`, bezeichnung: 'Platte', sorte: 'REIN', farbe: 'natur', oberflaeche, dickeMm: 20, laengeMm: 2050, breiteMm: 1020 })),
  ergebnis: { hindernis: null, plaene: [], platten: 1, mindestplatten: 1, bestmoeglich: true, fehlmenge: 0, schnitte: 4, flaechen: FLAECHEN, jePlatte: null },
})
const PLAN = { plattendickeMm: 20, dickenwahl: 'Platte in Endstärke', hobeln: null, fugeMm: 4, fugenherkunft: 'Staffel', zuschnitte: [], hinweise: [], klemmrand: { mm: 150, herkunft: 'Vorgabe', vorgabeMm: 150 }, lagerformate: [], wege: [weg('2.050 × 1.020', 'Pressblank', 'Gehobelt'), weg('3.050 × 1.250', 'Pressblank')] }
let angelegt: { positionen: { oberflaeche: string | null }[] }[] = []

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
beforeEach(() => {
  angelegt = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    if (url.includes('/verschnitt/stamm')) return json({ vorgaben: { drehen: true, aufmassMm: null, teileabstandMm: null }, werkstoffe: [{ nummer: 'PE1000', bezeichnung: 'Polyethylen' }], saegen: [], pressformate: [] })
    if (url.includes('/verschnitt/platten')) return json([])
    if (url.includes('/verschnitt/berechnen')) return json(PLAN)
    if (init?.method === 'POST') { angelegt.push(JSON.parse(init.body as string) as (typeof angelegt)[number]); return json({ nummer: 2000001, versionsnummer: 1 }) }
    return json([])
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

/** Plan rechnen und „Ins Angebot“ drücken; gibt den Dialog zurück. */
async function bisZumDialog(format?: string) {
  render(mitRechten(['kalkulation.verschnitt.rechnen', 'angebot.angebot.anlegen'], <><VerschnittPage absender="Demo" onOpen={() => undefined} /><RueckfrageDialog /></>))
  const werkstoff = screen.getByRole('combobox', { name: /^Werkstoff/ })
  await waitFor(() => { fireEvent.focus(werkstoff); fireEvent.change(werkstoff, { target: { value: 'PE1000' } }); expect(screen.getByRole('option', { name: /PE1000/ })).toBeTruthy() })
  fireEvent.click(screen.getByRole('option', { name: /PE1000/ }))
  for (const [feld, value] of [[/^Endstärke/, '20'], ['Länge, Zeile 1', '505'], ['Breite, Zeile 1', '305'], ['Menge, Zeile 1', '4']] as const) fireEvent.change(screen.getByLabelText(feld), { target: { value } })
  if (format) fireEvent.click(await screen.findByRole('button', { name: `Plan zeigen: ${format}` }, { timeout: 3000 }))
  const knopf = screen.getByRole('button', { name: 'Ins Angebot' })
  await waitFor(() => expect(knopf).toHaveProperty('disabled', false), { timeout: 3000 })
  fireEvent.click(knopf)
  const dialog = await screen.findByRole('alertdialog')
  fireEvent.change(within(dialog).getByRole('textbox', { name: /Kunde/ }), { target: { value: 'Anrufer GmbH' } })
  return dialog
}
const waehleOberflaeche = (dialog: HTMLElement, name: string) => {
  fireEvent.click(within(dialog).getByRole('combobox', { name: /Oberfläche/ }))
  fireEvent.click(screen.getByRole('option', { name }))
}
const lege = async (dialog: HTMLElement) => {
  fireEvent.click(within(dialog).getByRole('button', { name: 'Angebot anlegen' }))
  await waitFor(() => expect(angelegt).toHaveLength(1))
  return angelegt[0]?.positionen[0]?.oberflaeche
}

describe('KA31 Druckblatt', () => {
  it('nennt alle Warnungen und Hinweise des Plans: Wer sägt, hat nur das Blatt', async () => {
    const vorher = { hinweise: PLAN.hinweise, meldungen: PLAN.wege[0]!.meldungen }
    Object.assign(PLAN, { hinweise: ['Grenzen der Säge nicht gepflegt.'] })
    Object.assign(PLAN.wege[0]!, { meldungen: ['Passt nur ganz genau: In der Breite bleiben 0 mm Luft.'] })
    try {
      const dialog = await bisZumDialog()
      fireEvent.click(within(dialog).getByRole('button', { name: 'Abbrechen' }))
      fireEvent.click(screen.getByRole('button', { name: 'Druckansicht' }))
      const hinweise = within(await screen.findByRole('article')).getByRole('region', { name: 'Bitte beachten' })
      expect(within(hinweise).getAllByRole('listitem').map((x) => x.textContent)).toEqual(['Passt nur ganz genau: In der Breite bleiben 0 mm Luft.', 'Grenzen der Säge nicht gepflegt.'])
    } finally { Object.assign(PLAN, { hinweise: vorher.hinweise }); Object.assign(PLAN.wege[0]!, { meldungen: vorher.meldungen }) }
  })
})

describe('KA31 „Ins Angebot“: Die Oberfläche ändert den Preis und wird nie still gesetzt', () => {
  it('zeigt den Vorschlag „gehobelt“ mit Grund vor dem Anlegen', async () => {
    const dialog = await bisZumDialog()
    expect(within(dialog).getByRole('combobox', { name: /Oberfläche/ }).textContent).toContain('gehobelt')
    expect(dialog.textContent).toContain('im Format 2.050 × 1.020 mm gibt es eine gehobelte Platte')
    expect(await lege(dialog)).toBe('Gehobelt')
  })
  it('lässt ihn vor dem Anlegen ändern', async () => {
    const dialog = await bisZumDialog()
    waehleOberflaeche(dialog, 'pressblank (ungehobelt)')
    expect(await lege(dialog)).toBe('Pressblank')
  })
  it('lässt ihn auch offen', async () => {
    const dialog = await bisZumDialog()
    waehleOberflaeche(dialog, 'noch offen')
    expect(await lege(dialog)).toBeNull()
  })
  it('schlägt ohne gehobelte Platte nichts vor', async () => {
    const dialog = await bisZumDialog('3.050 × 1.250')
    expect(within(dialog).getByRole('combobox', { name: /Oberfläche/ }).textContent).toContain('noch offen')
    expect(await lege(dialog)).toBeNull()
  })
})

describe('KA31: Text, der keinem Werkstoff zugeordnet ist', () => {
  it('hält „Ins Angebot“ und „Druckansicht“ an, statt still mit dem vorigen Werkstoff weiterzugehen', async () => {
    fireEvent.click(within(await bisZumDialog()).getByRole('button', { name: 'Abbrechen' }))
    await waitFor(() => expect(screen.queryByRole('alertdialog')).toBeNull())
    const werkstoff = screen.getByRole('combobox', { name: /^Werkstoff/ })
    for (const name of ['Ins Angebot', 'Druckansicht']) {
      fireEvent.focus(werkstoff)
      fireEvent.change(werkstoff, { target: { value: 'PE100O' } })
      fireEvent.blur(werkstoff)
      const knopf = screen.getByRole('button', { name })
      expect(knopf).toHaveProperty('disabled', false)
      fireEvent.click(knopf)
      expect(screen.queryByRole('alertdialog')).toBeNull()
      expect(screen.queryByRole('article')).toBeNull()
      expect(document.activeElement).toBe(werkstoff)
      expect(werkstoff).toHaveProperty('value', 'PE100O')
    }
    expect(angelegt).toHaveLength(0)
  })
})

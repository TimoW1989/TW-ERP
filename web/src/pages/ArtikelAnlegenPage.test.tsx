// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Artikel, ArtikelEingabe, ArtikelVorschau } from '../lib/material'
import { getMitgebracht, nimmMit } from '../lib/dubletten'
import type { Route } from '../lib/router'
import { STAMM, VORLAGEN, WERKSTOFFE } from '../testdaten/artikel'
import { mitRechten } from '../testdaten/ich'
import { ArtikelAnlegenPage } from './ArtikelAnlegenPage'

const AV = ['material.artikel.sehen', 'material.artikel.anlegen', 'material.artikel.aendern', 'material.werkstoff.sehen', 'material.artikel.freigeben', 'material.index.freigeben']
let angelegt: ArtikelEingabe[] = []
let freigaben: unknown[] = []

/** Nachgestellter Server: meldet fehlende Pflichtfelder der Pressplatte und bildet die Bezeichnung wie der echte. */
function vorschau(e: ArtikelEingabe): ArtikelVorschau {
  const fehler: Record<string, string> = {}
  if (!e.werkstoff) fehler.werkstoff = 'Der Werkstoff fehlt (Pressplatte).'
  else if (e.werkstoff === 'PE1000' && !e.sorte) fehler.sorte = 'Die Sorte fehlt (Pressplatte).'
  if (e.vorlage === 'pressplatte' && !e.mass1) fehler.mass1 = 'Dicke d fehlt (mm).'
  if (e.vorlage === 'drehteil' && !e.stueckgewichtKg) fehler.stueckgewichtKg = 'Das Stückgewicht fehlt (kg je Stück).'
  const vorschlag = e.werkstoff && e.mass1 ? `Platte ${e.sorte ?? ''} ${e.mass1} mm` : null
  if (!e.bezeichnung && !vorschlag) fehler.bezeichnung = 'Die Bezeichnung fehlt.'
  return { fehler, basiseinheit: 'KG', einheiten: [], dichteWirksam: 0.93, bezeichnungsvorschlag: vorschlag, rezyklat: e.sorte === 'REIN' ? 'Neuware' : 'Rezyklat', chargenpflichtig: true, sorteBekannt: true,
    dubletten: e.mass1 === 20 ? [{ nummer: '30000001', bezeichnung: 'Platte alt', status: 'Freigegeben', gesperrt: false, grund: 'gleicher Werkstoff', sicher: e.breite !== 999, neuerIndex: false, nachfolger: null, kunde: null }] : [] }
}
const artikel = (x: Partial<Artikel>) => ({
  id: 'a1', nummer: '30000009', bezeichnung: 'Platte', art: 'Eigenhalbzeug', ziffer: 3, artBezeichnung: 'Eigenhalbzeug', vorlage: 'pressplatte', status: 'Freigegeben', form: 'Platte', werkstoff: 'PE1000', sorte: 'REIN', farbe: 'natur', rezyklat: 'Neuware',
  mass1: 20, laenge: 2000, breite: 1000, chargenpflichtig: true, basiseinheit: 'KG', lagereinheit: 'STK', einheiten: [], indizes: [], version: 1, gesperrt: false, stueckgewichtKg: null, ...x,
}) as unknown as Artikel
const VORARTIKEL = artikel({
  id: 'v1', nummer: '50000004', bezeichnung: 'Flansch', art: 'Fertigteil', ziffer: 5, vorlage: 'drehteil', status: 'Vorartikel', form: 'Teil', werkstoff: '1.0503', sorte: null, farbe: null, mass1: null, laenge: null, breite: null, basiseinheit: 'STK', zeichnungsteil: true,
  zeichnungsnummer: 'FL-1', zeichnungsindex: null, indizes: [{ id: 'i1', index: 'A', status: 'InArbeit', aktuell: false, gueltigAb: null, aenderungsgrund: '', aenderungsnotiz: null, sperrgrund: null, freigegebenAm: null, erstelltAm: '2026-12-01T00:00:00Z' }],
})

beforeEach(() => {
  angelegt = []
  freigaben = []
  Element.prototype.scrollTo = () => undefined
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const body = init?.body ? (JSON.parse(init.body as string) as ArtikelEingabe) : null
    const antwort = (x: unknown, status = 200) => new Response(JSON.stringify(x), { status, headers: { 'Content-Type': 'application/json' } })
    const seite = (zeilen: unknown[]) => ({ zeilen, treffer: zeilen.length, gesamt: zeilen.length, seite: 1, groesse: 100 })
    if (url.endsWith('/artikel/stamm')) return antwort(STAMM)
    if (url.endsWith('/artikelvorlagen')) return antwort(VORLAGEN)
    if (url.includes('/werkstoffe')) return antwort(WERKSTOFFE)
    if (url.includes('naechste-nummer')) return antwort({ nummer: '30000009', frei: 9, warnung: true })
    if (url.includes('/vorschau') && body) return antwort(vorschau(body))
    if (url.endsWith('/freigeben')) { freigaben.push(body); return antwort({ ...VORARTIKEL, status: 'Freigegeben', version: 3 }) }
    if (init?.method === 'PUT') return antwort({ ...VORARTIKEL, ...body, version: 2 })
    if (init?.method === 'POST' && body) {
      angelegt.push(body)
      await new Promise((r) => { setTimeout(r, 20) })
      return antwort(artikel({ bezeichnung: body.bezeichnung || 'Platte REIN 25 mm' }), 201)
    }
    if (url.includes('nummer=50000004')) return antwort(seite([VORARTIKEL]))
    if (url.includes('nummer=30000001')) return antwort(seite([artikel({ nummer: '30000001', bezeichnung: 'Alter Name' })]))
    return antwort(seite([]))
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const oeffne = async (route: Extract<Route, { page: 'artikel-anlegen' | 'vorartikel-freigeben' }> = { page: 'artikel-anlegen' }) => {
  const onOpen = vi.fn()
  const seite = render(mitRechten(AV, <main><ArtikelAnlegenPage route={route} onOpen={onOpen} /></main>))
  await waitFor(() => { expect((screen.getByRole('button', { name: /^(Weiter|Artikel)/ }) as HTMLButtonElement).disabled).toBe(false) })
  return { onOpen, ...seite }
}
const taste = (key: string, o: KeyboardEventInit = {}) => fireEvent.keyDown(document.activeElement ?? document.body, { key, ...o })
const strg = (key: string) => taste(key, { ctrlKey: true })
const schritt = (name: string) => waitFor(() => { expect(document.querySelector('[aria-current="step"]')?.textContent).toContain(name) })
const feld = (name: string) => {
  const f = document.getElementById(`mm-${name}`)
  if (!(f instanceof HTMLInputElement)) throw new Error(`Feld ${name} fehlt`)
  return f
}
const tippe = (name: string, wert: string) => fireEvent.change(feld(name), { target: { value: wert } })

/** Pressplatte bis zu den Angaben, nur mit Tasten. */
async function bisAngaben() {
  const seite = await oeffne()
  taste('3')
  expect(document.activeElement?.textContent).toBe('Pressplatte')
  fireEvent.click(document.activeElement as HTMLElement)
  strg('Enter')
  await schritt('Werkstoff')
  fireEvent.change(document.activeElement as HTMLInputElement, { target: { value: 'pe 1000' } })
  taste('Enter')
  expect(document.activeElement?.id).toBe('mm-sorte')
  tippe('sorte', 'REIN')
  expect(feld('farbe').value).toBe('natur')
  strg('Enter')
  await schritt('Angaben')
  return seite
}

describe('Geführte Anlage', () => {
  it('Tastatur: Ziffer, Werkstoff über den Kurznamen, Fokus im nächsten Feld; angelegt wird genau einmal', async () => {
    await bisAngaben()
    expect(document.activeElement?.id).toBe('mm-mass1')
    tippe('mass1', '25')
    await waitFor(() => { expect(feld('bezeichnung').value).toBe('Platte REIN 25 mm') })
    strg('Enter')
    await schritt('Zusammenfassung')
    strg('Enter')
    strg('Enter')
    expect(await screen.findByText('Artikel 30000009 angelegt.')).toBeTruthy()
    expect(angelegt).toHaveLength(1)
    // Ohne eigene Bezeichnung bildet sie der Server aus genau diesen Angaben.
    expect(angelegt[0]).toMatchObject({ vorlage: 'pressplatte', werkstoff: 'PE1000', sorte: 'REIN', mass1: 25, bezeichnung: '' })
    expect(angelegt[0]).not.toHaveProperty('nummer')
    fireEvent.click(screen.getByRole('button', { name: 'Weiteren Artikel anlegen' }))
    await schritt('Werkstoff')
    await waitFor(() => { expect(screen.getByText('Pressplatte', { selector: '.tw-badge' })).toBeTruthy() })
  })
  it('Bezeichnung folgt den Angaben, bis sie jemand überschreibt; geleert folgt sie wieder', async () => {
    await bisAngaben()
    tippe('mass1', '25')
    await waitFor(() => { expect(feld('bezeichnung').value).toBe('Platte REIN 25 mm') })
    tippe('bezeichnung', 'Meine Platte')
    tippe('mass1', '30')
    expect(await screen.findByText('Von Hand und damit fest. Vorschlag: Platte REIN 30 mm')).toBeTruthy()
    expect(feld('bezeichnung').value).toBe('Meine Platte')
    tippe('bezeichnung', '')
    expect(feld('bezeichnung').value).toBe('')
    fireEvent.blur(feld('bezeichnung'))
    expect(feld('bezeichnung').value).toBe('Platte REIN 30 mm')
  })
  it('vor dem Laden getippte Ziffer und Enter gelten, sobald die Kacheln da sind', async () => {
    render(mitRechten(AV, <ArtikelAnlegenPage route={{ page: 'artikel-anlegen' }} onOpen={() => undefined} />))
    expect(document.querySelector('[data-art]')).toBeNull()
    taste('3')
    fireEvent.keyDown(document.body, { key: 'Enter' })
    await waitFor(() => { expect(document.querySelector('[data-vorlage="pressplatte"]')?.getAttribute('aria-pressed')).toBe('true') })
    expect((document.activeElement as HTMLElement).dataset.vorlage).toBe('pressplatte')
  })
  it('Weiter bleibt mit Meldung am Feld stehen; Strg+S springt zum ersten Schritt, dem etwas fehlt', async () => {
    await oeffne()
    strg('Enter')
    expect(await screen.findByText(/Bitte eine Artikelart wählen/)).toBeTruthy()
    taste('3')
    fireEvent.click(screen.getByRole('button', { name: 'Pressplatte' }))
    strg('s')
    await schritt('Werkstoff')
    expect(screen.getByText('Noch nicht vollständig.')).toBeTruthy()
    expect(document.activeElement?.id).toBe('aa-werkstoffsuche')
    expect(angelegt).toHaveLength(0)
  })
  it('Strg+S legt an, sobald alles da ist; eine wahrscheinliche Dublette ist ein Hinweis, kein Verbot', async () => {
    await bisAngaben()
    tippe('mass1', '20')
    tippe('breite', '999')
    const hinweis = await screen.findByText('Den Artikel gibt es vielleicht schon.')
    expect(within(hinweis.closest('.tw-message') as HTMLElement).getByRole('link').getAttribute('target')).toBe('_blank')
    expect(screen.getByRole('button', { name: /^Gleich anlegen/ })).toBeTruthy()
    strg('s')
    await screen.findByText('Artikel 30000009 angelegt.')
    expect(angelegt).toHaveLength(1)
  })
  it('Eine sichere Dublette hält an: mit Grund geht es weiter, der Grund geht mit', async () => {
    await bisAngaben()
    tippe('mass1', '20')
    await screen.findByText('Den Artikel gibt es schon.')
    strg('s')
    await waitFor(() => expect(document.activeElement?.id).toBe('mm-dublettengrund'))
    expect(angelegt).toHaveLength(0)
    tippe('dublettengrund', 'Kundeneigentum')
    strg('s')
    await screen.findByText('Artikel 30000009 angelegt.')
    expect(angelegt[0]).toMatchObject({ dublettengrund: 'Kundeneigentum', dublettenGesehen: ['30000001'] })
  })
  it('Vorhandenen verwenden nimmt die Eingaben mit, „Zurück zur Anlage“ setzt sie wieder ein', async () => {
    const { unmount } = await bisAngaben()
    tippe('mass1', '20')
    fireEvent.click(await screen.findByRole('button', { name: '30000001 verwenden' }))
    const m = getMitgebracht()
    expect([m?.zu, m?.form.mass1, m?.form.sorte]).toEqual(['30000001', '20', 'REIN'])
    unmount()
    if (m) nimmMit({ ...m, zurueck: true })
    await oeffne()
    await schritt('Angaben')
    expect(feld('mass1').value).toBe('20')
    expect(getMitgebracht()).toBeNull()
  })
  it('Zurück verliert nichts; Wechsel der Art nennt das Verworfene und lässt sich rückgängig machen', async () => {
    await bisAngaben()
    tippe('mass1', '25')
    fireEvent.click(screen.getByRole('button', { name: 'Zurück' }))
    await schritt('Werkstoff')
    expect(feld('sorte').value).toBe('REIN')
    fireEvent.click(screen.getByRole('button', { name: 'Zurück' }))
    await schritt('Artikelart')
    taste('5')
    fireEvent.click(screen.getByRole('button', { name: 'Drehteil' }))
    expect(screen.getByText('Dicke d verworfen, alles andere bleibt.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Rückgängig' }))
    strg('Enter')
    await schritt('Werkstoff')
    strg('Enter')
    await schritt('Angaben')
    expect(feld('mass1').value).toBe('25')
  })
  it('Direkteinstieg: Vorlage beginnt beim Werkstoff, Ziffer wählt nur die Art, Nummer kopiert ohne Bezeichnung', async () => {
    await oeffne({ page: 'artikel-anlegen', vorlage: 'pressplatte' })
    await schritt('Werkstoff')
    cleanup()
    await oeffne({ page: 'artikel-anlegen', vorlage: '5' })
    await schritt('Artikelart')
    expect(document.querySelector('[data-art="Fertigteil"]')?.getAttribute('aria-pressed')).toBe('true')
    cleanup()
    await oeffne({ page: 'artikel-anlegen', vorlage: '30000001' })
    expect(await screen.findByText('Kopie von 30000001.')).toBeTruthy()
    await schritt('Angaben')
    expect(feld('mass1').value).toBe('20')
    await waitFor(() => { expect(feld('bezeichnung').value).toBe('Platte REIN 20 mm') })
  })
  it('Dieselbe Adresse noch einmal beginnt erst nach dem Anlegen neu', async () => {
    const { rerender, onOpen } = await oeffne({ page: 'artikel-anlegen', vorlage: 'pressplatte' })
    await schritt('Werkstoff')
    const nochmal = () => { rerender(mitRechten(AV, <main><ArtikelAnlegenPage route={{ page: 'artikel-anlegen', vorlage: 'pressplatte' }} onOpen={onOpen} /></main>)) }
    fireEvent.click(screen.getByRole('button', { name: /^Werkstoff PE1000/ }))
    nochmal()
    expect(feld('sorte')).toBeTruthy()
  })
})

describe('Vorartikel freigeben', () => {
  it('springt zum fehlenden Stückgewicht; Freigeben sichert und gibt den Index mit frei', async () => {
    const { onOpen } = await oeffne({ page: 'vorartikel-freigeben', nummer: '50000004' })
    await schritt('Angaben')
    await waitFor(() => { expect(document.activeElement?.id).toBe('mm-stueckgewichtKg') })
    expect(screen.getByRole('combobox', { name: 'Zeichnungsindex' }).textContent).toBe('A (in Arbeit)')
    tippe('stueckgewichtKg', '0,4')
    strg('Enter')
    await schritt('Zusammenfassung')
    expect(screen.getByText('Index A wird mit freigegeben.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: /^Artikel freigeben/ }))
    expect(await screen.findByText('Artikel 50000004 freigegeben.')).toBeTruthy()
    expect(freigaben).toEqual([{ version: 2, index: 'A', indexFreigeben: true }])
    fireEvent.click(screen.getAllByRole('button', { name: /^Zur Arbeitsliste/ })[0] as HTMLElement)
    expect(onOpen).toHaveBeenCalledWith({ page: 'vorartikel' })
  })
  it('Zwischensichern geht mit offenen Punkten', async () => {
    await oeffne({ page: 'vorartikel-freigeben', nummer: '50000004' })
    await schritt('Angaben')
    tippe('kundenSachnummer', '77')
    strg('s')
    expect(await screen.findByText('Vorartikel 50000004 gesichert.')).toBeTruthy()
    expect(freigaben).toHaveLength(0)
  })
})

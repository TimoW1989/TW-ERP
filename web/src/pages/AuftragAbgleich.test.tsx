// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { RueckfrageDialog } from '../components/RueckfrageDialog'
import type { Abweichung, Auftrag, Klaerung } from '../lib/auftrag'
import { auftrag, auftragsposition, einteilung } from '../testdaten/auftrag'
import { mitRechten } from '../testdaten/ich'
import { AuftragPage } from './AuftragPage'

beforeEach(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.location.hash = '' })

const SEHEN = 'auftrag.auftrag.sehen'
const VERTRIEB = [SEHEN, 'auftrag.preis.sehen', 'auftrag.auftrag.anlegen', 'auftrag.auftrag.aendern', 'auftrag.preis.aendern', 'auftrag.auftrag.bestaetigen']
const AV = [SEHEN, 'auftrag.termin.zusagen', 'auftrag.klaerung.bearbeiten', 'kalkulation.kalkulation.sehen']
interface Ruf { url: string; methode: string; inhalt: Record<string, unknown> | null }
type Antwort = { status: number; body: unknown }
function zeige(a: Auftrag, rechte: string[], antwort: (r: Ruf) => unknown = () => undefined) {
  const rufe: Ruf[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const r = { url, methode: init?.method ?? 'GET', inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) as Record<string, unknown> : null }
    rufe.push(r)
    const x = antwort(r) ?? (url.endsWith('/stamm') ? { einheiten: [{ kennung: 'STK', text: 'Stk', nachkommastellen: 0 }] } : /auftraege\/3000001(\/rechnen)?$/.test(url) ? a : r.methode === 'GET' ? [] : a)
    const { status, body } = typeof x === 'object' && x !== null && 'status' in x && 'body' in x ? x as Antwort : { status: 200, body: x }
    return Promise.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }))
  }))
  render(<>{mitRechten(rechte, <><AuftragPage nummer="3000001" onOpen={() => undefined} /><RueckfrageDialog /></>)}</>)
  return rufe
}
const abweichung = (teil: Partial<Abweichung> = {}): Abweichung => ({
  id: 'x1', position: 10, merkmal: 'Preis', lautBestellung: null, unserWert: null, lautZahl: 14.5, lautJe: 1, unserZahl: 15.5, unserJe: 1, einheit: null, lautTag: null, unserTag: null, betragsdifferenz: -300, prozentDifferenz: -6.45,
  entscheidung: 'Offen', abweichungsgrund: null, von: 'Demo Vertrieb', am: '2027-01-05T08:00:00Z', ...teil,
})
const punkt = (teil: Partial<Klaerung>): Klaerung => ({ art: 'Rueckfrage', bei: 'Vertrieb', erledigt: false, tag: null, menge: null, tage: null, vermerk: null, antwort: null, von: null, am: null, antwortVon: null, antwortAm: null, version: 0, ...teil })
const bereit = (teil: Partial<Auftrag> = {}) => auftrag({ offen: [], wartetAuf: 'Vertrieb', ...teil })

describe('Abgleich mit der Bestellung', () => {
  it('der Normalfall kostet keinen Klick mehr: Bestätigen hält zugleich fest, dass die Bestellung entspricht', async () => {
    const rufe = zeige(bereit(), VERTRIEB)
    await screen.findByText(/Mit „Bestätigen“ halten Sie fest/)
    fireEvent.click(await screen.findByRole('button', { name: /^Bestätigen/ }))
    await waitFor(() => expect(rufe.filter((r) => r.methode === 'POST')).toHaveLength(1))
    expect(rufe.find((r) => r.methode === 'POST')).toMatchObject({ url: expect.stringMatching(/\/bestaetigen$/) as string, inhalt: { version: 3, entspricht: true } })
  })

  it('am Telefon gibt es keine Bestellung zum Vergleichen', async () => {
    zeige(bereit({ bestellart: 'Telefonisch', bestellnummer: null, besteller: 'Erika Beispiel' }), VERTRIEB)
    await screen.findByRole('button', { name: /^Bestätigen/ })
    expect(screen.queryByText('Abgleich mit der Bestellung')).toBeNull()
  })

  it('anderer Preis: Zeile wählen, Zahl eintragen, entscheiden', async () => {
    const rufe = zeige(bereit(), VERTRIEB, (r) => r.url.endsWith('/abweichungen') ? bereit({ version: 4, abweichungen: [abweichung({ entscheidung: 'UnserWertBleibt' })] }) : undefined)
    fireEvent.click(await screen.findByRole('button', { name: 'Bestellung weicht ab, Position 10' }))
    fireEvent.click(screen.getByRole('button', { name: 'Unser Wert bleibt' }))
    await screen.findByText('Bitte eintragen, was in der Bestellung steht.')
    expect(rufe.some((r) => r.methode === 'POST')).toBe(false)
    fireEvent.change(screen.getByLabelText(/^Laut Bestellung/), { target: { value: '14,50' } })
    fireEvent.click(screen.getByRole('button', { name: 'Unser Wert bleibt' }))
    await screen.findByText('-300,00 EUR')
    expect(rufe.find((r) => r.url.endsWith('/abweichungen'))?.inhalt).toEqual({ version: 3, position: 10, merkmal: 'Preis', laut: null, zahl: 14.5, je: 1, entscheidung: 'UnserWertBleibt', grund: null })
    expect(screen.getByText('1 Abweichung von der Bestellung')).toBeTruthy()
  })

  it('eine offene Abweichung entscheidet ein Klick und lässt, was eingetragen ist', async () => {
    const rufe = zeige(bereit({ abweichungen: [abweichung()] }), VERTRIEB)
    fireEvent.click(await screen.findByRole('button', { name: 'Übernehmen: Preis, Position 10' }))
    await waitFor(() => expect(rufe.find((r) => r.url.endsWith('/abweichungen'))?.inhalt).toEqual({ version: 3, position: 10, merkmal: 'Preis', entscheidung: 'Uebernommen' }))
  })

  it('andere Zeichnung lässt sich nicht übernehmen', async () => {
    zeige(bereit({ abweichungen: [abweichung({ merkmal: 'Zeichnung', lautBestellung: 'Z-9', unserWert: 'Z-2041-07', lautZahl: null, unserZahl: null, betragsdifferenz: null, prozentDifferenz: null })] }), VERTRIEB)
    await screen.findByRole('button', { name: 'Unser Wert bleibt: Zeichnung, Position 10' })
    expect(screen.queryByRole('button', { name: /^Übernehmen: Zeichnung/ })).toBeNull()
  })

  it('die Abweichung eines anders zugeordneten Artikels lässt sich nicht entfernen, eine eingetragene schon', async () => {
    const zeile = abweichung({ merkmal: 'Zeichnung', lautBestellung: 'HP-1010', unserWert: 'Z-2041-12', lautZahl: null, unserZahl: null, betragsdifferenz: null, prozentDifferenz: null, entscheidung: 'UnserWertBleibt' })
    zeige(bereit({ positionen: [auftragsposition({ artikel: '50000002', artikelgrund: 'Kunde hat umgezeichnet', zeichnungsnummer: 'HP-1010' })], abweichungen: [zeile, { ...zeile, id: 'x2', merkmal: 'Oberflaeche', lautBestellung: 'verzinkt', unserWert: null }] }), VERTRIEB)
    await screen.findByRole('button', { name: 'Abweichung entfernen: Oberfläche, Position 10' })
    expect(screen.queryByRole('button', { name: 'Abweichung entfernen: Zeichnung, Position 10' })).toBeNull()
  })

  it('verfehlter Wunschtermin steht vor dem Bestätigen da; ohne ihn fragt nichts', async () => {
    const termin = abweichung({ id: null, merkmal: 'Termin', lautZahl: null, unserZahl: null, lautTag: '2099-12-30', unserTag: '2100-01-05', betragsdifferenz: null, prozentDifferenz: null, von: null, am: null })
    const rufe = zeige(bereit({ abweichungen: [termin] }), VERTRIEB)
    fireEvent.click(await screen.findByRole('button', { name: /^Bestätigen/ }))
    const frage = await screen.findByRole('alertdialog')
    expect(within(frage).getByText('Position 10: gewünscht 30.12.2099, bestätigt wird 05.01.2100')).toBeTruthy()
    expect(rufe.some((r) => r.url.endsWith('/bestaetigen'))).toBe(false)
    fireEvent.click(within(frage).getByRole('button', { name: 'Bestätigen' }))
    await waitFor(() => expect(rufe.some((r) => r.url.endsWith('/bestaetigen'))).toBe(true))
  })

  it('Freigabe: zurückgeben mit Grund, danach erneut vorlegen', async () => {
    const wartet = auftrag({ freigabepflichtig: true, darfFreigeben: true, wartetAuf: 'Freigabe', freigabegruende: ['Position 10: 6,45 % unter dem gefundenen Preis'], offen: [] })
    const rufe = zeige(wartet, [...VERTRIEB, 'auftrag.auftrag.freigeben'], (r) => r.url.endsWith('/freigabe/zurueck') ? { ...wartet, version: 4, darfFreigeben: false, rueckgabeVon: 'Demo Leitung', rueckgabeAm: '2027-01-05T09:00:00Z', rueckgabegrund: 'Bitte 15,00' } : undefined)
    fireEvent.click(await screen.findByRole('button', { name: 'Zurückgeben …' }))
    fireEvent.change(await screen.findByLabelText(/^Was muss sich ändern\?/), { target: { value: 'Bitte 15,00' } })
    fireEvent.click(screen.getByRole('button', { name: 'Zurückgeben' }))
    await screen.findByText('Bitte 15,00')
    expect(rufe.find((r) => r.url.endsWith('/freigabe/zurueck'))?.inhalt).toEqual({ version: 3, grund: 'Bitte 15,00' })
    fireEvent.click(screen.getByRole('button', { name: 'Erneut vorlegen' }))
    await waitFor(() => expect(rufe.find((r) => r.url.endsWith('/freigabe/vorlegen'))?.inhalt).toEqual({ version: 4 }))
  })

  it('neuer Handpreis: Der alte Grund verschwindet, der neue bleibt beim Weitertippen', async () => {
    zeige(bereit({ positionen: [auftragsposition({ vonHand: true, preis: 17, preisgrund: 'Mengenrabatt', abweichungProzent: 7.2 })] }), VERTRIEB)
    const grund = () => screen.getByLabelText<HTMLInputElement>(/^Grund für (den|die) .*Position 10$/)
    await waitFor(() => expect(grund().value).toBe('Mengenrabatt'))
    const preis = screen.getByLabelText('Preis, Position 10')
    fireEvent.focus(preis)
    fireEvent.change(preis, { target: { value: '16' } })
    expect(grund().value).toBe('')
    fireEvent.change(grund(), { target: { value: 'Zusage' } })
    fireEvent.change(preis, { target: { value: '16,5' } })
    expect(grund().value).toBe('Zusage')
  })

  it('am bestätigten Auftrag steht, was bei einem Änderungswunsch zu tun ist', async () => {
    zeige(bereit({ status: 'Bestaetigt', wartetAuf: null as never }), VERTRIEB)
    expect(await screen.findByText('Der Kunde möchte etwas ändern?')).toBeTruthy()
  })
})

describe('Artikel zuordnen', () => {
  const ohne = bereit({ positionen: [auftragsposition({ angebotsposition: 10, artikel: null, index: null, ohneArtikel: true, zeichnungsnummer: 'DEMO-1002', werkstoff: 'EN AW-6082' })], offen: [{ bei: 'Vertrieb', text: 'Position 10: noch keinen Artikel, bitte zuordnen', position: 10, feld: 'artikel', sprungziel: null }] })
  const passt = { nummer: '50000007', bezeichnung: 'Halteplatte', zeichnungsnummer: 'DEMO-1002', index: 'A', werkstoff: 'EN AW-6082', status: 'Aktiv', unterschiede: [] }
  const achse = { nummer: '50000002', bezeichnung: 'Achse', zeichnungsnummer: 'DEMO-2001', index: 'A', werkstoff: 'C45', status: 'Aktiv', unterschiede: [{ merkmal: 'Zeichnung', bestellt: 'DEMO-1002', artikel: 'DEMO-2001' }, { merkmal: 'Werkstoff', bestellt: 'EN AW-6082', artikel: 'C45' }] }
  const suche = (r: Ruf) => r.url.includes('/artikelvorschlaege') ? (r.url.includes('artikel=50000002') ? [achse] : [passt]) : undefined

  it('der offene Punkt springt zum Artikelfeld, nicht zum Wunschtermin', async () => {
    zeige(ohne, VERTRIEB, suche)
    fireEvent.click(await screen.findByRole('button', { name: /noch keinen Artikel/ }))
    await waitFor(() => expect(document.activeElement?.getAttribute('aria-label')).toBe('Artikel, Position 10'))
  })
  it('der passende Artikel ist ein Klick', async () => {
    const rufe = zeige(ohne, VERTRIEB, suche)
    fireEvent.click(await screen.findByRole('button', { name: 'Artikel 50000007 zuordnen, Position 10' }))
    await waitFor(() => expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toEqual({ version: 3, position: 10, artikel: '50000007', grund: null }))
  })
  it('nach dem Zuordnen steht der Fokus im nächsten Teil ohne Artikel', async () => {
    const zweites = auftragsposition({ id: 'p2', nummer: 20, angebotsposition: 20, artikel: null, index: null, ohneArtikel: true, zeichnungsnummer: 'DEMO-1003' })
    zeige({ ...ohne, positionen: [...ohne.positionen, zweites] }, VERTRIEB, (r) => r.methode === 'POST' ? { ...ohne, version: 4, positionen: [{ ...ohne.positionen[0], artikel: '50000007', ohneArtikel: false }, zweites] } : r.url.includes('position=20') ? [] : suche(r))
    fireEvent.click(await screen.findByRole('button', { name: 'Artikel 50000007 zuordnen, Position 10' }))
    await waitFor(() => expect(document.activeElement?.getAttribute('aria-label')).toBe('Artikel, Position 20'))
  })
  it('„Neuen Artikel anlegen“ führt mit Auftrag und Position nach MM05, nur mit dem Recht dazu', async () => {
    zeige(ohne, [...VERTRIEB, 'material.vorartikel.anlegen'], suche)
    expect((await screen.findByRole('link', { name: 'Neuen Artikel anlegen, Position 10' })).getAttribute('href')).toBe(`#/vorartikel?auftrag=${ohne.nummer}&position=10`)
    cleanup()
    zeige(ohne, VERTRIEB, suche)
    await screen.findByRole('button', { name: 'Artikel 50000007 zuordnen, Position 10' })
    expect(screen.queryByRole('link', { name: /Neuen Artikel anlegen/ })).toBeNull()
  })
  it('ein anderes Teil wird gegenübergestellt und braucht einen Grund', async () => {
    const rufe = zeige(ohne, VERTRIEB, suche)
    fireEvent.change(await screen.findByRole('combobox', { name: 'Artikel, Position 10' }), { target: { value: '50000002' } })
    const tabelle = await screen.findByRole('table', { name: 'Artikel 50000002 weicht ab' })
    expect(within(tabelle).getByText('EN AW-6082')).toBeTruthy()
    expect(within(tabelle).getByText('C45')).toBeTruthy()
    const knopf = screen.getByRole<HTMLButtonElement>('button', { name: 'Trotzdem zuordnen' })
    expect(knopf.disabled).toBe(true)
    fireEvent.change(screen.getByLabelText('Grund für den abweichenden Artikel, Position 10'), { target: { value: 'Kunde stellt um' } })
    fireEvent.click(knopf)
    await waitFor(() => expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toEqual({ version: 3, position: 10, artikel: '50000002', grund: 'Kunde stellt um' }))
  })
})

describe('Klärung und Termine der Arbeitsvorbereitung', () => {
  const ohnePreise = { preis: undefined, wert: undefined, herkunft: undefined, fundpreis: undefined, kalkulation: 40000001, kalkulationsversion: 2 }

  it('später als gewünscht: Der Hinweis an den Vertrieb geht mit der Zusage, frühestens steht vorher da', async () => {
    const rufe = zeige(auftrag({ netto: undefined, positionen: [auftragsposition({ ...ohnePreise, einteilung: einteilung({ wunschtermin: '2099-03-01' }) })] }), AV)
    expect(await screen.findByText(/frühestens 26\.03\.2099/)).toBeTruthy()
    fireEvent.change(screen.getByLabelText('Hinweis an den Vertrieb zum Termin, Position 10'), { target: { value: 'Vormaterial fehlt' } })
    fireEvent.click(screen.getByRole('button', { name: 'Termine zusagen' }))
    await waitFor(() => expect(rufe.find((r) => r.url.endsWith('/termine'))?.inhalt).toEqual({ zusagen: [{ position: 10, version: 3, termin: '2099-03-26', materialeingang: null, grund: 'Vormaterial fehlt' }] }))
  })

  it('Rückfrage: Die Arbeitsvorbereitung fragt, sieht keine Preise und öffnet Zeichnung und Kalkulation', async () => {
    const rufe = zeige(auftrag({ netto: undefined, positionen: [auftragsposition(ohnePreise)] }), AV)
    fireEvent.click(await screen.findByRole('button', { name: /^Mehr Angaben, Position 10/ }))
    fireEvent.change(await screen.findByLabelText('Rückfrage an den Vertrieb, Position 10'), { target: { value: 'Bohrung durchgehend?' } })
    fireEvent.click(screen.getByRole('button', { name: 'Fragen, Position 10' }))
    await waitFor(() => expect(rufe.find((r) => r.url.endsWith('/klaerung'))?.inhalt).toEqual({ position: 10, art: 'Rueckfrage', version: 0, vermerk: 'Bohrung durchgehend?' }))
    expect(screen.getByRole('link', { name: 'Artikel und Zeichnung 50000001, Position 10' })).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Kalkulation 40000001/2, Position 10' })).toBeTruthy()
    expect(document.body.textContent).not.toMatch(/Preis|€|18,32/)
  })

  it('der Vertrieb antwortet an der Zeile; die Meldung des Servers steht am Feld', async () => {
    const frage = punkt({ vermerk: 'Bohrung durchgehend?', von: 'Demo AV', am: '2027-01-05T08:00:00Z', version: 5 })
    const rufe = zeige(auftrag({ positionen: [auftragsposition({ klaerung: [frage] })] }), VERTRIEB, (r) => r.url.endsWith('/klaerung') ? { status: 400, body: { title: 'Eingabe prüfen', errors: { antwort: ['Zu lang.'] } } } : undefined)
    fireEvent.click(await screen.findByRole('button', { name: 'Antworten, Position 10' }))
    await screen.findByText('Bitte die Antwort eintragen.')
    expect(rufe.some((r) => r.url.endsWith('/klaerung'))).toBe(false)
    fireEvent.change(screen.getByLabelText('Antwort an die Arbeitsvorbereitung, Position 10'), { target: { value: 'Ja' } })
    fireEvent.click(screen.getByRole('button', { name: 'Antworten, Position 10' }))
    await screen.findByText(/Zu lang\./)
    expect(rufe.find((r) => r.url.endsWith('/klaerung'))?.inhalt).toEqual({ position: 10, art: 'Rueckfrage', version: 5, antwort: 'Ja' })
  })

  it('eine hinfällige Zusage steht beim Termin', async () => {
    zeige(auftrag({ positionen: [auftragsposition({ einteilung: einteilung({ hinfaellig: '2099-03-20' }) })] }), VERTRIEB)
    expect(await screen.findByText(/20\.03\.2099 gilt nicht mehr/)).toBeTruthy()
  })
})

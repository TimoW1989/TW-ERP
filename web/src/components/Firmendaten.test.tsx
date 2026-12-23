// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { FirmendatenPage } from '../pages/FirmendatenPage'
import { mitRechten } from '../testdaten/ich'
import { RueckfrageDialog } from './RueckfrageDialog'

const antwort = (daten: unknown, status = 200) => new Response(status === 204 ? null : JSON.stringify(daten), { status, headers: { 'Content-Type': 'application/json' } })
const gesendet: { methode: string; pfad: string; koerper: unknown }[] = []
const RECHTE = ['druck.vorlage.aendern', 'druck.bankverbindung.aendern']
const form = (wert: string, mehr: object) => ({ wert, text: wert, grundlage: '§', hinweis: null, register: 'HRB', mitKomplementaerin: false, funktionen: ['Geschaeftsfuehrung'], pflichtfelder: ['firma', 'sitz', 'vertretung'], ...mehr })
const stamm = {
  belegarten: [{ wert: 'Angebot', text: 'Angebot' }, { wert: 'Rechnung', text: 'Rechnung' }], platzhalter: [], saetze: [], logo: { maxBytes: 1, maxKante: 1 },
  rechtsformen: [form('GmbH', {}), form('GmbHCoKG', { mitKomplementaerin: true, pflichtfelder: ['firma', 'sitz', 'komplFirma', 'komplVertretung'] }), form('EK', { funktionen: ['Inhaber'], pflichtfelder: ['firma', 'sitz'] })],
  funktionen: [{ wert: 'Geschaeftsfuehrung', text: 'Geschäftsführung' }, { wert: 'Inhaber', text: 'Inhaberschaft' }],
}
const firma = { version: 2, daten: { firma: 'Prüfwerk GmbH', rechtsform: 'GmbH', vertretung: [{ vorname: 'Alex', nachname: 'Beispiel', funktion: 'Geschaeftsfuehrung', komplementaerin: false }], komplementaerin: {}, sitz: null } }
const bank = { id: 'b1', iban: 'DE09000000000000000001', bic: null, bank: 'Musterbank', inhaber: null, waehrung: 'EUR', standard: true, immerNennen: false, gueltigAb: null, gueltigBis: null, belegarten: ['Rechnung'], version: 4 }
const pruefliste = [
  { belegart: 'Angebot', text: 'Angebot', punkte: [{ bezeichnung: 'Sitz', grundlage: '§ 35a GmbHG', stufe: 'Pflicht', feld: 'sitz', erfuellt: false }, { bezeichnung: 'Firma', grundlage: '§ 35a GmbHG', stufe: 'Pflicht', feld: 'firma', erfuellt: true }] },
  { belegart: 'Rechnung', text: 'Rechnung', punkte: [{ bezeichnung: 'Zeitpunkt der Leistung', grundlage: '§ 14 UStG', stufe: 'Pflicht', feld: null, erfuellt: null }] },
]
let verlauf: unknown[] = []

beforeEach(() => {
  gesendet.length = 0
  verlauf = []
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
  HTMLElement.prototype.scrollIntoView = () => undefined
  window.location.hash = ''
  vi.stubGlobal('fetch', vi.fn((ziel: string, init?: RequestInit) => {
    const methode = init?.method ?? 'GET'
    const pfad = ziel.split('?')[0] ?? ''
    if (methode !== 'GET') {
      gesendet.push({ methode, pfad: ziel, koerper: typeof init?.body === 'string' ? JSON.parse(init.body) as unknown : null })
      return Promise.resolve(antwort(pfad.endsWith('/firma') ? { ...firma, version: 3 } : bank))
    }
    if (pfad.endsWith('/stamm')) return Promise.resolve(antwort(stamm))
    if (pfad.endsWith('/firma')) return Promise.resolve(antwort(firma))
    if (pfad.endsWith('/pruefliste')) return Promise.resolve(antwort(pruefliste))
    if (pfad.endsWith('/bankverbindungen')) return Promise.resolve(antwort([bank]))
    if (pfad.endsWith('/bankverbindungen/aenderungen')) return Promise.resolve(antwort(verlauf))
    return Promise.resolve(antwort([]))
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const zeige = async (rechte = RECHTE) => {
  render(mitRechten(rechte, <><FirmendatenPage /><RueckfrageDialog /></>))
  await waitFor(() => expect(screen.getByLabelText<HTMLInputElement>(/^Firma/).value).toBe('Prüfwerk GmbH'))
  // Nur die Zelle der Bankliste: Im Protokoll steht „Musterbank 0000 01: Geändert“, je nach Ladezeit schon jetzt.
  await screen.findByRole('cell', { name: /^Musterbank(?! 0000)/ })
}

it('Rechtsform steuert Pflichtfelder und den Block der Komplementärin', async () => {
  await zeige()
  expect(screen.getByLabelText(/^Sitz/).getAttribute('aria-required')).toBe('true')
  expect(screen.queryByLabelText(/^Firma der Komplementärin/)).toBeNull()
  fireEvent.click(screen.getByRole('combobox', { name: /^Rechtsform/ }))
  fireEvent.click(await screen.findByRole('option', { name: 'GmbHCoKG' }))
  expect(screen.getByLabelText(/^Firma der Komplementärin/).getAttribute('aria-required')).toBe('true')
  fireEvent.change(screen.getByLabelText(/^Firma der Komplementärin/), { target: { value: 'Verwaltungs-GmbH' } })
  fireEvent.keyDown(window, { key: 's', ctrlKey: true })
  await screen.findByText('Firmendaten gesichert.')
  expect(gesendet[0]).toMatchObject({ methode: 'PUT', pfad: '/api/druck/firma', koerper: { version: 2, daten: { rechtsform: 'GmbHCoKG', komplementaerin: { firma: 'Verwaltungs-GmbH' }, vertretung: [{ vorname: 'Alex', nachname: 'Beispiel', funktion: 'Geschaeftsfuehrung', komplementaerin: true }] } } })
})

it('Prüfliste nennt offene Punkte und springt ins Feld, auch aus der Adresse', async () => {
  window.location.hash = '#/t/OX02?feld=ustIdNr'
  await zeige()
  await waitFor(() => expect(document.activeElement?.id).toBe('fd-ustIdNr'))
  expect(screen.getByText(/^1 Pflichtangabe fehlt/)).toBeTruthy()
  fireEvent.click(screen.getByRole('button', { name: 'Zum Feld: Sitz' }))
  expect(document.activeElement?.id).toBe('fd-sitz')
  fireEvent.click(screen.getByRole('combobox', { name: 'Belegart' }))
  fireEvent.click(await screen.findByRole('option', { name: 'Rechnung' }))
  expect(screen.getByText('Kommt vom Beleg')).toBeTruthy()
  expect(screen.getByRole('link', { name: 'Muster ansehen' }).getAttribute('href')).toContain('belegart=Rechnung')
})

it('eine neue IBAN geht erst nach der Rückfrage mit alt und neu an den Server', async () => {
  await zeige()
  fireEvent.click(screen.getByRole('button', { name: /^Musterbank .* ändern$/ }))
  const dialog = within(document.querySelector('dialog') as HTMLElement)
  fireEvent.change(dialog.getByLabelText(/^IBAN/), { target: { value: 'DE79 0000 0000 0000 0000 02' } })
  fireEvent.submit(document.querySelector('dialog form') as HTMLElement)
  expect(await screen.findByText('IBAN: DE09 0000 0000 0000 0000 01 → DE79 0000 0000 0000 0000 02')).toBeTruthy()
  expect(gesendet).toEqual([])
  fireEvent.click(screen.getByRole('button', { name: 'Ändern' }))
  await screen.findByText('Bankverbindung Musterbank gesichert.')
  expect(gesendet[0]).toMatchObject({ methode: 'PUT', pfad: '/api/druck/bankverbindungen/b1', koerper: { iban: 'DE79 0000 0000 0000 0000 02', standard: true, belegarten: ['Rechnung'], version: 4 } })
})

it('zeigt eine frische Änderung der Bank oben an, eine alte nicht', async () => {
  const zeile = (id: string, zeit: string, feld: string) => ({ id, zeit, modul: 'druck', benutzer: 'kim', objektart: 'Bankverbindung', objektschluessel: 'b1', aktion: 'Geändert', verborgen: 0, felder: [{ feld, alt: 'ALT' + id, neu: 'NEU' + id }] })
  verlauf = [zeile('1', new Date().toISOString(), 'Iban'), zeile('2', '2020-01-01T00:00:00Z', 'Iban'), zeile('3', new Date().toISOString(), 'ImmerNennen')]
  await zeige()
  expect(await screen.findByText(/IBAN ALT1 → NEU1.*kim/)).toBeTruthy()
  expect(screen.getAllByText(/^Bankverbindung geändert/)).toHaveLength(1)
})

it('ohne eigenes Recht sind Bankverbindungen nur zu sehen', async () => {
  await zeige(['druck.vorlage.aendern'])
  expect(screen.queryByRole('button', { name: 'Bankverbindung hinzufügen' })).toBeNull()
  expect(screen.queryByRole('button', { name: /^Musterbank/ })).toBeNull()
  expect(screen.getByText(/Zum Ändern fehlt die Berechtigung/)).toBeTruthy()
})

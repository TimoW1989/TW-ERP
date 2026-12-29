// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import type { Pruefmittel, Pruefmittelzeile, Typ } from '../lib/pruefmittel'
import { mitRechten } from '../testdaten/ich'
import { PruefmitteleinstellungPage } from './PruefmitteleinstellungPage'
import { PruefmittellistePage } from './PruefmittellistePage'
import { PruefmittelPage } from './PruefmittelPage'

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.location.hash = '' })
const SEHEN = 'pruefmittel.pruefmittel.sehen'
const PFLEGEN = [SEHEN, 'pruefmittel.pruefmittel.anlegen', 'pruefmittel.pruefmittel.aendern', 'pruefmittel.pruefmittel.sperren', 'pruefmittel.kalibrierung.erfassen', 'pruefmittel.kalibrierung.abschliessen', 'pruefmittel.einstellung.aendern']

const TYP: Typ = { schluessel: 'MESSSCHIEBER', version: 0, abWerk: true, bezeichnung: 'Messschieber', messgroesse: 'Länge', klasse: 'Ueberwacht', weg: 'Intern', intervallMonate: 12, einheit: 'mm', messbereichVon: 0, messbereichBis: 150, aufloesung: 0.01, fehlergrenzeFest: 0.03, fehlergrenzeJeLaenge: null, vorEinsatz: null, richtlinie: null, gesperrt: false }
const ZEILE = {
  nummer: 'PM-00001', version: 4, bezeichnung: 'Messschieber 0–150 mm', typ: 'MESSSCHIEBER', typText: 'Messschieber', klasse: 'Ueberwacht', status: 'Frei', einsetzbar: true, hindernis: null, frist: 'Ok', faelligAm: '2027-01-31', uebersteuertBis: null, seriennummer: 'S-1', ort: '2101', erfasst: null, fehlt: [],
  messbereichVon: 0, messbereichBis: 150, einheit: 'mm',
} as unknown as Pruefmittelzeile
const SATZ = {
  ...ZEILE, hersteller: null, modell: null, partner: null, kunde: null, mitarbeiter: null, eigentum: 'Eigen', fremdkennzeichnung: null, aufloesung: 0.01, fehlergrenzeFest: 0.03, fehlergrenzeJeLaenge: null, einschraenkung: null, weg: 'Intern', intervallMonate: 12, labor: null, arbeitsplatz: null, standort: null,
  angeschafftAm: null, bemerkung: null, vorEinsatz: null, richtlinie: null, umgezogen: false, uebersteuerbarBis: null, artVorschlag: 'Regel', pruefer: 'Prüfer A', vorgaenge: [], meldungen: [],
} as unknown as Pruefmittel
const EINSTELLUNG = { version: 0, vorlaufTage: 30, uebersteuernTage: 14, uebersteuernMax: 14, einheiten: ['mm', 'Nm'] }

type Antwort = (url: string, methode: string) => unknown
function server(antwort: Antwort) {
  const rufe: { url: string; methode: string; inhalt: unknown }[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const methode = init?.method ?? 'GET'
    rufe.push({ url, methode, inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) : null })
    const a = url.includes('/typen') ? [TYP] : url.includes('/einstellung') ? EINSTELLUNG : await antwort(url, methode)
    return a instanceof Response ? a : new Response(JSON.stringify(a ?? []), { status: 200, headers: { 'Content-Type': 'application/json' } })
  }))
  return rufe
}
const zeige = (kind: ReactNode, rechte: string[]) => render(<>{mitRechten(rechte, kind)}</>)
const wert = (id: string) => (document.getElementById(id) as HTMLInputElement).value
const tippe = (id: string, value: string) => fireEvent.change(document.getElementById(id) as HTMLInputElement, { target: { value } })
const satzserver = (anders: Antwort) => server((u, m) => anders(u, m) ?? (u.endsWith('/PM-00001') ? SATZ : []))

describe('Prüfmittel (PM02)', () => {
  it('Getipptes bleibt, wenn die Antwort auf das Sichern später kommt; das nächste Sichern trägt die neue Version', async () => {
    let fertig = (_: unknown) => undefined as void
    const spaet = new Promise((r) => { fertig = r as typeof fertig })
    const rufe = satzserver((_, m) => (m === 'PUT' ? spaet : undefined))
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    await waitFor(() => expect(wert('pm-bezeichnung')).toBe('Messschieber 0–150 mm'))
    tippe('pm-standort', 'A')
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    await waitFor(() => expect(rufe.some((r) => r.methode === 'PUT')).toBe(true))
    tippe('pm-standort', 'AB')
    fertig({ ...SATZ, version: 5, standort: 'A' })
    await screen.findByText('Prüfmittel PM-00001 gesichert.')
    expect(wert('pm-standort')).toBe('AB')
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    await waitFor(() => expect(rufe.filter((r) => r.methode === 'PUT').at(-1)?.inhalt).toMatchObject({ version: 5, standort: 'AB' }))
  })

  it('Sperren mit offenen Eingaben: Hat jemand den Stamm geändert, bleibt die alte Version und der Server lehnt ab', async () => {
    const rufe = satzserver((u, m) => (u.endsWith('/sperren') ? { ...SATZ, version: 9, hersteller: 'Von jemand anderem', status: 'Gesperrt', einsetzbar: false, hindernis: 'Heruntergefallen.' } : m === 'PUT' ? new Response(JSON.stringify({ title: 'Konflikt', detail: 'Inzwischen geändert.' }), { status: 409, headers: { 'Content-Type': 'application/problem+json' } }) : undefined))
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    await waitFor(() => expect(wert('pm-bezeichnung')).not.toBe(''))
    tippe('pm-standort', 'Messraum')
    fireEvent.click(screen.getByRole('button', { name: 'Sperren' }))
    fireEvent.click(screen.getByRole('button', { name: 'Heruntergefallen' }))
    await screen.findByText('Nicht benutzen.')
    expect(rufe.find((r) => r.url.endsWith('/sperren'))?.inhalt).toMatchObject({ grund: 'Heruntergefallen' })
    expect(wert('pm-standort')).toBe('Messraum')
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    expect(await screen.findByRole('button', { name: 'Neu laden' })).toBeTruthy()
    expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toMatchObject({ version: 4 })
  })

  it('Sperren wegen „Sonstiges“ verlangt einen Satz', async () => {
    const rufe = satzserver(() => undefined)
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Sperren' }))
    fireEvent.click(screen.getByRole('button', { name: 'Sonstiges' }))
    fireEvent.click(screen.getAllByRole('button', { name: 'Sperren' }).at(-1) as HTMLElement)
    expect((await screen.findByRole('alert')).textContent).toContain('was passiert ist')
    expect(rufe.some((r) => r.methode === 'POST')).toBe(false)
  })

  it('ohne Pflegerecht keine Felder, keine Kosten, aber Sperren geht', async () => {
    satzserver(() => undefined)
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, [SEHEN, 'pruefmittel.pruefmittel.sperren'])
    expect(await screen.findByRole('button', { name: 'Sperren' })).toBeTruthy()
    expect(document.getElementById('pm-bezeichnung')).toBeNull()
    expect(screen.queryByRole('button', { name: /Kalibrierung eintragen/ })).toBeNull()
    expect(document.body.textContent).not.toContain('Anschaffungswert')
  })

  it('eine abgelehnte Kalibrierung lässt die Eingaben stehen und zeigt den Fehler am Feld', async () => {
    satzserver((u, m) => (m === 'POST' && u.endsWith('/kalibrierungen') ? new Response(JSON.stringify({ title: 'Ungültig', errors: { datum: ['Das Datum liegt in der Zukunft.'] } }), { status: 400, headers: { 'Content-Type': 'application/problem+json' } }) : undefined))
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Kalibrierung eintragen' }))
    expect(wert('kv-pruefer')).toBe('Prüfer A')
    tippe('kv-groessteAbweichung', '0,02')
    fireEvent.click(screen.getAllByRole('radio', { name: 'Bestanden' })[0] as HTMLElement)
    fireEvent.click(screen.getByRole('button', { name: /Bewerten und abschließen/ }))
    expect(await screen.findByText('Das Datum liegt in der Zukunft.')).toBeTruthy()
    expect(wert('kv-groessteAbweichung')).toBe('0,02')
  })
})

describe('Kalibrierung eintragen und inzwischen geändert', () => {
  it('„Neu laden“ holt den neuen Stand, die Eingaben bleiben, das nächste Sichern geht', async () => {
    let version = 4
    const rufe = server((u, m) => {
      if (m === 'POST') return version === 4 ? (version = 5, new Response(JSON.stringify({ title: 'Prüfmittel wurde inzwischen geändert', detail: 'Neu laden und die Änderung erneut vornehmen.' }), { status: 409, headers: { 'Content-Type': 'application/problem+json' } })) : { vorgang: 'KV-2027-00001', pruefmittel: { ...SATZ, version: 6 } }
      return u.endsWith('/PM-00001') ? { ...SATZ, version, ...(version === 5 ? { status: 'Gesperrt', einsetzbar: false, hindernis: 'Gesperrt: Heruntergefallen' } : {}) } : []
    })
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Kalibrierung eintragen' }))
    tippe('kv-groessteAbweichung', '0,02')
    fireEvent.click(screen.getAllByRole('radio', { name: 'Bestanden' })[0] as HTMLElement)
    fireEvent.click(screen.getByRole('button', { name: /Bewerten und abschließen/ }))
    fireEvent.click(await screen.findByRole('button', { name: 'Neu laden' }))
    // Warum sich etwas geändert hat, steht gleich da.
    expect(await screen.findByText('Gesperrt: Heruntergefallen')).toBeTruthy()
    expect(wert('kv-groessteAbweichung')).toBe('0,02')
    fireEvent.click(screen.getByRole('button', { name: /Bewerten und abschließen/ }))
    await screen.findByText('Kalibrierung KV-2027-00001 abgeschlossen.')
    expect(rufe.filter((r) => r.methode === 'POST').map((r) => (r.inhalt as { version: number }).version)).toEqual([4, 5])
  })

  it('„Nur Zwischenprüfung“ steht nur zur Wahl, wenn das Prüfmittel so geplant ist', async () => {
    satzserver(() => undefined)
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Kalibrierung eintragen' }))
    fireEvent.click(document.getElementById('kv-weg') as HTMLElement)
    expect(await screen.findByRole('option', { name: 'Akkreditiertes Labor' })).toBeTruthy()
    expect(screen.queryByRole('option', { name: 'Nur Zwischenprüfung' })).toBeNull()
  })
})

describe('Liste (PM05) und Einstellungen (OPM1)', () => {
  it('Schalter filtert, Ankreuzen druckt die Etiketten', async () => {
    const rufe = server(() => ({ zeilen: [ZEILE, { ...ZEILE, nummer: 'PM-00002' }], treffer: 2, gesamt: 2, seite: 1, groesse: 50, aehnlich: false, zahlen: { Ueberfaellig: 3 } }))
    zeige(<PruefmittellistePage onOpen={vi.fn()} />, [SEHEN])
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Alle dieser Seite auswählen' }))
    expect(screen.queryByRole('link', { name: 'Prüfmittel anlegen' })).toBeNull()
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Prüfmittel PM-00001 auswählen' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Prüfmittel PM-00002 auswählen' }))
    expect(document.querySelector('a[href*="etiketten.pdf"]')?.getAttribute('href')).toMatch(/nummern=PM-0000\d/)
    fireEvent.click(screen.getByRole('button', { name: /^Überfällig/ }))
    await waitFor(() => expect(rufe.at(-1)?.url).toContain('zustand=Ueberfaellig'))
  })

  it('legt einen Typ mit eigenem Schlüssel an', async () => {
    const rufe = server(() => [])
    zeige(<PruefmitteleinstellungPage />, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Typ hinzufügen' }))
    tippe('opm-t-bezeichnung', 'Prüfstift ⌀ groß')
    tippe('opm-t-messgroesse', 'Durchmesser')
    fireEvent.click(screen.getAllByRole('button', { name: 'Sichern' }).at(-1) as HTMLElement)
    await waitFor(() => expect(rufe.find((r) => r.methode === 'PUT')).toMatchObject({ url: expect.stringMatching(/typen\/E_PRUEFSTIFT_GROSS$/) as string, inhalt: { version: 0, bezeichnung: 'Prüfstift ⌀ groß', intervallMonate: 12, messbereichVon: null } }))
  })
})

// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Freigabeansicht, Preisvergleich, Vereinbarung } from '../lib/preispflege'
import { mitRechten } from '../testdaten/ich'
import { VereinbarungPage } from './VereinbarungPage'

const json = (inhalt: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(inhalt), { status, headers: { 'Content-Type': 'application/json' } }))
const V: Vereinbarung = {
  id: 'v1', nummer: 'V-000007', kunde: '100001', kundenname: 'Demokunde', artikel: '40000009', index: null, artikelBezeichnung: 'Platte', waehrung: 'EUR', einheit: 'KG', preismenge: 1, stufen: [{ abMenge: 0, preis: 6.45 }],
  gueltigAb: '2027-04-01', gueltigBis: null, stand: 'WartetAufFreigabe', abgeloestDurch: null, beleg: 'Bestellung 4711', objekt: null, transaktion: null, bemerkung: 'Jahresmenge zugesagt', endegrund: null, erstelltVon: 'erfasser',
  geaendertAm: '2027-03-01T10:00:00Z', version: 3, freigabe: 'Wartet', freigabeVon: null, freigabeAm: null, rueckgabegrund: null, erstelltAm: '2027-03-01T10:00:00Z', geaendertVon: null,
}
const STUFE: Preisvergleich = { abMenge: 0, preis: 6.45, standard: 6.8, standardAm: '2027-04-01', standardAus: 'Preisliste 500000/1, Zeile 1', abweichungProzent: 5.147, ueberGrenze: true, unklar: null, bisher: 6.5, bisherWaehrung: 'EUR', bisherAus: 'Kundenblatt 500001/1, Zeile 1' }
const ANSICHT: Freigabeansicht = { vereinbarung: V, stufen: [STUFE], hinweis: 'Der Preis liegt unter der Grenze.', entscheiden: true, warumNicht: null, grenze: 5 }

let ansicht: Freigabeansicht
let gesendet: { url: string; methode: string; inhalt: unknown }[]
let antwort: () => Promise<Response>

beforeEach(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
  ansicht = ANSICHT
  gesendet = []
  antwort = () => json({ ...ANSICHT, entscheiden: false, vereinbarung: { ...V, stand: 'Kuenftig', freigabe: 'Erteilt', freigabeVon: 'leitung', freigabeAm: '2027-03-02T08:00:00Z', version: 4 } })
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    if (init?.method === 'POST' || init?.method === 'PUT') { gesendet.push({ url, methode: init.method, inhalt: JSON.parse(init.body as string) as unknown }); return antwort() }
    if (url.endsWith('/freigabe')) return json(ansicht)
    if (url.endsWith('/aenderungen')) return json([])
    return json({ zeilen: [ansicht.vereinbarung], treffer: 1, gesamt: 1, seite: 1, seitengroesse: 50 })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const zeige = (rechte: string[]) => render(mitRechten(['preise.liste.sehen', ...rechte], <VereinbarungPage nummer="V-000007" onOpen={() => undefined} />))

describe('Vereinbarung (VK19) mit Freigabe', () => {
  it('zeigt alles für die Entscheidung auf einer Seite und gibt mit der gesehenen Version frei', async () => {
    zeige(['preise.liste.freigeben'])
    const tabelle = within(await screen.findByRole('table', { name: /^Vergleich mit dem Standardpreis/ }))
    for (const text of [/6,80/, /6,45/, /5,2 % darunter/, /6,50/, /Kundenblatt 500001/]) expect(tabelle.getByText(text)).toBeTruthy()
    for (const text of [/100001 Demokunde/, /40000009/, 'Jahresmenge zugesagt', /erfasser/]) expect(screen.getByText(text)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Freigeben' }))
    expect(await screen.findByText('V-000007 freigegeben.')).toBeTruthy()
    expect(gesendet).toEqual([{ url: '/api/preise/vereinbarungen/v1/freigeben', methode: 'POST', inhalt: { version: 3 } }])
    await waitFor(() => expect(screen.getByText(/Freigegeben von leitung/)).toBeTruthy())
  })
  it('bietet dem Ersteller keine Entscheidung an und sagt warum', async () => {
    ansicht = { ...ANSICHT, entscheiden: false, warumNicht: 'Entscheiden muss jemand anderes.' }
    zeige(['preise.liste.freigeben', 'preise.vereinbarung.aendern'])
    expect(await screen.findByText('Entscheiden muss jemand anderes.')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Freigeben' })).toBeNull()
    expect(screen.getByRole('button', { name: 'Ändern …' })).toBeTruthy()
  })
  it('nennt einen Konflikt, wenn jemand sie inzwischen geändert hat', async () => {
    antwort = () => json({ title: 'Inzwischen geändert', detail: 'Neuer Stand.', status: 409 }, 409)
    zeige(['preise.liste.freigeben'])
    fireEvent.click(await screen.findByRole('button', { name: 'Freigeben' }))
    expect(await screen.findByText('Nicht freigegeben.')).toBeTruthy()
    expect(screen.getByText(/noch einmal ansehen/)).toBeTruthy()
  })
  it('zeigt im Bestand und innerhalb der Grenze nichts Zusätzliches', async () => {
    ansicht = { ...ANSICHT, entscheiden: false, hinweis: null, vereinbarung: { ...V, stand: 'Kuenftig', freigabe: 'Frei' } }
    zeige(['preise.liste.freigeben', 'preise.vereinbarung.aendern'])
    expect(await screen.findByRole('button', { name: 'Neuen Preis vereinbaren …' })).toBeTruthy()
    expect(screen.queryByRole('table', { name: /^Vergleich/ })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Ändern …' })).toBeNull()
  })
  it('ändert eine wartende mit ihrer Version und fragt vor dem Vorlegen', async () => {
    antwort = () => json({ befund: 'Angelegt', vereinbarung: { nummer: 'V-000007', wartetAufFreigabe: false }, hinweise: [], freigabehinweis: null })
    ansicht = { ...ANSICHT, entscheiden: false }
    zeige(['preise.vereinbarung.aendern'])
    fireEvent.click(await screen.findByRole('button', { name: 'Ändern …' }))
    const dialog = within(screen.getByRole('dialog', { name: 'V-000007 ändern' }))
    expect(dialog.getByLabelText<HTMLInputElement>(/^Nummer/).value).toBe('4711')
    fireEvent.change(dialog.getByLabelText('Preis Stufe 1'), { target: { value: '6,46' } })
    fireEvent.click(dialog.getByRole('button', { name: 'Sichern' }))
    expect(await screen.findByText('V-000007 geändert.')).toBeTruthy()
    expect(gesendet.map((g) => `${g.methode} ${g.url}`)).toEqual(['POST /api/preise/vereinbarungen/pruefen', 'PUT /api/preise/vereinbarungen/v1'])
    expect(gesendet[1]?.inhalt).toMatchObject({ version: 3, belegart: 'Bestellung', belegnummer: '4711', stufen: [{ abMenge: 0, preis: 6.46 }], bemerkung: 'Jahresmenge zugesagt' })
  })
})

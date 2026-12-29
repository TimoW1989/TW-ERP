// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Auftragszeile } from '../lib/fertigung'
import { GRUENDE } from '../testdaten/fertigung'
import { mitRechten } from '../testdaten/ich'
import { FertigungsauftraegePage } from './FertigungsauftraegePage'
import { FertigungseinstellungPage } from './FertigungseinstellungPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.location.hash = '' })
const SEHEN = 'fertigung.auftrag.sehen'

function server(antwort: (url: string, methode: string) => unknown) {
  const rufe: { url: string; methode: string; inhalt: unknown }[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const methode = init?.method ?? 'GET'
    rufe.push({ url, methode, inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) : null })
    return Promise.resolve(new Response(JSON.stringify(antwort(url, methode)), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  }))
  return rufe
}
const zeige = (kind: ReactNode, rechte: string[]) => render(<>{mitRechten(rechte, kind)}</>)
const zeile = (nummer: string, teil: Partial<Auftragszeile> = {}): Auftragszeile => ({
  nummer, version: 1, art: 'Lager', status: 'Angelegt', artikel: '50000001', index: 'A', bezeichnung: 'Lagerbuchse', menge: 100, gut: 0, endtermin: '2027-03-15', arbeitsgang: null, halt: [], kundenaenderung: false, pruefung: [], freigebbar: true, ...teil,
})

describe('Fertigungsaufträge (CO05)', () => {
  const zeilen = [zeile('4000001'), zeile('4000002'), zeile('4000003', { freigebbar: false, pruefung: [{ merkmal: 'Arbeitsplan', text: 'Der Arbeitsplan ist leer.', sperrt: true }] })]
  const liste = { zeilen, treffer: 3, gesamt: 3, seite: 1, groesse: 50, aehnlich: false, zahlen: { Angelegt: 3 } }

  it('gibt alle freigebbaren mit zwei Klicks frei; was sich nicht freigeben lässt, bleibt außen vor', async () => {
    const rufe = server((u) => (u.endsWith('/freigeben') ? { freigegeben: ['4000001'], abgelehnt: [{ nummer: '4000002', text: 'Index überholt.' }] } : liste))
    const fenster = { location: { href: '' }, close: vi.fn() }
    vi.stubGlobal('open', vi.fn(() => fenster))
    zeige(<FertigungsauftraegePage onOpen={vi.fn()} />, [SEHEN, 'fertigung.auftrag.freigeben'])
    expect(await screen.findByText('Der Arbeitsplan ist leer.')).toBeTruthy()
    fireEvent.click(screen.getByRole('checkbox', { name: 'Alle freigebbaren auswählen' }))
    fireEvent.click(screen.getByRole('button', { name: '2 freigeben und Karten drucken' }))
    await screen.findByText('Fertigungsauftrag 4000001 freigegeben.')
    expect(screen.getByText('4000002: Index überholt.')).toBeTruthy()
    expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toEqual({ auftraege: [{ nummer: '4000001', version: 1 }, { nummer: '4000002', version: 1 }] })
    expect(fenster.location.href).toMatch(/karten\.pdf\?nummern=4000001$/)
  })

  it('ohne das Recht gibt es nichts zu wählen; Erledigtes findet der eigene Schalter', async () => {
    const rufe = server(() => liste)
    zeige(<FertigungsauftraegePage onOpen={vi.fn()} />, [SEHEN])
    await screen.findByText('4000001')
    expect(screen.queryByRole('checkbox')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Abgeschlossen' }))
    await waitFor(() => expect(rufe.at(-1)?.url).toContain('status=Abgeschlossen'))
  })
})

describe('Fertigung einstellen (OCO1)', () => {
  const einstellung = { version: 2, gruppen: [{ gruppe: '2100', arbeitsplaetze: ['2101'], nurFertig: false, mitPerson: false }] }

  it('sichert die Betriebsart je Gruppe und legt einen Grund mit eigenem Schlüssel an', async () => {
    const rufe = server((u) => (u.includes('/gruende') ? GRUENDE : einstellung))
    zeige(<FertigungseinstellungPage />, [SEHEN, 'fertigung.einstellung.aendern'])
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Nur „Fertig“ melden, Gruppe 2100' }))
    fireEvent.click(screen.getByRole('button', { name: 'Sichern' }))
    await screen.findByText('Einstellungen gesichert.')
    expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toEqual({ version: 2, nurFertig: ['2100'], mitPerson: [] })
    fireEvent.change(screen.getByLabelText('Neuer Grund'), { target: { value: 'Späne in der Bohrung' } })
    fireEvent.click(screen.getByRole('button', { name: 'Hinzufügen' }))
    await screen.findByText('„Späne in der Bohrung“ steht jetzt zur Wahl.')
    const neu = rufe.filter((r) => r.methode === 'PUT').at(-1)
    expect(neu?.url).toMatch(/\/gruende\/E_SPAENE_IN_DER_BOHRUNG$/)
    expect(neu?.inhalt).toEqual({ version: 0, art: 'Ausschuss', bezeichnung: 'Späne in der Bohrung', gesperrt: false })
  })

  it('nur Lesen: keine Eingabe', async () => {
    server((u) => (u.includes('/gruende') ? GRUENDE : einstellung))
    zeige(<FertigungseinstellungPage />, [SEHEN])
    expect((await screen.findByRole('checkbox', { name: 'Name erfassen, Gruppe 2100' })).hasAttribute('disabled')).toBe(true)
    expect(screen.queryByRole('button')).toBeNull()
  })
})

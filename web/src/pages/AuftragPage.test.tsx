// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { auftrag, auftragsposition, einteilung } from '../testdaten/auftrag'
import { hatUngesichertes } from '../lib/ungesichert'
import { mitRechten } from '../testdaten/ich'
import { AuftraegePage } from './AuftraegePage'
import { AuftragAnlegenPage } from './AuftragAnlegenPage'
import { AuftragPage } from './AuftragPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.location.hash = '' })

const SEHEN = 'auftrag.auftrag.sehen'
const VERTRIEB = [SEHEN, 'auftrag.preis.sehen', 'auftrag.auftrag.anlegen', 'auftrag.auftrag.aendern', 'auftrag.preis.aendern', 'auftrag.auftrag.bestaetigen', 'partner.ansprechpartner.sehen']
const AV = [SEHEN, 'auftrag.termin.zusagen']
interface Ruf { url: string; methode: string; inhalt: Record<string, unknown> | null }
function server(antwort: (r: Ruf) => unknown, status = 200) {
  const rufe: Ruf[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const r = { url, methode: init?.method ?? 'GET', inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) as Record<string, unknown> : null }
    rufe.push(r)
    return Promise.resolve(new Response(JSON.stringify(antwort(r) ?? []), { status, headers: { 'Content-Type': 'application/json' } }))
  }))
  return rufe
}
const zeige = (kind: ReactNode, rechte: string[]) => render(<>{mitRechten(rechte, kind)}</>)
const nichts = () => undefined
const betont = () => [...document.querySelectorAll('.tw-btn-emphasized')].map((b) => (b.firstChild?.textContent ?? '').trim())
const stammOder = (a: unknown) => (r: Ruf) => r.url.endsWith('/stamm') ? { einheiten: [{ kennung: 'STK', text: 'Stk', nachkommastellen: 0 }] } : /auftraege\/3000001$/.test(r.url) ? a : undefined

describe('Auftrag (VA02)', () => {
  it('AV: ein Klick sagt alle vorgeschlagenen Termine zu, Preise sieht sie nicht', async () => {
    const ohnePreise = auftrag({ netto: undefined, positionen: [auftragsposition({ preis: undefined, wert: undefined, herkunft: undefined })] })
    const rufe = server((r) => r.url.endsWith('/termine') ? auftrag({ version: 4, offen: [], wartetAuf: 'Vertrieb', positionen: [auftragsposition({ einteilung: einteilung({ bestaetigterTermin: '2099-03-26' }) })] }) : stammOder(ohnePreise)(r))
    zeige(<AuftragPage nummer="3000001" onOpen={nichts} />, AV)
    const knopf = await screen.findByRole('button', { name: 'Termine wie vorgeschlagen zusagen' })
    expect(betont()).toEqual(['Termine wie vorgeschlagen zusagen'])
    expect(screen.queryByText(/^Preis/)).toBeNull()
    expect(screen.queryByRole('button', { name: /^Bestätigen/ })).toBeNull()
    fireEvent.click(knopf)
    await screen.findByText('Termin zugesagt.')
    expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toEqual({ zusagen: [{ position: 10, version: 3, termin: '2099-03-26', materialeingang: null, grund: null }] })
  })

  it('betont ist nur, was als Nächstes dran ist: erst die Termine, dann die Freigabe', async () => {
    const rechte = [...AV, ...VERTRIEB]
    server(stammOder(auftrag({ freigabepflichtig: true, darfFreigeben: true, wartetAuf: 'Arbeitsvorbereitung' })))
    zeige(<AuftragPage nummer="3000001" onOpen={nichts} />, rechte)
    await screen.findByRole('button', { name: 'Freigeben' })
    expect(betont()).toEqual(['Termine wie vorgeschlagen zusagen'])
    cleanup()
    server(stammOder(auftrag({ freigabepflichtig: true, darfFreigeben: true, wartetAuf: 'Freigabe' })))
    zeige(<AuftragPage nummer="3000001" onOpen={nichts} />, rechte)
    await screen.findByRole('button', { name: 'Freigeben' })
    expect(betont()).toEqual(['Freigeben'])
  })

  it('Vertrieb: „Bestätigen“ mit offenen Punkten schickt nichts und nennt sie', async () => {
    const rufe = server(stammOder(auftrag()))
    zeige(<AuftragPage nummer="3000001" onOpen={nichts} />, VERTRIEB)
    fireEvent.click(await screen.findByRole('button', { name: /^Bestätigen/ }))
    await screen.findByText('Noch nicht bestätigt.')
    expect(rufe.some((r) => r.url.endsWith('/bestaetigen'))).toBe(false)
  })

  it('„Bestätigen“ auf einer alten Seite nennt, was jetzt offen ist, auch wenn es gleich viele Punkte sind', async () => {
    const punkt = (text: string) => auftrag({ version: 3, offen: [{ bei: 'Vertrieb', text, position: 10, feld: null, sprungziel: null }] })
    let geladen = 0
    server((r) => r.methode === 'GET' && /auftraege\/3000001$/.test(r.url) ? punkt(++geladen === 1 ? 'Der Artikel fehlt.' : 'Der Werkstoff fehlt.') : stammOder(punkt(''))(r))
    zeige(<AuftragPage nummer="3000001" onOpen={nichts} />, VERTRIEB)
    fireEvent.click(await screen.findByRole('button', { name: /^Bestätigen/ }))
    await screen.findByText('Noch nicht bestätigt.')
    expect(screen.getAllByText(/Der Werkstoff fehlt\./).length).toBeGreaterThan(0)
    expect(screen.queryByText(/Der Artikel fehlt\./)).toBeNull()
  })

  it('ohne Hinweis bestätigt ein Klick; danach ist nichts mehr zu ändern', async () => {
    const fertig = auftrag({ offen: [], wartetAuf: 'Vertrieb' })
    server((r) => r.url.endsWith('/bestaetigen') ? { ...fertig, status: 'Bestaetigt', version: 4 } : stammOder(fertig)(r))
    zeige(<AuftragPage nummer="3000001" onOpen={nichts} />, VERTRIEB)
    fireEvent.click(await screen.findByRole('button', { name: /^Bestätigen/ }))
    await screen.findByText('Auftrag 3000001 bestätigt.')
    expect(screen.queryByRole('button', { name: /^Sichern/ })).toBeNull()
    expect(screen.queryByLabelText('Bestellnummer')).toBeNull()
  })

  it('zweimal dieselbe Bestellnummer fragt gleich nach dem Grund', async () => {
    server((r) => r.url.includes('/bestellnummer') ? [{ auftrag: '3000000', bestelldatum: '2027-01-02', status: 'Bestaetigt' }] : stammOder(auftrag())(r))
    zeige(<AuftragPage nummer="3000001" onOpen={nichts} />, VERTRIEB)
    expect(await screen.findByLabelText(/^Grund für die zweite Bestellung/)).toBeTruthy()
    expect(screen.getByText('B-1 steht schon im Auftrag 3000000 vom 02.01.2027')).toBeTruthy()
  })

  it('neuer Auftrag: Formular mit einer leeren Artikelzeile, „Anlegen“ schickt die Eingabe', async () => {
    const leer = auftrag({ nummer: '', version: 0, bestellnummer: null, positionen: [], offen: [], netto: null })
    const rufe = server((r) => r.url.endsWith('/rechnen') ? leer : r.url.endsWith('/auftraege') && r.methode === 'POST' ? auftrag() : r.url.endsWith('/stamm') ? { einheiten: [], endungen: ['pdf'], arten: [] } : undefined)
    const onOpen = vi.fn()
    zeige(<AuftragPage partner="100001" onOpen={onOpen} />, VERTRIEB)
    fireEvent.change(await screen.findByLabelText(/^Bestellnummer/), { target: { value: 'B-9' } })
    fireEvent.change(screen.getByLabelText('Artikel, neue Position 1'), { target: { value: '50000001' } })
    fireEvent.change(screen.getByLabelText('Menge, neue Position 1'), { target: { value: '60' } })
    fireEvent.click(screen.getByRole('button', { name: /^Anlegen Strg|^Anlegen$/ }))
    await waitFor(() => expect(onOpen).toHaveBeenCalledWith({ page: 'auftrag', nummer: '3000001' }))
    const inhalt = rufe.find((r) => r.methode === 'POST' && r.url.endsWith('/auftraege'))?.inhalt
    expect(inhalt).toMatchObject({ partner: '100001', bestellnummer: 'B-9', positionen: [{ artikel: '50000001', menge: 60 }] })
  })

  it('neuer Auftrag: Auch eine nur angehängte Bestellung gilt als ungesichert', async () => {
    const leer = auftrag({ nummer: '', version: 0, bestellnummer: null, positionen: [], offen: [], netto: null })
    server((r) => r.url.endsWith('/rechnen') ? leer : r.url.endsWith('/stamm') ? { einheiten: [], endungen: ['pdf'], arten: [] } : undefined)
    zeige(<AuftragPage partner="100001" onOpen={nichts} />, VERTRIEB)
    await screen.findByLabelText(/^Bestellnummer/)
    expect(hatUngesichertes()).toBe(false)
    await waitFor(() => { fireEvent.change(screen.getByTestId('vo-datei-dateien'), { target: { files: [new File(['x'], 'bestellung.pdf', { type: 'application/pdf' })] } }); expect(screen.getByText('bestellung.pdf')).toBeTruthy() })
    expect(hatUngesichertes()).toBe(true)
    fireEvent.click(screen.getAllByRole('button', { name: 'bestellung.pdf doch nicht ablegen' })[0]!)
    await waitFor(() => expect(hatUngesichertes()).toBe(false))
  })
})

describe('Aufträge (VA05) und Anlegen (VA01)', () => {
  const seite = { zeilen: [], treffer: 0, gesamt: 0, seite: 1, groesse: 50 }
  it('die Arbeitsvorbereitung beginnt mit dem, was auf sie wartet, der Vertrieb mit allem', async () => {
    const rufe = server(() => seite)
    zeige(<AuftraegePage onOpen={nichts} />, AV)
    await waitFor(() => expect(rufe.find((r) => r.url.includes('/auftraege'))?.url).toContain('wartetAuf=Arbeitsvorbereitung'))
    expect(screen.queryByText('Netto')).toBeNull()
    cleanup()
    rufe.length = 0
    zeige(<AuftraegePage onOpen={nichts} />, VERTRIEB)
    await waitFor(() => expect(rufe[0]?.url).toBeTruthy())
    expect(rufe[0]?.url).not.toContain('wartetAuf')
    expect(screen.getByText('Netto')).toBeTruthy()
  })
  it('eine Suche findet auch, was nicht auf die Arbeitsvorbereitung wartet, und sagt es; zurücksetzen lässt das Suchwort stehen', async () => {
    const rufe = server(() => ({ ...seite, gesamt: 3 }))
    zeige(<AuftraegePage onOpen={nichts} />, AV)
    const letzter = () => rufe.filter((r) => r.url.includes('/auftraege?')).at(-1)?.url ?? ''
    await waitFor(() => expect(letzter()).toContain('wartetAuf=Arbeitsvorbereitung'))
    expect(await screen.findByText('0 von 3 Aufträgen')).toBeTruthy()
    const suche = screen.getByPlaceholderText<HTMLInputElement>('Auftrag, Bestellung, Kunde oder Teil')
    fireEvent.change(suche, { target: { value: '4500-77' } })
    await waitFor(() => expect(letzter()).toContain('4500-77'))
    expect(letzter()).not.toContain('wartetAuf')
    expect(screen.getByText(/^Gesucht wird in allen laufenden Aufträgen, nicht nur in denen, die auf die Arbeitsvorbereitung warten\./)).toBeTruthy()
    // Wer es enger will, sagt es; danach gilt der Filter auch für die Suche.
    fireEvent.click(screen.getByRole('button', { name: 'Nur diese durchsuchen' }))
    await waitFor(() => expect(letzter()).toContain('wartetAuf=Arbeitsvorbereitung'))
    expect(letzter()).toContain('4500-77')
    expect(screen.queryByText(/^Gesucht wird in allen/)).toBeNull()
    fireEvent.click(await screen.findByRole('button', { name: 'Filter zurücksetzen' }))
    await waitFor(() => expect(letzter()).not.toContain('wartetAuf'))
    expect(letzter()).toContain('4500-77')
    expect(suche.value).toBe('4500-77')
  })
  it('ein Klick am angenommenen Angebot legt an', async () => {
    const rufe = server((r) => r.url.endsWith('/angebote') ? [{ nummer: '2000001', version: 1, partner: '100001', kunde: 'Demokunde', bestellnummer: 'B-7', bestelldatum: '2027-01-04' }] : r.methode === 'POST' ? auftrag() : undefined)
    const onOpen = vi.fn()
    zeige(<AuftragAnlegenPage onOpen={onOpen} />, VERTRIEB)
    fireEvent.click(await screen.findByRole('button', { name: 'Auftrag anlegen zu Angebot 2000001' }))
    await waitFor(() => expect(onOpen).toHaveBeenCalledWith({ page: 'auftrag', nummer: '3000001' }))
    expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toEqual({ angebot: '2000001', doppelgrund: null })
  })
})

// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { aenderungText, altpreisText, type Kopieposition, type Kopievorschau, type Kopierwunsch } from '../../lib/angebot'
import { mitRechten } from '../../testdaten/ich'
import { Kopierdialog } from './Kopierdialog'

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const position = (nummer: number, mehr: Partial<Kopieposition> = {}): Kopieposition => ({
  nummer, art: 'Kalkulation', bezeichnung: `Teil ${nummer}`, artikel: '40000001', index: 'A', zeichnungsnummer: null, uebernehmen: true, grund: null, teil: null, hinweise: [],
  mengen: [{ menge: 10, einheitText: 'Stk', altpreis: 66.77, altpreiseinheit: 10, preis: 79.91, preiseinheit: 10, aenderung: 19.7, handpreis: '3 % Nachlass', hinweis: null }], ...mehr,
})
const vorschau = (mehr: Partial<Kopievorschau> = {}): Kopievorschau => ({
  version: 7, schluessel: 'k1', art: 'Alles', offeneMoeglich: true, partner: '100001', kunde: 'Demokunde', gleicherKunde: true, sprache: 'de', waehrung: 'EUR', altwaehrung: 'EUR', gueltigBis: '2027-02-10', handpreise: 1, darfHandpreise: true, sperre: null, hinweise: ['Bleibt offen.'],
  positionen: [position(10), position(20, { art: 'Einmalkosten', bezeichnung: 'Vorrichtung', teil: 10 }), position(30)], ...mehr,
})
type Anfrage = Kopierwunsch & { version?: number; schluessel?: string }
/** Jede Vorschau bekommt einen neuen Schlüssel, wie am Server. */
function server(v: Partial<Kopievorschau> = {}, anlegen: () => Response = () => new Response(JSON.stringify({ nummer: '2000009', versionsnummer: 1 }), { status: 201, headers: { 'Content-Type': 'application/json' } })) {
  const s = { vorschauen: [] as Anfrage[], angelegt: [] as Anfrage[] }
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const e = init?.body ? (JSON.parse(String(init.body)) as Anfrage) : null
    if (e && url.endsWith('/kopie/vorschau')) { s.vorschauen.push(e); return Promise.resolve(new Response(JSON.stringify(vorschau({ schluessel: `k${s.vorschauen.length}`, art: e.art ?? 'Alles', ...v })), { headers: { 'Content-Type': 'application/json' } })) }
    if (e && url.endsWith('/kopie')) { s.angelegt.push(e); return Promise.resolve(anlegen()) }
    return Promise.resolve(new Response(JSON.stringify({ zeilen: [], treffer: 0 }), { headers: { 'Content-Type': 'application/json' } }))
  }))
  return s
}
const zeige = (fertig = vi.fn()) => { render(<>{mitRechten([], <Kopierdialog a={{ id: 'a1', nummer: '2000001', versionsnummer: 2, kunde: 'Demokunde' }} art={null} onAbbruch={() => undefined} onFertig={fertig} />)}</>); return fertig }
const knopf = () => screen.getByRole('button', { name: 'Entwurf anlegen' })
const bereit = () => waitFor(() => expect(knopf().getAttribute('aria-disabled')).toBeNull())

describe('Kopierdialog', () => {
  it('zeigt alten und neuen Preis und legt mit einem Klick an; ein zweiter zählt nicht', async () => {
    const s = server()
    const fertig = zeige()
    expect(knopf().getAttribute('aria-disabled')).toBe('true')
    await bereit()
    const text = document.body.textContent.replace(/\u00a0/g, ' ')
    expect(text).toContain('66,77 € je 10')
    expect(text).toContain('79,91 € je 10')
    expect(text).toContain('+19,7 %')
    expect(text).toContain('3 Positionen kommen mit; gültig bis 10.02.2027.')
    fireEvent.click(knopf())
    fireEvent.click(knopf())
    await waitFor(() => expect(fertig).toHaveBeenCalledWith({ page: 'angebot', nummer: '2000009', version: 1 }))
    expect(s.angelegt).toHaveLength(1)
    expect(s.angelegt[0]).toMatchObject({ art: 'Alles', positionen: [10, 20, 30], handpreise: false, version: 7, schluessel: 'k1' })
  })

  it('Einmalkosten gehen mit ihrem Teil, die neue Auswahl holt die Vorschau neu und behält den Schlüssel', async () => {
    const s = server()
    zeige()
    await bereit()
    fireEvent.click(screen.getByLabelText('Position 10 übernehmen, Teil 10'))
    const einmal = screen.getByLabelText<HTMLInputElement>('Position 20 übernehmen, Vorrichtung')
    expect([einmal.checked, einmal.disabled]).toEqual([false, true])
    expect(knopf().getAttribute('aria-disabled')).toBe('true')
    await bereit()
    fireEvent.click(screen.getByLabelText(/^Nachlässe und Preise von Hand übernehmen/))
    await bereit()
    fireEvent.click(knopf())
    await waitFor(() => expect(s.angelegt).toHaveLength(1))
    expect(s.angelegt[0]).toMatchObject({ handpreise: true, schluessel: 'k1' })
    expect(s.angelegt[0]?.positionen).not.toContain(10)
    expect(s.vorschauen.length).toBeGreaterThan(1)
  })

  it('gesperrter Kunde und fehlendes Recht: Grund sichtbar, kein Anlegen', async () => {
    const s = server({ sperre: 'Kunde ist gesperrt.', darfHandpreise: false })
    zeige()
    expect(await screen.findByText('Kunde ist gesperrt.')).toBeTruthy()
    expect(screen.getByLabelText<HTMLInputElement>(/dafür fehlt Ihnen das Recht$/).disabled).toBe(true)
    fireEvent.click(knopf())
    expect(s.angelegt).toHaveLength(0)
  })

  it('nach einem Fehler steht die Meldung da und der Knopf geht wieder', async () => {
    const s = server({}, () => new Response(JSON.stringify({ title: 'Konflikt', status: 409, detail: 'Inzwischen geändert.' }), { status: 409, headers: { 'Content-Type': 'application/problem+json' } }))
    zeige()
    await bereit()
    fireEvent.click(knopf())
    expect(await screen.findByText('Nicht angelegt.')).toBeTruthy()
    await bereit()
    expect(s.angelegt).toHaveLength(1)
  })
})

describe('Alter Preis', () => {
  it('nennt Menge, Preis und Änderung; Preiseinheit nur, wenn sie anders ist', () => {
    const glatt = (t: string) => t.replace(/\u00a0/g, ' ')
    const z = { menge: 50, einheitText: 'Stk', preiseinheit: 10, altpreis: { preis: 34.16, preiseinheit: 10, waehrung: 'EUR', aenderung: 41.6 } }
    expect(glatt(altpreisText(z))).toBe('50 Stk 34,16 € je 10 (+41,6 %)')
    expect(glatt(altpreisText({ ...z, preiseinheit: 1 }))).toBe('50 Stk 34,16 € je 10 (+41,6 %)')
    expect(glatt(altpreisText({ ...z, altpreis: { ...z.altpreis, aenderung: null } }))).toBe('50 Stk 34,16 € je 10')
    expect(glatt(altpreisText({ ...z, preiseinheit: 1, altpreis: { ...z.altpreis, preiseinheit: 1, aenderung: null } }))).toBe('50 Stk 34,16 €')
    expect(altpreisText({ ...z, altpreis: null })).toBe('')
    expect([aenderungText(0), glatt(aenderungText(-3.1)), aenderungText(null)]).toEqual(['gleich', '−3,1 %', ''])
  })
})

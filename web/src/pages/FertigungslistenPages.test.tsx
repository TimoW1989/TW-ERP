// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { addDays, isoDate } from '../lib/datum'
import type { Auftragszeile, Fehlzeile } from '../lib/fertigung'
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
  nummer, version: 1, art: 'Lager', status: 'Angelegt', artikel: '50000001', index: 'A', bezeichnung: 'Lagerbuchse', menge: 100, gut: 0, endtermin: '2027-03-15', ueberfaellig: false, arbeitsgang: null, halt: [], kundenaenderung: false, pruefung: [], freigebbar: true, ...teil,
})

describe('Fertigungsaufträge (CO05)', () => {
  const zeilen = [zeile('4000001'), zeile('4000002'), zeile('4000003', { freigebbar: false, pruefung: [{ merkmal: 'Arbeitsplan', text: 'Der Arbeitsplan ist leer.', sperrt: true }] })]
  const liste = { zeilen, treffer: 3, gesamt: 3, seite: 1, groesse: 50, aehnlich: false, zahlen: { Angelegt: 3 }, ohneChargeBis: null as string | null }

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

  it('nennt die laufende Frist zum Melden ohne Charge, was vorher zu tun ist und wo sie sich ändern lässt', async () => {
    const tag = (n: number) => addDays(isoDate(new Date()), n)
    server(() => ({ ...liste, ohneChargeBis: tag(90) }))
    zeige(<FertigungsauftraegePage onOpen={vi.fn()} />, [SEHEN, 'fertigung.einstellung.aendern'])
    expect((await screen.findByText(/Melden ohne Charge geht noch bis/)).textContent).toMatch(/noch 90 Tage/)
    expect(screen.getByText(/jedes chargenpflichtige Material in/)).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Frist ändern' }).getAttribute('href')).toBe('#/fertigung-einstellen')
    cleanup()
    server(() => ({ ...liste, ohneChargeBis: tag(0) }))
    zeige(<FertigungsauftraegePage onOpen={vi.fn()} />, [SEHEN])
    expect((await screen.findByText(/letzter Tag/)).closest('.tw-message')?.className).toContain('tw-message-warning')
    expect(screen.queryByRole('link', { name: 'Frist ändern' })).toBeNull()
    cleanup()
    server(() => liste)
    zeige(<FertigungsauftraegePage onOpen={vi.fn()} />, [SEHEN])
    await screen.findByText('4000001')
    expect(screen.queryByText(/Melden ohne Charge/)).toBeNull()
  })

  it('was der Server überfällig nennt, steht mit dem Wort da; der Schalter zeigt nur das', async () => {
    const rufe = server(() => ({ ...liste, zeilen: [zeile('4000001', { ueberfaellig: true }), zeile('4000002')], zahlen: { Angelegt: 3, Ueberfaellig: 1 } }))
    zeige(<FertigungsauftraegePage onOpen={vi.fn()} />, [SEHEN])
    const wort = await screen.findByText('überfällig')
    expect(wort.className).toContain('tw-dringend')
    expect(wort.closest('tr')?.textContent).toContain('4000001')
    fireEvent.click(screen.getByRole('button', { name: 'Überfällig 1' }))
    await waitFor(() => expect(rufe.at(-1)?.url).toContain('wartetAuf=Ueberfaellig'))
    expect(rufe.at(-1)?.url).not.toContain('status=')
    fireEvent.click(screen.getByRole('button', { name: 'Überfällig 1' }))
    await waitFor(() => expect(rufe.at(-1)?.url).not.toContain('wartetAuf'))
  })

  it('zeigt während des Ladens keine Nullen: Eine 0 hieße, es gebe nichts zu tun', async () => {
    let fertig = (_: Response) => undefined as void
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>((r) => { fertig = r })))
    zeige(<FertigungsauftraegePage onOpen={vi.fn()} />, [SEHEN])
    const zahlen = () => Array.from(document.querySelectorAll('.tw-fa-zahl'), (x) => x.textContent?.trim())
    expect(zahlen().length).toBeGreaterThan(3)
    expect(zahlen().every((z) => z === '')).toBe(true)
    expect(document.body.textContent).not.toMatch(/\b0\b/)
    await waitFor(() => expect(fetch).toHaveBeenCalled())
    fertig(new Response(JSON.stringify(liste), { status: 200, headers: { 'Content-Type': 'application/json' } }))
    // Geladen ist eine 0 wieder eine Aussage.
    await waitFor(() => expect([...new Set(zahlen())].sort()).toEqual(['0', '3']))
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

describe('Kundenaufträge ohne Fertigungsauftrag (CO05)', () => {
  const fehlt = (auftrag: string, teil: Partial<Fehlzeile> = {}): Fehlzeile => ({ auftrag, auftragsposition: 10, kunde: 'Demokunde 10001', artikel: '50000001', index: 'A', bezeichnung: 'Lagerbuchse', menge: 100, rest: 60, einheit: 'STK', termin: '2027-01-08', halt: false, frei: false, ausgeblendetVon: null, ausgeblendetAm: null, abweichung: 0, fertigungsauftraege: [], ...teil })
  const seite = (zeilen: Fehlzeile[], teil: object = {}) => ({ zeilen, treffer: zeilen.length, gesamt: zeilen.length, seite: 1, groesse: 100, offen: zeilen.length, frei: 0, ausgeblendet: 0, abweichend: 0, ...teil })
  const AV = [SEHEN, 'fertigung.kunde.sehen', 'fertigung.auftrag.anlegen', 'auftrag.auftrag.sehen']
  const oeffne = (rechte: string[]) => { window.location.hash = '#/fertigungsauftraege?ansicht=ohne'; zeige(<FertigungsauftraegePage onOpen={vi.fn()} />, rechte) }

  it('legt die gewählten mit zwei Klicks an und nennt je Position Nummer oder Grund; ein Doppelklick schickt einmal', async () => {
    const rufe = server((u) => (u.endsWith('/anlegen') ? { positionen: [{ auftrag: '3000001', auftragsposition: 10, angelegt: ['4000011'], grund: null, angerechnet: [{ nummer: '4000007', menge: 60 }] }, { auftrag: '3000002', auftragsposition: 10, angelegt: [], grund: 'Es gibt keinen Arbeitsplan.' }] } : seite([fehlt('3000001'), fehlt('3000002', { termin: null, halt: true })])))
    oeffne(AV)
    expect(await screen.findByText('von 100', { exact: false, selector: 'tr:first-child .tw-caption' })).toBeTruthy()
    expect(screen.getByText('Halt')).toBeTruthy()
    fireEvent.click(screen.getByRole('checkbox', { name: 'Alle auf dieser Seite auswählen' }))
    const knopf = screen.getByRole('button', { name: 'Fertigungsaufträge anlegen (2)' })
    fireEvent.click(knopf)
    fireEvent.click(knopf)
    await screen.findByText('1 Fertigungsauftrag angelegt. 1 Position nicht.')
    expect(screen.getByText('3000002/10 Lagerbuchse: Es gibt keinen Arbeitsplan.')).toBeTruthy()
    expect(screen.getByRole('link', { name: '4000011' }).getAttribute('href')).toBe('#/fertigungsauftraege/4000011')
    expect(screen.getByText(/60 Stück deckt schon 4000007/)).toBeTruthy()
    const gesendet = rufe.filter((r) => r.methode === 'POST')
    expect(gesendet.map((r) => r.inhalt)).toEqual([{ positionen: [{ auftrag: '3000001', auftragsposition: 10 }, { auftrag: '3000002', auftragsposition: 10 }] }])
    // Danach ist neu geladen und nichts mehr gewählt.
    await waitFor(() => expect(rufe.at(-1)?.methode).toBe('GET'))
    expect(screen.getByRole('button', { name: 'Fertigungsaufträge anlegen' }).hasAttribute('disabled')).toBe(true)
  })

  it('blendet aus und nimmt es mit einem Klick zurück', async () => {
    const rufe = server((_, m) => (m === 'POST' ? {} : seite([fehlt('3000001')])))
    oeffne(AV)
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Position 3000001/10 auswählen' }))
    fireEvent.click(screen.getByRole('button', { name: 'Kein Fertigungsauftrag nötig' }))
    await screen.findByText('1 Position ausgeblendet.')
    fireEvent.click(screen.getByRole('button', { name: 'Rückgängig' }))
    await screen.findByText('1 Position wieder in der Liste.')
    expect(rufe.filter((r) => r.methode === 'POST').map((r) => r.url.split('/').at(-1))).toEqual(['ausblenden', 'einblenden'])
  })

  it('freie Teile stehen für sich und fragen, ob sie zugekauft werden', async () => {
    const rufe = server((u) => (u.includes('frei=true') ? seite([fehlt('3000001', { bezeichnung: 'Frachtkiste', artikel: null, index: null, frei: true })], { offen: 2, frei: 1 }) : seite([fehlt('3000002')], { offen: 2, frei: 1 })))
    oeffne(AV)
    await screen.findByText('Lagerbuchse')
    expect(screen.queryByText('Gefertigt oder zugekauft?')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Freie Teile 1' }))
    expect(await screen.findByText('Frachtkiste')).toBeTruthy()
    expect(screen.getByText('Gefertigt oder zugekauft?')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Fehlt 2' }))
    expect(await screen.findByText('Lagerbuchse')).toBeTruthy()
    expect(rufe.at(-1)?.url).not.toContain('frei')
  })

  it('abweichende Mengen stehen für sich, mit ihren Fertigungsaufträgen und ohne Auswahl', async () => {
    const rufe = server((u) => (u.includes('abweichend=true') ? seite([fehlt('3000001', { rest: 0, abweichung: 15, fertigungsauftraege: ['4000001', '4000002'] })], { offen: 0, abweichend: 1 }) : seite([], { abweichend: 1 })))
    oeffne(AV)
    fireEvent.click(await screen.findByRole('button', { name: 'Menge weicht ab 1' }))
    expect(await screen.findByText(/^15 St mehr eingeplant als bestellt/)).toBeTruthy()
    expect(screen.getByRole('link', { name: '4000002' }).getAttribute('href')).toBe('#/fertigungsauftraege/4000002')
    expect(screen.queryByRole('checkbox')).toBeNull()
    expect(rufe.at(-1)?.url).toContain('abweichend=true')
  })

  it('Ausgeblendete stehen mit Name und Zeitpunkt da', async () => {
    const rufe = server((u) => (u.includes('ausgeblendet=true') ? seite([fehlt('3000001', { ausgeblendetVon: 'Demo AV', ausgeblendetAm: '2027-01-05T09:30:00Z' })], { offen: 0, ausgeblendet: 1 }) : seite([], { ausgeblendet: 1 })))
    oeffne(AV)
    expect(await screen.findByText('Zu keiner offenen Position fehlt ein Fertigungsauftrag. Hier ist nichts zu tun.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Ausgeblendet 1' }))
    expect(await screen.findByText('Demo AV')).toBeTruthy()
    expect(screen.getByText(/05\.01\.27/)).toBeTruthy()
    expect(rufe.at(-1)?.url).toContain('ausgeblendet=true')
  })

  it('ohne Recht auf den Kunden: weder Kundenauftrag noch Auswahl', async () => {
    server(() => seite([{ ...fehlt('x'), auftrag: undefined, auftragsposition: undefined, kunde: undefined }]))
    oeffne([SEHEN])
    expect(await screen.findByText('Lagerbuchse')).toBeTruthy()
    expect(screen.queryByRole('checkbox')).toBeNull()
    expect(screen.queryByRole('columnheader', { name: 'Kundenauftrag' })).toBeNull()
    expect(screen.queryByRole('button', { name: /anlegen|nötig/ })).toBeNull()
  })
})

describe('Fertigung einstellen (OCO1)', () => {
  const einstellung = { version: 2, ohneChargeBis: null, gruppen: [{ gruppe: '2100', arbeitsplaetze: ['2101'], nurFertig: false, mitPerson: false }] }

  it('sichert die Betriebsart je Gruppe und legt einen Grund mit eigenem Schlüssel an', async () => {
    const rufe = server((u) => (u.includes('/gruende') ? GRUENDE : einstellung))
    zeige(<FertigungseinstellungPage />, [SEHEN, 'fertigung.einstellung.aendern'])
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Nur „Fertig“ melden, Gruppe 2100' }))
    fireEvent.click(screen.getByRole('button', { name: 'Sichern' }))
    await screen.findByText('Einstellungen gesichert.')
    expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toEqual({ version: 2, nurFertig: ['2100'], mitPerson: [], ohneChargeBis: null })
    fireEvent.change(screen.getByLabelText('Neuer Grund'), { target: { value: 'Späne in der Bohrung' } })
    fireEvent.click(screen.getByRole('button', { name: 'Hinzufügen' }))
    await screen.findByText('„Späne in der Bohrung“ steht jetzt zur Wahl.')
    const neu = rufe.filter((r) => r.methode === 'PUT').at(-1)
    expect(neu?.url).toMatch(/\/gruende\/E_SPAENE_IN_DER_BOHRUNG$/)
    expect(neu?.inhalt).toEqual({ version: 0, art: 'Ausschuss', bezeichnung: 'Späne in der Bohrung', gesperrt: false })
  })

  it('Übergang ohne Charge: Frist setzen und wieder aufheben', async () => {
    const rufe = server((u) => (u.includes('/gruende') ? GRUENDE : { ...einstellung, ohneChargeBis: '2027-01-31' }))
    zeige(<FertigungseinstellungPage />, [SEHEN, 'fertigung.einstellung.aendern'])
    const feld = await screen.findByLabelText<HTMLInputElement>('Erlaubt bis einschließlich')
    await waitFor(() => expect(feld.value).toBe('2027-01-31'))
    // Läuft sie noch oder ist sie vorbei: Der Tag steht in jedem Fall da.
    expect(screen.getByText(/31\.01\.2027/)).toBeTruthy()
    fireEvent.change(feld, { target: { value: '' } })
    fireEvent.click(screen.getByRole('button', { name: 'Übergang sichern' }))
    await screen.findByText('Einstellungen gesichert.')
    expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toMatchObject({ ohneChargeBis: null })
  })

  it('nur Lesen: keine Eingabe', async () => {
    server((u) => (u.includes('/gruende') ? GRUENDE : einstellung))
    zeige(<FertigungseinstellungPage />, [SEHEN])
    expect((await screen.findByRole('checkbox', { name: 'Name erfassen, Gruppe 2100' })).hasAttribute('disabled')).toBe(true)
    expect(screen.queryByRole('button')).toBeNull()
  })
})

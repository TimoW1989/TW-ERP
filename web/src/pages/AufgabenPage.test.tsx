// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Aufgabenvorrat } from '../components/start/Aufgabenvorrat'
import { Aufgabenzaehler } from '../components/Aufgabenzaehler'
import { aufgabenGeaendert, type Aufgabe, type Aufgabendetail } from '../lib/aufgaben'
import { anfrage } from '../lib/api'
import { mitRechten, testIch } from '../testdaten/ich'
import { AufgabenPage } from './AufgabenPage'
import { AutomatikenPage } from './AutomatikenPage'
import { LaunchpadPage } from './LaunchpadPage'

const AV = ['vorgang.aufgabe.sehen', 'vorgang.aufgabe.bearbeiten']
const aufgabe = (x: Partial<Aufgabe> = {}): Aufgabe => ({
  id: 'a1', typ: 'material.freigabe.offen', typBezeichnung: 'Artikel freigeben', schluessel: '50000005', objekt: '50000005 Halteplatte', transaktion: 'MM05 50000005', text: 'Alle Angaben sind da.',
  vomSystem: true, rolle: 'Arbeitsvorbereitung', zustaendig: null, meine: true, frist: '2027-01-04T14:00:00Z', ueberfaellig: false, status: 'Offen', wiedervorlageAm: null, eskalationsstufe: 0, eskalationsRolle: null,
  erstelltAm: '2026-12-22T08:00:00Z', erledigtAm: null, erledigtVon: null, version: 1, ...x,
})
const detail = (x: Partial<Aufgabe> = {}): Aufgabendetail => ({
  aufgabe: aufgabe(x), erledigtSichSobald: 'Artikel und Index freigegeben sind', bearbeitbar: true,
  verlauf: [{ id: 'v1', zeit: '2026-12-22T08:00:00Z', art: 'Angelegt', wer: 'system (Automatik material.freigabe.melden)', vomSystem: true, text: 'Alle Angaben sind da.' }],
})
let zeilen: Aufgabe[]
let zaehler: { offen: number; ueberfaellig: number }
let status: number
let gesendet: { url: string; body: unknown }[]
let gelesen: string[]
let fremdUeberfaellig: number
let leer: boolean

beforeEach(() => {
  zeilen = [aufgabe()]
  zaehler = { offen: 3, ueberfaellig: 1 }
  status = 200
  gesendet = []
  gelesen = []
  fremdUeberfaellig = 0
  leer = false
  window.location.hash = '#/aufgaben'
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const json = (x: unknown, s = 200) => new Response(JSON.stringify(x), { status: s, headers: { 'Content-Type': 'application/json' } })
    if (init?.method && init.method !== 'GET') {
      gesendet.push({ url, body: JSON.parse(init.body as string) })
      if (url.includes('/automatiken')) return json({ ...AUTOMATIK, aktiv: false, version: 1 })
      return status === 200 ? json(detail({ version: 2, status: 'InArbeit' })) : json({ title: 'Aufgabe wurde inzwischen geändert', detail: 'Neu laden.', status }, status)
    }
    gelesen.push(url)
    if (url.includes('/zaehler')) return json(zaehler)
    if (url.includes('/empfaenger')) return json({ rollen: ['Kalkulator'], personen: [{ id: 'p1', name: 'Demo Kalkulation', rollen: ['Kalkulator'] }] })
    if (url.includes('/automatiken')) return json([AUTOMATIK])
    if (/aufgaben\/a1$/.test(url)) return json(detail())
    if (url.includes('sicht=Alle') && url.includes('faellig=Ueberfaellig')) return json({ zeilen: [], treffer: fremdUeberfaellig, gesamt: 9, seite: 1, groesse: 1 })
    if (leer) return json({ zeilen: [], treffer: 0, gesamt: 0, seite: 1, groesse: 100 })
    return json({ zeilen, treffer: zeilen.length === 0 ? 0 : 5, gesamt: 5, seite: 1, groesse: 100 })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); vi.useRealTimers() })

const AUTOMATIK = { kennung: 'm.a.b', modul: 'Material', bezeichnung: 'Offene Freigaben melden', beschreibung: 'Legt Aufgaben an.', stufe: 'Selbsttaetig', ruecknahme: 'Zieht Aufgaben zurück.', aktiv: true, standardAn: true, vorschlaege: null, version: 0 }

const oeffne = async () => {
  render(mitRechten(AV, <AufgabenPage onOpen={() => undefined} />))
  fireEvent.click(await screen.findByRole('button', { name: 'Mehr zu Aufgabe 50000005' }))
  return await screen.findByRole('region', { name: 'Artikel freigeben: 50000005 Halteplatte' })
}

describe('Weg zur Arbeit', () => {
  it('„Bearbeiten“ öffnet den Beleg selbst; Titel und Wunschtermin stehen in der Zeile', async () => {
    zeilen = [aufgabe({ typBezeichnung: 'Termin zusagen', schluessel: '3000001', objekt: '3000001 Muster GmbH', transaktion: 'VA02 3000001', bedarf: '2027-02-01' })]
    const onOpen = vi.fn()
    render(mitRechten(AV, <AufgabenPage onOpen={onOpen} />))
    const zeile = (await screen.findByRole('link', { name: 'Aufgabe 3000001 bearbeiten' })).closest('tr')!
    expect(within(zeile).getByText('01.02.2027')).toBeTruthy()
    expect(zeile.textContent).toContain('Termin zusagen')
    fireEvent.click(within(zeile).getByRole('link', { name: 'Aufgabe 3000001 bearbeiten' }))
    expect(onOpen).toHaveBeenCalledWith({ page: 'auftrag', nummer: '3000001' })
  })
})

describe('Fälligkeit und leere Liste', () => {
  it('ein Klick in die Zeile neben den Link klappt die Aufgabe auf, eine Rückfrage heißt dort „Ansehen“', async () => {
    zeilen = [aufgabe({ rueckfrage: 'r1', schluessel: '3000003', objekt: '3000003 Demokunde' })]
    render(mitRechten(AV, <AufgabenPage onOpen={() => undefined} />))
    const link = await screen.findByRole('link', { name: '3000003 Demokunde' })
    expect(screen.getByRole('button', { name: 'Ansehen: Aufgabe 3000003' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Mehr zu Aufgabe 3000003' })).toBeNull()
    fireEvent.click(link.closest('td')!)
    await waitFor(() => expect(gelesen).toContain('/api/vorgang/aufgaben/a1'))
  })

  it('ohne eigene Aufgaben nennt sie das Überfällige der anderen, aber nur mit dem Recht darauf', async () => {
    leer = true
    fremdUeberfaellig = 3
    render(mitRechten([...AV, 'vorgang.alle.sehen'], <AufgabenPage onOpen={() => undefined} />))
    expect((await screen.findByRole('link', { name: 'Bei anderen sind 3 Aufgaben überfällig' })).getAttribute('href')).toBe('#/aufgaben?sicht=Alle&faellig=Ueberfaellig')
    expect(screen.queryByText(/Nichts zu tun/)).toBeNull()
    cleanup()
    gelesen = []
    render(mitRechten(AV, <AufgabenPage onOpen={() => undefined} />))
    await screen.findByText(/Nichts zu tun/)
    expect(gelesen.some((u) => u.includes('sicht=Alle'))).toBe(false)
  })
  it('hat auch sonst niemand Überfälliges, bleibt es bei „Nichts zu tun“', async () => {
    leer = true
    render(mitRechten([...AV, 'vorgang.alle.sehen'], <AufgabenPage onOpen={() => undefined} />))
    await screen.findByText(/Nichts zu tun/)
  })
  it('übernimmt Fälligkeit und Zuständigen aus der Adresse; Unbekanntes und abgeschlossene Aufgaben filtern nicht', async () => {
    window.location.hash = '#/aufgaben?faellig=Heute&bei=Kim%20Muster'
    render(mitRechten(AV, <AufgabenPage onOpen={() => undefined} />))
    await waitFor(() => expect(gelesen.some((u) => u.includes('faellig=Heute') && u.includes('bei=Kim+Muster'))).toBe(true))
    fireEvent.click(screen.getByRole('button', { name: 'Filter „bei Kim Muster“ entfernen' }))
    await waitFor(() => expect(window.location.hash).toBe('#/aufgaben?faellig=Heute'))
    cleanup()
    for (const adresse of ['#/aufgaben?faellig=Irgendwann', '#/aufgaben?faellig=Heute&stand=Abgeschlossen']) {
      gelesen = []
      window.location.hash = adresse
      render(mitRechten(AV, <AufgabenPage onOpen={() => undefined} />))
      await waitFor(() => expect(gelesen.some((u) => u.startsWith('/api/vorgang/aufgaben?'))).toBe(true))
      expect(gelesen.some((u) => u.includes('faellig='))).toBe(false)
      cleanup()
    }
  })
})

describe('Meine Aufgaben (SBWP)', () => {
  it('zeigt Objekt mit Link und, wodurch sich die Aufgabe erledigt; „Alle Rollen“ nur mit Recht', async () => {
    const karte = await oeffne()
    expect(within(karte).getByRole('link', { name: 'Öffnen (MM05)' }).getAttribute('href')).toBe('#/vorartikel/50000005')
    expect(within(karte).getByText(/Erledigt sich selbst, sobald Artikel und Index freigegeben sind\./)).toBeTruthy()
    expect(within(within(karte).getByRole('table', { name: 'Verlauf' })).getByText('System')).toBeTruthy()
    fireEvent.click(document.getElementById('au-sicht') as HTMLElement)
    expect(screen.getByRole('option', { name: 'Meine Rollen, alle' })).toBeTruthy()
    expect(screen.queryByRole('option', { name: 'Alle Rollen' })).toBeNull()
  })

  it('ohne Sicht auf das Objekt steht kein Text und kein Link da', async () => {
    zeilen = [aufgabe({ objekt: null, transaktion: null, text: null })]
    render(mitRechten(AV, <AufgabenPage onOpen={() => undefined} />))
    expect(await screen.findByText('50000005 nicht mehr vorhanden')).toBeTruthy()
    expect(screen.queryByRole('link')).toBeNull()
  })

  it('von Hand erledigen verlangt eine Begründung und sendet Version und Text', async () => {
    const karte = await oeffne()
    fireEvent.click(within(karte).getByRole('button', { name: 'Von Hand erledigen' }))
    fireEvent.click(within(karte).getByRole('button', { name: 'Erledigen' }))
    expect(within(karte).getByRole('alert').textContent).toBe('Die Begründung fehlt.')
    expect(gesendet).toEqual([])
    fireEvent.change(document.getElementById('au-text') as HTMLElement, { target: { value: ' Anfrage verloren ' } })
    fireEvent.click(within(karte).getByRole('button', { name: 'Erledigen' }))
    await waitFor(() => expect(gesendet).toEqual([{ url: '/api/vorgang/aufgaben/a1/erledigen', body: { kommentar: 'Anfrage verloren', version: 1 } }]))
    expect(await screen.findByText('Erledigt.')).toBeTruthy()
  })

  it('weitergeben: Rolle oder Person zur Wahl', async () => {
    const karte = await oeffne()
    fireEvent.click(within(karte).getByRole('button', { name: 'Weitergeben' }))
    await waitFor(() => expect(gelesen.some((u) => u.includes('/empfaenger'))).toBe(true))
    fireEvent.click(document.getElementById('au-an') as HTMLElement)
    fireEvent.click(await screen.findByRole('option', { name: /Demo Kalkulation/ }))
    fireEvent.submit(within(karte).getByRole('form', { name: 'Weitergeben' }))
    await waitFor(() => expect(gesendet).toEqual([{ url: '/api/vorgang/aufgaben/a1/weitergeben', body: { person: 'p1', version: 1 } }]))
  })

  it('Konflikt: Meldung mit „Neu laden“, die Eingabe bleibt', async () => {
    status = 409
    const karte = await oeffne()
    fireEvent.click(within(karte).getByRole('button', { name: 'Annehmen' }))
    expect((await within(karte).findByRole('alert')).textContent).toContain('Neu laden.')
    expect(within(karte).getByRole('button', { name: 'Neu laden' })).toBeTruthy()
  })
})

describe('Zähler und Startseite', () => {
  it('nennt offene und überfällige, lädt nach einer Aktion und jede Minute neu', async () => {
    vi.useFakeTimers()
    render(<Aufgabenzaehler ich={testIch(AV)} seite="#/" />)
    await act(async () => { await vi.advanceTimersByTimeAsync(0) })
    expect(screen.getByRole('link', { name: 'Meine Aufgaben, 3 offen, davon 1 überfällig' }).textContent).toBe('3')
    zaehler = { offen: 0, ueberfaellig: 0 }
    await act(async () => { aufgabenGeaendert(); await vi.advanceTimersByTimeAsync(0) })
    expect(screen.getByRole('link', { name: 'Meine Aufgaben' }).textContent).toBe('')
    // Ein Sichern auf irgendeiner Seite kann eine Aufgabe erledigt haben: kurz danach neu fragen, bei vielen in Folge einmal.
    zaehler = { offen: 2, ueberfaellig: 0 }
    gelesen = []
    await act(async () => { await anfrage('PUT', '/api/ressourcen/betriebsmittel/1', {}); await anfrage('PUT', '/api/ressourcen/betriebsmittel/1', {}); await vi.advanceTimersByTimeAsync(1_000) })
    expect(gelesen).toEqual([])
    await act(async () => { await vi.advanceTimersByTimeAsync(1_500) })
    expect(gelesen).toHaveLength(1)
    expect(screen.getByRole('link', { name: 'Meine Aufgaben, 2 offen' })).toBeTruthy()
    zaehler = { offen: 120, ueberfaellig: 0 }
    await act(async () => { await vi.advanceTimersByTimeAsync(60_000) })
    expect(screen.getByRole('link', { name: 'Meine Aufgaben, 120 offen' }).textContent).toBe('99+')
  })

  it('ohne Recht weder Zähler noch Anfrage', () => {
    render(<><Aufgabenzaehler ich={testIch([])} seite="#/" /><LaunchpadPage ich={testIch([])} /></>)
    expect(screen.queryByRole('link', { name: /Aufgaben/ })).toBeNull()
    expect(gelesen).toEqual([])
  })

  it('Startseite: Link direkt zum Objekt und zur ganzen Liste; ohne Aufgaben ein ruhiger Satz', async () => {
    zeilen = [aufgabe({ ueberfaellig: true })]
    const { unmount } = render(<Aufgabenvorrat ich={testIch(AV)} />)
    expect((await screen.findByRole('link', { name: /überfällig\s*Artikel freigeben: 50000005 Halteplatte/ })).getAttribute('href')).toBe('#/vorartikel/50000005')
    expect(screen.getByRole('link', { name: 'Alle 5 anzeigen' })).toBeTruthy()
    unmount()
    zeilen = []
    gelesen = []
    render(<Aufgabenvorrat ich={testIch(AV)} />)
    expect(await screen.findByText('Nichts offen.')).toBeTruthy()
    expect(gelesen).toHaveLength(1)
  })
})

describe('Automatiken (SM36)', () => {
  it('ohne Änderungsrecht nur Anzeige, ohne Vorgabenrecht keine Vorgaben', async () => {
    render(mitRechten(['system.automatik.sehen'], <AutomatikenPage />))
    expect(await screen.findByText('Offene Freigaben melden')).toBeTruthy()
    expect(screen.getByText('handelt selbst')).toBeTruthy()
    expect(screen.queryByRole('button', { name: /ausschalten/ })).toBeNull()
    expect(gelesen.some((u) => u.includes('/einstellungen'))).toBe(false)
  })
})

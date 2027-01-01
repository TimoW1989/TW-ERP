// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { testIch } from '../testdaten/ich'
import { LaunchpadPage } from './LaunchpadPage'

let antworten: (url: string) => unknown
let rufe: string[]
const liste = (treffer: number, mehr = {}) => ({ zeilen: [], treffer, gesamt: treffer, seite: 1, groesse: 1, ...mehr })

beforeEach(() => {
  rufe = []
  antworten = () => liste(0)
  window.localStorage.clear()
  vi.stubGlobal('fetch', vi.fn((url: string) => {
    rufe.push(url)
    const a = antworten(url)
    if (a === 403) return Promise.resolve(new Response('{}', { status: 403 }))
    return Promise.resolve(a === null ? new Response('', { status: 500 }) : new Response(JSON.stringify(a), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const bereich = (name: string) => within(screen.getByRole('region', { name }))

describe('Startseite', () => {
  it('drei Bereiche mit Überschriften; Kachel und Zeile sind Links, „+“ sagt, was es anlegt', () => {
    render(<LaunchpadPage ich={testIch(['material.artikel.sehen', 'material.artikel.anlegen', 'vorgang.aufgabe.sehen'])} />)
    expect(screen.getAllByRole('heading').map((h) => `${h.tagName} ${h.textContent}`)).toEqual(['H1 Startseite', 'H2 Meine Aufgaben', 'H2 Zuletzt bearbeitet', 'H2 Häufig', 'H2 Alle Funktionen', 'H3 Material und Partner', 'H3 System'])
    for (const b of ['Häufig', 'Alle Funktionen']) {
      expect(bereich(b).getByRole('link', { name: /Artikel$/ }).getAttribute('href')).toBe('#/artikel')
      expect(bereich(b).getByRole('link', { name: 'Artikel anlegen, MM01' }).getAttribute('href')).toBe('#/artikel-anlegen')
    }
  })

  it('ohne Recht fehlt die Funktion samt ihrer Gruppe', () => {
    render(<LaunchpadPage ich={testIch(['ressourcen.arbeitsplatz.sehen'])} />)
    expect(bereich('Alle Funktionen').getByRole('link', { name: /Arbeitsplätze/ })).toBeTruthy()
    expect(screen.queryByRole('link', { name: /Kalkulation/ })).toBeNull()
    expect(screen.queryByRole('heading', { name: /Kalkulation/ })).toBeNull()
  })

  it('Werkstatt: die Kacheln stehen vor „Zuletzt bearbeitet“, „Rückmelden“ zuerst', () => {
    render(<LaunchpadPage ich={testIch(['fertigung.rueckmeldung.melden', 'fertigung.auftrag.sehen'])} />)
    expect(screen.getAllByRole('heading', { level: 2 }).map((h) => h.textContent)).toEqual(['Häufig', 'Zuletzt bearbeitet', 'Alle Funktionen'])
    expect(bereich('Häufig').getAllByRole('link')[0]?.textContent).toBe('Rückmelden')
  })

  it('Zahl an Kachel und Zeile, einmal gefragt: die Arbeitsvorbereitung sieht, was auf einen Termin wartet; der Vertrieb nicht', async () => {
    antworten = (url) => (url.startsWith('/api/auftrag/auftraege') ? liste(3) : liste(0))
    const { unmount } = render(<LaunchpadPage ich={testIch(['auftrag.auftrag.sehen', 'auftrag.termin.zusagen'])} />)
    await waitFor(() => expect(bereich('Alle Funktionen').getByRole('link', { name: /Aufträge.*3 ohne Termin/ })).toBeTruthy())
    expect(bereich('Häufig').getByText('3 ohne Termin')).toBeTruthy()
    expect(rufe.filter((u) => u.startsWith('/api/auftrag/auftraege'))).toEqual([expect.stringContaining('wartetAuf=Arbeitsvorbereitung')])
    unmount()
    rufe.length = 0
    render(<LaunchpadPage ich={testIch(['auftrag.auftrag.sehen', 'auftrag.termin.zusagen', 'auftrag.auftrag.aendern'])} />)
    await screen.findByText(/zuletzt geöffnet/)
    expect(rufe.filter((u) => u.startsWith('/api/auftrag/auftraege'))).toEqual([])
  })

  it('Überfälliges steht rot, null steht nicht da', async () => {
    antworten = (url) => (url.includes('zustand=Ueberfaellig') ? liste(2) : liste(0, { offen: 0 }))
    render(<LaunchpadPage ich={testIch(['pruefmittel.pruefmittel.sehen', 'pruefmittel.kalibrierung.erfassen', 'kalkulation.anfrage.sehen'])} />)
    await waitFor(() => expect(bereich('Häufig').getByText('2 überfällig').className).toContain('tw-dringend'))
    expect(screen.queryByText(/^0 /)).toBeNull()
  })

  it('Meister: überfällige Fertigungsaufträge stehen vorn und rot; der Werker sieht keine Zahl und fragt nicht', async () => {
    antworten = (url) => (url.startsWith('/api/fertigung/auftraege') ? liste(2, { zahlen: { Angelegt: 2, Ueberfaellig: 3 } }) : liste(0))
    const { unmount } = render(<LaunchpadPage ich={testIch(['fertigung.rueckmeldung.melden', 'fertigung.auftrag.sehen', 'fertigung.auftrag.freigeben'])} />)
    await waitFor(() => expect(bereich('Häufig').getByText('3 überfällig, 2 freizugeben').className).toContain('tw-dringend'))
    expect(rufe.filter((u) => u.startsWith('/api/fertigung/'))).toHaveLength(1)
    unmount()
    rufe.length = 0
    render(<LaunchpadPage ich={testIch(['fertigung.rueckmeldung.melden', 'fertigung.auftrag.sehen'])} />)
    await screen.findByText(/zuletzt geöffnet/)
    expect(rufe.filter((u) => u.startsWith('/api/fertigung/'))).toEqual([])
  })

  it('Zahl nicht geladen: Die Seite sagt es, bleibt bedienbar und versucht es auf Wunsch noch einmal', async () => {
    antworten = (url) => (url.startsWith('/api/kalkulation/anfragen') ? null : liste(0))
    render(<LaunchpadPage ich={testIch(['kalkulation.anfrage.sehen'])} />)
    expect((await screen.findByText(/Nicht alle Zahlen geladen/)).getAttribute('role')).toBe('status')
    expect(bereich('Häufig').getByRole('link', { name: 'Anfragen' })).toBeTruthy()
    antworten = () => liste(4, { offen: 4 })
    fireEvent.click(screen.getByRole('button', { name: 'Zahlen erneut laden' }))
    expect(await bereich('Häufig').findByText('4 offen')).toBeTruthy()
    expect(screen.queryByText(/Nicht alle Zahlen geladen/)).toBeNull()
  })

  it('Recht im Betrieb entzogen: kein Ladefehler, den „Erneut laden“ nie beheben könnte; neue Rechte zeigen den neuen Stand', async () => {
    antworten = (url) => (url.startsWith('/api/kalkulation/anfragen') ? 403 : liste(3, { offen: 3, inArbeit: 3 }))
    const { rerender } = render(<LaunchpadPage ich={testIch(['kalkulation.anfrage.sehen', 'kalkulation.kalkulation.sehen'])} />)
    expect(await bereich('Häufig').findByText('3 in Arbeit')).toBeTruthy()
    expect(screen.queryByText(/Nicht alle Zahlen geladen/)).toBeNull()
    rerender(<LaunchpadPage ich={testIch(['kalkulation.kalkulation.sehen'])} />)
    expect(screen.queryByRole('link', { name: /Anfragen/ })).toBeNull()
  })

  it('Ladefehler gilt nur für die Zahlen, die gerade da stehen: Mit anderen Rechten zählt der neue Versuch', async () => {
    antworten = (url) => (url.startsWith('/api/kalkulation/anfragen') ? null : liste(3, { inArbeit: 3 }))
    const { rerender } = render(<LaunchpadPage ich={testIch(['kalkulation.anfrage.sehen', 'kalkulation.kalkulation.sehen'])} />)
    await screen.findByText(/Nicht alle Zahlen geladen/)
    rerender(<LaunchpadPage ich={testIch(['kalkulation.kalkulation.sehen'])} />)
    expect(await bereich('Häufig').findByText('3 in Arbeit')).toBeTruthy()
    expect(screen.queryByText(/Nicht alle Zahlen geladen/)).toBeNull()
  })

  it('Aufgaben nicht geladen ist nicht „nichts offen“', async () => {
    antworten = () => null
    render(<LaunchpadPage ich={testIch(['vorgang.aufgabe.sehen'])} />)
    fireEvent.click(await screen.findByRole('button', { name: 'Meine Aufgaben erneut laden' }))
    expect(screen.queryByText('Nichts offen.')).toBeNull()
    antworten = () => liste(0)
    fireEvent.click(await screen.findByRole('button', { name: 'Meine Aufgaben erneut laden' }))
    expect(await screen.findByText('Nichts offen.')).toBeTruthy()
  })

  it('frische Firma: Aufgaben und Zuletzt erklären sich, statt leer zu stehen', async () => {
    render(<LaunchpadPage ich={testIch(['vorgang.aufgabe.sehen'])} />)
    expect(await screen.findByText('Nichts offen.')).toBeTruthy()
    expect(await screen.findByText('Hier steht, was Sie zuletzt geöffnet haben.')).toBeTruthy()
  })

  it('Einrichten bleibt nach dem Aufklappen auch beim nächsten Besuch offen', () => {
    const ich = testIch(['material.werkstoff.sehen'])
    const klappe = () => screen.getByText('4', { selector: '.tw-fn-anzahl' }).closest('details') as HTMLDetailsElement
    const mit = testIch([...ich.berechtigungen, 'material.artikel.sehen', 'system.mengeneinheit.sehen', 'material.zuschnittvorgabe.aendern'])
    const { unmount } = render(<LaunchpadPage ich={mit} />)
    expect(klappe().open).toBe(false)
    klappe().open = true
    fireEvent(klappe(), new Event('toggle'))
    unmount()
    render(<LaunchpadPage ich={mit} />)
    expect(klappe().open).toBe(true)
  })

  it('Pfeiltasten gehen durch das Verzeichnis, zugeklapptes Einrichten überspringen sie', () => {
    render(<LaunchpadPage ich={testIch(['material.artikel.sehen', 'material.artikel.anlegen', 'material.charge.sehen'])} />)
    const v = bereich('Alle Funktionen')
    const hier = () => document.activeElement?.textContent ?? ''
    const taste = (key: string) => fireEvent.keyDown(document.activeElement as Element, { key })
    v.getByRole('link', { name: 'Artikel anlegen, MM01' }).focus()
    taste('ArrowDown'); expect(hier()).toContain('Chargen')
    taste('ArrowDown'); taste('ArrowDown'); expect(hier()).toContain('Einrichten')
    taste('End'); expect(hier()).toContain('System')
    taste('ArrowDown'); expect(hier()).toContain('System')
    taste('Home'); expect(hier()).toContain('Artikel')
  })
})

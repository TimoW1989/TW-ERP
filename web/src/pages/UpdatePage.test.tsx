// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import updateantworten from '../../../tests/updateantworten.json'
import { Updatehinweis } from '../components/Updatehinweis'
import { testIch } from '../testdaten/ich'
import { hinweis, updatelauf, updateseite } from '../testdaten/update'
import type { Hinweis, Updateseite } from '../lib/update'
import { UpdatePage } from './UpdatePage'

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})

interface Antwort { name: string; methode: string; pfad: string; status: number; felder: string[] | null }
const ANTWORTEN = updateantworten as Antwort[]

let seite: Updateseite
let antwort: Hinweis | null
let start: { status: number; body: unknown }
const anfragen: { methode: string; url: string; body: unknown }[] = []

beforeEach(() => {
  seite = updateseite()
  antwort = hinweis(null)
  start = { status: 202, body: updatelauf() }
  anfragen.length = 0
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const methode = init?.method ?? 'GET'
    if (url.endsWith('/hinweis')) return antwort ? Promise.resolve(Response.json(antwort)) : Promise.reject(new TypeError('Failed to fetch'))
    if (methode === 'GET') return Promise.resolve(Response.json(seite))
    anfragen.push({ methode, url, body: init?.body ? JSON.parse(init.body as string) as unknown : null })
    if (methode === 'POST' && url === '/api/system/update') return Promise.resolve(Response.json(start.body, { status: start.status }))
    // Ohne Inhalt, mit dem Status des echten Hosts (tests/updateantworten.json, geprüft in UpdateDatenbankTests).
    const wie = ANTWORTEN.find((a) => a.methode === methode && url === `/api/system/update${a.pfad}`)
    if (!wie || wie.felder) throw new Error(`Antwort für ${methode} ${url} fehlt`)
    return Promise.resolve(new Response(null, { status: wie.status }))
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); vi.useRealTimers() })

describe('Update (SPAM)', () => {
  it('zeigt Versionen mit Änderungen und startet mit Vorlauf und Passwort', async () => {
    render(<UpdatePage />)
    fireEvent.click(await screen.findByRole('button', { name: '2026.12.15 einspielen …' }))
    const dialog = screen.getByRole('alertdialog', { name: '2026.12.15 in Entwicklung einspielen?' })
    expect(within(dialog).getByRole<HTMLInputElement>('textbox', { name: /Vorlauf/ }).value).toBe('5')

    // Ohne Passwort geht nichts hinaus.
    fireEvent.click(within(dialog).getByRole('button', { name: 'Update starten' }))
    expect(within(dialog).getByText('Passwort angeben.')).toBeTruthy()
    expect(anfragen).toEqual([])

    fireEvent.change(within(dialog).getByLabelText(/Ihr Passwort/), { target: { value: 'geheim' } })
    seite = updateseite({ lauf: updatelauf() })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Update starten' }))
    expect(await screen.findByRole('button', { name: 'Update abbrechen' })).toBeTruthy()
    expect(anfragen).toEqual([{ methode: 'POST', url: '/api/system/update', body: { version: '2026.12.15', vorlaufMinuten: 5, passwort: 'geheim' } }])
    expect(screen.queryByRole('alertdialog')).toBeNull()
    expect(screen.getByRole<HTMLButtonElement>('button', { name: '2026.12.15 einspielen …' }).disabled).toBe(true)
  })

  it('falsches Passwort: Meldung am Feld, Feld geleert', async () => {
    start = { status: 400, body: { title: 'Update nicht gestartet', errors: { passwort: ['Passwort falsch.'] } } }
    render(<UpdatePage />)
    fireEvent.click(await screen.findByRole('button', { name: '2026.12.15 einspielen …' }))
    const feld = screen.getByLabelText<HTMLInputElement>(/Ihr Passwort/)
    fireEvent.change(feld, { target: { value: 'falsch' } })
    fireEvent.click(screen.getByRole('button', { name: 'Update starten' }))
    expect(await screen.findByText('Passwort falsch.')).toBeTruthy()
    expect(feld.value).toBe('')
    expect(document.activeElement).toBe(feld)
  })

  it('Prod gesperrt: Grund in Klartext am Knopf', async () => {
    const v = updateseite().versionen[0]!
    seite = updateseite({ umgebung: 'prod', versionen: [{ ...v, sperrgrund: 'Erst in der Entwicklungsumgebung einspielen.' }] })
    render(<UpdatePage />)
    const knopf = await screen.findByRole<HTMLButtonElement>('button', { name: '2026.12.15 einspielen …' })
    expect(knopf.disabled).toBe(true)
    expect(document.getElementById(knopf.getAttribute('aria-describedby') ?? '')?.textContent).toBe('Gesperrt: Erst in der Entwicklungsumgebung einspielen.')
  })

  it('ohne Betriebsdienst: genauer Befehl; ohne Internet: Meldung, Rest bleibt', async () => {
    seite = updateseite({ dienst: 'fehlt', einrichtungsbefehl: '& "C:\\TW-ERP\\prod\\aktuell\\twerp-betrieb.exe" einrichten --umgebung prod', versionen: [], geprueft: null, umgebungen: [] })
    render(<UpdatePage />)
    expect((await screen.findByLabelText('Einrichtungsbefehl')).textContent).toBe(seite.einrichtungsbefehl)
    expect(screen.getByRole<HTMLButtonElement>('button', { name: 'Jetzt prüfen' }).disabled).toBe(true)
    cleanup()

    seite = updateseite({ prueffehler: 'Keine Verbindung zur Bezugsquelle.' })
    render(<UpdatePage />)
    expect(await screen.findByText(/Keine Verbindung zur Bezugsquelle/)).toBeTruthy()
    expect(screen.getByRole<HTMLButtonElement>('button', { name: '2026.12.15 einspielen …' }).disabled).toBe(false)
  })

  it('auf einem Linux-Server nennt die Seite dessen Befehle statt Windows', async () => {
    seite = updateseite({ dienst: 'fehlt', einrichtungsbefehl: '/opt/twerp/releases/2026.12.14/twerp-betrieb einrichten --umgebung prod', versionen: [], geprueft: null, umgebungen: [] })
    render(<UpdatePage />)
    expect(await screen.findByText(/Am Server anmelden.*zu root wechseln/)).toBeTruthy()
    expect(document.body.textContent).not.toMatch(/Windows|PowerShell/)
    cleanup()

    seite = updateseite({ dienst: 'antwortetNicht', einrichtungsbefehl: 'systemctl restart TwErp-Betrieb' })
    render(<UpdatePage />)
    expect((await screen.findByText('systemctl restart TwErp-Betrieb')).tagName).toBe('CODE')
    expect(document.body.textContent).not.toContain('Windows')
  })

  it.each([
    ['fehlt', null, 'Es gibt noch keine nächtliche Sicherung.', ''],
    ['gescheitert', '2026-12-21T00:10:00Z', 'Die nächtliche Sicherung ist gescheitert.', 'Die letzte gute ist vom 21.12.26, 01:10.'],
    ['gescheitert', null, 'Die nächtliche Sicherung ist gescheitert.', 'Eine gute gibt es noch nicht.'],
    ['zuAlt', '2026-12-20T00:10:00Z', 'Die nächtliche Sicherung ist ausgefallen.', 'Die letzte gute ist vom 20.12.26, 01:10.'],
  ] as const)('nächtliche Sicherung %s (letzte gute %s): Warnung mit dem Befehl zum Nachholen', async (warnung, zuletzt, titel, text) => {
    seite = updateseite({ umgebung: 'prod', sicherung: { zuletzt, warnung } })
    render(<UpdatePage />)
    const streifen = (await screen.findByText(titel)).closest('[role="status"]')
    expect(streifen?.textContent).toContain(text)
    expect(within(streifen as HTMLElement).getByText('twerp-betrieb sichern --umgebung prod --naechtlich').tagName).toBe('CODE')
    expect(screen.getByRole('region', { name: 'Nächtliche Sicherung' }).textContent).toContain(zuletzt ? text.slice(-16, -1) : 'noch keine')
  })

  it('nächtliche Sicherung in Ordnung, vor der ersten Nacht oder unbekannt: keine Warnung', async () => {
    seite = updateseite({ sicherung: { zuletzt: '2026-12-22T00:10:00Z', warnung: null } })
    render(<UpdatePage />)
    expect((await screen.findByRole('region', { name: 'Nächtliche Sicherung' })).textContent).toContain('22.12.26, 01:10')
    expect(document.body.textContent).not.toContain('--naechtlich')
    cleanup()

    seite = updateseite({ sicherung: { zuletzt: null, warnung: null } })
    render(<UpdatePage />)
    expect(await screen.findByText('Die erste läuft in der kommenden Nacht.')).toBeTruthy()
    expect(document.body.textContent).not.toContain('--naechtlich')
    cleanup()

    // Windows oder ein Betriebsdienst, der das Feld noch nicht kennt.
    seite = updateseite({ sicherung: null })
    render(<UpdatePage />)
    expect(await screen.findByRole('region', { name: 'Umgebungen' })).toBeTruthy()
    expect(document.body.textContent).not.toMatch(/ächtliche Sicherung/)
  })

  it.each([
    ['ueberfaellig', 'Das Zertifikat läuft bald ab.', 'Es gilt noch bis 02.01.27, 09:00, die Verlängerung ist überfällig.'],
    ['abgelaufen', 'Das Zertifikat ist abgelaufen.', 'Es galt bis 02.01.27, 09:00.'],
  ] as const)('Zertifikat %s: Warnung mit dem Befehl zum Verlängern', async (warnung, titel, text) => {
    seite = updateseite({ umgebung: 'prod', zertifikat: { gueltigBis: '2027-01-02T08:00:00Z', warnung } })
    render(<UpdatePage />)
    const streifen = (await screen.findByText(titel)).closest('[role="status"]')
    expect(streifen?.textContent).toContain(text)
    expect(within(streifen as HTMLElement).getByText('twerp-betrieb zertifikat --umgebung prod').tagName).toBe('CODE')
    expect(screen.getByRole('region', { name: 'Zertifikat' }).textContent).not.toContain('von selbst')
  })

  it('Zertifikat in Ordnung: nur das Datum; ohne öffentliches Zertifikat nichts', async () => {
    seite = updateseite({ zertifikat: { gueltigBis: '2027-03-01T08:00:00Z', warnung: null } })
    render(<UpdatePage />)
    expect((await screen.findByRole('region', { name: 'Zertifikat' })).textContent).toContain('01.03.27, 09:00')
    expect(document.body.textContent).not.toContain('twerp-betrieb zertifikat')
    cleanup()

    seite = updateseite()
    render(<UpdatePage />)
    expect(await screen.findByRole('region', { name: 'Umgebungen' })).toBeTruthy()
    expect(screen.queryByRole('region', { name: 'Zertifikat' })).toBeNull()
  })

  it('die Testantworten haben die Felder des echten Hosts', () => {
    const felder = (name: string) => ANTWORTEN.find((a) => a.name === name)?.felder?.toSorted()
    expect(Object.keys(updateseite()).sort()).toEqual(felder('seite'))
    expect(Object.keys(updatelauf()).sort()).toEqual(felder('starten'))
    expect(Object.keys(hinweis(null)).sort()).toEqual(felder('hinweis'))
  })

  it.each([
    ['nichts Neues', { versionen: [] }, 'Auf dem neuesten Stand.'],
    ['neue Version', {}, 'Neue Version 2026.12.15 verfügbar.'],
    ['kein Internet', { prueffehler: 'Keine Verbindung.' }, 'Prüfung ohne Ergebnis.'],
  ])('Jetzt prüfen (%s): erst „wird geprüft“, dann das Ergebnis', async (_, ergebnis, titel) => {
    seite = updateseite(ergebnis)
    render(<UpdatePage />)
    fireEvent.click(await screen.findByRole('button', { name: 'Jetzt prüfen' }))
    expect(await screen.findByText('Es wird geprüft, ob es neue Versionen gibt …')).toBeTruthy()
    expect(screen.getByRole<HTMLButtonElement>('button', { name: 'Wird geprüft …' }).disabled).toBe(true)
    expect(screen.queryByText(/nicht möglich/)).toBeNull()
    seite = updateseite({ ...ergebnis, pruefversuch: '2026-12-22T18:00:05Z' })
    expect(await screen.findByText(titel, {}, { timeout: 4_000 })).toBeTruthy()
    expect(screen.getByRole<HTMLButtonElement>('button', { name: 'Jetzt prüfen' }).disabled).toBe(false)
  })

  it('gescheitertes Update steht mit Grund oben und im Protokoll', async () => {
    seite = updateseite({ protokoll: [updatelauf({ status: 'rueckfall', grund: 'Health-Check nicht grün', beendetAm: '2026-12-22T18:07:00Z' })] })
    render(<UpdatePage />)
    expect((await screen.findByRole('alert')).textContent).toContain('Die vorige Version 2026.12.14 läuft wieder')
    expect(within(screen.getByRole('table', { name: 'Protokoll' })).getByText('Zurückgesetzt')).toBeTruthy()
  })
})

describe('Hinweis an alle Angemeldeten', () => {
  const weiter = async (ms: number) => { await act(async () => { await vi.advanceTimersByTimeAsync(ms) }) }

  it('führt durch Vorlauf, Neustart und Ergebnis und hält die Seite dahinter', async () => {
    vi.useFakeTimers({ now: Date.parse('2026-12-22T18:00:00Z') })
    antwort = hinweis({})
    render(<><input aria-label="Eingabe" defaultValue="bleibt" /><Updatehinweis ich={testIch([])} version="2026.12.14" /></>)
    await weiter(0)
    expect(screen.getByRole('status').textContent).toContain('Update in 5 Minuten, bitte sichern.')
    expect(screen.queryByRole('link', { name: 'Zum Update' })).toBeNull()

    antwort = hinweis({ status: 'beauftragt', schritt: 'sichern' })
    await weiter(10_000)
    const dialog = screen.getByRole('dialog', { name: 'TW-ERP wird aktualisiert' })
    expect(within(dialog).getByText('Datenbank sichern', { exact: false }).closest('li')?.getAttribute('aria-current')).toBe('step')
    expect(within(dialog).getByRole('status').textContent).toBe('Verbunden.')

    antwort = null
    await weiter(1_500)
    expect(within(dialog).getByRole('status').textContent).toContain('startet neu')
    await weiter(11 * 60_000)
    expect(within(dialog).getByText('Das dauert länger als üblich.')).toBeTruthy()

    antwort = hinweis(null, '2026.12.15')
    await weiter(1_500)
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(screen.getByRole('status').textContent).toContain('TW-ERP läuft jetzt mit Version 2026.12.15.')
    expect(screen.getByRole('button', { name: 'Neu laden' })).toBeTruthy()
    expect(screen.getByRole<HTMLInputElement>('textbox', { name: 'Eingabe' }).value).toBe('bleibt')
  })

  it('Warnung zur nächtlichen Sicherung auf jeder Seite außer SPAM, weggeklickt bis zum nächsten Fall', async () => {
    vi.useFakeTimers({ now: Date.parse('2026-12-22T18:00:00Z') })
    const ich = testIch(['system.update.ausfuehren'], true)
    antwort = hinweis(null, '2026.12.14', undefined, { zuletzt: '2026-12-20T00:10:00Z', warnung: 'zuAlt' })
    const { rerender } = render(<Updatehinweis ich={ich} version="2026.12.14" />)
    await weiter(0)
    expect(screen.getByRole('status').textContent).toContain('Die nächtliche Sicherung ist ausgefallen.Die letzte gute ist vom 20.12.26, 01:10.')
    expect(screen.getByRole('link', { name: 'Zum Update' }).getAttribute('href')).toBe('#/update')
    rerender(<Updatehinweis ich={ich} version="2026.12.14" aufUpdateseite />)
    expect(screen.queryByRole('status')).toBeNull()

    rerender(<Updatehinweis ich={ich} version="2026.12.14" />)
    fireEvent.click(screen.getByRole('button', { name: 'Meldung schließen' }))
    await weiter(20_000)
    expect(screen.queryByRole('status')).toBeNull()
    antwort = hinweis(null, '2026.12.14', undefined, { zuletzt: '2026-12-20T00:10:00Z', warnung: 'gescheitert' })
    await weiter(20_000)
    expect(screen.getByRole('status').textContent).toContain('Die nächtliche Sicherung ist gescheitert.')

    // Nachgeholt: Der Streifen geht von selbst.
    antwort = hinweis(null)
    await weiter(20_000)
    expect(screen.queryByRole('status')).toBeNull()
  })

  it('Warnung zum Zertifikat neben der zur Sicherung, einzeln wegzuklicken', async () => {
    vi.useFakeTimers({ now: Date.parse('2026-12-22T18:00:00Z') })
    antwort = hinweis(null, '2026.12.14', undefined, { zuletzt: '2026-12-20T00:10:00Z', warnung: 'zuAlt' }, { gueltigBis: '2027-01-02T08:00:00Z', warnung: 'ueberfaellig' })
    render(<Updatehinweis ich={testIch(['system.update.ausfuehren'], true)} version="2026.12.14" />)
    await weiter(0)
    const streifen = screen.getAllByRole('status').map((s) => s.textContent)
    expect(streifen).toHaveLength(2)
    expect(streifen[0]).toContain('Die nächtliche Sicherung ist ausgefallen.')
    expect(streifen[1]).toContain('Das Zertifikat läuft bald ab.')

    fireEvent.click(screen.getAllByRole('button', { name: 'Meldung schließen' })[0]!)
    await weiter(20_000)
    expect(screen.getByRole('status').textContent).toContain('Das Zertifikat läuft bald ab.')
    antwort = hinweis(null)
    await weiter(20_000)
    expect(screen.queryByRole('status')).toBeNull()
  })

  it('nach dem Rückfall: weiterarbeiten, Systemverwalter kommt zum Grund', async () => {
    vi.useFakeTimers({ now: Date.parse('2026-12-22T18:00:00Z') })
    antwort = hinweis({ status: 'beauftragt', schritt: 'migrieren' })
    render(<Updatehinweis ich={testIch(['system.update.ausfuehren'], true)} version="2026.12.14" />)
    await weiter(0)
    antwort = hinweis(null)
    await weiter(1_500)
    expect(screen.getByText('Das Update auf 2026.12.15 wurde nicht eingespielt.')).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Grund ansehen' }).getAttribute('href')).toBe('#/update')
    fireEvent.click(screen.getByRole('button', { name: 'Meldung schließen' }))
    expect(screen.queryByRole('status')).toBeNull()
  })
})

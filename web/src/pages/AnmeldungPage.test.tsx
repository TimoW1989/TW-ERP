// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError, type Ich, type SystemInfo } from '../lib/api'
import { anmelden } from '../lib/benutzer'
import { AnmeldungPage } from './AnmeldungPage'

vi.mock('../lib/benutzer', () => ({ anmelden: vi.fn(), einrichten: vi.fn() }))
const anmeldenMock = vi.mocked(anmelden)

const basis: SystemInfo = { produkt: 'TW-ERP', version: '2026.12.4', anmeldung: 'normal', einrichtungNoetig: false }
const DEV: SystemInfo = { ...basis, umgebung: 'dev', umgebungName: 'DEV', partner: { kennung: 'prod', name: 'PROD', adresse: 'http://twerp.localhost:5100/' } }
const PROD: SystemInfo = { ...basis, umgebung: 'prod', umgebungName: 'PROD', partner: { kennung: 'dev', name: 'DEV', adresse: 'http://dev.twerp.localhost:5200/' } }
const FALSCH = 'Anmeldename oder Passwort falsch, oder das Konto ist gesperrt bzw. deaktiviert.'

const passwort = () => screen.getByLabelText<HTMLInputElement>(/^Passwort/)
const name = () => screen.getByLabelText<HTMLInputElement>(/^Anmeldename/)
const knopf = () => screen.getByRole<HTMLButtonElement>('button', { name: /^Anmelden/ })

function zeige(system: SystemInfo | null, onAngemeldet = vi.fn()) {
  render(<AnmeldungPage system={system} onAngemeldet={onAngemeldet} />)
  return onAngemeldet
}

function ausfuellen(pw = 'geheim-geheim-1') {
  fireEvent.change(name(), { target: { value: 'demo.kalkulator' } })
  fireEvent.change(passwort(), { target: { value: pw } })
}

beforeEach(() => { anmeldenMock.mockReset() })
afterEach(() => cleanup())

describe('Umgebung auf der Anmeldeseite', () => {
  it('Dev: Badge, gewählte Umgebung mit aria-current="page", Demohinweis und Demomandant', () => {
    zeige(DEV)
    expect(screen.getByText('Umgebung:', { exact: false }).parentElement?.textContent).toBe('Umgebung: Entwicklung')
    const aktuell = screen.getByRole('navigation', { name: 'Umgebung' }).querySelector('[aria-current]')
    expect(aktuell?.getAttribute('aria-current')).toBe('page')
    expect(aktuell?.textContent).toBe('Entwicklung')
    expect(screen.getByRole('link', { name: 'Produktiv' }).getAttribute('href')).toBe('http://twerp.localhost:5100/')
    expect(screen.getByText(/Demobenutzer je Rolle/)).toBeTruthy()
    expect(screen.getByText(/Demomandant: 900/)).toBeTruthy()
    expect(screen.queryByText(/LIESMICH/)).toBeNull()
    expect(document.querySelector('.tw-login-card-dev')).not.toBeNull()
  })

  it('Prod: Badge „Produktiv“, kein Demohinweis, stattdessen Zugangshinweis; Version einmal in der Fußzeile', () => {
    zeige(PROD)
    expect(screen.getByText('Umgebung:', { exact: false }).parentElement?.textContent).toBe('Umgebung: Produktiv')
    expect(screen.queryByText(/Demobenutzer/)).toBeNull()
    expect(screen.queryByText(/Demomandant/)).toBeNull()
    expect(screen.getByText('Zugang vergessen? Systemverwalter fragen.')).toBeTruthy()
    expect(screen.getAllByText(/2026\.12\.4/)).toHaveLength(1)
    expect(document.querySelector('.tw-login-card-dev')).toBeNull()
  })

  it('ohne Umgebung (Entwicklung am Arbeitsplatz): kein Badge, kein Umschalter, kein Demohinweis', () => {
    zeige(basis)
    expect(screen.queryByText('Umgebung:', { exact: false })).toBeNull()
    expect(screen.queryByRole('navigation', { name: 'Umgebung' })).toBeNull()
    expect(screen.queryByText(/Demobenutzer/)).toBeNull()
  })
})

describe('Passwortfeld', () => {
  it('meldet die Feststelltaste beim Tippen und blendet den Hinweis wieder aus', () => {
    zeige(DEV)
    expect(screen.queryByText('Feststelltaste ist an.')).toBeNull()
    fireEvent.keyDown(passwort(), { key: 'A', modifierCapsLock: true })
    expect(screen.getByRole('status').textContent).toContain('Feststelltaste ist an.')
    expect(passwort().getAttribute('aria-describedby')).toBe('login-passwort-feststell')
    fireEvent.keyUp(passwort(), { key: 'a', modifierCapsLock: false })
    expect(screen.queryByText('Feststelltaste ist an.')).toBeNull()
    fireEvent.keyDown(passwort(), { key: 'A', modifierCapsLock: true })
    fireEvent.blur(passwort())
    expect(screen.queryByText('Feststelltaste ist an.')).toBeNull()
  })

  it('Anzeigen/Verbergen schaltet die Eingabe sichtbar (aria-pressed, aria-controls)', () => {
    zeige(DEV)
    const zeigen = screen.getByRole('button', { name: 'Anzeigen' })
    expect(zeigen.getAttribute('aria-pressed')).toBe('false')
    expect(zeigen.getAttribute('aria-controls')).toBe('login-passwort')
    expect(passwort().type).toBe('password')
    fireEvent.click(zeigen)
    expect(passwort().type).toBe('text')
    expect(screen.getByRole('button', { name: 'Verbergen' }).getAttribute('aria-pressed')).toBe('true')
    fireEvent.click(screen.getByRole('button', { name: 'Verbergen' }))
    expect(passwort().type).toBe('password')
  })
})

describe('Anmelden', () => {
  it('falsche Anmeldung: Meldung mit Umgebung, Passwort leer und verdeckt, Fokus im Passwort', async () => {
    anmeldenMock.mockImplementation(async () => { throw new ApiError(401, FALSCH) })
    zeige(DEV)
    ausfuellen()
    fireEvent.click(screen.getByRole('button', { name: 'Anzeigen' }))
    await act(async () => { fireEvent.click(knopf()) })
    const meldung = screen.getByRole('alert').textContent ?? ''
    expect(meldung).toContain(FALSCH)
    expect(meldung).toContain('Passwort neu eingeben.')
    expect(meldung).toContain('Anmeldedaten gelten nur in der Umgebung Entwicklung.')
    expect(passwort().value).toBe('')
    expect(passwort().type).toBe('password')
    expect(document.activeElement).toBe(passwort())
    expect(name().value).toBe('demo.kalkulator')
  })

  it('andere Fehler (z. B. Mandant nicht zugeordnet) ohne Umgebungshinweis', async () => {
    anmeldenMock.mockImplementation(async () => { throw new ApiError(403, 'Sie sind dem Mandanten 1 nicht zugeordnet.') })
    zeige(PROD)
    ausfuellen()
    await act(async () => { fireEvent.click(knopf()) })
    expect(screen.getByRole('alert').textContent).toBe('×Sie sind dem Mandanten 1 nicht zugeordnet.')
  })

  it('leere Felder: Meldung und Fokus ins erste leere Feld', () => {
    zeige(DEV)
    fireEvent.change(name(), { target: { value: 'demo.kalkulator' } })
    fireEvent.click(knopf())
    expect(screen.getByRole('alert').textContent).toContain('Anmeldename und Passwort eingeben.')
    expect(document.activeElement).toBe(passwort())
    expect(anmeldenMock).not.toHaveBeenCalled()
  })

  it('Ladezustand: Knopf gesperrt mit „Anmelden …“, kein zweites Absenden', async () => {
    let fertig: (ich: Ich) => void = () => {}
    anmeldenMock.mockReturnValue(new Promise<Ich>((r) => { fertig = r }))
    const onAngemeldet = zeige(DEV)
    ausfuellen()
    const form = knopf().closest('form')!
    fireEvent.submit(form)
    fireEvent.submit(form)
    expect(anmeldenMock).toHaveBeenCalledTimes(1)
    expect(knopf().disabled).toBe(true)
    expect(knopf().textContent).toBe('Anmelden …')
    expect(form.getAttribute('aria-busy')).toBe('true')
    const ich = { benutzer: { id: '1' } } as Ich
    await act(async () => { fertig(ich) })
    expect(onAngemeldet).toHaveBeenCalledWith(ich)
    expect(knopf().disabled).toBe(false)
  })

  it('Tastenkürzel ist Tastenkappe und nicht Teil des Knopfnamens für Screenreader', () => {
    zeige(DEV)
    const kappe = knopf().querySelector('.tw-btn-key')
    expect(kappe?.getAttribute('aria-hidden')).toBe('true')
    expect(kappe?.textContent).toBe('Enter')
  })
})

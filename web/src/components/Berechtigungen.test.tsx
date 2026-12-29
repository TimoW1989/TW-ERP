// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import type { Aenderung } from '../lib/api'
import { KeineBerechtigungPage } from '../pages/KeineBerechtigungPage'
import { ohneRolle } from '../pages/BenutzerPage'
import { UnbekannteSeitePage } from '../pages/UnbekannteSeitePage'
import { Aenderungen } from './Aenderungen'

afterEach(() => cleanup())

describe('Keine Berechtigung', () => {
  it('nennt T-Code und fehlenden Schlüssel', () => {
    render(<KeineBerechtigungPage tcode="KA01" schluessel="kalkulation.kalkulation.anlegen" />)
    expect(screen.getByRole('heading', { name: 'Keine Berechtigung' })).toBeTruthy()
    expect(screen.getByRole('alert').textContent).toContain('kalkulation.kalkulation.anlegen')
    expect(screen.getByText('KA01')).toBeTruthy()
  })
})

describe('Unbekannte Adresse', () => {
  it('unbekannte Adresse nennt sich und führt zur Startseite', () => {
    render(<UnbekannteSeitePage adresse="/gibtsnicht" />)
    expect(screen.getByRole('heading', { name: 'Seite nicht gefunden' })).toBeTruthy()
    expect(screen.getByText('#/gibtsnicht')).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Zur Startseite' }).getAttribute('href')).toBe('#/')
  })

  it('SU01 nennt Mandanten ohne Rolle', () => {
    expect(ohneRolle({ 200: [], 900: ['r1'], 100: [] })).toEqual(['100', '200'])
    expect(ohneRolle({ 900: ['r1'] })).toEqual([])
  })
})

describe('Änderungsprotokoll', () => {
  it('zeigt alt → neu und den Hinweis auf ausgeblendete Felder', async () => {
    const zeilen: Aenderung[] = [
      { id: '1', zeit: '2026-12-21T09:15:00Z', modul: 'kalkulation', benutzer: 'demo.kalkulator', objektart: 'Kalkulation', objektschluessel: '1', aktion: 'Geändert', felder: [{ feld: 'Bezeichnung', alt: 'A', neu: 'B' }, { feld: 'Saetze', alt: '[]', neu: '[{"zeile":"120","wert":13.5},{"zeile":"100","wert":7}]' }], verborgen: 2 },
    ]
    render(<Aenderungen laden={() => Promise.resolve(zeilen)} stand="1" namen={{ zeilen: { 120: { text: 'Gewinn', einheit: '%' } } }} />)
    const zeile = await screen.findByRole('row', { name: /demo.kalkulator/ })
    expect(zeile.textContent).toContain('Bezeichnung')
    expect(zeile.textContent).toContain('A')
    expect(zeile.textContent).toContain('B')
    expect(screen.getByText('Zeile 120 Gewinn').closest('tr')?.textContent).toBe('Zeile 120 Gewinnaus dem Schema13,5\u00A0%')
    expect(screen.getAllByRole('row')).toHaveLength(4)
    expect(screen.getByText(/2 Feldänderungen .* ausgeblendet/)).toBeTruthy()
  })
})

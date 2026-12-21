// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Aenderung } from '../lib/api'
import { feldname, protokollwert } from '../lib/protokoll'
import { KeineBerechtigungPage } from '../pages/KeineBerechtigungPage'
import { erlaubteGruppen, LaunchpadPage } from '../pages/LaunchpadPage'
import { testIch } from '../testdaten/ich'
import { Aenderungen } from './Aenderungen'

afterEach(() => cleanup())

describe('Launchpad nach Berechtigung', () => {
  it('Vertrieb sieht nur Kalkulationen anzeigen; leere Gruppen entfallen', () => {
    const gruppen = erlaubteGruppen(testIch(['kalkulation.kalkulation.sehen']))
    expect(gruppen.map((g) => g.title)).toEqual(['Kalkulation', 'System'])
    expect(gruppen[0]?.kacheln.map((k) => k.tcode)).toEqual(['KA03'])
    expect(gruppen[1]?.kacheln.map((k) => k.tcode)).toEqual(['SU3'])
  })

  it('Mandanten (SCC4) nur für Systemverwalter', () => {
    expect(erlaubteGruppen(testIch(['system.benutzer.sehen'])).flatMap((g) => g.kacheln.map((k) => k.tcode))).not.toContain('SCC4')
    expect(erlaubteGruppen(testIch([], true)).flatMap((g) => g.kacheln.map((k) => k.tcode))).toContain('SCC4')
  })

  it('zeigt keine Kachel ohne Recht', () => {
    render(<LaunchpadPage version={null} ich={testIch(['ressourcen.arbeitsplatz.sehen'])} onOpen={vi.fn()} />)
    expect(screen.getByRole('button', { name: /Arbeitsplätze/ })).toBeTruthy()
    expect(screen.queryByRole('button', { name: /Kalkulation anlegen/ })).toBeNull()
    expect(screen.queryByRole('heading', { name: 'Kalkulation' })).toBeNull()
  })
})

describe('Keine Berechtigung', () => {
  it('nennt T-Code und fehlenden Schlüssel', () => {
    render(<KeineBerechtigungPage tcode="KA01" schluessel="kalkulation.kalkulation.anlegen" />)
    expect(screen.getByRole('heading', { name: 'Keine Berechtigung' })).toBeTruthy()
    expect(screen.getByRole('alert').textContent).toContain('kalkulation.kalkulation.anlegen')
    expect(screen.getByText('KA01')).toBeTruthy()
  })
})

describe('Änderungsprotokoll', () => {
  it('Feldnamen und Werte lesbar', () => {
    expect(feldname('Zuschlaege.GewinnProzent')).toBe('Zuschläge · Gewinn %')
    expect(feldname('Arbeitsgang 0010.StueckzeitMin')).toBe('Arbeitsgang 0010 · Stückzeit Min')
    expect(protokollwert({ feld: 'x', alt: '8', neu: '9.5' }, 'neu')).toBe('9,5')
    expect(protokollwert({ feld: 'x', alt: null, neu: null }, 'neu')).toBe('geändert')
    expect(feldname('Saetze')).toBe('Sätze')
    expect(protokollwert({ feld: 'Saetze', alt: '[]', neu: '[{"zeile":"120","wert":13.5},{"zeile":"100","wert":7}]' }, 'neu')).toBe('Zeile 120: 13,5 · Zeile 100: 7')
    expect(protokollwert({ feld: 'Saetze', alt: '[]', neu: '[]' }, 'alt')).toBe('aus dem Schema')
    expect(protokollwert({ feld: 'x', alt: '', neu: 'a' }, 'alt')).toBe('–')
  })

  it('zeigt alt → neu und den Hinweis auf ausgeblendete Felder', async () => {
    const zeilen: Aenderung[] = [
      { id: '1', zeit: '2026-12-21T09:15:00Z', modul: 'kalkulation', benutzer: 'demo.kalkulator', objektart: 'Kalkulation', objektschluessel: '1', aktion: 'Geändert', felder: [{ feld: 'Bezeichnung', alt: 'A', neu: 'B' }], verborgen: 2 },
    ]
    render(<Aenderungen laden={() => Promise.resolve(zeilen)} stand="1" />)
    const zeile = await screen.findByRole('row', { name: /demo.kalkulator/ })
    expect(zeile.textContent).toContain('Bezeichnung')
    expect(zeile.textContent).toContain('A')
    expect(zeile.textContent).toContain('B')
    expect(screen.getByText(/2 Feldänderungen .* ausgeblendet/)).toBeTruthy()
  })
})

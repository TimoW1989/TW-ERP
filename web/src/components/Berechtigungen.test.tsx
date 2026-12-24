// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Aenderung } from '../lib/api'
import { KeineBerechtigungPage } from '../pages/KeineBerechtigungPage'
import { erlaubteGruppen, LaunchpadPage } from '../pages/LaunchpadPage'
import { testIch } from '../testdaten/ich'
import { Aenderungen } from './Aenderungen'

afterEach(() => cleanup())

describe('Launchpad nach Berechtigung', () => {
  it('Vertrieb sieht nur Kalkulationen anzeigen; leere Gruppen entfallen', () => {
    const gruppen = erlaubteGruppen(testIch(['kalkulation.kalkulation.sehen']))
    expect(gruppen.map((g) => g.title)).toEqual(['Kalkulation und Preise', 'System'])
    expect(gruppen[0]?.kacheln.map((k) => k.tcode)).toEqual(['KA03'])
    expect(gruppen[1]?.kacheln.map((k) => k.tcode)).toEqual(['SU3'])
  })

  it('Fremdleistungspreise mit Leserecht, Arbeitsgangfolgen für die, die sie pflegen', () => {
    const codes = (rechte: string[]) => erlaubteGruppen(testIch(rechte)).flatMap((g) => g.kacheln.map((k) => k.tcode))
    expect(codes(['kalkulation.kalkulation.sehen'])).not.toEqual(expect.arrayContaining(['KA12']))
    expect(codes(['kalkulation.kalkulation.sehen', 'kalkulation.fremdleistung.sehen', 'kalkulation.arbeitsgangfolge.aendern'])).toEqual(expect.arrayContaining(['KA12', 'KA14']))
  })

  it('Kalkulationsschemata nur mit Recht', () => {
    const codes = (rechte: string[]) => erlaubteGruppen(testIch(rechte)).flatMap((g) => g.kacheln.map((k) => k.tcode))
    expect(codes(['kalkulation.kalkulation.sehen'])).not.toContain('KS02')
    expect(codes(['kalkulation.kalkulation.sehen', 'kalkulation.schema.sehen'])).toContain('KS02')
  })

  it('Vorartikel mit Recht zum Anlegen, Nummernkreise nur mit eigenem Recht', () => {
    const codes = (rechte: string[]) => erlaubteGruppen(testIch(rechte)).flatMap((g) => g.kacheln.map((k) => k.tcode))
    expect(codes(['material.artikel.sehen'])).not.toContain('MM05')
    expect(codes(['material.artikel.sehen', 'material.vorartikel.anlegen'])).toContain('MM05')
    expect(codes(['system.benutzer.sehen'])).not.toContain('SNRO')
    expect(codes(['system.nummernkreis.sehen'])).toContain('SNRO')
  })

  it('Mandanten (SCC4) nur für Systemverwalter', () => {
    expect(erlaubteGruppen(testIch(['system.benutzer.sehen'])).flatMap((g) => g.kacheln.map((k) => k.tcode))).not.toContain('SCC4')
    expect(erlaubteGruppen(testIch([], true)).flatMap((g) => g.kacheln.map((k) => k.tcode))).toContain('SCC4')
  })

  it('Update (SPAM) nur für Systemverwalter mit dem Recht', () => {
    const codes = (rechte: string[], systemverwalter: boolean) => erlaubteGruppen(testIch(rechte, systemverwalter)).flatMap((g) => g.kacheln.map((k) => k.tcode))
    expect(codes(['system.update.ausfuehren'], false)).not.toContain('SPAM')
    expect(codes([], true)).not.toContain('SPAM')
    expect(codes(['system.update.ausfuehren'], true)).toContain('SPAM')
    // Höchstens acht unter „System“: eine Reihe bei 1707 px.
    const system = ['system.benutzer.sehen', 'system.rolle.sehen', 'system.nummernkreis.sehen', 'system.update.ausfuehren', 'druck.vorlage.sehen', 'druck.firma.sehen', 'vorgang.automatik.sehen']
    expect(codes(system, true).filter((c) => ['SU3', 'SM01'].includes(c))).toEqual([])
    expect(codes(system, false)).toEqual(expect.arrayContaining(['SU3', 'SM01']))
  })

  it('zeigt keine Kachel ohne Recht', () => {
    render(<LaunchpadPage ich={testIch(['ressourcen.arbeitsplatz.sehen'])} onOpen={vi.fn()} />)
    expect(screen.getByRole('button', { name: /Arbeitsplätze/ })).toBeTruthy()
    expect(screen.queryByRole('button', { name: /Kalkulation anlegen/ })).toBeNull()
    expect(screen.queryByRole('heading', { name: /Kalkulation/ })).toBeNull()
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

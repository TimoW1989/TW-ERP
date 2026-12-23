// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Kalkulationsauftrag, Unterteil, Unterteilabgleich, Unterteilkosten } from '../../lib/api'
import { leereAgZeile, leereUtZeile, type UtZeile } from '../../lib/kalkulationFormular'
import type { Kostenbausteininfo } from '../../lib/unterteile'
import { Bausteindialog } from './Bausteindialog'
import { Teilekarte } from './Teilekarte'

// jsdom kennt showModal nicht.
HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) { this.open = true }
HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) { this.open = false }
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const teil = (nummer: number, version: number, name: string, am = 'T1'): Unterteil => ({ nummer, versionsnummer: version, menge: 1, status: 'Freigegeben', uebernommenAm: am, auftrag: { bezeichnung: name, fertiggewichtKg: 0.5 } as Kalkulationsauftrag })
const zeile = (key: number, t: Unterteil, menge = '1'): UtZeile => ({ key, nummer: `${t.nummer}/${t.versionsnummer}`, menge, teil: t })
const kosten = (t: Unterteil, bedarf: number, hk?: number, unterteile: Unterteilkosten[] = []): Unterteilkosten => ({ nummer: t.nummer, versionsnummer: t.versionsnummer, bezeichnung: t.auftrag?.bezeichnung ?? '', menge: 1, bedarf, fertigungsmenge: bedarf, herstellkosten: hk, herstellkostenJeStueck: hk === undefined ? undefined : hk / bedarf, unterteile })
const platte = teil(11, 1, 'Platte')
const rippe = teil(12, 1, 'Rippe')
const antwort = (inhalt: unknown) => vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response(JSON.stringify(inhalt), { status: 200 }))))

function Karte({ start, abgleich = [], ergebnis = [], details = true, nurLesen = false, onLeer = vi.fn(), onFertiggewicht = vi.fn() }: { start: UtZeile[]; abgleich?: Unterteilabgleich[]; ergebnis?: Unterteilkosten[]; details?: boolean; nurLesen?: boolean; onLeer?: () => void; onFertiggewicht?: (kg: string) => void }) {
  const [zeilen, setZeilen] = useState(start)
  return <fieldset disabled={nurLesen}><Teilekarte zeilen={zeilen} aendern={(f) => setZeilen((z) => f([...z]))} kosten={ergebnis} baugruppe={99} gesichert={[platte, rippe]} abgleich={abgleich} fertiggewicht="" onFertiggewicht={onFertiggewicht} feldfehler={{}} details={details} nurLesen={nurLesen} onLeer={onLeer} /></fieldset>
}
const feld = (name: string) => screen.getByLabelText(name)
const taste = (key: string, mehr: object = {}) => fireEvent.keyDown(document.activeElement ?? document.body, { key, bubbles: true, ...mehr })

describe('Teile der Baugruppe', () => {
  it('zeigt Bedarf, Herstellkosten, Summe und den Baum darunter; ohne Recht keine Kosten', () => {
    const ergebnis = [kosten(platte, 10, 144, [kosten(rippe, 40, 80)]), kosten(rippe, 20, 103)]
    const { rerender } = render(<Karte start={[zeile(1, platte), zeile(2, rippe, '2')]} ergebnis={ergebnis} />)
    const tabelle = screen.getByRole('table', { name: 'Teile der Baugruppe' })
    expect(within(tabelle).getByText('247,00')).toBeTruthy()
    expect(within(tabelle).getByText('5,15')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: /^mehr\s*zu Teil 1/ }))
    expect(within(tabelle).getByText('1 × 12/1 Rippe · Bedarf 40 Stk · 80,00 €')).toBeTruthy()
    rerender(<Karte start={[]} ergebnis={[kosten(platte, 10), kosten(rippe, 20)]} details={false} />)
    expect(screen.queryByText('HK €')).toBeNull()
    expect(screen.queryByText(/144|103/)).toBeNull()
  })

  it('Tastatur: Enter in die nächste Zeile und zum Knopf, Strg+Entf entfernt; nach dem letzten Teil meldet sich die Karte', () => {
    const onLeer = vi.fn()
    render(<Karte start={[zeile(1, platte), zeile(2, rippe)]} onLeer={onLeer} />)
    feld('Menge je Baugruppe, Teil 1').focus()
    taste('Enter')
    expect(document.activeElement).toBe(feld('Menge je Baugruppe, Teil 2'))
    taste('Enter')
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'Teil hinzufügen' }))
    feld('Menge je Baugruppe, Teil 2').focus()
    taste('Delete', { ctrlKey: true })
    expect(document.activeElement).toBe(feld('Kalkulation, Teil 1'))
    expect(onLeer).not.toHaveBeenCalled()
    taste('Delete', { ctrlKey: true })
    expect(onLeer).toHaveBeenCalledOnce()
  })

  it('Neue Zeile: Fokus auf der Nummer; die Nummer holt den Stand der Kalkulation', async () => {
    vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(new Response(JSON.stringify(/\/12\/3$/.test(url) ? teil(12, 3, 'Rippe neu') : [{ nummer: 12, versionsnummer: 3, status: 'Freigegeben', bezeichnung: 'Rippe neu', artikel: null, index: null, zeichnungsnummer: null, kunde: null, losgroesse: 1 }]), { status: 200 }))))
    render(<Karte start={[leereUtZeile()]} />)
    const nummer = feld('Kalkulation, Teil 1')
    expect(document.activeElement).toBe(nummer)
    fireEvent.change(nummer, { target: { value: '12' } })
    await screen.findByRole('link', { name: 'Rippe neu' })
    expect((feld('Kalkulation, Teil 1') as HTMLInputElement).value).toBe('12/3')
  })

  it('Neuer Stand: gemeldet, übernommen erst auf Knopfdruck, die Menge bleibt; danach ist die Meldung weg', async () => {
    antwort(teil(12, 2, 'Rippe', 'T2'))
    const abgleich: Unterteilabgleich[] = [{ position: 1, nummer: 12, versionsnummer: 1, status: 'Abgeloest', geaendert: false, neueVersion: 2, hinweise: ['Version 2 ist freigegeben.'], uebernehmbar: true }]
    render(<Karte start={[zeile(1, platte), zeile(2, rippe, '4')]} abgleich={abgleich} />)
    expect(screen.getByText('Ein Teil hat einen neuen Stand.')).toBeTruthy()
    expect((feld('Kalkulation, Teil 2') as HTMLInputElement).value).toBe('12/1')
    fireEvent.click(screen.getByRole('button', { name: 'Neuen Stand übernehmen' }))
    await waitFor(() => expect((feld('Kalkulation, Teil 2') as HTMLInputElement).value).toBe('12/2'))
    expect((feld('Menge je Baugruppe, Teil 2') as HTMLInputElement).value).toBe('4')
    expect(screen.queryByText('Ein Teil hat einen neuen Stand.')).toBeNull()
  })

  it('Gewicht der Teile lässt sich in den Kopf übernehmen; nur lesend gibt es keine Knöpfe', () => {
    const onFertiggewicht = vi.fn()
    render(<Karte start={[zeile(1, platte), zeile(2, rippe, '2')]} onFertiggewicht={onFertiggewicht} />)
    fireEvent.click(screen.getByRole('button', { name: 'Gewicht der Teile übernehmen: 1,5 kg' }))
    expect(onFertiggewicht).toHaveBeenCalledWith('1,5')
    cleanup()
    render(<Karte start={[zeile(1, platte)]} nurLesen />)
    expect(screen.queryByRole('button', { name: /hinzufügen|entfernen/ })).toBeNull()
  })
})

const zahl = (name: string, bezeichnung: string, mehr: object = {}) => ({ name, bezeichnung, einheit: null, typ: 'Zahl' as const, standard: null, min: 0, max: 100, optional: false, hinweis: null, gruppe: 'Pulver', ...mehr })
const PULVER: Kostenbausteininfo = { typ: 'pulverbeschichtung', bezeichnung: 'Pulverbeschichtung', parameter: [zahl('oberflaecheM2', 'Oberfläche je Teil'), zahl('schichtdickeUm', 'Schichtdicke', { standard: 80 }), zahl('taktMin', 'Takt je Gehänge')] }

describe('Kostenbaustein', () => {
  it('Fläche aus dem Kopf geht vor der hinterlegten; übernommen wird das Ergebnis zu genau diesen Eingaben', async () => {
    antwort({ trMin: 5, teMin: 0.6667, verbrauchJeStueckEuro: 0.156, kostenweg: ['Pulver je Teil'], meldungen: [], rechenbar: true })
    const onUebernehmen = vi.fn()
    render(<Bausteindialog info={PULVER} zeile={{ ...leereAgZeile('0030'), baustein: { typ: 'pulverbeschichtung', werte: { oberflaecheM2: 0.5, taktMin: 4 } } }} oberflaeche="0,12" onUebernehmen={onUebernehmen} onAbbrechen={vi.fn()} />)
    expect((screen.getByRole('textbox', { name: /Oberfläche je Teil/ }) as HTMLInputElement).value).toBe('0,12')
    expect((screen.getByRole('textbox', { name: /Takt je Gehänge/ }) as HTMLInputElement).value).toBe('4')
    const knopf = screen.getByRole('button', { name: 'In den Arbeitsgang übernehmen' }) as HTMLButtonElement
    expect(knopf.disabled).toBe(true)
    await screen.findByText('tr 5,00 min · te 0,6667 min · Verbrauch 0,1560 € je Stk')
    fireEvent.click(knopf)
    expect(onUebernehmen).toHaveBeenCalledWith({ typ: 'pulverbeschichtung', werte: { oberflaecheM2: 0.12, schichtdickeUm: null, taktMin: 4 } }, expect.objectContaining({ teMin: 0.6667 }))
  })

  it('keine Zahl oder nicht rechenbar: Meldung am Feld, kein Übernehmen', async () => {
    antwort({ trMin: 0, teMin: 0, verbrauchJeStueckEuro: 0, kostenweg: [], meldungen: [{ schwere: 'Fehler', text: 'Takt je Gehänge fehlt.', parameter: 'taktMin' }], rechenbar: false })
    render(<Bausteindialog info={PULVER} zeile={leereAgZeile('0030')} oberflaeche="" onUebernehmen={vi.fn()} onAbbrechen={vi.fn()} />)
    await screen.findByText('Takt je Gehänge fehlt.')
    fireEvent.change(screen.getByRole('textbox', { name: /Oberfläche je Teil/ }), { target: { value: 'groß' } })
    expect(screen.getByText('Keine Zahl.')).toBeTruthy()
    expect((screen.getByRole('button', { name: 'In den Arbeitsgang übernehmen' }) as HTMLButtonElement).disabled).toBe(true)
  })
})

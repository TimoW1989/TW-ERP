// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { ArbeitsplatzAuswahl, Detailauftrag } from '../lib/api'
import { hatUngesichertes, verwirfUngesichertes } from '../lib/ungesichert'
import { drehen, ergebnis, fraesen, lasern, leererKopf, pressen } from '../testdaten/technologien'
import { DetailDialog } from './DetailDialog'
import { Richtwertpflege } from './Richtwertpflege'

const api = vi.hoisted(() => ({ berechneDetail: vi.fn(), getRichtwerte: vi.fn(), updateRichtwert: vi.fn() }))
vi.mock('../lib/api', async (original) => ({ ...(await original<typeof import('../lib/api')>()), ...api, getBausteine: () => Promise.resolve([]) }))
vi.mock('../lib/berechtigungen', () => ({ useDarf: () => () => true }))
// jsdom kennt showModal nicht.
HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) { this.open = true }

const TECHNOLOGIEN = [drehen, fraesen, lasern, pressen]
const platz = (...technologien: string[]): ArbeitsplatzAuswahl => ({
  nummer: '2101', bezeichnung: 'Maschine', gruppe: 'X', energieGetrennt: false, gesperrt: false,
  technologien: technologien.map((kennung) => ({ kennung, bezeichnung: TECHNOLOGIEN.find((t) => t.kennung === kennung)?.bezeichnung ?? 'Sonstige' })),
})
const drehdetail: Detailauftrag = {
  technologie: 'drehen', regelwerk: 2, kopf: { ...leererKopf, werte: { ausgangsdurchmesserMm: 40 }, auswahl: { werkstoffgruppe: 'P2', schneidstoff: 'HM' } },
  aufspannungen: [{ bezeichnung: 'Futter', werkstueckwechselS: 20, ruestzeitMin: 0, elemente: [] }], schnittwertstand: [], richtwertstand: [],
}

function oeffne(teil: { arbeitsplatz?: ArbeitsplatzAuswahl | null; nummer?: string | null; detail?: Detailauftrag | null; nurLesen?: boolean } = {}) {
  const ruf = { onUebernehmen: vi.fn(), onAbbrechen: vi.fn(), onVonHand: vi.fn(), onArbeitsplatz: vi.fn() }
  render(<DetailDialog ag="0010" arbeitsplatz={teil.nummer ?? teil.arbeitsplatz?.nummer ?? null} platz={teil.arbeitsplatz ?? null} detail={teil.detail ?? null} technologien={TECHNOLOGIEN} nurLesen={teil.nurLesen} {...ruf} />)
  return ruf
}
const wahl = () => screen.queryByRole('group', { name: 'Technologie' })
const knoepfe = () => within(wahl()!).getAllByRole('button').map((b) => b.textContent)

beforeEach(() => { api.berechneDetail.mockReset().mockResolvedValue(ergebnis({})) })
afterEach(() => { cleanup(); verwirfUngesichertes() })

describe('Detaildialog: Technologie bestimmt die Angaben', () => {
  it('ohne Arbeitsplatz: erst Technologie wählen, vorher keine Angaben und keine Rechnung', () => {
    const { onArbeitsplatz } = oeffne()
    expect(screen.getByRole('heading', { name: 'Technologie wählen' })).toBeTruthy()
    expect(knoepfe()).toEqual(['Drehen', 'Fräsen', 'Lasern', 'Plattenpressen'])
    expect(screen.queryByRole('textbox')).toBeNull()
    expect(screen.queryByRole('combobox')).toBeNull()
    expect(api.berechneDetail).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button', { name: 'Arbeitsplatz im Arbeitsgang eintragen' }))
    expect(onArbeitsplatz).toHaveBeenCalledOnce()
  })

  it('nach der Wahl: Felder der Technologie, nichts vorbelegt, die Wahl allein ist keine Änderung', async () => {
    oeffne()
    fireEvent.click(screen.getByRole('button', { name: 'Drehen' }))
    const gruppe = screen.getByRole('combobox', { name: /Werkstoffgruppe/ })
    expect([gruppe, screen.getByRole('combobox', { name: /Schneidstoff/ })].map((f) => f.textContent)).toEqual(['wählen …', 'wählen …'])
    expect(document.activeElement).toBe(gruppe)
    expect(screen.getByRole<HTMLInputElement>('textbox', { name: /Ausgangs-Ø/ }).value).toBe('')
    expect(screen.getByText(/keine Prüfung gegen eine Maschine/)).toBeTruthy()
    expect(hatUngesichertes()).toBe(false)
    await waitFor(() => expect(api.berechneDetail).toHaveBeenCalled())
    expect(api.berechneDetail.mock.calls[0]?.[0]).toMatchObject({ technologie: 'drehen', kopf: { werte: {}, auswahl: {} } })
  })

  it('andere Technologie, andere Angaben: alles kommt aus der Beschreibung; Zurückwechseln verliert nichts', () => {
    oeffne()
    fireEvent.click(screen.getByRole('button', { name: 'Drehen' }))
    fireEvent.change(screen.getByRole('textbox', { name: /Ausgangs-Ø/ }), { target: { value: '42' } })
    expect(hatUngesichertes()).toBe(true)
    fireEvent.click(screen.getByRole('button', { name: 'Plattenpressen' }))
    expect(screen.getByRole('textbox', { name: /Dicke/ })).toBeTruthy()
    expect(screen.queryByRole('textbox', { name: /Ausgangs-Ø/ })).toBeNull()
    expect(screen.queryByRole('textbox', { name: /Grundrüsten/ })).toBeNull()
    expect(screen.getByRole('heading', { name: 'Pressungen und Elemente' })).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Drehen' }))
    expect(screen.getByRole<HTMLInputElement>('textbox', { name: /Ausgangs-Ø/ }).value).toBe('42')
  })

  it('eine Technologie am Arbeitsplatz steht fest, mehrere sind wählbar mit Vorschlag', () => {
    oeffne({ arbeitsplatz: platz('drehen') })
    expect(wahl()).toBeNull()
    expect(screen.getByRole('heading', { level: 2 }).textContent).toBe('Detailkalkulation Arbeitsgang 0010 · Drehen')
    cleanup()
    oeffne({ arbeitsplatz: platz('fraesen', 'drehen') })
    expect(knoepfe()).toEqual(['Fräsen', 'Drehen'])
    expect(within(wahl()!).getByRole('button', { name: 'Fräsen' }).getAttribute('aria-pressed')).toBe('true')
  })

  it('Technologie ohne Baustein und „Sonstige“: Hinweis und Zeiten von Hand statt Drehfeldern', () => {
    const { onVonHand } = oeffne({ arbeitsplatz: platz('lasern') })
    expect(screen.getByRole('heading', { name: 'Für Lasern gibt es noch keine Detailkalkulation' })).toBeTruthy()
    expect(screen.queryByRole('textbox')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Zeiten von Hand eintragen' }))
    expect(onVonHand).toHaveBeenCalledWith(false)
    cleanup()
    oeffne({ arbeitsplatz: platz('sonstige') })
    expect(screen.getByRole('heading', { name: 'Keine Detailkalkulation für diesen Arbeitsplatz' })).toBeTruthy()
  })

  it('Arbeitsplatz ohne hinterlegte Technologie nennt den Weg zur Pflege', () => {
    oeffne({ arbeitsplatz: platz() })
    expect(screen.getByText(/Am Arbeitsplatz 2101 ist keine Technologie hinterlegt/)).toBeTruthy()
    expect(screen.getByText(/am Arbeitsplatz pflegen \(CR02\)/)).toBeTruthy()
  })

  it('Detail passt nicht zum Arbeitsplatz: bleibt erhalten, Warnung, Entfernen nur ausdrücklich', () => {
    const { onVonHand } = oeffne({ arbeitsplatz: platz('lasern'), detail: drehdetail })
    expect(screen.getByText('Detail passt nicht zum Arbeitsplatz.')).toBeTruthy()
    expect(screen.getByRole<HTMLInputElement>('textbox', { name: /Ausgangs-Ø/ }).value).toBe('40')
    fireEvent.click(screen.getByRole('button', { name: 'Lasern' }))
    fireEvent.click(screen.getByRole('button', { name: 'Vorhandenes Detail entfernen' }))
    expect(onVonHand).toHaveBeenCalledWith(true)
  })

  it('Übernehmen gibt Technologie, Regelwerk und den Stand der Werte mit; Bedienanteil nur bei getrennter Personenzeit', async () => {
    const zeile = { technologie: 'plattenpressen', tabelle: 'zeiten', schluessel: ['PE', 'x'], werte: { halten: 2 }, herkunft: 'Firma', hinweis: null }
    api.berechneDetail.mockResolvedValue(ergebnis({ technologie: 'plattenpressen', regelwerk: 1, maschinenzeitMin: 60, personenzeitMin: 12, bedienanteil: 0.2, verwendeteRichtwerte: [zeile] }))
    const { onUebernehmen } = oeffne({ arbeitsplatz: platz('plattenpressen') })
    expect(await screen.findByText(/Maschinenzeit 60,00 min · Personenzeit 12,00 min je Stück\. Übernehmen setzt den Bedienanteil des Arbeitsgangs auf 0,20\./)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: /übernehmen/ }))
    expect(onUebernehmen.mock.calls[0]?.[0]).toMatchObject({ technologie: 'plattenpressen', regelwerk: 1, schnittwertstand: [], richtwertstand: [zeile] })
  })

  it('Vorgaben zeigen ihre Herkunft: Richtwert der Technologie, auch wenn der Wert übersteuert ist', async () => {
    api.berechneDetail.mockResolvedValue(ergebnis({ vorgaben: [
      { feld: 'grundruestzeitMin', wert: 45, herkunft: 'Eingabe', vorgabeWert: 40, vorgabeHerkunft: 'Arbeitsplatz 2101' },
      { feld: 'werkstueckwechselS', wert: 60, herkunft: 'Richtwert Schraubstock, 30 s · 2 Zuschnitte', vorgabeWert: 60, vorgabeHerkunft: 'Richtwert Schraubstock, 30 s · 2 Zuschnitte' },
    ] }))
    oeffne({ arbeitsplatz: platz('drehen') })
    fireEvent.change(screen.getByRole('textbox', { name: /Grundrüsten/ }), { target: { value: '45' } })
    expect(await screen.findByText('übersteuert · Vorgabe 40 min (Arbeitsplatz 2101)')).toBeTruthy()
    expect(screen.getByText('Vorgabe Richtwert Schraubstock, 30 s · 2 Zuschnitte')).toBeTruthy()
    expect(screen.getByRole<HTMLInputElement>('textbox', { name: /Werkstückwechsel/ }).placeholder).toBe('60')
    expect(screen.getByText('60 s (Vorgabe)')).toBeTruthy()
  })

  it('Pflichtfelder im Kopf werden erst rot, wenn ein Element sie braucht', async () => {
    api.berechneDetail.mockResolvedValue(ergebnis({ rechenbar: false, meldungen: [{ schwere: 'Fehler', text: 'Werkstoffgruppe fehlt.', position: null, parameter: 'werkstoffgruppe', aufspannung: null }] }))
    oeffne({ arbeitsplatz: platz('drehen') })
    const gruppe = screen.getByRole('combobox', { name: /Werkstoffgruppe/ })
    await screen.findByText(/Werkstoffgruppe fehlt/)
    expect(gruppe.getAttribute('aria-invalid')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: /Element hinzufügen/ }))
    fireEvent.click(screen.getByRole('menuitem', { name: /Längsdrehen/ }))
    await waitFor(() => expect(gruppe.getAttribute('aria-invalid')).toBe('true'))
  })
})

describe('Richtwerttabelle einer Technologie (KA11)', () => {
  const tabelle = pressen.tabellen[0]!
  const zeile = { id: 'r1', technologie: 'plattenpressen', tabelle: 'zeiten', schluessel: ['PE', 'heiß'], werte: { halten: 1.5, faktor: 2 }, herkunft: 'Richtwert', hinweis: null, version: 1, geaendertAm: '' }

  it('zeichnet Spalten aus der Definition; geänderte Werte werden als Zahl gesichert und sind „Firma“', async () => {
    api.getRichtwerte.mockResolvedValue([zeile])
    api.updateRichtwert.mockResolvedValue({ ...zeile, werte: { halten: 1.75, faktor: 2 }, herkunft: 'Firma', version: 2 })
    render(<Richtwertpflege technologie="plattenpressen" tabelle={tabelle} aendern stand={0} />)
    expect((await screen.findAllByRole('columnheader')).map((h) => h.textContent)).toEqual(['Werkstoff', 'Verfahren', 'Halten min/mm', 'Faktor', 'Herkunft', 'Aktion'])
    fireEvent.click(await screen.findByRole('button', { name: 'PE / heiß ändern' }))
    const feld = screen.getByRole('textbox', { name: 'Halten PE / heiß' })
    fireEvent.change(feld, { target: { value: 'x' } })
    fireEvent.keyDown(feld, { key: 'Enter' })
    expect(await screen.findByText('Nur Zahlen eintragen, z. B. 0,25.')).toBeTruthy()
    fireEvent.change(feld, { target: { value: '1,75' } })
    fireEvent.keyDown(feld, { key: 'Enter' })
    expect(await screen.findByText('Firma')).toBeTruthy()
    expect(api.updateRichtwert).toHaveBeenCalledWith('r1', { werte: { halten: 1.75, faktor: 2 }, hinweis: null, version: 1 })
  })

  it('ohne Änderungsrecht nur Anzeige; leere Tabelle sagt, was zu tun ist', async () => {
    api.getRichtwerte.mockResolvedValue([])
    render(<Richtwertpflege technologie="plattenpressen" tabelle={tabelle} aendern={false} stand={0} />)
    expect(await screen.findByText(/Noch keine Zeilen/)).toBeTruthy()
    expect(screen.queryByRole('button')).toBeNull()
  })
})

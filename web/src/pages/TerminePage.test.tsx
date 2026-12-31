// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { Kundenauftragskarte } from '../components/auftrag/Kundenauftragskarte'
import type { AuftragEingabe } from '../lib/auftrag'
import type { Kundenauftraege, Rueckstand, Terminzeile } from '../lib/auftragTermine'
import { auftrag, auftragsposition, einteilung } from '../testdaten/auftrag'
import { mitRechten } from '../testdaten/ich'
import { AuftragPage } from './AuftragPage'
import { TerminePage } from './TerminePage'

afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.location.hash = '' })

const SEHEN = 'auftrag.auftrag.sehen'
const VERTRIEB = [SEHEN, 'auftrag.preis.sehen', 'auftrag.auftrag.anlegen', 'auftrag.auftrag.aendern', 'auftrag.auftrag.bestaetigen']
const AV = [SEHEN, 'auftrag.termin.zusagen', 'auftrag.lieferung.melden']
function server(antwort: (url: string, inhalt: unknown) => unknown) {
  const rufe: { url: string; methode: string; inhalt: unknown }[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const inhalt: unknown = typeof init?.body === 'string' ? JSON.parse(init.body) : null
    rufe.push({ url, methode: init?.method ?? 'GET', inhalt })
    return Promise.resolve(new Response(JSON.stringify(url.endsWith('/stamm') ? { einheiten: [], endungen: [], arten: [] } : antwort(url, inhalt) ?? []), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  }))
  return rufe
}
const zeige = (kind: ReactNode, rechte: string[]) => render(<>{mitRechten(rechte, kind)}</>)
const zeile = (teil: Partial<Terminzeile> = {}): Terminzeile => ({
  auftrag: '3000001', position: 10, einteilung: 1, termin: '2027-03-15', verzug: 4, kunde: 'Demokunde', partner: '100001', bestellnummer: 'B-1', artikel: '50000001', index: 'A', zeichnungsnummer: 'Z-1', bezeichnung: 'Lagerbuchse', menge: 300, geliefert: 250, offen: 50,
  einheitText: 'Stk', wunschtermin: null, halt: false, aenderung: false, betreuer: 'Demo Vertrieb', waehrung: 'EUR', ...teil,
})
const rueckstand: Rueckstand = {
  stichtag: '2027-03-19', lieferungen: 1, verzug: 4, wert: [{ waehrung: 'EUR', betrag: 690 }], kunden: [{ partner: '100001', kunde: 'Demokunde', lieferungen: 1, auftraege: 1, aeltester: '2027-03-15', verzug: 4, wert: [{ waehrung: 'EUR', betrag: 690 }] }],
  kundenGesamt: 1, termintreue: 50, treueAlle: 2, treueTage: 90,
}
const liste = (zeilen: Terminzeile[]) => ({ zeilen, treffer: zeilen.length, gesamt: zeilen.length, seite: 1, groesse: 50 })

describe('Versandtermine (VA06)', () => {
  it('Arbeitsvorbereitung: Rückstand ohne Betrag, von der Zeile mit einem Klick zur Liefermeldung', async () => {
    server((u) => (u.includes('/rueckstand') ? { ...rueckstand, wert: undefined, kunden: rueckstand.kunden.map((k) => ({ ...k, wert: undefined })) } : liste([zeile(), zeile({ auftrag: '3000002', halt: true, verzug: 0 })])))
    zeige(<TerminePage onOpen={vi.fn()} />, AV)
    expect((await screen.findByRole('link', { name: 'Lieferung melden zu Auftrag 3000001, Position 10' })).getAttribute('href')).toBe('#/lieferung-melden/3000001')
    // Auf Halt geht nichts hinaus.
    expect(screen.queryByRole('link', { name: /Auftrag 3000002/ })).toBeNull()
    expect(screen.getAllByText('50 von 300 Stk')).toHaveLength(2)
    expect(screen.getByText('seit 4 Arbeitstagen')).toBeTruthy()
    expect(await screen.findByText(/^1 Lieferung überfällig, die älteste seit 4 Arbeitstagen$/)).toBeTruthy()
    expect(screen.queryByText(/€/)).toBeNull()
    expect(screen.queryByRole('columnheader', { name: 'Wert' })).toBeNull()
  })

  it('ein Klick auf den Kunden zeigt seinen Rückstand, der nächste hebt es auf', async () => {
    window.location.hash = '#/versandtermine'
    const rufe = server((u) => (u.includes('/rueckstand') ? rueckstand : liste([zeile({ wert: 690 })])))
    zeige(<TerminePage onOpen={vi.fn()} />, VERTRIEB)
    const kunde = within(await screen.findByRole('list', { name: 'Rückstand je Kunde' })).getByRole('button', { name: 'Demokunde' })
    fireEvent.click(kunde)
    await waitFor(() => expect(rufe.at(-1)?.url).toBe('/api/auftrag/termine?zeitraum=Ueberfaellig&kunde=100001&sortierung=termin'))
    expect(kunde.getAttribute('aria-pressed')).toBe('true')
    fireEvent.click(screen.getByRole('button', { name: 'Kunde Demokunde: Filter aufheben' }))
    await waitFor(() => expect(rufe.at(-1)?.url).toBe('/api/auftrag/termine?zeitraum=Ueberfaellig&sortierung=termin'))
    expect(screen.queryByRole('link', { name: /^Lieferung melden/ })).toBeNull()
  })
})

describe('Aufträge am Kunden (BP03)', () => {
  const k: Kundenauftraege = {
    auftraege: 3, offen: 7, ueberfaellig: 1, lieferungen: [zeile()], unbestaetigtGesamt: 4, unbestaetigt: [{ nummer: '3000009', bestellnummer: null, eingang: '2027-03-18', wunschtermin: null }], rahmen: [],
    umsatz: [{ waehrung: 'EUR', jahr: 2027, offen: 690, geliefert: 6210, geliefertVorjahr: 0 }],
  }
  it('zeigt Lieferungen, Unbestätigtes und Umsatz, mit Sprung in die Listen', async () => {
    server(() => k)
    zeige(<Kundenauftragskarte nummer="100001" />, VERTRIEB)
    expect((await screen.findByRole('link', { name: 'Alle 7 offenen Lieferungen' })).getAttribute('href')).toBe('#/versandtermine?kunde=100001&zeitraum=Alle')
    expect(screen.getByText(/^6\.210,00\s€$/)).toBeTruthy()
    expect(screen.getByText('und 3 weitere')).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Auftrag anlegen' }).getAttribute('href')).toBe('#/auftrag-anlegen/100001')
  })
  it('ohne Preisrecht kein Umsatz, ohne Anlegerecht kein Knopf', async () => {
    server(() => ({ ...k, umsatz: undefined }))
    zeige(<Kundenauftragskarte nummer="100001" />, AV)
    await screen.findByRole('link', { name: 'Auftrag 3000001' })
    expect(screen.queryByText(/€|Geliefert/)).toBeNull()
    expect(screen.queryByRole('link', { name: 'Auftrag anlegen' })).toBeNull()
  })
})

describe('Wiederholteil (VA01)', () => {
  const neu = auftrag({ nummer: '', bestellnummer: null, positionen: [auftragsposition({ index: 'B', preis: 19 }), auftragsposition({ id: 'p20', nummer: 20, artikel: '50000002', bezeichnung: 'Achse', menge: 5 })] })
  const vorlage = { auftrag: '3000001', eingang: '2026-11-02', neu, hinweise: [{ position: 10, text: 'Index B statt A.', warnung: true }], preishinweise: [{ position: 20, text: 'Preis 19,00 € statt 18,32 €.', warnung: true }] }

  it('übernimmt alle Positionen, nennt die Unterschiede und legt mit Bezug an', async () => {
    const rufe = server((u) => (u.endsWith('/vorlage') ? vorlage : u.endsWith('/rechnen') ? neu : /auftraege$/.test(u) ? { ...neu, nummer: '3000050' } : undefined))
    zeige(<AuftragPage vorlage="3000001" onOpen={vi.fn()} />, VERTRIEB)
    await screen.findByText('Aus Auftrag 3000001 vom 02.11.2026 übernommen.')
    expect(within(screen.getByRole('list', { name: 'Seitdem geändert' })).getAllByRole('listitem').map((x) => x.textContent)).toEqual(['1. 50000001: Index B statt A.', '2. 50000002: Preis 19,00 € statt 18,32 €.'])
    await waitFor(() => expect(rufe.some((r) => r.url.endsWith('/rechnen'))).toBe(true))
    fireEvent.change(screen.getByLabelText(/^Bestellnummer/), { target: { value: 'B-2' } })
    fireEvent.click(screen.getByRole('button', { name: /^Anlegen Strg|^Anlegen$/ }))
    await waitFor(() => expect(rufe.some((r) => r.methode === 'POST' && /auftraege$/.test(r.url))).toBe(true))
    const gesendet = rufe.find((r) => r.methode === 'POST' && /auftraege$/.test(r.url))?.inhalt as AuftragEingabe
    expect(gesendet).toMatchObject({ vorlage: '3000001', partner: '100001', bestellnummer: 'B-2' })
    // Preis und Index kommen vom Server; hier steht nur, was bestellt ist.
    expect(gesendet.positionen.map((p) => [p.id, p.art, p.artikel, p.menge, p.index, p.preis, p.vonHand])).toEqual([[null, 'Artikel', '50000001', 60, null, null, false], [null, 'Artikel', '50000002', 5, null, null, false]])
  })

  it('„Zuletzt bestellt“: ein Klick füllt die leere Zeile', async () => {
    const einzeln = { ...vorlage, neu: { ...neu, positionen: [auftragsposition()] }, preishinweise: [] }
    const rufe = server((u) => (u.endsWith('/zuletzt') ? [{ auftrag: '3000001', position: 10, artikel: '50000001', index: 'A', zeichnungsnummer: 'Z-1', bezeichnung: 'Lagerbuchse', masse: null, menge: 60, einheitText: 'Stk', eingang: '2026-11-02' }]
      : u.includes('/vorlage') ? einzeln : u.endsWith('/rechnen') ? auftrag({ nummer: '', positionen: [] }) : undefined))
    zeige(<AuftragPage partner="100001" onOpen={vi.fn()} />, VERTRIEB)
    fireEvent.click(await screen.findByRole('button', { name: '50000001 Lagerbuchse übernehmen' }))
    await screen.findByText('Index B statt A.')
    expect(rufe.some((r) => r.url.endsWith('/auftraege/3000001/vorlage?position=10'))).toBe(true)
    expect(screen.getByLabelText<HTMLInputElement>('Menge, neue Position 1').value).toBe('60')
    expect(screen.queryByLabelText('Menge, neue Position 2')).toBeNull()
  })

  it('aus VA06 steht „Lieferung melden“ gleich offen', async () => {
    const a = auftrag({ status: 'Bestaetigt', offen: [], positionen: [auftragsposition({ status: 'Bestaetigt', einteilung: einteilung({ bestaetigterTermin: '2027-03-15' }) })] })
    server((u) => (/auftraege\/3000001$/.test(u) ? a : undefined))
    zeige(<AuftragPage nummer="3000001" liefern onOpen={vi.fn()} />, AV)
    expect(await screen.findByLabelText(/^Lieferschein/)).toBe(document.activeElement)
  })
})

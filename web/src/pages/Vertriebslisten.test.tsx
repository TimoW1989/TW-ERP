// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { isoDate } from '../lib/datum'
import * as seitenmeldung from '../lib/seitenmeldung'
import { mitRechten } from '../testdaten/ich'
import { AnfragePage } from './AnfragePage'
import { AngebotAnlegenPage } from './AngebotAnlegenPage'
import { AngebotePage } from './AngebotePage'
import { MaterialpreisePage } from './MaterialpreisePage'
import { NachfassenPage } from './NachfassenPage'
import { PreiseAendernPage } from './PreiseAendernPage'
import { VereinbarungenPage } from './VereinbarungenPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.location.hash = '' })

const seite = (zeilen: object[], gesamt = zeilen.length) => ({ zeilen, treffer: zeilen.length, gesamt, seite: 1, groesse: 50 })
function server(antwort: (url: string) => unknown) {
  vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(new Response(JSON.stringify(antwort(url)), { headers: { 'Content-Type': 'application/json' } }))))
}
const zeige = (kind: ReactNode, rechte: string[] = []) => render(<>{mitRechten(rechte, kind)}</>)
const text = (e: Element | null = document.body) => (e?.textContent ?? '').replace(/\u00a0/g, ' ')
const nichts = () => undefined

describe('Angebotswert in VA22 und VA25', () => {
  const zeile = (nummer: string, mehr: object) => ({
    id: nummer, nummer, versionsnummer: 1, partner: null, kunde: 'Demokunde', anfrage: null, kundenreferenz: null, status: 'Versendet', angebotsdatum: '2027-01-10', gueltigBis: '2099-02-10', netto: null, angebotswert: 0, waehrung: 'EUR', betreuer: null,
    geaendertAm: '2027-01-10T08:00:00Z', versendetAm: null, nachfassenAm: null, abgelaufen: false, faellig: false, freigabe: 'Keine', letzteNotiz: null, letzteNotizAm: null, offenerWert: null, ...mehr,
  })
  it.each([['VA22', <AngebotePage key="a" onOpen={nichts} />], ['VA25', <NachfassenPage key="n" onOpen={nichts} />]])('%s: leer ist kein „bis 0,00 €“, eine Teilabsage nennt den offenen Wert daneben', async (_, kind) => {
    server(() => seite([zeile('2000001', {}), zeile('2000002', { angebotswert: 916 }), zeile('2000003', { netto: 1436.4, angebotswert: 1436.4, offenerWert: 718.2 })]))
    zeige(kind)
    const reihe = async (nummer: string) => text((await screen.findByText(new RegExp(`^${nummer}`))).closest('tr'))
    expect(await reihe('2000001')).not.toContain('0,00')
    expect(await reihe('2000002')).toContain('bis 916,00 €')
    expect(await reihe('2000003')).toContain('1.436,40 €')
    expect(await reihe('2000003')).toContain('noch offen 718,20 €')
  })
})

describe('Angebot anlegen (VA21)', () => {
  it('sagt ohne Suche, dass keine Anfrage offen ist, statt von einem Filter zu reden', async () => {
    server(() => seite([], 12))
    zeige(<AngebotAnlegenPage onOpen={nichts} />)
    expect(await screen.findByText(/^Keine offene Anfrage\./)).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Filter zurücksetzen' })).toBeNull()
  })
})

describe('Preispflege', () => {
  it('VK19 nennt eine abgelöste Vereinbarung abgelöst und wodurch', async () => {
    const v = { id: 'v1', nummer: 'V-000001', kunde: '100001', kundenname: 'Demokunde', artikel: '30000001', index: null, artikelBezeichnung: null, waehrung: 'EUR', einheit: 'KG', preismenge: 1, stufen: [{ abMenge: 0, preis: 6.1 }], gueltigAb: '2027-01-01', gueltigBis: null, stand: 'Abgeloest', abgeloestDurch: 'V-000002', beleg: 'Bestellung 4711', objekt: null, transaktion: null, bemerkung: null, endegrund: null, erstelltVon: 'x', geaendertAm: '2027-01-01T08:00:00Z', version: 1 }
    server(() => seite([v]))
    zeige(<VereinbarungenPage onOpen={nichts} />)
    const reihe = (await screen.findByText('V-000001')).closest('tr')
    expect(text(reihe)).toContain('abgelöst')
    expect(text(reihe)).toContain('durch V-000002')
    fireEvent.click(screen.getByLabelText('Stand'))
    expect(await screen.findByRole('option', { name: 'abgelöst' })).toBeTruthy()
  })
  it.each([['2099-03-01', 'Sie wirkt ab 01.03.2099; bis dahin gilt der bisherige Preis.'], [isoDate(new Date()), 'Sie wirkt sofort in der Preisauskunft.']])('VK19 sagt beim Anlegen ab %s, ab wann der Preis wirkt', async (gueltigAb, meldung) => {
    // jsdom kennt keine modalen Dialoge.
    HTMLDialogElement.prototype.showModal = function () { this.open = true }
    HTMLDialogElement.prototype.close = function () { this.open = false }
    const melde = vi.spyOn(seitenmeldung, 'meldeNachWechsel').mockImplementation(nichts)
    server((url) => (url.endsWith('/pruefen') ? { hinweise: [] } : url.includes('/vereinbarungen') && !url.includes('?') ? { hinweise: [], vereinbarung: { nummer: 'V-000009' } } : seite([])))
    zeige(<VereinbarungenPage onOpen={nichts} />, ['preise.vereinbarung.aendern'])
    fireEvent.click(await screen.findByRole('button', { name: 'Vereinbarung anlegen' }))
    const dialog = within(await screen.findByRole('dialog'))
    fireEvent.change(dialog.getByLabelText(/^Gültig ab/), { target: { value: gueltigAb } })
    fireEvent.change(dialog.getByLabelText(/^Nummer/), { target: { value: '4711' } })
    fireEvent.change(dialog.getByLabelText('Preis Stufe 1'), { target: { value: '6,10' } })
    fireEvent.click(dialog.getByRole('button', { name: 'Anlegen' }))
    await waitFor(() => expect(melde).toHaveBeenCalledWith('Vereinbarung V-000009 angelegt.', meldung))
  })
  it('VK16 zeigt am alten Preis den letzten Tag, wenn ein neuer folgt', async () => {
    const p = { id: 'e1', material: 'PE1000', bezeichnung: 'Polyethylen', artikel: null, werkstoff: 'PE1000', sorte: null, form: null, dickeVon: null, dickeBis: null, einheit: 'KG', preismenge: 1, preis: 7, gueltigAb: '2027-01-01', gueltigBis: null, giltBis: '2027-03-31', stand: 'Gueltig', bemerkung: null, ausUebernahme: false, geaendertVon: 'x', geaendertAm: '2027-01-01T08:00:00Z', version: 1 }
    server((url) => (url.includes('/uebernahme') ? { offen: false, quelle: null, zeilen: [], lauf: null } : url.includes('/einsatz') ? seite([p]) : url.includes('/stamm') ? { formen: [], einheiten: { feste: [], eigene: [] } } : []))
    zeige(<MaterialpreisePage />, ['preise.einsatz.sehen'])
    const reihe = (await screen.findByText('Polyethylen')).closest('tr')
    expect(text(reihe)).toContain('31.03.2027')
    expect(text(reihe)).toContain('dann neuer Preis')
    expect(text(reihe)).not.toContain('offen')
  })
  it('VK15 zeigt in der Vorschau gleich alte und neue Preise, auch bei mehreren Listen', async () => {
    const liste = (nummer: string) => ({ nummer, version: 1, bezeichnung: `Liste ${nummer}`, kunde: null, kundenname: null, waehrung: 'EUR', gueltigAb: '2027-01-01', gueltigBis: null, gueltigBisNeu: null, zeilen: 1, betroffen: 1, gleich: 0, hindernis: null })
    server((url) => url.endsWith('/auswahl') ? ['500000', '500001'].map((n) => ({ ...liste(n), seit: '2027-01-01', entwurf: null }))
      : url.endsWith('/laeufe') ? [] : url.endsWith('/vorschau') ? [liste('500000'), liste('500001')]
      : [{ nr: 1, text: 'PE1000', basis: 'KG', preismenge: 1, alt: [{ abMenge: 0, preis: 6.8 }], neu: [{ abMenge: 0, preis: 7.07 }], betroffen: true, fehler: null }])
    zeige(<PreiseAendernPage />)
    fireEvent.click(await screen.findByLabelText('Alle angezeigten wählen'))
    fireEvent.change(screen.getByLabelText(/^Wert/), { target: { value: '4' } })
    fireEvent.change(screen.getByLabelText(/^Gültig ab/), { target: { value: '2099-01-01' } })
    fireEvent.click(screen.getByRole('button', { name: 'Vorschau' }))
    // 6,80 × 1,04 = 7,072 → 7,07
    for (const n of ['500000', '500001']) {
      const tabelle = await screen.findByRole('table', { name: `Preise alt und neu, ${n}` })
      await waitFor(() => expect(text(tabelle)).toContain('6,80 €'))
      expect(text(tabelle)).toContain('7,07 €')
    }
    fireEvent.click(screen.getByRole('button', { name: /^500000\/1/ }))
    expect(screen.queryByRole('table', { name: 'Preise alt und neu, 500000' })).toBeNull()
  })
})

describe('Anfrage anlegen (KA21)', () => {
  it('meldet eine einzelne Zeile ohne Zeichnungsnummer und schickt Zuschnitte ins Angebot', async () => {
    server((url) => (url.includes('/vorlagen') ? { vorlagen: [] } : url.includes('/stamm') ? { formen: [], einheiten: { feste: [], eigene: [] } } : []))
    zeige(<AnfragePage nummer={null} onOpen={nichts} />, ['kalkulation.anfrage.aendern'])
    const gruppe = within(await screen.findByRole('group', { name: 'Einzelne Position' }))
    expect(gruppe.getByRole('link', { name: 'VA21' }).getAttribute('href')).toBe('#/angebot-anlegen')
    fireEvent.change(gruppe.getByLabelText('Bezeichnung'), { target: { value: 'Platte 300 × 200' } })
    fireEvent.keyDown(gruppe.getByLabelText('Bezeichnung'), { key: 'Enter' })
    const feld = gruppe.getByLabelText(/^Zeichnung/)
    expect(feld.getAttribute('aria-invalid')).toBe('true')
    expect(gruppe.getByRole('alert').textContent).toContain('Zeichnungsnummer fehlt')
    expect(document.activeElement).toBe(feld)
    fireEvent.change(feld, { target: { value: 'Z-1' } })
    expect(gruppe.queryByRole('alert')).toBeNull()
  })
})

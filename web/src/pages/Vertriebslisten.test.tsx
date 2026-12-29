// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { isoDate } from '../lib/datum'
import { Auftragsknopf } from '../components/auftrag/Auftragsknopf'
import * as seitenmeldung from '../lib/seitenmeldung'
import { mitRechten } from '../testdaten/ich'
import { AnfragePage } from './AnfragePage'
import { AngebotAnlegenPage } from './AngebotAnlegenPage'
import { AngebotePage } from './AngebotePage'
import { AuftraegePage } from './AuftraegePage'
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

describe('Suche über alle Stände', () => {
  const zeile = { id: 'x', nummer: '2000007', versionsnummer: 1, partner: null, kunde: 'Demokunde', anfrage: null, kundenreferenz: null, status: 'Angenommen', angebotsdatum: '2027-01-10', gueltigBis: '2027-02-10', netto: 100, angebotswert: 100, waehrung: 'EUR', betreuer: null,
    geaendertAm: '2027-01-10T08:00:00Z', versendetAm: null, nachfassenAm: null, abgelaufen: false, faellig: false, freigabe: 'Keine', letzteNotiz: null, letzteNotizAm: null, offenerWert: null, restOffen: false }
  it.each([['VA22', '/angebote', <AngebotePage key="a" onOpen={nichts} />], ['VA25', '/angebote-nachfassen', <NachfassenPage key="n" onOpen={nichts} />]])('%s nennt Treffer in anderen Ständen und zeigt sie auf Klick', async (_, pfad, kind) => {
    window.location.hash = `#${pfad}?suche=Spannpratze`
    server((url) => (url.includes('alleStaende=true') ? { ...seite([zeile], 9), andereStaende: 0 } : { ...seite([], 9), andereStaende: 1 }))
    zeige(kind)
    fireEvent.click(await screen.findByRole('button', { name: '1 Treffer in anderen Ständen anzeigen' }))
    expect(await screen.findByText('2000007/1')).toBeTruthy()
    expect(text()).toContain('bestellt')
    expect(window.location.hash).toContain('Spannpratze')
    fireEvent.click(screen.getByRole('button', { name: 'Nur die Auswahl zeigen' }))
    expect(await screen.findByRole('button', { name: '1 Treffer in anderen Ständen anzeigen' })).toBeTruthy()
  })
  it('„Filter zurücksetzen“ behält die Suche; ist nichts gefiltert, lässt sie sich leeren', async () => {
    window.location.hash = '#/angebote?suche=nichtda&status=Entwurf'
    server((url) => (url.includes('suche=') ? { ...seite([], 9), andereStaende: 0 } : { ...seite([zeile], 9), andereStaende: 0 }))
    zeige(<AngebotePage onOpen={nichts} />)
    fireEvent.click(await screen.findByRole('button', { name: 'Filter zurücksetzen' }))
    expect(window.location.hash).toBe('#/angebote?suche=nichtda')
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Filter zurücksetzen' })).toBeNull())
    fireEvent.click(screen.getByRole('button', { name: 'Suche leeren' }))
    expect(await screen.findByText('2000007/1')).toBeTruthy()
    expect(screen.getByLabelText<HTMLInputElement>('Suche').value).toBe('')
  })
})

describe('Suche ohne genauen Treffer', () => {
  const angebot = { id: 'x', nummer: '2000007', versionsnummer: 1, partner: null, kunde: 'Demokunde', anfrage: null, kundenreferenz: null, status: 'Versendet', angebotsdatum: '2027-01-10', gueltigBis: '2099-02-10', netto: 100, angebotswert: 100, waehrung: 'EUR', betreuer: null,
    geaendertAm: '2027-01-10T08:00:00Z', versendetAm: null, nachfassenAm: null, abgelaufen: false, faellig: false, freigabe: 'Keine', letzteNotiz: null, letzteNotizAm: null, offenerWert: null, restOffen: false }
  it('kennzeichnet ähnliche Treffer; Enter öffnet dann nichts ungefragt', async () => {
    window.location.hash = '#/angebote?suche=Halteplatten'
    server(() => ({ ...seite([angebot], 9), andereStaende: 0, aehnlich: true }))
    const oeffne = vi.fn()
    zeige(<AngebotePage onOpen={oeffne} />)
    expect(await screen.findByText('„Halteplatten“ gibt es so nicht.')).toBeTruthy()
    fireEvent.keyDown(screen.getByLabelText('Suche'), { key: 'Enter' })
    expect(oeffne).not.toHaveBeenCalled()
  })
  it('ist die Liste leer, stehen die Treffer in anderen Ständen dort, wo man hinsieht', async () => {
    window.location.hash = '#/angebote?suche=Spannpratze'
    server((url) => (url.includes('alleStaende=true') ? { ...seite([angebot], 9), andereStaende: 0 } : { ...seite([], 9), andereStaende: 2 }))
    zeige(<AngebotePage onOpen={nichts} />)
    const zelle = (await screen.findByText(/^Alle 2 Treffer haben einen anderen Stand/)).closest('td') as HTMLElement
    fireEvent.click(within(zelle).getByRole('button', { name: 'Treffer anzeigen' }))
    expect(await screen.findByText('2000007/1')).toBeTruthy()
  })
  it('VA05 grenzt den Eingang ein', async () => {
    const urls: string[] = []
    server((url) => { urls.push(url); return seite([], 9) })
    zeige(<AuftraegePage onOpen={nichts} />)
    fireEvent.change(await screen.findByLabelText('Eingang von'), { target: { value: '2027-01-01' } })
    fireEvent.change(screen.getByLabelText('bis'), { target: { value: '2027-01-31' } })
    await waitFor(() => expect(urls.at(-1)).toContain('von=2027-01-01&bis=2027-01-31'))
  })
})

describe('Termine in VA05', () => {
  const zeile = (mehr: object) => ({ nummer: '3000001', kunde: 'Demokunde', partner: '100001', bestellnummer: 'B-1', eingang: '2027-01-10', status: 'Bestaetigt', wartetAuf: null, termin: '2999-02-01', wunschtermin: null, positionen: 3, offen: 0, waehrung: 'EUR', betreuer: null, angebot: null,
    geaendertAm: '2027-01-10T08:00:00Z', terminBis: '2999-02-01', termine: 1, wunschterminBis: null, wunschtermine: 0, einzeltermine: [], ...mehr })
  it('zeigt die Spanne und die Termine je Position mit einem Klick, ohne den Auftrag zu öffnen', async () => {
    const oeffne = vi.fn()
    server(() => seite([zeile({ termin: '2999-02-01', terminBis: '2999-02-15', termine: 2, offen: 1, einzeltermine: [{ position: 10, bezeichnung: 'Buchse', termin: '2999-02-01', wunschtermin: null }, { position: 20, bezeichnung: 'Ring', termin: '2999-02-15', wunschtermin: null }, { position: 30, bezeichnung: 'Bolzen', termin: null, wunschtermin: '2999-02-20' }] })]))
    zeige(<AuftraegePage onOpen={oeffne} />)
    const knopf = await screen.findByRole('button', { name: 'Termine je Position, Auftrag 3000001' })
    expect(text(knopf.closest('tr'))).toContain('01.02. – 15.02.2999 (2 Termine)')
    expect(text(knopf.closest('tr'))).toContain('1 offen')
    expect(screen.queryByText(/Bolzen/)).toBeNull()
    fireEvent.click(knopf)
    expect(knopf.getAttribute('aria-expanded')).toBe('true')
    const liste = await screen.findByRole('list', { name: 'Termine je Position, Auftrag 3000001' })
    expect([...liste.querySelectorAll('li')].map((x) => text(x))).toEqual(['10 Buchse: 01.02.2999', '20 Ring: 15.02.2999', '30 Bolzen: noch kein Termin, Wunsch 20.02.2999'])
    expect(oeffne).not.toHaveBeenCalled()
  })
  it('nennt einen einzigen Termin ohne Spanne und über das Jahr hinweg beide Jahre', async () => {
    server(() => seite([zeile({}), zeile({ nummer: '3000002', termin: '2998-12-20', terminBis: '2999-01-08', termine: 3 })]))
    zeige(<AuftraegePage onOpen={nichts} />)
    expect(text((await screen.findByText('3000001')).closest('tr'))).toContain('01.02.2999')
    expect(text(screen.getByText('3000001').closest('tr'))).not.toContain('Termine')
    expect(text(screen.getByText('3000002').closest('tr'))).toContain('20.12.2998 – 08.01.2999 (3 Termine)')
  })
})

describe('Auftrag je Bestellung', () => {
  it('führt zum vorhandenen Auftrag und legt den zur zweiten Bestellung an', async () => {
    const gesendet: unknown[] = []
    vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
      if (init?.method === 'POST') gesendet.push(JSON.parse(String(init.body)))
      const antwort = url.includes('/angebote/') ? { nummer: '2000001', version: 1, angenommen: true, stand: 'bestellt', kunde: 'Demokunde', auftrag: null, bestellungen: [{ nummer: 1, bestellnummer: 'RO-1', bestelldatum: '2027-01-20', auftrag: '3000001' }, { nummer: 2, bestellnummer: 'RO-2', bestelldatum: '2027-02-03', auftrag: null }] } : { nummer: '3000002' }
      return Promise.resolve(new Response(JSON.stringify(antwort), { headers: { 'Content-Type': 'application/json' } }))
    }))
    const oeffne = vi.fn()
    zeige(<Auftragsknopf angebot="2000001" stand={1} onOpen={oeffne} onFehler={nichts} />, ['auftrag.auftrag.sehen', 'auftrag.auftrag.anlegen'])
    expect((await screen.findByRole('link', { name: 'Auftrag 3000001' })).getAttribute('href')).toContain('3000001')
    fireEvent.click(screen.getByRole('button', { name: 'Auftrag anlegen zu RO-2' }))
    await waitFor(() => expect(oeffne).toHaveBeenCalledWith({ page: 'auftrag', nummer: '3000002' }))
    expect(gesendet[0]).toMatchObject({ angebot: '2000001', angebotsbestellung: 2 })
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
    server((url) => url.endsWith('/auswahl') ? ['500000', '500001'].map((n) => ({ ...liste(n), bezeichnung: n === '500000' ? 'Frästeile' : 'Drehkörper', seit: '2027-01-01', entwurf: null }))
      : url.endsWith('/laeufe') ? [] : url.endsWith('/vorschau') ? [liste('500000'), liste('500001')]
      : [{ nr: 1, text: 'PE1000', basis: 'KG', preismenge: 1, alt: [{ abMenge: 0, preis: 6.8 }], neu: [{ abMenge: 0, preis: 7.07 }], betroffen: true, fehler: null }])
    zeige(<PreiseAendernPage />)
    // Gesucht wird wie in jeder Liste: Umschrift und Wörter in beliebiger Reihenfolge.
    const suche = await screen.findByLabelText('Suchen')
    for (const [getippt, da] of [['fraesteile 500000', true], ['FRÄSTEILE', true], ['kunden alle', true], ['drehteile', false]] as const) {
      fireEvent.change(suche, { target: { value: getippt } })
      expect(screen.queryByText('Frästeile') !== null, getippt).toBe(da)
    }
    fireEvent.change(suche, { target: { value: '' } })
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
  it('sagt bei leerer Tabelle, was zu tun ist, und schickt Zuschnitte ins Angebot', async () => {
    server((url) => (url.includes('/vorlagen') ? { vorlagen: [] } : url.includes('/stamm') ? { formen: [], einheiten: { feste: [], eigene: [] } } : []))
    zeige(<AnfragePage nummer={null} onOpen={nichts} />, ['kalkulation.anfrage.aendern'])
    expect((await screen.findByText(/^Noch kein Teil\./)).textContent).toContain('die erste Zeile eintippen')
    expect(screen.getByRole('link', { name: 'VA21' }).getAttribute('href')).toBe('#/angebot-anlegen')
    fireEvent.change(screen.getByLabelText('Bezeichnung, Zeile 1'), { target: { value: 'Platte 300 × 200' } })
    expect(screen.queryByText(/^Noch kein Teil\./)).toBeNull()
  })
})

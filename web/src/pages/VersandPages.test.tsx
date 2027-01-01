// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { RueckfrageDialog } from '../components/RueckfrageDialog'
import type { Ausleihzeile, Pruefmittel } from '../lib/pruefmittel'
import type { Position, Sendung } from '../lib/pruefmittelversand'
import { mitRechten } from '../testdaten/ich'
import { PruefmittelausgabePage } from './PruefmittelausgabePage'
import { SendungenPage } from './SendungenPage'
import { SendungPage } from './SendungPage'

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.location.hash = '' })

const WERKER = ['pruefmittel.pruefmittel.sehen', 'pruefmittel.pruefmittel.sperren', 'pruefmittel.ausgabe.buchen']
const AV = ['pruefmittel.pruefmittel.sehen', 'pruefmittel.pruefmittel.sperren', 'pruefmittel.sendung.bearbeiten', 'pruefmittel.kalibrierung.erfassen', 'dms.dokument.ablegen']
const BEAUFTRAGTER = [...AV, 'pruefmittel.kalibrierung.abschliessen', 'pruefmittel.kosten.sehen']

type Antwort = (url: string, methode: string) => unknown
function server(antwort: Antwort) {
  const rufe: { url: string; methode: string; inhalt: unknown }[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const methode = init?.method ?? 'GET'
    rufe.push({ url, methode, inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) : null })
    const a = url.endsWith('/aenderungen') ? [] : url.endsWith('/dms/stamm') ? { maxMegabyte: 50, endungen: ['.pdf'] } : await antwort(url, methode)
    return a instanceof Response ? a : new Response(JSON.stringify(a ?? []), { status: 200, headers: { 'Content-Type': 'application/json' } })
  }))
  return { rufe, gebucht: () => rufe.filter((r) => r.methode !== 'GET').map((r) => [r.url.replace('/api/pruefmittel', ''), r.inhalt]) }
}
const zeige = (kind: ReactNode, rechte: string[]) => render(<>{mitRechten(rechte, <>{kind}<RueckfrageDialog /></>)}</>)
const problem = (status: number, detail: string) => new Response(JSON.stringify({ title: 'Abgelehnt', detail }), { status, headers: { 'Content-Type': 'application/problem+json' } })
const seite = (zeilen: unknown[]) => ({ zeilen, treffer: zeilen.length, gesamt: zeilen.length, seite: 1, groesse: 50 })
const scanne = (code: string) => { for (const key of code) fireEvent.keyDown(document.activeElement ?? document.body, { key }); fireEvent.keyDown(document.activeElement ?? document.body, { key: 'Enter' }) }

/** Erst mit dem Fokus im Scanfeld hört die Seite zu; ein Scan davor ginge unter Last verloren. */
const bereit = () => waitFor(() => expect(document.activeElement?.className).toContain('tw-rm-eingabe'))

const AUSGABE: Ausleihzeile = { id: 'a1', pruefmittel: 'PM-00001', bezeichnung: 'Messschieber', seriennummer: null, an: 'Muster', arbeitsplatz: '2101', seit: '2027-01-04T06:00:00Z', ausgegebenVon: 'muster', zurueckAm: null, zurueckVon: null, rueckgabe: null, hindernis: null }
const ZIELE = { ich: 'Muster', personen: ['Muster', 'Beispiel'], arbeitsplaetze: [{ nummer: '2101', bezeichnung: 'Drehen' }] }

describe('Ausgabe (PM21)', () => {
  /** Kleiner Bestand: Was ausgegeben ist, merkt sich der Server. */
  const bestand = (rueckgabe: Partial<Ausleihzeile> = {}) => {
    let offen: Ausleihzeile | null = null
    return server((u, m) => {
      if (u.endsWith('/ziele')) return ZIELE
      if (m === 'POST' && u.endsWith('/ausgaben')) return (offen = AUSGABE)
      if (m === 'POST' && u.endsWith('/rueckgabe')) { offen = null; return { ...AUSGABE, zurueckAm: '2027-01-04T07:00:00Z', rueckgabe: 'InOrdnung', ...rueckgabe } }
      if (u.endsWith('/PM-00001')) return { nummer: 'PM-00001', bezeichnung: 'Messschieber', klasse: 'Ueberwacht' }
      if (u.endsWith('/sperren')) return { nummer: 'PM-00001' }
      return seite(offen ? [offen] : [])
    })
  }

  it('ein Scan gibt aus, derselbe Code gleich noch einmal fragt nur; bestätigt geht es zurück', async () => {
    const s = bestand()
    zeige(<PruefmittelausgabePage onOpen={vi.fn()} />, WERKER)
    await waitFor(() => expect((document.getElementById('pa-an') as HTMLInputElement).value).toBe('Muster'))
    scanne('PMPM-00001')
    await screen.findByText('PM-00001 hat jetzt Muster an Platz 2101.')
    expect(s.gebucht()).toEqual([['/ausgaben', { pruefmittel: 'PM-00001', an: 'Muster', arbeitsplatz: null }]])
    scanne('PMPM-00001')
    await screen.findByText('Schon wieder zurück?')
    expect(s.gebucht()).toHaveLength(1)
    fireEvent.click(screen.getByRole('button', { name: 'Zurücknehmen' }))
    await screen.findByText('PM-00001 ist zurück.')
    expect(s.gebucht()[1]).toEqual(['/ausgaben/PM-00001/rueckgabe', { ausgabe: 'a1' }])
  })

  it('„Auffällig“ nach der Rückgabe sperrt mit Bezug auf die Ausgabe', async () => {
    const s = bestand({ hindernis: 'Die Kalibrierung ist seit dem 01.01.2027 überfällig.' })
    zeige(<PruefmittelausgabePage onOpen={vi.fn()} />, WERKER)
    scanne('PMPM-00001')
    await screen.findByText(/hat jetzt/)
    fireEvent.click(await screen.findByRole('button', { name: 'Zurück: PM-00001' }))
    await screen.findByText(/Bitte beiseitelegen\. Die Kalibrierung ist seit dem 01\.01\.2027 überfällig\./)
    fireEvent.click(screen.getByRole('button', { name: 'Auffällig' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Heruntergefallen' }))
    await screen.findByText('PM-00001 ist gesperrt.')
    expect(s.gebucht().at(-1)).toEqual(['/pruefmittel/PM-00001/sperren', { grund: 'Heruntergefallen', ausgabe: 'a1' }])
  })

  it('abgewiesen steht der Grund da, und derselbe Code versucht es danach wieder', async () => {
    const s = server((u, m) => (u.endsWith('/ziele') ? ZIELE : m === 'POST' ? problem(409, 'Gesperrt: Heruntergefallen') : seite([])))
    zeige(<PruefmittelausgabePage onOpen={vi.fn()} />, WERKER)
    for (const mal of [1, 2]) {
      scanne('PMPM-00004')
      await waitFor(() => expect(s.gebucht()).toHaveLength(mal))
      expect((await screen.findByRole('alert')).textContent).toContain('Gesperrt: Heruntergefallen')
    }
  })

  it('zwei schnelle Scans buchen beide, der Reihe nach', async () => {
    const s = server((u, m) => (u.endsWith('/ziele') ? ZIELE : m === 'POST' ? AUSGABE : seite([])))
    zeige(<PruefmittelausgabePage onOpen={vi.fn()} />, WERKER)
    scanne('PMPM-00001')
    scanne('PMPM-00002')
    await waitFor(() => expect(s.gebucht().map(([, i]) => (i as { pruefmittel: string }).pruefmittel)).toEqual(['PM-00001', 'PM-00002']))
  })

  it('ohne Antwort vom Server bucht der nächste Scan nicht, sondern zeigt den Stand', async () => {
    let mal = 0
    const s = server((u, m) => (u.endsWith('/ziele') ? ZIELE : m === 'POST' ? problem(502, 'weg') : seite(u.includes('nummern=') && ++mal > 1 ? [AUSGABE] : [])))
    zeige(<PruefmittelausgabePage onOpen={vi.fn()} />, WERKER)
    scanne('PMPM-00001')
    await screen.findByText('Keine Antwort zu PM-00001.')
    scanne('PMPM-00001')
    await screen.findByText('PM-00001 hat Muster an Platz 2101.')
    expect(s.gebucht()).toHaveLength(1)
  })
})

const POSITION: Position = { pruefmittel: 'PM-00001', bezeichnung: 'Messuhr', seriennummer: 'S-4711', weg: 'Extern', justieren: true, stand: 'Vorgesehen', faelligAm: '2027-01-31', status: 'Frei', hindernis: null, hinweis: null, zurueckAm: null, zurueckVon: null, kalibrierung: null, kalibrierstatus: null, urteil: null }
const ENTWURF: Sendung = { nummer: 'PS-2027-00001', version: 3, status: 'Entwurf', labor: 'Labor A', anschrift: null, ruecktermin: '2027-02-01', ueberfaellig: false, bemerkung: null, versandtag: null, versendetVon: null, stornogrund: null, storniertVon: null, erstelltVon: 'muster', positionen: [POSITION, { ...POSITION, pruefmittel: 'PM-00002', seriennummer: 'S-0815' }] }
const UNTERWEGS: Sendung = { ...ENTWURF, version: 4, status: 'Unterwegs', versandtag: '2027-01-11', versendetVon: 'muster', positionen: ENTWURF.positionen.map((p) => ({ ...p, stand: 'Unterwegs' as const, status: 'AusserHaus' as const })) }
const MITTEL = { nummer: 'PM-00001', version: 7, bezeichnung: 'Messuhr', einheit: 'mm', artVorschlag: 'Regel', weg: 'Extern', labor: 'Labor A', fehlergrenzeFest: null, fehlergrenzeJeLaenge: null, hindernis: null, faelligAm: null } as unknown as Pruefmittel

describe('Sendung (PM31)', () => {
  it('Versenden sichert offene Eingaben zuerst und öffnet den Begleitschein', async () => {
    const fenster = { location: { href: '' }, close: vi.fn() }
    vi.stubGlobal('open', vi.fn(() => fenster))
    const s = server((_, m) => (m === 'PUT' ? { ...ENTWURF, version: 4, labor: 'Labor B' } : m === 'POST' ? UNTERWEGS : ENTWURF))
    zeige(<SendungPage nummer="PS-2027-00001" onOpen={vi.fn()} />, AV)
    await screen.findByText('PM-00002')
    fireEvent.change(document.getElementById('ps-labor') as HTMLInputElement, { target: { value: 'Labor B' } })
    fireEvent.click(screen.getByRole('button', { name: 'Versenden und Begleitschein drucken' }))
    await screen.findByText('PS-2027-00001 ist unterwegs.')
    expect(s.gebucht().map(([u]) => u)).toEqual(['/sendungen/PS-2027-00001', '/sendungen/PS-2027-00001/versenden'])
    expect(s.gebucht()[1]?.[1]).toEqual({ version: 4 })
    expect(fenster.location.href).toBe('/api/pruefmittel/sendungen/PS-2027-00001/begleitschein.pdf')
  })

  it('abgelehnt schließt sich das leere Fenster, und der Grund steht da', async () => {
    const fenster = { location: { href: '' }, close: vi.fn() }
    vi.stubGlobal('open', vi.fn(() => fenster))
    server((_, m) => (m === 'POST' ? problem(409, 'PM-00001: Es ist schon außer Haus.') : ENTWURF))
    zeige(<SendungPage nummer="PS-2027-00001" onOpen={vi.fn()} />, AV)
    fireEvent.click(await screen.findByRole('button', { name: 'Versenden und Begleitschein drucken' }))
    expect((await screen.findByRole('alert')).textContent).toContain('schon außer Haus')
    expect(fenster.close).toHaveBeenCalled()
  })

  it('ohne Antwort vom Server behauptet die Seite nicht, es sei nichts gebucht, und führt zum Stand', async () => {
    vi.stubGlobal('open', vi.fn(() => ({ location: { href: '' }, close: vi.fn() })))
    let gebucht = false
    server((_, m) => { if (m === 'POST') { gebucht = true; throw new TypeError('weg') } return gebucht ? UNTERWEGS : ENTWURF })
    zeige(<SendungPage nummer="PS-2027-00001" onOpen={vi.fn()} />, AV)
    fireEvent.click(await screen.findByRole('button', { name: 'Versenden und Begleitschein drucken' }))
    await screen.findByText('Keine Antwort vom Server.')
    expect(screen.queryByText('Nicht versendet.')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Neu laden' }))
    await screen.findByRole('link', { name: 'Begleitschein drucken' })
    await bereit()
    scanne('PMPM-00001')
    await screen.findByText('Keine Antwort vom Server.')
    expect(screen.queryByText('Kein Rücklauf gebucht.')).toBeNull()
  })

  it('auch in der Liste: ohne Antwort vom Server bleibt offen, ob gebucht ist', async () => {
    server((u, m) => { if (m === 'POST') throw new TypeError('weg'); return u.endsWith('/vorschlag') ? [{ labor: 'Labor A', nummern: ['PM-00001'] }] : seite([]) })
    zeige(<SendungenPage onOpen={vi.fn()} />, AV)
    fireEvent.click(await screen.findByRole('button', { name: 'Sendung zusammenstellen: Labor A' }))
    await screen.findByText('Vielleicht ist die Sendung schon angelegt. Bitte die Seite neu laden und in der Liste nachsehen.')
    scanne('PMPM-00001')
    await screen.findByText('Vielleicht ist der Rücklauf gebucht. Bitte noch einmal scannen, dann steht hier der Stand.')
  })

  it('Scan im Entwurf fügt hinzu, unterwegs bucht er den Rücklauf', async () => {
    const s = server((u, m) => (u.endsWith('/pruefmittel/PM-00003') ? { ...MITTEL, nummer: 'PM-00003', weg: 'ExternAkkreditiert' } : m === 'PUT' ? { ...ENTWURF, version: 4 } : ENTWURF))
    zeige(<SendungPage nummer="PS-2027-00001" onOpen={vi.fn()} />, AV)
    await screen.findByText('PM-00002')
    await bereit()
    scanne('PMPM-00003')
    await screen.findByText('PM-00003 ist in der Sendung.')
    expect((s.gebucht()[0]?.[1] as { positionen: unknown[] }).positionen.at(-1)).toEqual({ pruefmittel: 'PM-00003', weg: 'ExternAkkreditiert', justieren: true })
    cleanup()
    const r = server((_, m) => (m === 'POST' ? { sendung: 'PS-2027-00001', schonZurueck: false, pruefmittel: { ...MITTEL, hindernis: 'Gesperrt: Zurück aus PS-2027-00001' } } : UNTERWEGS))
    zeige(<SendungPage nummer="PS-2027-00001" onOpen={vi.fn()} />, AV)
    await screen.findByText('PM-00002')
    await bereit()
    scanne('PMPM-00001')
    await screen.findByText('PM-00001 ist zurück.')
    expect(screen.getByText('Es bleibt gesperrt, bis die Kalibrierung bestanden ist.')).toBeTruthy()
    expect(r.gebucht()).toEqual([['/sendungen/ruecklauf', { pruefmittel: 'PM-00001' }]])
  })

  it('Zeugnisse: Der Dateiname schlägt vor, eingetragen wird erst nach dem Klick und mit Bezug zur Sendung', async () => {
    const s = server((u, m) => {
      if (u.includes('/api/dms/')) return { befund: 'Angelegt', id: 'd', art: 'Zeugnis', version: 1, dateiname: 'x' }
      if (m === 'POST') return { vorgang: 'KV-2027-00009', pruefmittel: MITTEL }
      return u.endsWith('/pruefmittel/PM-00001') ? MITTEL : UNTERWEGS
    })
    zeige(<SendungPage nummer="PS-2027-00001" onOpen={vi.fn()} />, BEAUFTRAGTER)
    const wahl = await screen.findByTestId('ps-zeugnis-dateien')
    fireEvent.change(wahl, { target: { files: [new File(['%PDF'], 'Schein S4711.pdf'), new File(['%PDF'], 'scan.pdf')] } })
    const knopf = (name: string) => screen.getByRole('button', { name }) as HTMLButtonElement
    await waitFor(() => expect(knopf('Schein S4711.pdf prüfen und eintragen').disabled).toBe(false))
    expect(knopf('scan.pdf prüfen und eintragen').disabled).toBe(true)
    expect(s.gebucht()).toEqual([])
    fireEvent.click(knopf('Schein S4711.pdf prüfen und eintragen'))
    await screen.findByRole('heading', { name: 'Zeugnis für PM-00001 Messuhr' })
    expect((document.getElementById('kv-pruefer') as HTMLInputElement).value).toBe('Labor A')
    expect((document.getElementById('kv-datum') as HTMLInputElement).value).toBe('')
    fireEvent.change(document.getElementById('kv-datum') as HTMLInputElement, { target: { value: '2027-01-15' } })
    fireEvent.click(screen.getByRole('button', { name: /^Bewerten und abschließen/ }))
    await screen.findByText('PM-00001: Kalibrierung KV-2027-00009 abgeschlossen.')
    expect(s.gebucht()[0]).toEqual(['/pruefmittel/PM-00001/kalibrierungen', expect.objectContaining({ version: 7, sendung: 'PS-2027-00001', weg: 'Extern', datum: '2027-01-15' })])
  })

  it('nach dem Versand storniert nur, wer bewerten darf; Kosten sieht nur, wer sie sehen darf', async () => {
    server(() => UNTERWEGS)
    zeige(<SendungPage nummer="PS-2027-00001" onOpen={vi.fn()} />, AV)
    await screen.findByText('PM-00002')
    expect(screen.queryByRole('button', { name: 'Stornieren' })).toBeNull()
    expect(screen.queryByRole('button', { name: /war nicht dabei/ })).toBeNull()
    expect(screen.queryByRole('region', { name: 'Kosten' })).toBeNull()
    cleanup()
    zeige(<SendungPage nummer="PS-2027-00001" onOpen={vi.fn()} />, BEAUFTRAGTER)
    expect(await screen.findByRole('button', { name: 'Stornieren' })).toBeTruthy()
    expect(screen.getAllByRole('button', { name: /war nicht dabei/ })).toHaveLength(2)
    expect(screen.getByRole('region', { name: 'Kosten' })).toBeTruthy()
  })

  it('der Rechnungsbetrag geht als Summe hinaus, einzelne Beträge je Prüfmittel', async () => {
    const s = server(() => UNTERWEGS)
    zeige(<SendungPage nummer="PS-2027-00001" onOpen={vi.fn()} />, BEAUFTRAGTER)
    const gesamt = await screen.findByLabelText('Rechnung insgesamt')
    fireEvent.change(document.getElementById('pk-PM-00001') as HTMLInputElement, { target: { value: '40,50' } })
    fireEvent.click(screen.getByRole('button', { name: 'Kosten sichern' }))
    await waitFor(() => expect(s.gebucht()).toHaveLength(1))
    expect(s.gebucht()[0]?.[1]).toEqual({ version: 4, positionen: [{ pruefmittel: 'PM-00001', kostenEuro: 40.5 }, { pruefmittel: 'PM-00002', kostenEuro: null }] })
    await waitFor(() => expect((screen.getByRole('button', { name: 'Kosten sichern' }) as HTMLButtonElement).disabled).toBe(false))
    fireEvent.change(gesamt, { target: { value: '100' } })
    fireEvent.click(screen.getByRole('button', { name: 'Kosten sichern' }))
    await waitFor(() => expect(s.gebucht()[1]?.[1]).toEqual({ version: 4, kostenEuro: 100 }))
  })

  it('die Liste legt die vorgeschlagene Sendung mit einem Klick an; ein Rücklaufscan führt zur Sendung', async () => {
    const onOpen = vi.fn()
    const s = server((u, m) => (u.endsWith('/vorschlag') ? [{ labor: 'Labor A', nummern: ['PM-00001', 'PM-00002'] }] : u.endsWith('/ruecklauf') ? { sendung: 'PS-2027-00001', schonZurueck: true, pruefmittel: MITTEL } : m === 'POST' ? ENTWURF : seite([])))
    zeige(<SendungenPage onOpen={onOpen} />, AV)
    fireEvent.click(await screen.findByRole('button', { name: 'Sendung zusammenstellen: Labor A' }))
    await waitFor(() => expect(onOpen).toHaveBeenLastCalledWith({ page: 'sendung', nummer: 'PS-2027-00001' }, true))
    expect(s.gebucht()[0]).toEqual(['/sendungen', { labor: 'Labor A', nummern: ['PM-00001', 'PM-00002'] }])
    scanne('PMPM-00001')
    await waitFor(() => expect(onOpen).toHaveBeenLastCalledWith({ page: 'sendung', nummer: 'PS-2027-00001' }))
  })
})

// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { AehnlicherArtikel, VorartikelAntwort, Vorartikelliste, Vorartikelzeile } from '../lib/vorartikel'
import { VORLAGEN, WERKSTOFFE } from '../testdaten/artikel'
import { auftrag, auftragsposition } from '../testdaten/auftrag'
import { mitRechten } from '../testdaten/ich'
import { legeInEingang, lies, uebernimmDatei, type Ausleseergebnis } from '../lib/zeichnungen'
import { VorartikelPage } from './VorartikelPage'

vi.mock('../lib/zeichnungen', async (original) => ({ ...(await original<object>()), legeInEingang: vi.fn(), lies: vi.fn(), uebernimmDatei: vi.fn(), verwirf: vi.fn(() => Promise.resolve()) }))

const VERTRIEB = ['material.artikel.sehen', 'material.werkstoff.sehen', 'material.vorartikel.anlegen']
const AV = [...VERTRIEB, 'material.artikel.aendern', 'material.artikel.freigeben', 'material.artikel.archivieren', 'material.index.freigeben']
const zeile = (x: Partial<Vorartikelzeile>): Vorartikelzeile => ({
  id: 'v1', nummer: '50000007', bezeichnung: 'Flansch', kunde: 'Kunde A', zeichnungsnummer: 'FL-1', index: 'A', indexId: 'i1', aktuellerIndex: null, indexstatus: 'InArbeit', weitereIndizes: 0, vorlage: 'drehteil', vorlageBezeichnung: 'Drehteil',
  werkstoff: null, werkstoffNummer: null, werkstoffText: '42CrMo4+QT', oberflaecheText: null, gewichtZeichnungKg: null, kundenSachnummer: null, gesperrt: false, sperrgrund: null, berichtigbar: true, fehlend: ['Werkstoff'], zuletztAm: '2026-12-22T08:00:00Z', version: 1, ...x,
})
const antwort = (x: Partial<VorartikelAntwort>): VorartikelAntwort => ({
  befund: 'Gefunden', artikel: '50000007', index: 'A', status: 'Vorartikel', hinweise: [], id: 'v1', version: 1, gesperrt: false, sperrgrund: null, berichtigbar: true, abweichungen: [], werkstoffvorschlaege: [], ...x,
})
let zeilen: Vorartikelzeile[]
let ergebnis: VorartikelAntwort
let aehnliche: AehnlicherArtikel[]
let gesendet: { method: string; url: string; body: unknown }[]

beforeEach(() => {
  zeilen = [zeile({})]
  ergebnis = antwort({})
  aehnliche = []
  gesendet = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const json = (x: unknown) => new Response(JSON.stringify(x), { status: 200, headers: { 'Content-Type': 'application/json' } })
    if (init?.method && init.method !== 'GET') {
      gesendet.push({ method: init.method, url, body: JSON.parse(init.body as string) })
      return json(init.method === 'PUT' ? antwort({ befund: 'Berichtigt', version: 2 }) : ergebnis)
    }
    if (url.includes('/artikelvorlagen')) return json(VORLAGEN)
    if (url.includes('/werkstoffe')) return json(WERKSTOFFE)
    if (url.endsWith('/dms/stamm')) return json({ maxMegabyte: 100, endungen: ['.pdf'] })
    if (url.includes('/vorartikel/aehnlich')) return json(aehnliche)
    if (url.includes('/vorartikel/bekannt')) return new Response(null, { status: 204 })
    return json({ zeilen, treffer: zeilen.length, gesamt: zeilen.length, seite: 1, groesse: 100, offen: 1, indexOffen: 2, archivvorschlag: 0, archiviert: 0, archivfristMonate: 24, einstellungVersion: 0 } satisfies Vorartikelliste)
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const oeffne = async (rechte: string[]) => {
  render(mitRechten(rechte, <VorartikelPage onOpen={() => undefined} />))
  await screen.findByRole('link', { name: '50000007' })
}
const erfasse = async () => {
  fireEvent.click(screen.getByRole('button', { name: /^Vorartikel erfassen/ }))
  fireEvent.change(document.getElementById('ve-zeichnungsnummer') as HTMLElement, { target: { value: 'FL-1' } })
  fireEvent.keyDown(window, { key: 's', ctrlKey: true })
  await waitFor(() => expect(gesendet).toHaveLength(1))
}

describe('Aus einer Auftragsposition', () => {
  const position = auftragsposition({ artikel: null, index: 'C', ohneArtikel: true, zeichnungsnummer: 'DEMO-1002', bezeichnung: 'Halteplatte', werkstoff: 'EN AW-6082', oberflaeche: 'eloxiert E6/EV1', kundenSachnummer: 'S-77', gewichtKg: 1.41, menge: 40, einheitText: 'Stk', angaben: ['120 × 80 × 10 mm'] })
  const a = auftrag({ positionen: [position] })
  const oeffneFuer = async (rechte: string[]) => {
    window.location.hash = `#/vorartikel?auftrag=${a.nummer}&position=10`
    const vorher = window.fetch
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      if (!url.includes('/api/auftrag/')) return vorher(url, init)
      if (init?.method === 'POST') gesendet.push({ method: 'POST', url, body: JSON.parse(init.body as string) })
      return new Response(JSON.stringify(a), { status: 200, headers: { 'Content-Type': 'application/json' } })
    }))
    ergebnis = antwort({ befund: 'Angelegt', artikel: '50000099', index: 'C' })
    render(mitRechten(rechte, <VorartikelPage onOpen={() => undefined} />))
    await waitFor(() => expect((document.getElementById('ve-zeichnungsnummer') as HTMLInputElement | null)?.value).toBe('DEMO-1002'))
  }
  afterEach(() => { window.location.hash = '' })

  it('ist alles Bekannte vorbelegt, danach ist der Artikel zugeordnet und es geht zurück', async () => {
    await oeffneFuer(AV)
    const wert = (n: string) => (document.getElementById(`ve-${n}`) as HTMLInputElement).value
    expect(['index', 'bezeichnung', 'werkstoff', 'oberflaeche', 'kundenSachnummer', 'gewichtKg', 'kunde'].map(wert)).toEqual(['C', 'Halteplatte', 'EN AW-6082', 'eloxiert E6/EV1', 'S-77', '1,41', a.kunde])
    expect(screen.getByText(/120 × 80 × 10 mm/)).toBeTruthy()
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    expect((await screen.findByRole('link', { name: `Zurück zum Auftrag ${a.nummer}` })).getAttribute('href')).toBe(`#/auftraege/${a.nummer}`)
    expect(gesendet.map((g) => g.body)).toEqual([expect.objectContaining({ partner: a.partner, zeichnungsnummer: 'DEMO-1002', index: 'C' }), { version: a.version, position: 10, artikel: '50000099', grund: null }])
    expect(screen.getByRole('link', { name: 'Artikel freigeben' }).getAttribute('href')).toBe(`#/vorartikel/50000099?auftrag=${a.nummer}&position=10`)
  })
})

describe('Vorartikel (MM05)', () => {
  it('nennt ähnliche Artikel mit Grund und übernimmt deren Zeichnung und Index', async () => {
    aehnliche = [{ artikel: '50000007', bezeichnung: 'Flansch', grund: 'Zeichnung mit angehängtem Index', zeichnungsnummer: 'FL-1', index: 'B' }]
    await oeffne(VERTRIEB)
    fireEvent.click(screen.getByRole('button', { name: /^Vorartikel erfassen/ }))
    const feld = (name: string) => document.getElementById(`ve-${name}`) as HTMLInputElement
    fireEvent.change(feld('kunde'), { target: { value: 'Kunde A' } })
    fireEvent.change(feld('zeichnungsnummer'), { target: { value: 'FL-1-B' } })
    const hinweis = (await screen.findByText('Den Artikel gibt es vielleicht schon.')).closest('.tw-msgstrip, [role]') as HTMLElement
    expect(hinweis.textContent).toContain('Zeichnung mit angehängtem Index')
    fireEvent.click(within(hinweis).getByRole('button'))
    expect([feld('zeichnungsnummer').value, feld('index').value]).toEqual(['FL-1', 'B'])
  })

  it('ein selbst gewähltes Verfahren bleibt, auch wenn die Zeichnung erst danach erkannt wird', async () => {
    let erkannt: (r: Response) => void = () => undefined
    const vorher = window.fetch
    vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => (url.includes('/vorartikel/bekannt') ? new Promise<Response>((r) => { erkannt = r }) : vorher(url, init))))
    await oeffne(VERTRIEB)
    fireEvent.click(screen.getByRole('button', { name: /^Vorartikel erfassen/ }))
    const feld = (name: string) => document.getElementById(`ve-${name}`) as HTMLInputElement
    fireEvent.change(feld('kunde'), { target: { value: 'Kunde A' } })
    fireEvent.change(feld('zeichnungsnummer'), { target: { value: 'FL-1' } })
    await waitFor(() => expect(vi.mocked(window.fetch).mock.calls.some(([u]) => String(u).includes('/vorartikel/bekannt'))).toBe(true))
    fireEvent.click(feld('vorlage'))
    fireEvent.click(await waitFor(() => document.querySelector('[role="option"][data-wert="fraesteil"]') as HTMLElement))
    erkannt(new Response(JSON.stringify({ artikel: '50000007', bezeichnung: 'Flansch', vorlage: 'drehteil', indizes: [] }), { status: 200, headers: { 'Content-Type': 'application/json' } }))
    await waitFor(() => expect(feld('bezeichnung').value).toBe('Flansch'))
    expect(feld('vorlage').textContent + feld('vorlage').value).toContain('Frästeil')
  })

  /** Zeichnung ablegen und Strg+S drücken, während sie noch gelesen wird; `fertig` beendet das Lesen. */
  const sichereBeimLesen = async () => {
    let fertig: (r: Ausleseergebnis) => void = () => undefined
    vi.mocked(legeInEingang).mockResolvedValue({ id: 'd1', version: 1 })
    vi.mocked(lies).mockReturnValue(new Promise((r) => { fertig = r }))
    vi.mocked(uebernimmDatei).mockResolvedValue({ befund: 'Angelegt', dateiname: 'FL-1.pdf' })
    ergebnis = antwort({ befund: 'Angelegt' })
    await oeffne([...VERTRIEB, 'dms.dokument.ablegen'])
    fireEvent.click(screen.getByRole('button', { name: /^Vorartikel erfassen/ }))
    fireEvent.change(document.getElementById('ve-zeichnungsnummer') as HTMLElement, { target: { value: 'FL-1' } })
    fireEvent.change(screen.getByTestId('ve-dateien-dateien'), { target: { files: [new File(['x'], 'FL-1.pdf')] } })
    await screen.findByText('wird gelesen …')
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    expect(await screen.findByText(/FL-1\.pdf wird noch gelesen\. Danach wird das Teil angelegt\./)).toBeTruthy()
    expect(gesendet).toHaveLength(0)
    return (verlaesslichkeit: 'Sicher' | 'Wahrscheinlich') => fertig({ stand: 'Gelesen', meldung: null, seiten: 1, gewichtKg: null, hinweise: [], felder: [{ feld: 'Oberflaeche', stand: 'Gelesen', weitere: [], vorschlag: { wert: 'brüniert', verlaesslichkeit, herkunft: 'Text', fundstelle: null, hinweis: null } }] })
  }
  it('Strg+S während des Auslesens: legt an, sobald gelesen ist, und nennt, was die Zeichnung ergänzt hat', async () => {
    (await sichereBeimLesen())('Sicher')
    expect(await screen.findByText(/Aus der Zeichnung ergänzt: Oberfläche brüniert\./)).toBeTruthy()
    expect(gesendet).toHaveLength(1)
    expect(gesendet[0]?.body).toMatchObject({ zeichnungsnummer: 'FL-1', oberflaeche: 'brüniert' })
  })
  it('Strg+S während des Auslesens: Unsicheres hält an, Weiterschreiben auch', async () => {
    const fertig = await sichereBeimLesen()
    fertig('Wahrscheinlich')
    expect((await screen.findByRole('alert')).textContent).toBe('Noch nicht angelegt: Aus der Zeichnung kam Oberfläche. Bitte prüfen, dann noch einmal Strg+S.')
    expect(document.activeElement?.id).toBe('ve-oberflaeche')
    expect(gesendet).toHaveLength(0)
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    await waitFor(() => expect(gesendet).toHaveLength(1))
  })
  it('Weiterschreiben während des Auslesens nimmt das Strg+S zurück', async () => {
    const fertig = await sichereBeimLesen()
    fireEvent.change(document.getElementById('ve-bezeichnung') as HTMLElement, { target: { value: 'Flansch' } })
    expect(screen.queryByText(/Danach wird das Teil angelegt/)).toBeNull()
    fertig('Sicher')
    await waitFor(() => expect((document.getElementById('ve-oberflaeche') as HTMLInputElement).value).toBe('brüniert'))
    expect(gesendet).toHaveLength(0)
  })

  it('Abweichungen stehen mit vorhanden/neu da; erst der Klick übernimmt genau dieses Feld', async () => {
    ergebnis = antwort({ abweichungen: [
      { feld: 'werkstoff', vorhanden: 'C45 (1.0503)', neu: '42CrMo4+QT', wert: '42CrMo4+QT', uebernehmbar: true },
      { feld: 'vorlage', vorhanden: 'Drehteil', neu: 'Frästeil', wert: 'fraesteil', uebernehmbar: true },
    ] })
    await oeffne(VERTRIEB)
    await erfasse()
    const tabelle = await screen.findByRole('table', { name: 'Anfrage weicht von Artikel 50000007 ab' })
    expect(within(tabelle).getByRole('row', { name: /Werkstoff C45 \(1\.0503\) 42CrMo4\+QT/ })).toBeTruthy()
    expect(gesendet).toHaveLength(1)
    fireEvent.click(within(tabelle).getByRole('button', { name: 'Verfahren Frästeil übernehmen' }))
    await waitFor(() => expect(within(tabelle).queryByRole('row', { name: /Verfahren/ })).toBeNull())
    expect(gesendet[1]).toEqual({ method: 'PUT', url: '/api/material/vorartikel/v1', body: { version: 1, vorlage: 'fraesteil' } })
    // Das zweite Feld geht mit der neuen Version hinaus.
    fireEvent.click(within(tabelle).getByRole('button', { name: 'Werkstoff 42CrMo4+QT übernehmen' }))
    await waitFor(() => expect(gesendet[2]?.body).toEqual({ version: 2, werkstoff: '42CrMo4+QT' }))
  })

  it('freigegeben: nur Anzeige, kein Übernehmen', async () => {
    ergebnis = antwort({ status: 'Freigegeben', berichtigbar: false, abweichungen: [{ feld: 'vorlage', vorhanden: 'Drehteil', neu: 'Frästeil', wert: 'fraesteil', uebernehmbar: false }] })
    await oeffne(VERTRIEB)
    await erfasse()
    expect(await screen.findByText(/ändern kann ihn die Arbeitsvorbereitung/)).toBeTruthy()
    expect(screen.queryByRole('button', { name: /übernehmen$/ })).toBeNull()
  })

  it('Sperre samt Grund in der Meldung, Werkstoffvorschlag ordnet nur zu', async () => {
    ergebnis = antwort({ gesperrt: true, sperrgrund: 'Zeichnung falsch', berichtigbar: false })
    await oeffne(VERTRIEB)
    await erfasse()
    expect(await screen.findByText('Artikel 50000007 ist gesperrt: Zeichnung falsch.')).toBeTruthy()
    ergebnis = antwort({ befund: 'Angelegt', werkstoffvorschlaege: [{ nummer: '1.7225', bezeichnung: '42CrMo4' }] })
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    fireEvent.click(await screen.findByRole('button', { name: '1.7225 42CrMo4 zuordnen' }))
    await waitFor(() => expect(gesendet[2]?.body).toEqual({ version: 1, werkstoffNummer: '1.7225' }))
  })

  it('der Vertrieb berichtigt eigene Teile in derselben Maske, der Index steht fest', async () => {
    zeilen = [zeile({}), zeile({ id: 'v2', nummer: '50000008', berichtigbar: false })]
    await oeffne(VERTRIEB)
    expect(screen.queryByRole('button', { name: 'Vorartikel 50000008 berichtigen' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Vorartikel 50000007 berichtigen' }))
    const form = await screen.findByRole('form', { name: 'Vorartikel 50000007 berichtigen' })
    expect((document.getElementById('ve-index') as HTMLInputElement).readOnly).toBe(true)
    expect((document.getElementById('ve-werkstoff') as HTMLInputElement).value).toBe('42CrMo4+QT')
    fireEvent.change(document.getElementById('ve-bezeichnung') as HTMLElement, { target: { value: 'Flansch groß' } })
    fireEvent.submit(form)
    await waitFor(() => expect(gesendet).toEqual([{ method: 'PUT', url: '/api/material/vorartikel/v1', body: { version: 1, bezeichnung: 'Flansch groß' } }]))
    expect(await screen.findByText('Vorartikel 50000007 berichtigt.')).toBeTruthy()
    expect(screen.queryByRole('form', { name: /berichtigen/ })).toBeNull()
  })

  it('Index offen: Hinweis mit Anzahl; freigeben darf nur, wer das Recht hat', async () => {
    zeilen = [zeile({ index: 'C', aktuellerIndex: 'B', berichtigbar: false, fehlend: [] })]
    await oeffne(AV)
    expect(screen.queryByRole('button', { name: /berichtigen$/ })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Index offen anzeigen' }))
    expect(await screen.findByRole('button', { name: 'Index C freigeben, Artikel 50000007' })).toBeTruthy()
    expect(screen.getByRole('link', { name: '50000007' }).getAttribute('href')).toBe('#/artikel/50000007')
    expect(document.getElementById('va-ansicht')?.textContent).toContain('Index offen (2)')
    cleanup()
    await oeffne(VERTRIEB)
    fireEvent.click(screen.getByRole('button', { name: 'Index offen anzeigen' }))
    await screen.findByRole('columnheader', { name: 'Aktueller Index' })
    expect(screen.queryByRole('button', { name: /^Index C freigeben/ })).toBeNull()
  })
})

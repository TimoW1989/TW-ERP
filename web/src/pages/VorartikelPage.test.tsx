// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { VorartikelAntwort, Vorartikelliste, Vorartikelzeile } from '../lib/vorartikel'
import { VORLAGEN, WERKSTOFFE } from '../testdaten/artikel'
import { mitRechten } from '../testdaten/ich'
import { VorartikelPage } from './VorartikelPage'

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
let gesendet: { method: string; url: string; body: unknown }[]

beforeEach(() => {
  zeilen = [zeile({})]
  ergebnis = antwort({})
  gesendet = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const json = (x: unknown) => new Response(JSON.stringify(x), { status: 200, headers: { 'Content-Type': 'application/json' } })
    if (init?.method && init.method !== 'GET') {
      gesendet.push({ method: init.method, url, body: JSON.parse(init.body as string) })
      return json(init.method === 'PUT' ? antwort({ befund: 'Berichtigt', version: 2 }) : ergebnis)
    }
    if (url.includes('/artikelvorlagen')) return json(VORLAGEN)
    if (url.includes('/werkstoffe')) return json(WERKSTOFFE)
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

describe('Vorartikel (MM05)', () => {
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

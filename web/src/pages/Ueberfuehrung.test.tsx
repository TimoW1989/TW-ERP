// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Partnermarke } from '../components/partner/Partnermarke'
import type { Importvorschau, Zuordnungsliste } from '../lib/ueberfuehrung'
import { mitRechten } from '../testdaten/ich'
import { KundenZuordnenPage } from './KundenZuordnenPage'
import { PartnerEinlesenPage } from './PartnerEinlesenPage'

type Antwort = [status: number, inhalt: unknown]
let antworten: (methode: string, url: string, inhalt: Record<string, unknown> | null) => Antwort | undefined
let gesendet: { methode: string; url: string; inhalt: Record<string, unknown> | null }[]

beforeEach(() => {
  gesendet = []
  HTMLElement.prototype.showPopover = () => undefined
  HTMLElement.prototype.hidePopover = () => undefined
  HTMLElement.prototype.scrollIntoView = () => undefined
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const inhalt = typeof init?.body === 'string' ? JSON.parse(init.body) as Record<string, unknown> : null
    const methode = init?.method ?? 'GET'
    gesendet.push({ methode, url, inhalt })
    const [status, r] = antworten(methode, url, inhalt) ?? [404, { title: 'fehlt' }]
    return Promise.resolve(status === 204 ? new Response(null, { status }) : new Response(JSON.stringify(r), { status }))
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const LISTE: Zuordnungsliste = {
  schreibweisen: 2, objekte: 5, gruppen: [{
    schluessel: 'muster', bezug: 'Kunde', anzahl: 5,
    texte: [
      { text: 'Muster', bezug: 'Kunde', anzahl: 4, fundstellen: [{ objektart: 'Artikel', anzahl: 4, beispiele: ['50000001'] }] },
      { text: 'MUSTER GmbH', bezug: 'Kunde', anzahl: 1, fundstellen: [{ objektart: 'Kalkulation', anzahl: 1, beispiele: ['7'] }] },
    ],
    vorschlaege: [{ nummer: '100001', name: 'Muster GmbH', plz: '00001', ort: 'Musterstadt', grund: 'gleicher Kurzname', eindeutig: true }],
  }],
}

describe('Partner zuordnen (BP09)', () => {
  const partner = { nummer: '100001', name: 'Muster GmbH', kurzname: 'Muster', plz: null, ort: null, rollen: [], sperren: [] }
  const grund = (methode: string, url: string): Antwort | undefined =>
    url.endsWith('/zuordnung') && methode === 'GET' ? [200, LISTE] : url.endsWith('/laeufe') ? [200, []] : url.startsWith('/api/partner?') ? [200, { zeilen: [partner], treffer: 1, gesamt: 1 }] : undefined

  it('wählt nichts von selbst; erst Vorschlag, dann Vorschau, dann Zuordnen', async () => {
    antworten = (m, u) => u.endsWith('/zuordnung/vorschau') ? [200, { ausfuehrbar: 1, objekte: 4, zeilen: [{ ...LISTE.gruppen[0]!.texte[0]!, partner: '100001', partnername: 'Muster GmbH', konflikte: [] }] }]
      : u.endsWith('/zuordnung') && m === 'POST' ? [200, { lauf: 'l', objekte: 4, schreibweisen: 1, offen: [] }] : grund(m, u)
    render(mitRechten(['partner.stamm.sehen', 'partner.zuordnung.ausfuehren'], <KundenZuordnenPage />))
    const knopf = await screen.findByRole('button', { name: '100001 Muster GmbH zuordnen' })
    expect(screen.getByRole<HTMLButtonElement>('button', { name: 'Vorschau' }).disabled).toBe(true)
    expect(screen.queryByText('Daraus einen neuen Partner anlegen')).toBeNull()
    fireEvent.click(knopf)
    // Eine Schreibweise ausnehmen: Sie geht nicht mit.
    fireEvent.click(screen.getByRole('checkbox', { name: /MUSTER GmbH/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Vorschau' }))
    fireEvent.click(await screen.findByRole('button', { name: '1 Schreibweise zuordnen' }))
    await screen.findByText('4 Objekte zugeordnet.')
    const posts = gesendet.filter((g) => g.methode === 'POST')
    expect(posts.map((p) => p.url)).toEqual(['/api/partner/zuordnung/vorschau', '/api/partner/zuordnung'])
    expect(posts[1]!.inhalt).toEqual({ zeilen: [{ text: 'Muster', bezug: 'Kunde', partner: '100001' }] })
  })

  it('Konflikt: zeigt beide Artikel, ohne Artikelrecht keinen Knopf; nichts ist ausführbar', async () => {
    const konflikt = { modul: 'material', objektart: 'Artikel', objekte: ['50000001', '50000002'], grund: 'Zeichnung Z-1: doppelt.' }
    const artikel = (nummer: string) => ({ id: nummer, nummer, bezeichnung: 'Buchse', status: 'Vorartikel', zeichnungsnummer: 'Z-1', indizes: [{ index: 'A' }], kunde: 'Muster', gesperrt: false, geaendertAm: '2026-12-23T08:00:00Z', version: 1 })
    antworten = (m, u) => u.endsWith('/zuordnung/vorschau') ? [200, { ausfuehrbar: 0, objekte: 0, zeilen: LISTE.gruppen[0]!.texte.map((t) => ({ ...t, partner: '100001', partnername: 'Muster GmbH', konflikte: [konflikt] })) }]
      : u.startsWith('/api/material/artikel?') ? [200, { zeilen: [artikel('50000001'), artikel('50000002')], treffer: 2, gesamt: 2 }] : grund(m, u)
    const { rerender } = render(mitRechten(['partner.stamm.sehen'], <KundenZuordnenPage />))
    fireEvent.click(await screen.findByRole('button', { name: 'Eindeutige Vorschläge übernehmen (2)' }))
    fireEvent.click(screen.getByRole('button', { name: 'Vorschau' }))
    // Beide Schreibweisen melden denselben Konflikt; gelöst wird er einmal.
    const bereich = await screen.findByRole('region', { name: 'Konflikt 50000001 und 50000002' })
    expect(screen.getByRole<HTMLButtonElement>('button', { name: '0 Schreibweisen zuordnen' }).disabled).toBe(true)
    await within(bereich).findByText('50000002')
    expect(within(bereich).queryByRole('button')).toBeNull()
    rerender(mitRechten(['partner.stamm.sehen', 'material.artikel.aendern'], <KundenZuordnenPage />))
    expect(within(await screen.findByRole('region', { name: 'Konflikt 50000001 und 50000002' })).getAllByRole('button').map((b) => b.textContent)).toEqual(['50000001 gilt', '50000002 gilt'])
  })
})

describe('Partner einlesen (BP08)', () => {
  const stamm = { felder: [{ wert: 'Name', text: 'Name', hilfe: 'Pflicht', person: false, pflicht: true }, { wert: 'Ansprechpartner', text: 'Ansprechpartner', hilfe: '', person: true, pflicht: false }], zeichensaetze: [{ wert: 'Utf8', text: 'UTF-8' }], maxZeilen: 10000, zeilenJeArt: 500 }
  const v: Importvorschau = {
    problem: null, zeichensatz: 'Utf8', trennzeichen: ';', mitKopf: true, gemerkt: false, hinweise: [], gesamt: 3, neu: 1, vorhanden: 0, pruefen: 1, fehler: 1,
    spalten: [{ kopf: 'Firma', feld: 'Name', person: false, beispiele: ['Muster'] }, { kopf: 'Kontaktperson', feld: 'Ignorieren', person: true, beispiele: [] }],
    zeilen: [
      { zeile: 2, befund: 'Neu', name: 'Muster', ort: null, rollen: ['Kunde'], aktiv: false, grund: null, partner: null, meldungen: [], hinweise: [] },
      { zeile: 3, befund: 'Pruefen', name: 'Beispiel', ort: null, rollen: ['Kunde'], aktiv: false, grund: 'gleicher Name, anderer Ort', partner: '100003', meldungen: [], hinweise: [] },
      { zeile: 4, befund: 'Fehler', name: null, ort: null, rollen: ['Kunde'], aktiv: false, grund: null, partner: null, meldungen: ['Der Name fehlt.'], hinweise: [] },
    ],
  }

  it('Fehler zuerst, Personen ungelesen, angelegt wird genau das Angekündigte', async () => {
    antworten = (m, u) => u.endsWith('/stamm') ? [200, stamm] : u.endsWith('/laeufe') ? [200, []] : u.endsWith('/vorschau') ? [200, v] : m === 'POST' ? [200, { id: 'i', angelegt: 2, vorhanden: 0, ausgelassen: 1, ersteNummer: '100009', letzteNummer: '100010' }] : undefined
    render(mitRechten(['partner.import.ausfuehren'], <PartnerEinlesenPage />))
    await screen.findByText('Was eingelesen wird')
    fireEvent.change(screen.getByTestId('im-datei'), { target: { files: [new File(['Firma;Kontaktperson\nMuster;'], 'liste.csv')] } })
    await screen.findByText('Der Name fehlt.')
    expect(screen.getByText(/„Kontaktperson“: personenbezogen, wird nicht gelesen/)).toBeTruthy()
    const knopf = () => screen.getByRole<HTMLButtonElement>('button', { name: /Partner anlegen/ })
    expect(knopf().disabled).toBe(true)
    fireEvent.click(screen.getByRole('checkbox', { name: 'Fehlerhafte Zeilen auslassen' }))
    fireEvent.click(screen.getByRole('button', { name: 'prüfen (1)' }))
    fireEvent.click(screen.getByRole('checkbox', { name: 'Zeile 3 trotzdem anlegen' }))
    expect(knopf().textContent).toContain('2 Partner anlegen')
    // Entscheidungen je Zeile lösen keine neue Vorschau aus.
    expect(gesendet.filter((g) => g.url.endsWith('/vorschau'))).toHaveLength(1)
    fireEvent.keyDown(window, { key: 'Enter', ctrlKey: true })
    await screen.findByText('2 Partner angelegt.')
    expect(gesendet.find((g) => g.url.endsWith('/import'))?.inhalt).toMatchObject({ dateiname: 'liste.csv', anlegen: [3], fehlerAuslassen: true, erwartet: 2, spalten: ['Name', 'Ignorieren'], inhalt: btoa('Firma;Kontaktperson\nMuster;') })
  })
})

describe('Partnermarke am Kundenfeld', () => {
  it('nennt Nummer, Sperre und Regenerat; ohne Nummer nur Text, ohne Recht nichts', async () => {
    antworten = () => [200, { nummer: '100001', name: 'Muster GmbH', kurzname: 'Muster', meldungen: [{ art: 'Sperre', warnung: true, text: 'Auftragssperre.' }, { art: 'Rezyklat', warnung: false, text: 'Kein Regenerat.' }] }]
    const { rerender, container } = render(mitRechten(['partner.stamm.sehen'], <Partnermarke nummer="100001" text="Muster" artikel="50000001" />))
    await screen.findByText('Auftragssperre.')
    expect(gesendet[0]!.url).toBe('/api/partner/hinweise?nummer=100001&artikel=50000001')
    rerender(mitRechten(['partner.stamm.sehen'], <Partnermarke nummer="100001" text="Muster" artikel="50000001" ohneSperre />))
    await waitFor(() => expect(screen.queryByText('Auftragssperre.')).toBeNull())
    expect(screen.getByText('Kein Regenerat.')).toBeTruthy()
    rerender(mitRechten(['partner.stamm.sehen'], <Partnermarke nummer="" text="Muster" />))
    expect(container.textContent).toBe('Nur Text, keinem Partner zugeordnet')
    rerender(mitRechten([], <Partnermarke nummer="100001" text="Muster" />))
    expect(container.textContent).toBe('')
  })
})

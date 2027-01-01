// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { RueckfrageDialog } from '../components/RueckfrageDialog'
import type { Fertigungsauftrag, Gang } from '../lib/fertigung'
import type { Halter, Halterzeile, Ruestliste } from '../lib/ruesten'
import { fertigungsauftrag, gang, scan } from '../testdaten/fertigung'
import { mitRechten } from '../testdaten/ich'
import { AusgabePage } from './AusgabePage'
import { MagazinPage } from './MagazinPage'
import { RuestenPage } from './RuestenPage'

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); localStorage.clear() })
const RUESTEN = ['werkzeuge.stamm.sehen', 'werkzeuge.bestand.buchen', 'werkzeuge.ruesten.buchen']

const ZEILE: Halterzeile = { kennzeichen: 'H-00004', version: 3, zustand: 'Bereit', komplettwerkzeug: 'T-30002', bezeichnung: 'Schlichten', ort: 'Wagen 1', arbeitsplatz: null, platz: null, laengeMm: 120.5, radiusMm: 0.8, rest: 45, restAm: null, standgroessenart: 'Zeit', eingetragen: false, fest: false, gesperrt: false, brauchbar: true }
const HALTER: Halter = {
  ...ZEILE, zustandText: 'Bereit', lagerortId: 'w', gemessenAm: '2026-12-01T08:00:00Z', messquelle: 'Voreinstellgeraet', sollLaengeMm: 120, laengeToleranzMm: 1, sollRadiusMm: null, radiusToleranzMm: null, standgroesse: 45, statt: null, platten: [], vorschlag: 'Bereit',
  teile: [{ komponente: 'WK-000001', bezeichnung: 'Fräser', kurztext: null, menge: 1, schneidet: true, rueckort: 'f', orte: [] }], verlauf: [], naechstes: null,
}
const LISTE: Ruestliste = {
  schluessel: 'fertigung:4000003/0010', auftrag: { bezug: { modul: 'fertigung', objektart: 'Arbeitsgang', schluessel: '4000003/0010' }, beleg: '4000003', auftrag: '4000003', arbeitsgang: '0010 Drehen', teil: 'Lagerbuchse', artikel: null, index: 'A', endtermin: null, laeuft: false, halt: null, meldecode: 'FA4000003-01' },
  arbeitsplatz: '2101', arbeitsplatzText: 'Drehen', liste: 'WL-00003', versionsnummer: 1, programm: 'O2041', stueck: 102, hinweise: [], plaetze: 12, frei: 11, fehlen: 1, entladen: 0, vorschlag: [], vorrichtungen: [], abweichungen: [],
  zeilen: [{ komplettwerkzeug: 'T-30002', bezeichnung: 'Schlichten', lage: 'Fehlt', fehlen: 1, bedarf: 30.6, rest: 0, offen: 30.6, standgroessenart: 'Zeit', standgroesse: 45, gesperrt: false, platztext: '2', platzVorschlag: 2, bemerkung: null, steckt: [], bereit: [ZEILE], montierbar: 1, knapp: [] }],
}
const problem = (status: number, mehr: object) => new Response(JSON.stringify({ title: 'Problem', ...mehr }), { status, headers: { 'Content-Type': 'application/problem+json' } })
function server(antwort: (url: string, methode: string, inhalt: Record<string, unknown> | null) => unknown) {
  const rufe: { url: string; methode: string; inhalt: Record<string, unknown> | null }[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const [methode, inhalt] = [init?.method ?? 'GET', typeof init?.body === 'string' ? (JSON.parse(init.body) as Record<string, unknown>) : null]
    rufe.push({ url, methode, inhalt })
    const a = antwort(url, methode, inhalt) ?? (url.endsWith('/magazine') ? [{ arbeitsplatz: '2101', bezeichnung: 'Drehen', plaetze: 12, belegt: 1, verschlissen: 0 }] : url.includes('/magazine/2101') ? { arbeitsplatz: '2101', bezeichnung: 'Drehen', version: 1, plaetze: 12, belegt: [{ ...ZEILE, platz: 1 }] }
      : url.includes('/vorrat') ? [] : url.includes('/ruestliste') ? LISTE : url.includes('/lagerorte') ? [{ id: 'w', pfad: 'Wagen 1', art: 'Wagen', gesperrt: false }, { id: 'f', pfad: 'Fach 1', art: 'Fach', gesperrt: false }] : /exemplare\/H-/.test(url) ? HALTER : { zeilen: [ZEILE], treffer: 1, gesamt: 1, seite: 1, groesse: 50 })
    if (a instanceof Error) throw a
    return a instanceof Response ? a : a === null ? new Response(null, { status: 204 }) : new Response(JSON.stringify(a), { status: 200, headers: { 'Content-Type': 'application/json' } })
  }))
  return rufe
}
const zeige = (kind: ReactNode, rechte = RUESTEN) => render(<>{mitRechten(rechte, kind)}<RueckfrageDialog /></>)
const gebucht = (rufe: { url: string; methode: string; inhalt: Record<string, unknown> | null }[], was: string) => rufe.filter((r) => r.methode === 'POST' && r.url.endsWith(`/${was}`)).map((r) => r.inhalt)

describe('Rüsten (WZ25)', () => {
  it('Karte: was fehlt, einsetzen mit Platz und Auftrag; danach steht die neue Liste da', async () => {
    let gesetzt = false
    const rufe = server((url, methode) => { if (methode === 'POST') { gesetzt = true; return { ...HALTER, zustand: 'InMaschine', arbeitsplatz: '2101', platz: 2 } } return gesetzt && url.includes('/ruestliste?') ? { ...LISTE, fehlen: 0, zeilen: [{ ...LISTE.zeilen[0], lage: 'Steckt', fehlen: 0 }] } : undefined })
    const onOpen = vi.fn()
    zeige(<RuestenPage code="4000003/0010" onOpen={onOpen} />)
    expect((await screen.findByText('1 Werkzeug fehlt')).parentElement?.textContent).toBe('1 Werkzeug fehlt, 11 Plätze sind frei.')
    fireEvent.click(screen.getByRole('button', { name: 'H-00004 einsetzen, liegt in Wagen 1' }))
    expect(await screen.findByText('120,500')).toBeTruthy()
    expect((document.getElementById('rz-platz') as HTMLInputElement).value).toBe('2')
    // Gerade zusammengebaut oder unbeklebt: das Etikett ohne Umweg über die Werkzeugausgabe.
    expect(screen.getByRole('link', { name: 'Etikett drucken' }).getAttribute('href')).toBe('/api/werkzeuge/exemplare/etiketten.pdf?nummern=H-00004')
    fireEvent.click(screen.getByRole('button', { name: 'Eingesetzt und in Steuerung eingetragen' }))
    expect(await screen.findByText('Alles da.')).toBeTruthy()
    expect(gebucht(rufe, 'laden')).toEqual([expect.objectContaining({ version: 3, arbeitsplatz: '2101', platz: 2, eingetragen: true, statt: null, stattFuer: null, bezug: LISTE.auftrag?.bezug })])
    fireEvent.click(screen.getByRole('button', { name: 'Liste abschließen' }))
    // Wer nicht melden darf, kommt nicht auf eine gesperrte Seite.
    expect(await screen.findByText('Liste abgeschlossen.')).toBeTruthy()
    expect(onOpen).not.toHaveBeenCalled()
  })

  describe('nach „Liste abschließen“', () => {
    const MELDEN = [...RUESTEN, 'fertigung.rueckmeldung.melden']
    const gaenge = (teil: Partial<Gang>) => [gang({ id: 'g0', nummer: '0005', status: 'Laeuft', phase: 'Ruesten', laeuftSeit: '2026-12-21T07:30:00Z' }), gang({ id: 'g1', nummer: '0010', version: 7, ...teil })]
    const ruestet = { status: 'Laeuft', phase: 'Ruesten', laeuftSeit: '2026-12-21T07:30:00Z' } as const
    const abschliessen = async (a: Partial<Fertigungsauftrag>, melden?: () => unknown) => {
      const rufe = server((url) => (url.includes('/scan/') ? scan(fertigungsauftrag({ nummer: '4000003', status: 'InArbeit', ...a })) : url.endsWith('/rueckmeldungen') ? (melden?.() ?? { meldung: 'm1', stand: 8, schongebucht: false }) : url.includes('/ruestliste?') ? { ...LISTE, fehlen: 0 } : undefined))
      const onOpen = vi.fn()
      zeige(<RuestenPage code="4000003/0010" onOpen={onOpen} />, MELDEN)
      fireEvent.click(await screen.findByRole('button', { name: 'Liste abschließen' }))
      return { rufe, onOpen }
    }

    it('läuft die Rüstzeit, endet sie mit einem Klick; danach geht es zum Rückmelden', async () => {
      const { rufe, onOpen } = await abschliessen({ arbeitsgaenge: gaenge(ruestet) })
      expect(await screen.findByText('4000003, Arbeitsgang 0010 Drehen: Rüsten seit 21.12.2026, 08:30.')).toBeTruthy()
      expect(onOpen).not.toHaveBeenCalled()
      fireEvent.click(screen.getByRole('button', { name: 'Rüstzeit beenden' }))
      await waitFor(() => expect(onOpen).toHaveBeenCalledWith({ page: 'rueckmelden', code: 'FA4000003-01' }))
      expect(gebucht(rufe, 'rueckmeldungen')).toEqual([{ schluessel: expect.any(String) as string, arbeitsgang: 'g1', stand: 7, art: 'RuestenFertig' }])
    })

    it('läuft sie weiter oder scheitert die Meldung, steht das da; ein zweiter Versuch zählt nicht doppelt', async () => {
      let mal = 0
      const { rufe, onOpen } = await abschliessen({ arbeitsgaenge: gaenge(ruestet) }, () => (++mal === 1 ? problem(409, { detail: 'Inzwischen hat ein anderes Gerät gemeldet.' }) : undefined))
      const knopf = await screen.findByRole('button', { name: 'Rüstzeit beenden' })
      fireEvent.click(knopf)
      expect(await screen.findByText('Rüstzeit nicht beendet.')).toBeTruthy()
      expect(onOpen).not.toHaveBeenCalled()
      fireEvent.click(knopf)
      await waitFor(() => expect(onOpen).toHaveBeenCalledTimes(1))
      const [a, b] = gebucht(rufe, 'rueckmeldungen')
      expect(a?.schluessel).toBe(b?.schluessel)
      cleanup()
      const weiter = await abschliessen({ arbeitsgaenge: gaenge(ruestet) })
      fireEvent.click(await screen.findByRole('button', { name: 'Weiterlaufen lassen' }))
      expect(await screen.findByText('Liste abgeschlossen.')).toBeTruthy()
      expect([gebucht(weiter.rufe, 'rueckmeldungen'), weiter.onOpen.mock.calls]).toEqual([[], []])
    })

    it.each([
      ['noch nicht begonnen', { arbeitsgaenge: gaenge({}) }],
      ['fertigt schon', { arbeitsgaenge: gaenge({ status: 'Laeuft', phase: 'Fertigen', laeuftSeit: '2026-12-21T07:30:00Z' }) }],
      ['angehalten', { arbeitsgaenge: gaenge(ruestet), halte: [{ grund: 'Zeichnung', seit: '2026-12-21T07:30:00Z', vonHand: true }] }],
    ])('%s: gleich zum Rückmelden, wie bisher', async (_, a) => {
      const { rufe, onOpen } = await abschliessen(a)
      await waitFor(() => expect(onOpen).toHaveBeenCalledWith({ page: 'rueckmelden', code: 'FA4000003-01' }))
      expect(screen.queryByRole('button', { name: 'Rüstzeit beenden' })).toBeNull()
      expect(gebucht(rufe, 'rueckmeldungen')).toEqual([])
    })
  })

  it('Halter: Messung und Reststand kurz nach Mitternacht zählen zum neuen Tag', async () => {
    server((url) => (/exemplare\/H-/.test(url) ? { ...HALTER, gemessenAm: '2026-12-31T23:30:00Z', restAm: '2027-06-30T22:30:00Z' } : undefined))
    zeige(<RuestenPage code="H-00004" onOpen={vi.fn()} />)
    expect(await screen.findByText(/am 01\.01\.2027, Reststand vom 01\.07\.2027$/)).toBeTruthy()
  })

  it('unbekannter Rest: keine Entwarnung, sondern eine eigene Gruppe mit dem Weg zum Halter', async () => {
    const steckt = { ...ZEILE, zustand: 'InMaschine' as const, arbeitsplatz: '2101', platz: 2, rest: null }
    const z = { ...LISTE.zeilen[0], fehlen: 0, offen: null, bereit: [], steckt: [steckt] }
    let zeilen: object[] = [{ ...z, lage: 'RestUnbekannt', rest: null }]
    server((url) => (url.includes('/ruestliste?') ? { ...LISTE, fehlen: 0, zeilen } : undefined))
    const { unmount } = zeige(<RuestenPage code="4000003" onOpen={vi.fn()} />)
    expect(await screen.findByText('Bei einem Werkzeug ist der Rest unbekannt.')).toBeTruthy()
    expect(screen.queryByText('Alles da.')).toBeNull()
    expect(within(screen.getByRole('region', { name: 'Steckt, Rest unbekannt' })).getByRole('button', { name: 'Platz 2, Rest unbekannt, H-00004' })).toBeTruthy()
    unmount()
    // Nennt die Liste keinen Eingriff, steht alles da; „reicht“ verspricht die Seite nicht.
    zeilen = [{ ...z, lage: 'Steckt', bedarf: null, rest: null }]
    zeige(<RuestenPage code="4000003" onOpen={vi.fn()} />)
    expect(await screen.findByText('Alles da.')).toBeTruthy()
    expect(screen.getByText('Alle Werkzeuge stecken.')).toBeTruthy()
  })

  it('Magazin voll: wie viele heraus müssen und welche', async () => {
    server((url) => (url.includes('/ruestliste?') ? { ...LISTE, frei: 0, entladen: 1, vorschlag: [{ ...ZEILE, kennzeichen: 'H-00009', zustand: 'InMaschine', arbeitsplatz: '2101', platz: 7 }] } : undefined))
    zeige(<RuestenPage code="4000003" onOpen={vi.fn()} />)
    expect((await screen.findByText('1 Werkzeug fehlt')).parentElement?.textContent).toBe('1 Werkzeug fehlt, 0 Plätze sind frei. Vorher 1 entladen.')
    expect(within(screen.getByRole('region', { name: 'Zuerst entladen, dieser Auftrag braucht sie nicht' })).getByRole('button', { name: /H-00009/ })).toBeTruthy()
  })

  it('nicht mehr verwendetes Werkzeug: kein Knopf, sondern wer zu fragen ist; zu wenig Teile stehen da', async () => {
    const z = LISTE.zeilen[0]
    server((url) => (url.includes('/ruestliste?') ? { ...LISTE, fehlen: 4, zeilen: [{ ...z, gesperrt: true, bereit: [] }, { ...z, komplettwerkzeug: 'T-30001', fehlen: 3, bereit: [], montierbar: 1, knapp: ['Wendeplatte CNMG'] }] } : undefined))
    zeige(<RuestenPage code="4000003" onOpen={vi.fn()} />)
    expect(await screen.findByText(/Bitte die Arbeitsvorbereitung fragen/)).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'T-30002 zusammenbauen' })).toBeNull()
    expect(screen.getByRole('button', { name: 'T-30001 zusammenbauen' })).toBeTruthy()
    expect(screen.getByText('Die Teile im Schrank reichen nur für 1: Wendeplatte CNMG.')).toBeTruthy()
  })
})

describe('Werkzeugausgabe (WZ31)', () => {
  it('Antwort blieb aus: noch einmal gedrückt geht dieselbe Buchung hinaus', async () => {
    let n = 0
    const rufe = server((_, methode) => (methode === 'POST' && n++ === 0 ? new TypeError('Failed to fetch') : undefined))
    zeige(<AusgabePage code="H-00004" />)
    fireEvent.click(await screen.findByRole('button', { name: 'Verschleiß oder Bruch' }))
    fireEvent.click(screen.getByRole('button', { name: 'Gebrochen' }))
    expect(await screen.findByText(/es wird nur einmal gebucht/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Gebrochen' }))
    expect(await screen.findByText('H-00004: als gebrochen gemeldet.')).toBeTruthy()
    const [a, b] = gebucht(rufe, 'melden')
    expect([a?.schluessel === b?.schluessel, a?.grund]).toEqual([true, 'Bruch'])
  })

  it('Messwert weit daneben: erst nach der Bestätigung gesichert', async () => {
    const rufe = server((_, methode, inhalt) => (methode === 'POST' && inhalt?.bestaetigt !== true ? problem(400, { warnungen: ['12 mm sind weit weg vom Soll 120 mm.'] }) : undefined))
    zeige(<AusgabePage code="H-00004" />)
    fireEvent.click(await screen.findByRole('button', { name: 'Messen' }))
    fireEvent.change(document.getElementById('rz-m-laenge') as HTMLInputElement, { target: { value: '12' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sichern' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Stimmt, so sichern' }))
    expect(await screen.findByText('H-00004: Messwerte gesichert.')).toBeTruthy()
    expect(gebucht(rufe, 'messen')).toEqual([expect.objectContaining({ laengeMm: 12, bestaetigt: false }), expect.objectContaining({ laengeMm: 12, bestaetigt: true })])
  })

  it('Punkt statt Komma beim Maß: Hinweis statt tausendfacher Länge; ab 1000 mm geht es ohne Punkt', async () => {
    const rufe = server(() => undefined)
    zeige(<AusgabePage code="H-00004" />)
    fireEvent.click(await screen.findByRole('button', { name: 'Messen' }))
    const laenge = document.getElementById('rz-m-laenge') as HTMLInputElement
    fireEvent.change(laenge, { target: { value: '12.345' } })
    fireEvent.change(document.getElementById('rz-m-radius') as HTMLInputElement, { target: { value: '6.003' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sichern' }))
    expect(await screen.findByText('Bitte Komma verwenden: 12,345.')).toBeTruthy()
    expect(screen.getByText('Bitte Komma verwenden: 6,003.')).toBeTruthy()
    expect(gebucht(rufe, 'messen')).toEqual([])
    fireEvent.change(laenge, { target: { value: '1200,5' } })
    fireEvent.change(document.getElementById('rz-m-radius') as HTMLInputElement, { target: { value: '6,003' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sichern' }))
    expect(await screen.findByText('H-00004: Messwerte gesichert.')).toBeTruthy()
    expect(gebucht(rufe, 'messen')).toEqual([expect.objectContaining({ laengeMm: 1200.5, radiusMm: 6.003 })])
  })

  it('jemand war schneller: Meldung und neuer Stand', async () => {
    let gelesen = 0
    server((url, methode) => (methode === 'POST' ? problem(409, { detail: 'Inzwischen eingesetzt.' }) : /exemplare\/H-/.test(url) && gelesen++ > 0 ? { ...HALTER, version: 4, zustand: 'InMaschine', arbeitsplatz: '2101', platz: 7 } : undefined))
    zeige(<AusgabePage code="H-00004" />)
    fireEvent.click(await screen.findByRole('button', { name: 'Weglegen oder zerlegen' }))
    fireEvent.click(await screen.findByRole('radio', { name: 'Zerlegen, Teile zurück' }))
    fireEvent.click(screen.getByRole('button', { name: 'Zerlegt und weggelegt' }))
    expect(await screen.findByText(/Inzwischen eingesetzt\./)).toBeTruthy()
    expect(await screen.findByText(/2101, Platz 7/)).toBeTruthy()
  })

  it('ein neues Etikett gescannt: Zusammenbau mit diesem Kennzeichen, Teile und Ablage sind vorbelegt', async () => {
    const typ = { nummer: 'T-10001', bezeichnung: 'Schaftfräser', laengeMm: 125, laengeToleranzMm: 0.5, durchmesserMm: 12, durchmesserToleranzMm: 0.02, standgroessenart: 'Zeit', standgroesse: null, standgroesseKlasse: 60, gesperrt: false, stueckliste: [{ komponente: 'WK-000001', bezeichnung: 'Fräser', kurztext: null, menge: 1, schneidet: true, gesperrt: false, bestandNeu: 4, orte: [{ lagerortId: 'f', lagerort: 'Fach 1', zustand: 'Neu', menge: 4 }] }] }
    const rufe = server((url, methode) => (methode === 'GET' && url.includes('/exemplare/SK40-17') ? problem(404, {}) : url.includes('/komplettwerkzeuge/T-10001') ? typ : methode === 'POST' ? { ...HALTER, kennzeichen: 'SK40-17' } : undefined))
    zeige(<AusgabePage code="WHSK40-17" />)
    expect(await screen.findByText('SK40-17 ist neu.')).toBeTruthy()
    fireEvent.change(document.getElementById('rz-typ') as HTMLInputElement, { target: { value: 'T-10001' } })
    fireEvent.change(await screen.findByLabelText('Länge in mm'), { target: { value: '125,012' } })
    fireEvent.click(screen.getByRole('button', { name: 'Zusammengebaut' }))
    expect(await screen.findByText('SK40-17 ist zusammengebaut.')).toBeTruthy()
    expect(gebucht(rufe, 'exemplare')).toEqual([expect.objectContaining({ kennzeichen: 'SK40-17', komplettwerkzeug: 'T-10001', lagerortId: 'w', laengeMm: 125.012, radiusMm: null, rest: null, teile: [{ komponente: 'WK-000001', lagerortId: 'f', zustand: 'Neu' }] })])
  })

  it('Auftragskarte: Von mehreren offenen Arbeitsgängen zählt der an der Maschine dieses Geräts', async () => {
    localStorage.setItem('tw-erp.rueckmelden.arbeitsplatz', '2101')
    const rufe = server(() => undefined)
    zeige(<AusgabePage code="FA4000003-01" />)
    expect(await screen.findByText('Gebucht wird für 4000003/0010 Drehen.')).toBeTruthy()
    expect(rufe.find((r) => r.url.includes('/ruestliste?'))?.url).toContain('arbeitsplatz=2101')
    // Der Bruch danach gehört zu diesem Auftrag und nennt die Version, die auf dem Schirm stand.
    fireEvent.change(screen.getByLabelText(/^Halter, Fach oder Karte/), { target: { value: 'WHH-00004' } })
    fireEvent.submit(screen.getByRole('search'))
    fireEvent.click(await screen.findByRole('button', { name: 'Verschleiß oder Bruch' }))
    fireEvent.click(screen.getByRole('button', { name: 'Gebrochen' }))
    expect(await screen.findByText('H-00004: als gebrochen gemeldet.')).toBeTruthy()
    expect(gebucht(rufe, 'melden')).toEqual([expect.objectContaining({ grund: 'Bruch', version: 3, bezug: LISTE.auftrag?.bezug })])
  })

  it('Arbeitsgang inzwischen beendet: erst fragen, dann dieselbe Buchung bestätigt', async () => {
    const rufe = server((_, methode, inhalt) => (methode === 'POST' && (inhalt?.bezug as { trotzEnde?: boolean } | null)?.trotzEnde !== true ? problem(400, { detail: 'Beendet.', warnungen: [{ art: 'beendet', beleg: 'Fertigungsauftrag 4000003, Arbeitsgang 0010 Drehen' }] }) : undefined))
    zeige(<AusgabePage code="FA4000003-01" />)
    expect(await screen.findByText('Gebucht wird für 4000003/0010 Drehen.')).toBeTruthy()
    fireEvent.change(screen.getByLabelText(/^Halter, Fach oder Karte/), { target: { value: 'WHH-00004' } })
    fireEvent.submit(screen.getByRole('search'))
    fireEvent.click(await screen.findByRole('button', { name: 'Verschleiß oder Bruch' }))
    fireEvent.click(screen.getByRole('button', { name: 'Gebrochen' }))
    expect(await screen.findByText(/^Fertigungsauftrag 4000003, Arbeitsgang 0010 Drehen ist schon beendet\./)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Abbrechen' }))
    expect(await screen.findByText(/Es ist nichts gebucht\./)).toBeTruthy()
    expect(gebucht(rufe, 'melden')).toHaveLength(1)
    fireEvent.click(screen.getByRole('button', { name: 'Gebrochen' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Trotzdem buchen' }))
    expect(await screen.findByText('H-00004: als gebrochen gemeldet.')).toBeTruthy()
    const [, zweite, dritte] = gebucht(rufe, 'melden')
    expect([dritte?.schluessel === zweite?.schluessel, dritte?.bezug]).toEqual([true, { ...LISTE.auftrag?.bezug, trotzEnde: true }])
  })

  it('Karte ohne Maschine: hier wählen, danach wird für den Auftrag gebucht', async () => {
    const rufe = server((url) => (url.includes('/ruestliste?') && !url.includes('arbeitsplatz=') ? problem(400, { errors: { arbeitsplatz: ['Am Arbeitsgang steht keine Maschine. Bitte eine wählen.'] } }) : undefined))
    zeige(<AusgabePage code="FA4000003-01" />)
    expect(await screen.findByRole('heading', { name: 'An welcher Maschine?' })).toBeTruthy()
    expect(screen.queryByText('Nicht geladen.')).toBeNull()
    fireEvent.click(await screen.findByLabelText('Maschine'))
    fireEvent.click(await screen.findByRole('option', { name: '2101 Drehen' }))
    expect(await screen.findByText('Gebucht wird für 4000003/0010 Drehen.')).toBeTruthy()
    expect(screen.queryByRole('heading', { name: 'An welcher Maschine?' })).toBeNull()
    expect(rufe.filter((r) => r.url.includes('/ruestliste?')).at(-1)?.url).toContain('arbeitsplatz=2101')
    // Die Wahl gilt für diese Karte, nicht für das Gerät.
    expect(localStorage.getItem('tw-erp.rueckmelden.arbeitsplatz')).toBeNull()
  })

  it('zweimal schnell gescannt: Die späte Antwort zum ersten ersetzt den zweiten nicht', async () => {
    let los = () => undefined as void
    const warte = new Promise<void>((r) => { los = r })
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (url.includes('/exemplare/H-00001')) await warte
      const h = /exemplare\/(H-\d+)/.exec(url)?.[1]
      return new Response(JSON.stringify(h ? { ...HALTER, kennzeichen: h } : { zeilen: [], treffer: 0, gesamt: 0, seite: 1, groesse: 50 }), { headers: { 'Content-Type': 'application/json' } })
    }))
    zeige(<AusgabePage />)
    for (const code of ['WHH-00001', 'WHH-00002']) {
      fireEvent.change(await screen.findByLabelText(/^Halter, Fach oder Karte/), { target: { value: code } })
      fireEvent.submit(screen.getByRole('search'))
    }
    expect(await screen.findByText('H-00002')).toBeTruthy()
    await act(async () => { los(); await new Promise((r) => { setTimeout(r, 0) }) })
    expect([screen.queryByText('H-00001'), screen.getByText('H-00002').textContent]).toEqual([null, 'H-00002'])
  })

  it('getippt mit „ß“ statt Bindestrich: derselbe Halter, kein neuer', async () => {
    const rufe = server(() => undefined)
    zeige(<AusgabePage />)
    fireEvent.change(await screen.findByLabelText(/^Halter, Fach oder Karte/), { target: { value: 'WHHß00004' } })
    fireEvent.submit(screen.getByRole('search'))
    expect(await screen.findByText('120,500')).toBeTruthy()
    expect(rufe.some((r) => r.url.endsWith('/exemplare/H-00004'))).toBe(true)
  })

  it('ein Suchwort sucht in der Liste, statt einen Halter zu verlangen', async () => {
    const rufe = server(() => undefined)
    zeige(<AusgabePage />)
    fireEvent.change(await screen.findByLabelText(/^Halter, Fach oder Karte/), { target: { value: 'T-30002' } })
    fireEvent.submit(screen.getByRole('search'))
    expect(await screen.findByRole('heading', { name: 'Halter zu „T-30002“' })).toBeTruthy()
    expect(rufe.some((r) => r.url.includes('/exemplare/T-30002'))).toBe(false)
    await waitFor(() => expect(rufe.some((r) => r.url.includes('suche=T-30002'))).toBe(true))
  })
})

describe('Werkzeugmagazin (WZ27)', () => {
  it('nur ansehen: keine Knöpfe zum Buchen und keine Platzzahl', async () => {
    server(() => undefined)
    zeige(<MagazinPage arbeitsplatz="2101" onOpen={vi.fn()} />, ['werkzeuge.stamm.sehen'])
    expect((await screen.findByText('11 von 12 Plätzen frei:')).parentElement?.textContent).toBe('11 von 12 Plätzen frei: 2–12')
    expect(screen.queryByRole('button', { name: 'Platzzahl ändern' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: /H-00004/ }))
    expect(await screen.findByText('120,500')).toBeTruthy()
    expect(screen.queryByRole('group', { name: 'Was tun?' })).toBeNull()
  })
})

// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { Werkzeuglistenverweis } from '../components/werkzeuge/Werkzeuglistenverweis'
import type { Klasse, Komplettwerkzeug, Komponente, Vorschlagszeile, Werkzeugliste } from '../lib/werkzeuge'
import { mitRechten } from '../testdaten/ich'
import { KomplettwerkzeugPage } from './KomplettwerkzeugPage'
import { WerkzeugbestandPage } from './WerkzeugbestandPage'
import { WerkzeugbestellungPage } from './WerkzeugbestellungPage'
import { WerkzeugeEinlesenPage } from './WerkzeugeEinlesenPage'
import { WerkzeugeinstellungPage } from './WerkzeugeinstellungPage'
import { WerkzeugkomponentePage } from './WerkzeugkomponentePage'
import { WerkzeuglistePage } from './WerkzeuglistePage'

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.location.hash = '' })
const SEHEN = 'werkzeuge.stamm.sehen'
const BUCHEN = [SEHEN, 'werkzeuge.bestand.buchen']
const ALLES = [...BUCHEN, 'werkzeuge.stamm.aendern', 'werkzeuge.liste.aendern', 'werkzeuge.liste.freigeben', 'werkzeuge.bestand.korrigieren', 'werkzeuge.bestellung.vorschlagen', 'werkzeuge.preis.sehen']

const FRAESER: Klasse = { schluessel: 'SCHAFTFRAESER', version: 0, abWerk: true, bezeichnung: 'Schaftfräser', art: 'Schaftfraeser', standgroessenart: 'Zeit', standgroesse: 60, standgroesseAbWerk: true, gesperrt: false, merkmale: [{ kuerzel: 'DC', bezeichnung: 'Durchmesser', einheit: 'mm', istText: false }] }
const HALTER: Klasse = { ...FRAESER, schluessel: 'HALTER', bezeichnung: 'Halter', art: 'Halter', standgroessenart: null, standgroesse: null, merkmale: [{ kuerzel: 'KH', bezeichnung: 'Aufnahme', einheit: null, istText: true }] }
const ORT = { id: 'o1', version: 0, elternId: null, art: 'Fach', bezeichnung: 'Fach 1', pfad: 'Schrank 1 / Fach 1', arbeitsplatz: null, gesperrt: false, stueck: 11 }
const ORT2 = { ...ORT, id: 'o2', bezeichnung: 'Fach 2', pfad: 'Schrank 1 / Fach 2', stueck: 0 }
const K = {
  nummer: 'WK-000001', version: 4, bezeichnung: 'Schaftfräser', klasse: 'SCHAFTFRAESER', klasseText: 'Schaftfräser', art: 'Schaftfraeser', kurztext: 'Ø 12', merkmale: [{ kuerzel: 'DC', zahl: 12, text: null }], schneidstoff: null, schneiden: 4, hersteller: 'Muster', bestellnummer: 'A-1', lieferant: null, partner: null, preisEuro: 48.5,
  packung: 10, standgroessenart: 'Zeit', standgroesse: null, standgroesseKlasse: 60, klasseAbWerk: true, standgroesseNachSchliff: null, hoechsteNachschliffe: null, meldebestand: 5, hoechstbestand: null, bestellmenge: null, lieferzeitTage: null, bemerkung: null, gesperrt: false, bestandNeu: 11, bestellt: 0, bestelltAm: null, bestellvorschlag: 0,
  meldebestandVorschlag: null, bestand: [{ lagerortId: 'o1', lagerort: ORT.pfad, zustand: 'Neu', menge: 11 }], verwendung: [],
} as unknown as Komponente
const T = {
  nummer: 'T-10001', version: 2, bezeichnung: 'Schaftfräser 12 lang', klasse: 'SCHAFTFRAESER', klasseText: 'Schaftfräser', art: 'Schaftfraeser', laengeMm: 125, laengeToleranzMm: 0.5, durchmesserMm: 12, durchmesserToleranzMm: null, auskraglaengeMm: null, auskraglaengeToleranzMm: null, schneiden: 4,
  standgroessenart: 'Zeit', standgroesse: null, standgroesseKlasse: 60, klasseAbWerk: true, aufnahme: 'SK40', bemerkung: null, gesperrt: false, stueckliste: [], maschinen: [], schnittwerte: [], verwendung: [],
} as unknown as Komplettwerkzeug
const L = {
  nummer: 'WL-00001', kopfversion: 1, arbeitsplatz: '2201', arbeitsplatzText: 'BAZ', programm: 'O1201', gesperrt: false, versionsnummer: 1, version: 3, status: 'Freigegeben', bezeichnung: null, artikel: null, index: null, arbeitsgang: null, freigegebenVon: 'av', freigegebenAm: '2026-12-01T08:00:00Z', schonFreigegeben: true,
  zeilen: [{ zeile: 1, platz: '1', komplettwerkzeug: 'T-10001', betriebsmittel: null, bezeichnung: 'Schaftfräser 12 lang', eingriffJeTeil: 2.4, standgroessenart: 'Zeit', standgroesse: 60, bemerkung: null, gesperrt: false, bedarf: null, anzahl: null }],
  versionen: [{ versionsnummer: 1, status: 'Freigegeben', freigegebenVon: 'av', freigegebenAm: '2026-12-01T08:00:00Z' }], verwendung: [],
} as unknown as Werkzeugliste
const V = { nummer: 'WK-000001', version: 4, bezeichnung: 'Schaftfräser', kurztext: 'Ø 12', hersteller: 'Muster', bestellnummer: 'A-1', lieferant: 'Händler A', partner: null, bestandNeu: 11, meldebestand: 11, packung: 10, vorschlag: 20, preisEuro: 48.5, bestellt: 0, bestelltAm: null } as unknown as Vorschlagszeile
const seite = (zeilen: unknown[]) => ({ zeilen, treffer: zeilen.length, gesamt: zeilen.length, seite: 1, groesse: 50, aehnlich: false, zahlen: {} })
const konflikt = (detail = 'Inzwischen geändert.') => new Response(JSON.stringify({ title: 'Konflikt', detail }), { status: 409, headers: { 'Content-Type': 'application/problem+json' } })

type Antwort = (url: string, methode: string) => unknown
function server(antwort: Antwort) {
  const rufe: { url: string; methode: string; inhalt: unknown }[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const methode = init?.method ?? 'GET'
    rufe.push({ url, methode, inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) : null })
    const a = (await antwort(url, methode)) ?? (url.includes('/klassen') ? [FRAESER, HALTER] : url.includes('/lagerorte') ? [ORT, ORT2] : url.includes('/einstellung') ? { version: 0, verbrauchTage: 60, lieferzeitTage: 3, sicherheitTage: 4 }
      : url.includes('/buchungen') ? seite([]) : url.includes('/komponenten/WK-') && !url.includes('aenderungen') ? K : url.includes('/komplettwerkzeuge/T-') && !url.includes('aenderungen') ? T : url.includes('/listen/WL-') && !url.includes('aenderungen') ? L : url.includes('/material') ? { zerspanungsgruppen: [] } : [])
    return a instanceof Response ? a : new Response(JSON.stringify(a), { status: 200, headers: { 'Content-Type': 'application/json' } })
  }))
  return rufe
}
const zeige = (kind: ReactNode, rechte: string[]) => render(<>{mitRechten(rechte, kind)}</>)
const wert = (id: string) => (document.getElementById(id) as HTMLInputElement).value
const tippe = (id: string, value: string) => fireEvent.change(document.getElementById(id) as HTMLInputElement, { target: { value } })
const scanne = (code: string) => { for (const key of code) fireEvent.keyDown(window, { key }); fireEvent.keyDown(window, { key: 'Enter' }) }
const buchungen = (rufe: { url: string; methode: string; inhalt: unknown }[]) => rufe.filter((r) => r.methode === 'POST' && r.url.endsWith('/buchungen')).map((r) => r.inhalt as Record<string, unknown>)

describe('Komponente (WZ02/WZ03)', () => {
  it('Werker: keine Felder und kein Preis, aber Entnehmen mit vorgewähltem Platz und Menge 1', async () => {
    const rufe = server((u, m) => (m === 'POST' ? { ...K, bestandNeu: 10, bestand: [{ ...K.bestand[0], menge: 10 }] } : u.endsWith('/WK-000001') ? { ...K, preisEuro: undefined } : undefined))
    zeige(<WerkzeugkomponentePage nummer="WK-000001" nurAnzeigen onOpen={vi.fn()} />, BUCHEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Entnehmen' }))
    expect(document.getElementById('wz-bezeichnung')).toBeNull()
    expect(document.body.textContent).not.toContain('€')
    expect(screen.queryByRole('button', { name: 'Zählen' })).toBeNull()
    fireEvent.submit(await screen.findByRole('form', { name: 'Buchung' }))
    await screen.findByText('1 Stück entnommen.')
    expect(buchungen(rufe)).toHaveLength(1)
    expect(buchungen(rufe)[0]).toMatchObject({ art: 'Entnahme', menge: 1, vonLagerortId: 'o1', vonZustand: 'Neu', nachLagerortId: null })
  })

  it('zweimal gedrückt bucht einmal; ohne Antwort noch einmal gesendet trägt denselben Schlüssel, geändert einen neuen', async () => {
    let n = 0
    const rufe = server((_, m) => (m === 'POST' ? (++n < 3 ? new Response('', { status: 503 }) : K) : undefined))
    zeige(<WerkzeugkomponentePage nummer="WK-000001" nurAnzeigen onOpen={vi.fn()} />, BUCHEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Entnehmen' }))
    const form = await screen.findByRole('form', { name: 'Buchung' })
    fireEvent.submit(form)
    fireEvent.submit(form)
    await screen.findByText(/wird nur einmal gebucht/)
    expect(buchungen(rufe)).toHaveLength(1)
    fireEvent.submit(form)
    await waitFor(() => expect(buchungen(rufe)).toHaveLength(2))
    await waitFor(() => expect(within(form).getByRole<HTMLButtonElement>('button', { name: 'Entnehmen' }).disabled).toBe(false))
    tippe('wz-b-menge', '2')
    fireEvent.submit(form)
    await screen.findByText('2 Stück entnommen.')
    const [a, b, c] = buchungen(rufe)
    expect(b?.schluessel).toBe(a?.schluessel)
    expect(c?.schluessel).not.toBe(a?.schluessel)
  })

  it('abgelehnt: die Eingabe bleibt, der Grund steht am Feld und der Bestand wird nachgelesen', async () => {
    let gebucht = false
    server((u, m) => { if (m === 'POST') { gebucht = true; return new Response(JSON.stringify({ title: 'x', errors: { menge: ['Dort liegen nur noch 2.'] } }), { status: 400, headers: { 'Content-Type': 'application/problem+json' } }) } return u.endsWith('/WK-000001') && gebucht ? { ...K, bestandNeu: 2, bestand: [{ ...K.bestand[0], menge: 2 }] } : undefined })
    zeige(<WerkzeugkomponentePage nummer="WK-000001" nurAnzeigen onOpen={vi.fn()} />, BUCHEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Entnehmen' }))
    tippe('wz-b-menge', '5')
    fireEvent.submit(screen.getByRole('form', { name: 'Buchung' }))
    await screen.findByText('Dort liegen nur noch 2.')
    expect(wert('wz-b-menge')).toBe('5')
    await waitFor(() => expect(within(screen.getByRole('dialog')).getByText('2 Stück')).toBeTruthy())
  })

  it('Buchen lässt getippte Stammdaten stehen; Konflikt behält sie und bietet Neu laden', async () => {
    const rufe = server((_, m) => (m === 'POST' ? { ...K, bestandNeu: 10 } : m === 'PUT' ? konflikt() : undefined))
    zeige(<WerkzeugkomponentePage nummer="WK-000001" onOpen={vi.fn()} />, ALLES)
    await waitFor(() => expect(wert('wz-bezeichnung')).toBe('Schaftfräser'))
    tippe('wz-bemerkung', 'stumpf gewordene getrennt legen')
    fireEvent.click(screen.getByRole('button', { name: 'Entnehmen' }))
    fireEvent.submit(await screen.findByRole('form', { name: 'Buchung' }))
    await screen.findByText('1 Stück entnommen.')
    expect(wert('wz-bemerkung')).toBe('stumpf gewordene getrennt legen')
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    fireEvent.click(await screen.findByRole('button', { name: 'Neu laden' }))
    expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toMatchObject({ version: 4, bemerkung: 'stumpf gewordene getrennt legen' })
    await waitFor(() => expect(wert('wz-bemerkung')).toBe(''))
  })

  it('ein gescanntes Fach öffnet die andere Komponente', async () => {
    server(() => undefined)
    const onOpen = vi.fn()
    zeige(<WerkzeugkomponentePage nummer="WK-000001" nurAnzeigen onOpen={onOpen} />, BUCHEN)
    await screen.findByRole('button', { name: 'Entnehmen' })
    scanne('WKWK-000007')
    expect(onOpen).toHaveBeenCalledWith({ page: 'werkzeugkomponente', nummer: 'WK-000007', nurAnzeigen: true })
  })

  it('beim Anlegen fragt die Maske nur, was zur Klasse gehört', async () => {
    const rufe = server((_, m) => (m === 'POST' ? K : undefined))
    const onOpen = vi.fn()
    zeige(<WerkzeugkomponentePage nummer={null} onOpen={onOpen} />, ALLES)
    await waitFor(() => expect(document.querySelector('fieldset')?.disabled).toBe(false))
    expect(document.getElementById('wz-m-DC')).toBeNull()
    fireEvent.click(document.getElementById('wz-klasse') as HTMLElement)
    fireEvent.click(await screen.findByRole('option', { name: 'Halter' }))
    expect(document.getElementById('wz-m-KH')).toBeTruthy()
    expect(document.getElementById('wz-schneiden')).toBeNull()
    fireEvent.click(document.getElementById('wz-klasse') as HTMLElement)
    fireEvent.click(await screen.findByRole('option', { name: 'Schaftfräser' }))
    expect(document.getElementById('wz-m-KH')).toBeNull()
    expect(wert('wz-bezeichnung')).toBe('Schaftfräser')
    tippe('wz-m-DC', '12')
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    await waitFor(() => expect(onOpen).toHaveBeenCalledWith({ page: 'werkzeugkomponente', nummer: 'WK-000001' }, true))
    expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toMatchObject({ klasse: 'SCHAFTFRAESER', bezeichnung: 'Schaftfräser', merkmale: [{ kuerzel: 'DC', zahl: 12, text: null }] })
  })
})

describe('Bestand (WZ05)', () => {
  it('leer sagt es, und wer nicht pflegt, sieht keine Knöpfe dafür', async () => {
    server((u) => (u.includes('/komponenten') ? seite([]) : undefined))
    zeige(<WerkzeugbestandPage onOpen={vi.fn()} />, BUCHEN)
    await screen.findByText('Noch keine Werkzeuge.')
    for (const name of ['Komponente anlegen', 'Tabelle einfügen', 'Einstellen', 'Bestellen']) expect(screen.queryByRole('link', { name })).toBeNull()
  })
})

describe('Komplettwerkzeug (WZ12)', () => {
  it('eine gesperrte Komponente ist in der Stückliste gekennzeichnet', async () => {
    server((u) => (u.includes('/komplettwerkzeuge/T-') && !u.includes('aenderungen') ? { ...T, stueckliste: [{ komponente: 'WK-000001', bezeichnung: 'Schaftfräser', kurztext: null, menge: 1, gesperrt: true, bestandNeu: 0, orte: [] }] } : undefined))
    zeige(<KomplettwerkzeugPage nummer="T-10001" nurAnzeigen onOpen={vi.fn()} />, [SEHEN])
    await screen.findByText('Nicht mehr verwenden')
  })
  it('gescannte Fächer kommen in die Stückliste, jedes nur einmal', async () => {
    const rufe = server((_, m) => (m === 'PUT' ? T : undefined))
    zeige(<KomplettwerkzeugPage nummer="T-10001" onOpen={vi.fn()} />, ALLES)
    await waitFor(() => expect(wert('kw-bezeichnung')).toBe('Schaftfräser 12 lang'))
    scanne('WKWK-000001')
    scanne('WKWK-000001')
    scanne('WKWK-000002')
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    await waitFor(() => expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toMatchObject({ version: 2, stueckliste: [{ komponente: 'WK-000001', menge: 1 }, { komponente: 'WK-000002', menge: 1 }] }))
  })
})

describe('Werkzeugliste (WZ22)', () => {
  it('freigegeben gibt es keine Felder; „Ändern“ beginnt eine neue Version', async () => {
    const rufe = server((u, m) => (m === 'POST' && u.endsWith('/versionen') ? { ...L, versionsnummer: 2, version: 1, status: 'InArbeit', versionen: [...L.versionen, { versionsnummer: 2, status: 'InArbeit', freigegebenVon: null, freigegebenAm: null }] } : undefined))
    zeige(<WerkzeuglistePage nummer="WL-00001" onOpen={vi.fn()} />, ALLES)
    fireEvent.click(await screen.findByRole('button', { name: 'Ändern (neue Version)' }))
    await waitFor(() => expect(wert('wl-programm')).toBe('O1201'))
    expect(document.getElementById('wl-programm')?.hasAttribute('readonly')).toBe(true)
    expect(rufe.some((r) => r.url.includes('neueste=true'))).toBe(true)
  })
  it('Anzeigen verlangt die freigegebene Version und rechnet den Bedarf am Server', async () => {
    const rufe = server((u) => (u.includes('stueck=80') ? { ...L, zeilen: [{ ...L.zeilen[0], bedarf: 192, anzahl: 4 }] } : undefined))
    zeige(<WerkzeuglistePage nummer="WL-00001" nurAnzeigen onOpen={vi.fn()} />, [SEHEN])
    await screen.findByLabelText('Losgröße')
    expect(rufe.some((r) => r.url.includes('neueste'))).toBe(false)
    tippe('wl-stueck', '80')
    const liste = await screen.findByRole('list', { name: 'Bedarf für 80 Stück' })
    expect(liste.textContent).toContain('4\u00A0×')
    expect(liste.textContent).toContain('192\u00A0min nötig, eines hält 60\u00A0min')
  })
  it('„Nicht mehr verwenden“ hat, wer freigeben darf; gesperrt gibt es nichts zu sichern', async () => {
    server(() => undefined)
    zeige(<WerkzeuglistePage nummer="WL-00001" onOpen={vi.fn()} />, [SEHEN, 'werkzeuge.liste.aendern'])
    await screen.findByRole('button', { name: 'Ändern (neue Version)' })
    expect(screen.queryByRole('button', { name: 'Nicht mehr verwenden' })).toBeNull()
    cleanup()
    server((u) => (u.includes('/listen/WL-') && !u.includes('aenderungen') ? { ...L, status: 'InArbeit', gesperrt: true, versionen: [{ versionsnummer: 1, status: 'InArbeit', freigegebenVon: null, freigegebenAm: null }] } : undefined))
    zeige(<WerkzeuglistePage nummer="WL-00001" onOpen={vi.fn()} />, ALLES)
    await screen.findByRole('button', { name: 'Wieder verwenden' })
    expect(screen.queryByRole('button', { name: /Sichern|Freigeben/ })).toBeNull()
  })
  it('eine zu große Losgröße sagt die Grenze', async () => {
    server(() => undefined)
    zeige(<WerkzeuglistePage nummer="WL-00001" nurAnzeigen onOpen={vi.fn()} />, [SEHEN])
    fireEvent.change(await screen.findByLabelText(/Losgröße/), { target: { value: '100001' } })
    await screen.findByText('Bitte eine ganze Zahl von 1 bis 100.000.')
  })
  it('ein Fachetikett beim Schreiben der Liste ändert und sichert nichts', async () => {
    const rufe = server((u) => (u.includes('/listen/WL-') && !u.includes('aenderungen') ? { ...L, status: 'InArbeit', schonFreigegeben: false } : undefined))
    const onOpen = vi.fn()
    zeige(<WerkzeuglistePage nummer="WL-00001" onOpen={onOpen} />, ALLES)
    await waitFor(() => expect(wert('wl-programm')).toBe('O1201'))
    scanne('WKWK-000001')
    await screen.findByText('WK-000001 ist eine einzelne Komponente.')
    expect(wert('wl-programm')).toBe('O1201')
    expect(onOpen).not.toHaveBeenCalled()
    expect(rufe.some((r) => r.methode !== 'GET')).toBe(false)
  })
  it('am Arbeitsgang: Nummern werden zum Verweis, freie Texte und fehlendes Recht nicht', () => {
    zeige(<><p><Werkzeuglistenverweis nummer="wl-00001" vorsatz="Werkzeugliste " /></p><p><Werkzeuglistenverweis nummer="Kasten 3" vorsatz="Werkzeugliste " /></p></>, [SEHEN])
    expect(screen.getByRole('link').getAttribute('href')).toContain('WL-00001')
    expect(screen.getByText('Werkzeugliste Kasten 3')).toBeTruthy()
    cleanup()
    zeige(<Werkzeuglistenverweis nummer="WL-00001" vorsatz="Werkzeugliste " />, [])
    expect(screen.queryByRole('link')).toBeNull()
  })
})

describe('Bestellen (WZ51)', () => {
  it('kopiert Bestellnummer und Menge und merkt genau das als bestellt', async () => {
    const texte: string[] = []
    vi.stubGlobal('navigator', { ...window.navigator, clipboard: { writeText: async (t: string) => { texte.push(t) } } })
    const rufe = server((u, m) => (m === 'POST' ? null : u.includes('/bestellvorschlaege') ? seite([V, { ...V, nummer: 'WK-000002', bestellnummer: 'B-2', vorschlag: 3 }]) : undefined))
    zeige(<WerkzeugbestellungPage onOpen={vi.fn()} />, ALLES)
    fireEvent.change(await screen.findByLabelText('Menge WK-000001'), { target: { value: '30' } })
    fireEvent.click(screen.getByRole('checkbox', { name: 'WK-000002 bestellen' }))
    fireEvent.click(screen.getByRole('button', { name: 'Für den Shop kopieren' }))
    await screen.findByText(/^Eine Zeile kopiert/)
    expect(texte).toEqual(['A-1\t30'])
    fireEvent.click(screen.getByRole('button', { name: 'Als bestellt merken' }))
    await screen.findByText('Ein Werkzeug als bestellt gemerkt.')
    expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toEqual({ positionen: [{ nummer: 'WK-000001', menge: 30, bisher: 0 }] })
  })
  it('nach einer Teillieferung kommt die neue Menge zur noch offenen dazu; fehlende Preise stehen dabei', async () => {
    const rufe = server((u, m) => (m === 'POST' ? new Response(null, { status: 204 }) : u.includes('/bestellvorschlaege') ? seite([{ ...V, bestellt: 5 }, { ...V, nummer: 'WK-000002', preisEuro: null }]) : undefined))
    zeige(<WerkzeugbestellungPage onOpen={vi.fn()} />, ALLES)
    await screen.findByText('5 Stück sind noch unterwegs')
    expect(document.body.textContent).toContain('970,00\u00A0€, ein Preis fehlt')
    fireEvent.click(screen.getByRole('button', { name: 'Als bestellt merken' }))
    await screen.findByText('2 Werkzeuge als bestellt gemerkt.')
    expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toEqual({ positionen: [{ nummer: 'WK-000001', menge: 25, bisher: 5 }, { nummer: 'WK-000002', menge: 20, bisher: 0 }] })
  })
  it('hat jemand anderes schon bestellt, bleiben die Mengen bis „Neu laden“', async () => {
    server((u, m) => (m === 'POST' ? konflikt('WK-000001 ist schon bestellt.') : u.includes('/bestellvorschlaege') ? seite([V]) : undefined))
    zeige(<WerkzeugbestellungPage onOpen={vi.fn()} />, ALLES)
    const menge = await screen.findByLabelText<HTMLInputElement>('Menge WK-000001')
    fireEvent.change(menge, { target: { value: '30' } })
    fireEvent.click(screen.getByRole('button', { name: 'Als bestellt merken' }))
    const neu = await screen.findByRole('button', { name: 'Neu laden' })
    expect(menge.value).toBe('30')
    fireEvent.click(neu)
    await waitFor(() => expect(menge.value).toBe('20'))
  })
})

describe('Tabelle einfügen', () => {
  it('Zeilen mit Fehlern halten auf, bis sie ausgelassen werden', async () => {
    const z = { zeile: 2, bezeichnung: 'Fräser', klasse: 'Schaftfräser', kurztext: null, hersteller: null, bestellnummer: 'A-1', lieferant: null, bestand: null, lagerort: null, vorhanden: null, fehler: [] }
    const rufe = server((u) => (u.endsWith('/einlesen') ? { trennung: 'Tab', mitKopf: true, spalten: [{ titel: 'Text', feld: 'bezeichnung', beispiele: ['Fräser'] }], felder: [{ feld: '', text: 'nicht übernehmen' }, { feld: 'bezeichnung', text: 'Bezeichnung' }], hinweise: [], klassenfragen: [], zeilen: [z, { ...z, zeile: 3, fehler: ['Preis unklar.'] }] }
      : u.endsWith('/uebernehmen') ? { nummern: ['WK-000011'], uebersprungen: 0, ausgelassen: 1 } : undefined))
    const onOpen = vi.fn()
    zeige(<WerkzeugeEinlesenPage onOpen={onOpen} />, ALLES)
    fireEvent.change(document.getElementById('we-text') as HTMLElement, { target: { value: 'Text\nFräser\nx' } })
    const knopf = await screen.findByRole<HTMLButtonElement>('button', { name: 'Eine Komponente anlegen' })
    expect(knopf.disabled).toBe(true)
    fireEvent.click(screen.getByRole('checkbox', { name: 'Zeile mit Fehler auslassen' }))
    fireEvent.click(knopf)
    await waitFor(() => expect(onOpen).toHaveBeenCalledWith({ page: 'werkzeugbestand' }))
    expect(rufe.find((r) => r.url.endsWith('/uebernehmen'))?.inhalt).toMatchObject({ fehlerAuslassen: true })
  })

  it('eine nicht eindeutige Klasse wird einmal gefragt; die Antwort geht mit, bis eine andere Tabelle kommt', async () => {
    const z = { zeile: 2, bezeichnung: 'Schlichten', klasse: null, kurztext: null, hersteller: null, bestellnummer: 'A-1', lieferant: null, bestand: null, lagerort: null, vorhanden: null, fehler: ['Klasse unklar.'] }
    const rufe = server((u) => {
      if (u.endsWith('/uebernehmen')) return { nummern: ['WK-000011'], uebersprungen: 0, ausgelassen: 0 }
      if (!u.endsWith('/einlesen')) return undefined
      const klar = (rufe.at(-1)?.inhalt as { klassen?: Record<string, string> } | undefined)?.klassen?.Werkzeug === 'SCHAFTFRAESER'
      return { trennung: 'Tab', mitKopf: true, spalten: [{ titel: 'Klasse', feld: 'klasse', beispiele: ['Werkzeug'] }], felder: [{ feld: '', text: 'nicht übernehmen' }, { feld: 'klasse', text: 'Klasse' }], hinweise: [], klassenfragen: [{ text: 'Werkzeug', vorschlaege: ['SCHAFTFRAESER', 'HALTER'] }], zeilen: [klar ? { ...z, klasse: 'Schaftfräser', fehler: [] } : z] }
    })
    zeige(<WerkzeugeEinlesenPage onOpen={vi.fn()} />, ALLES)
    fireEvent.change(document.getElementById('we-text') as HTMLElement, { target: { value: 'Klasse\nWerkzeug' } })
    expect(await screen.findByText('Schaftfräser oder Halter?')).toBeTruthy()
    fireEvent.click(screen.getByRole('combobox', { name: 'Klasse „Werkzeug“ ist' }))
    fireEvent.click(await screen.findByRole('option', { name: 'Schaftfräser' }))
    await waitFor(() => expect(screen.getByRole<HTMLButtonElement>('button', { name: 'Eine Komponente anlegen' }).disabled).toBe(false))
    fireEvent.click(screen.getByRole('button', { name: 'Eine Komponente anlegen' }))
    await waitFor(() => expect(rufe.find((r) => r.url.endsWith('/uebernehmen'))?.inhalt).toMatchObject({ klassen: { Werkzeug: 'SCHAFTFRAESER' } }))
  })
})

describe('Einstellen (OWZ1)', () => {
  it('unter einem Schrank gleich mehrere Schubladen; ohne Recht nur ansehen', async () => {
    const schrank = { ...ORT, art: 'Schrank', bezeichnung: 'Schrank 1', pfad: 'Schrank 1' }
    const rufe = server((u) => (u.includes('/lagerorte') ? [schrank] : undefined))
    zeige(<WerkzeugeinstellungPage />, ALLES)
    fireEvent.click(await screen.findByRole('button', { name: 'Darunter anlegen: Schrank 1' }))
    tippe('owz-o-anzahl', '4')
    fireEvent.click(screen.getByRole('button', { name: 'Anlegen' }))
    await screen.findByText('4 Lagerorte angelegt.')
    expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toMatchObject({ elternId: 'o1', art: 'Schublade', bezeichnung: 'Schublade', anzahl: 4 })
    cleanup()
    zeige(<WerkzeugeinstellungPage />, [SEHEN])
    await screen.findByText('Schrank 1')
    expect(screen.queryByRole('button', { name: 'Lagerort anlegen' })).toBeNull()
  })
})

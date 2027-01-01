// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { AENDERUNGSMERKMAL, aenderungsformular, aenderungZuEingabe, nichtsGeaendert } from '../lib/auftragAenderung'
import { abrufformular, doppelhinweis, formularZuEingabe, passendeRahmen, restText, type Auftrag, type AuftragZeile } from '../lib/auftrag'
import { routeForTcode, hrefFor, parseHash } from '../lib/router'
import { abrufangaben, auftrag, auftragsposition, rahmenangaben, rahmenzeile } from '../testdaten/auftrag'
import { mitRechten } from '../testdaten/ich'
import { AuftraegePage } from './AuftraegePage'
import { AuftragAnlegenPage } from './AuftragAnlegenPage'
import { AuftragPage } from './AuftragPage'

beforeEach(() => { sessionStorage.clear() })
afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.location.hash = '' })

const SEHEN = 'auftrag.auftrag.sehen'
const VERTRIEB = [SEHEN, 'auftrag.preis.sehen', 'auftrag.auftrag.anlegen', 'auftrag.auftrag.aendern', 'auftrag.preis.aendern', 'auftrag.auftrag.bestaetigen']
interface Ruf { url: string; methode: string; inhalt: Record<string, unknown> | null }
function server(antwort: (r: Ruf) => unknown) {
  const rufe: Ruf[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const r = { url, methode: init?.method ?? 'GET', inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) as Record<string, unknown> : null }
    rufe.push(r)
    return Promise.resolve(new Response(JSON.stringify(r.url === '/api/dms/stamm' ? { maxMegabyte: 25, endungen: ['.pdf'] } : r.url.endsWith('/stamm') ? { einheiten: [{ kennung: 'STK', text: 'Stk', nachkommastellen: 0 }] } : antwort(r) ?? []), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  }))
  return rufe
}
const zeige = (kind: ReactNode, rechte = VERTRIEB) => render(<>{mitRechten(rechte, kind)}</>)
const nichts = () => undefined

const rahmen = (teil: Partial<Auftrag> = {}) => auftrag({ nummer: '3000004', art: 'Rahmen', rahmen: rahmenangaben(), status: 'Bestaetigt', wartetAuf: null, offen: [], positionen: [auftragsposition({ menge: 1200, einteilung: null, mindestabruf: 100 })], ...teil })
/** Der leere Abruf, wie ihn der Server beim Öffnen liefert. */
const neuerAbruf = (menge = 0, teil: Partial<Auftrag> = {}) => auftrag({ nummer: '', art: 'Abruf', abruf: abrufangaben(), version: 0, offen: [], positionen: [auftragsposition({ menge })], ...teil })

describe('Adressen und Eingaben für Rahmen', () => {
  it('jede Adresse führt hin und zurück', () => {
    for (const adresse of ['#/rahmen', '#/rahmen-anzeigen', '#/rahmen-anlegen', '#/rahmen-anlegen/100001', '#/rahmen/3000004', '#/rahmen-anzeigen/3000004', '#/abruf-anlegen/3000004', '#/abruf-anlegen/3000004/20'])
      expect(hrefFor(parseHash(adresse))).toBe(adresse)
  })
  it.each([
    ['VA41', '#/rahmen-anlegen'], ['VA42', '#/rahmen'], ['VA43', '#/rahmen-anzeigen'], ['VA42 3000004', '#/rahmen/3000004'], ['va43 3000004', '#/rahmen-anzeigen/3000004'],
    ['VA01 3000004', '#/abruf-anlegen/3000004'], ['VA01 3000004/20', '#/abruf-anlegen/3000004/20'],
  ])('„%s“ öffnet %s', (eingabe, ziel) => {
    const r = routeForTcode(eingabe)
    expect(r && hrefFor(r)).toBe(ziel)
  })
})

describe('Regeln im Formular', () => {
  it('neuer Abruf: Menge leer, Ware ohne Angaben, die der Rahmen vorgibt', () => {
    const f = abrufformular(neuerAbruf(1))
    expect(f.positionen[0]?.menge).toBe('')
    expect(f.positionen[0]?.ausRahmen).toBe(true)
    const { eingabe, fehler } = formularZuEingabe({ ...f, abrufnummer: ' 2 ', positionen: f.positionen.map((p) => ({ ...p, menge: '400' })) }, 0, '100001')
    expect(fehler).toEqual({})
    expect(eingabe).toMatchObject({ rahmen: '3000004', rahmenposition: 10, abrufnummer: '2', abrufgrund: null, positionen: [{ menge: 400 }] })
  })
  it('neuer Abruf: Ein geleerter Text geht als leer hinaus, nicht als „wie im Rahmen“', () => {
    const f = abrufformular(neuerAbruf(1))
    const mit = (id: string | null) => formularZuEingabe({ ...f, positionen: f.positionen.map((p) => ({ ...p, id, menge: '5', text: ' ', zeugnis: '', bestellposition: '' })) }, 0, '100001').eingabe.positionen[0]
    expect(mit(null)).toMatchObject({ text: '', zeugnis: '', bestellposition: '' })
    expect(mit('p1')).toMatchObject({ text: null, zeugnis: null, bestellposition: null })
  })
  it('ein Rahmen, der den Artikel enthält, wird genannt; einer auf Halt nicht', () => {
    const zeilen = [rahmenzeile(), rahmenzeile({ rahmen: '3000008', halt: true }), rahmenzeile({ rahmen: '3000009', artikel: null })]
    expect(passendeRahmen(zeilen, [{ artikel: ' 50000001 ' }]).map((r) => r.rahmen)).toEqual(['3000004'])
    expect(passendeRahmen(zeilen, [{ artikel: '' }])).toEqual([])
  })
  it('Texte: Rest und worin ein Abruf doppelt ist', () => {
    expect(restText({ rest: 350, menge: 1200, einheitText: 'Stk' })).toBe('350 von 1.200\u00a0Stk')
    const t = { auftrag: '3000005', bestelldatum: '2099-02-05', status: 'Bestaetigt' } as const
    expect(doppelhinweis({ ...t, gleich: 'Abrufnummer' }, 'R-77', '1')).toBe('Auftrag 3000005 vom 05.02.2099 ist schon der Abruf 1')
    expect(doppelhinweis({ ...t, gleich: 'MengeUndTermin' }, 'R-77', '')).toBe('Auftrag 3000005 vom 05.02.2099 ruft dieselbe Menge zum selben Tag ab')
    expect(doppelhinweis(t, 'R-77', '')).toBe('R-77 steht schon im Auftrag 3000005 vom 05.02.2099')
  })
  it('Änderung: nur ein neues Ende der Laufzeit ist auch eine', () => {
    const a = rahmen()
    const f = aenderungsformular(a)
    expect(nichtsGeaendert(aenderungZuEingabe(f, a, true).eingabe)).toBe(true)
    const { eingabe } = aenderungZuEingabe({ ...f, laufzeitBis: '2100-06-30' }, a, true)
    expect(eingabe.laufzeitBis).toBe('2100-06-30')
    expect(nichtsGeaendert(eingabe)).toBe(false)
    expect(AENDERUNGSMERKMAL.Laufzeit).toBe('Laufzeit bis')
  })
})

describe('Rahmen (VA42)', () => {
  it('zeigt Rest und Abrufe; „Abruf“ führt zum Formular, „Lieferung melden“ gibt es nicht', async () => {
    server((r) => (/3000004$/.test(r.url) ? rahmen() : undefined))
    zeige(<AuftragPage nummer="3000004" rahmen onOpen={nichts} />)
    expect(await screen.findByRole('heading', { name: 'Rahmen 3000004 · Demokunde' })).toBeTruthy()
    const rest = within(screen.getByRole('table', { name: 'Rest je Ware' })).getAllByRole('cell').map((c) => c.textContent)
    expect(rest).toEqual(['10', 'Lagerbuchse50000001 · Z-2041-07 · Index A', '1.200 Stk', '850', '850', '350'])
    expect(screen.getByRole('link', { name: 'Abruf' }).getAttribute('href')).toBe('#/abruf-anlegen/3000004/10')
    expect(within(screen.getByRole('table', { name: 'Abrufe' })).getByRole('link', { name: '3000005' }).getAttribute('href')).toBe('#/auftraege/3000005')
    expect(screen.queryByText(/Lieferung melden/)).toBeNull()
    expect(screen.queryByText('Noch einmal bestellen')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Verlängern' })).toBeNull()
  })

  it('mehrere Waren: Der Abruf steht an der Zeile; gesperrt gibt es keinen', async () => {
    const zwei = rahmenangaben({ positionen: [10, 20].map((position) => ({ ...rahmenangaben().positionen[0]!, position })) })
    server((r) => (/3000004$/.test(r.url) ? rahmen({ rahmen: zwei }) : undefined))
    zeige(<AuftragPage nummer="3000004" rahmen onOpen={nichts} />)
    expect((await screen.findAllByRole('link', { name: /^Abruf aus Position/ })).map((l) => l.getAttribute('href'))).toEqual(['#/abruf-anlegen/3000004/10', '#/abruf-anlegen/3000004/20'])
    expect(screen.queryByRole('link', { name: 'Abruf' })).toBeNull()
    cleanup()
    server((r) => (/3000004$/.test(r.url) ? rahmen({ rahmen: rahmenangaben({ sperre: 'Der Rahmen steht auf Halt.' }) }) : undefined))
    zeige(<AuftragPage nummer="3000004" rahmen onOpen={nichts} />)
    await screen.findByText('Der Rahmen steht auf Halt.')
    expect(screen.queryByRole('link', { name: 'Abruf' })).toBeNull()
  })

  it('läuft er aus, verlängert ein Klick mit dem vorgeschlagenen Ende', async () => {
    const laeuftAus = rahmen({ rahmen: rahmenangaben({ laeuftAus: true }) })
    const rufe = server((r) => (r.url.endsWith('/verlaengern') ? rahmen({ version: 4, rahmen: rahmenangaben({ bis: '2101-01-05' }) }) : /3000004$/.test(r.url) ? laeuftAus : undefined))
    zeige(<AuftragPage nummer="3000004" rahmen onOpen={nichts} />)
    fireEvent.click(await screen.findByRole('button', { name: 'Verlängern' }))
    await screen.findByText('Rahmen verlängert bis 05.01.2101.')
    expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toMatchObject({ version: 3, bis: '2101-01-05' })
  })

  it('wer nur sehen darf, bekommt weder Abruf noch Verlängern', async () => {
    server((r) => (/3000004$/.test(r.url) ? rahmen({ rahmen: rahmenangaben({ laeuftAus: true }) }) : undefined))
    zeige(<AuftragPage nummer="3000004" rahmen onOpen={nichts} />, [SEHEN])
    await screen.findByRole('table', { name: 'Rest je Ware' })
    expect(screen.queryByRole('link', { name: 'Abruf' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Verlängern' })).toBeNull()
  })

  it('Liste: nur Rahmen, mit Rest und Laufzeit statt Terminen', async () => {
    const zeile = { nummer: '3000004', art: 'Rahmen', rahmen: null, laufzeitBis: '2100-01-05', rahmenstatus: 'Ausgeschoepft', reste: [{ position: 10, bezeichnung: 'Lagerbuchse', menge: 1200, rest: 0, einheitText: 'Stk' }], status: 'Bestaetigt', kunde: 'Demokunde', partner: '100001', eingang: '2099-01-05', positionen: 1 } as unknown as AuftragZeile
    const rufe = server((r) => (r.url.startsWith('/api/auftrag/auftraege') ? { zeilen: [zeile], treffer: 1, gesamt: 1, seite: 1, groesse: 50 } : undefined))
    zeige(<AuftraegePage rahmen onOpen={nichts} />)
    await screen.findByText('noch 0 von 1.200\u00a0Stk', { normalizer: (t) => t })
    expect(rufe.some((r) => r.url.includes('art=Rahmen'))).toBe(true)
    expect(screen.getByText('ausgeschöpft')).toBeTruthy()
    expect(screen.queryByLabelText('Status')).toBeNull()
    expect(screen.getByRole('link', { name: '3000004' }).getAttribute('href')).toBe('#/rahmen/3000004')
  })
})

describe('Abruf (VA01)', () => {
  it('beginnt in der leeren Menge, ohne Preisfeld; über dem Rest fragt er nach dem Grund', async () => {
    const ueber = neuerAbruf(400, { abruf: abrufangaben({ fragen: ['400 sind 50 mehr als der Rest von 350.'] }) })
    const rufe = server((r) => (r.url.endsWith('/rechnen') ? ((r.inhalt?.positionen as { menge: number | null }[])[0]?.menge ? ueber : neuerAbruf()) : undefined))
    zeige(<AuftragPage abruf="3000004" onOpen={nichts} />)
    const menge = await screen.findByLabelText<HTMLInputElement>(/^Menge, /)
    await waitFor(() => expect(document.activeElement).toBe(menge))
    expect(menge.value).toBe('')
    expect(rufe.find((r) => r.url.endsWith('/rechnen'))?.inhalt).toEqual({ rahmen: '3000004', positionen: [{ menge: null }] })
    expect(screen.queryByLabelText(/^Preis, /)).toBeNull()
    expect(screen.queryByRole('button', { name: /^Artikel/ })).toBeNull()
    expect(screen.queryByLabelText(/Grund für diesen Abruf/)).toBeNull()
    fireEvent.change(menge, { target: { value: '400' } })
    expect(await screen.findByLabelText(/Grund für diesen Abruf/)).toBeTruthy()
    expect(screen.getByText('400 sind 50 mehr als der Rest von 350.')).toBeTruthy()
    // 1.200 − 850 − 400 = −50
    expect(within(screen.getByLabelText('Rest im Rahmen')).getByText('-50')).toBeTruthy()
  })

  it('neuer Auftrag über einen Artikel im Rahmen: Der Weg zum Abruf steht da', async () => {
    const neu = auftrag({ nummer: '', version: 0, offen: [], positionen: [auftragsposition()] })
    server((r) => (r.url.startsWith('/api/auftrag/rahmen') ? [rahmenzeile()] : r.url.endsWith('/rechnen') ? neu : undefined))
    zeige(<AuftragPage partner="100001" onOpen={nichts} />)
    fireEvent.change(await screen.findByLabelText(/^Artikel, /), { target: { value: '50000001' } })
    await screen.findByText('Für 50000001 läuft der Rahmen 3000004.')
    expect(screen.getByRole('link', { name: 'Abruf' }).getAttribute('href')).toBe('#/abruf-anlegen/3000004/10')
  })

  it('neuer Preis im Rahmen: ein Klick auf den offenen Punkt sichert den Abruf unverändert', async () => {
    const alt = auftrag({ nummer: '3000006', art: 'Abruf', abruf: abrufangaben(), offen: [{ bei: 'Vertrieb', text: 'Der Preis im Rahmen 3000004 hat sich geändert.', position: 10, feld: 'rahmenstand', sprungziel: null }] })
    const rufe = server((r) => (r.methode === 'PUT' ? { ...alt, version: 4, offen: [] } : /3000006$/.test(r.url) ? alt : undefined))
    zeige(<AuftragPage nummer="3000006" onOpen={nichts} />)
    fireEvent.click(await screen.findByRole('button', { name: 'Der Preis im Rahmen 3000004 hat sich geändert.' }))
    await screen.findByText('Auftrag 3000006 gesichert.')
    expect(rufe.filter((r) => r.methode === 'PUT')).toHaveLength(1)
  })

  it('VA01 zeigt laufende Rahmen mit dem Weg zum Abruf, VA41 nicht', async () => {
    const rufe = server((r) => (r.url.startsWith('/api/auftrag/rahmen') ? [rahmenzeile(), rahmenzeile({ rahmen: '3000008', halt: true })] : undefined))
    zeige(<AuftragAnlegenPage onOpen={nichts} />)
    expect((await screen.findByRole('link', { name: 'Abruf aus Rahmen 3000004, Position 10' })).getAttribute('href')).toBe('#/abruf-anlegen/3000004/10')
    expect(screen.queryByRole('link', { name: /Abruf aus Rahmen 3000008/ })).toBeNull()
    cleanup()
    rufe.length = 0
    zeige(<AuftragAnlegenPage rahmen onOpen={nichts} />)
    expect(await screen.findByRole('heading', { name: 'Rahmen anlegen' })).toBeTruthy()
    expect(rufe.some((r) => r.url.startsWith('/api/auftrag/rahmen'))).toBe(false)
  })
})

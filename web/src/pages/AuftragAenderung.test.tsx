// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Auftragsaenderung } from '../lib/auftrag'
import { auftrag, auftragsposition, einteilung } from '../testdaten/auftrag'
import { mitRechten } from '../testdaten/ich'
import { AuftraegePage } from './AuftraegePage'
import { AuftragPage } from './AuftragPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const VERTRIEB = ['auftrag.auftrag.sehen', 'auftrag.preis.sehen', 'auftrag.auftrag.aendern', 'auftrag.preis.aendern', 'auftrag.auftrag.bestaetigen', 'auftrag.lieferung.melden']
const AV = ['auftrag.auftrag.sehen', 'auftrag.termin.zusagen', 'auftrag.klaerung.bearbeiten']
interface Ruf { url: string; methode: string; inhalt: unknown }
function server(antwort: (r: Ruf) => unknown) {
  const rufe: Ruf[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const r = { url, methode: init?.method ?? 'GET', inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) as unknown : null }
    rufe.push(r)
    return Promise.resolve(new Response(JSON.stringify(r.url.endsWith('/stamm') ? { einheiten: [] } : antwort(r) ?? []), { headers: { 'Content-Type': 'application/json' } }))
  }))
  return rufe
}
const position = auftragsposition({ status: 'Bestaetigt', einteilung: einteilung({ wunschtermin: '2099-03-26', bestaetigterTermin: '2099-03-26' }) })
const fest = auftrag({ status: 'Bestaetigt', wartetAuf: null, offen: [], version: 5, positionen: [position] })
const antrag = (teil: Partial<Auftragsaenderung> = {}): Auftragsaenderung => ({
  nummer: 1, ausloeser: 'Kunde', grund: null, von: 'demo', am: '2027-01-05T08:00:00Z', wartetAuf: 'Vertrieb', brauchtStand: false, fertigungsstand: null, standVon: null, standAm: null, storno: false,
  positionen: [{ position: { ...position, menge: 80 }, neu: false, preisBleibt: null, preisfrage: false, vonHand: false, storno: null }],
  vergleich: [{ position: 10, merkmal: 'Menge', bezeichnung: 'Lagerbuchse', alt: { menge: 60, einheit: 'STK' }, neu: { menge: 80, einheit: 'STK' } }], netto: 1465.6, freigabepflichtig: false, freigabegruende: [], darfFreigeben: false,
  freigabeVon: null, freigabeAm: null, offen: [], hinweise: [], darfBestaetigen: true, ...teil,
})
const seite = (rechte: string[]) => render(<>{mitRechten(rechte, <AuftragPage nummer="3000001" onOpen={() => undefined} />)}</>)

describe('Auftrag ändern nach der Bestätigung', () => {
  it('andere Menge: Vergleich steht gleich da, ein Klick sichert und bestätigt', async () => {
    const rufe = server((r) => r.url.endsWith('/rechnen') ? antrag({ nummer: 0 }) : r.methode === 'PUT' ? { ...fest, version: 6, aenderung: antrag() } : r.url.endsWith('/bestaetigen') ? { ...fest, version: 7 } : /3000001$/.test(r.url) ? fest : undefined)
    seite(VERTRIEB)
    fireEvent.click(await screen.findByRole('button', { name: 'Ändern' }))
    fireEvent.change(screen.getByLabelText('Menge, Position 10'), { target: { value: '80' } })
    fireEvent.click(await screen.findByRole('button', { name: /^Änderung bestätigen/ }))
    await screen.findByText('Änderung bestätigt.')
    expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toEqual({ version: 5, ausloeser: 'Kunde', grund: null, positionen: [{ id: 'p10', menge: 80 }] })
    expect(rufe.find((r) => r.url.endsWith('/aenderung/bestaetigen'))?.inhalt).toEqual({ version: 6 })
  })

  it('fragt die Arbeitsvorbereitung: Der Knopf heißt „vorlegen“ und bestätigt nichts', async () => {
    const offen = antrag({ brauchtStand: true, wartetAuf: 'Arbeitsvorbereitung', offen: [{ bei: 'Arbeitsvorbereitung', text: 'Stand nennen', position: null, feld: 'stand', sprungziel: null }] })
    const rufe = server((r) => r.url.endsWith('/rechnen') ? offen : r.methode === 'PUT' ? { ...fest, aenderung: offen } : /3000001$/.test(r.url) ? fest : undefined)
    seite(VERTRIEB)
    fireEvent.click(await screen.findByRole('button', { name: 'Ändern' }))
    fireEvent.change(screen.getByLabelText('Menge, Position 10'), { target: { value: '80' } })
    await screen.findByRole('table', { name: 'Was sich ändert' })
    fireEvent.click(screen.getByRole('button', { name: /^Änderung vorlegen/ }))
    await screen.findByText('Änderung, noch nicht bestätigt')
    expect(rufe.some((r) => r.url.endsWith('/bestaetigen'))).toBe(false)
  })

  it('neue Menge, anderer Staffelpreis: Jemand entscheidet, nichts ändert sich still', async () => {
    const frage = antrag({ nummer: 0, positionen: [{ position: { ...position, menge: 80, fundpreis: 15.5 }, neu: false, preisBleibt: null, preisfrage: true, vonHand: false, storno: null }], offen: [{ bei: 'Vertrieb', text: 'Preis entscheiden', position: 10, feld: 'preis', sprungziel: null }] })
    const rufe = server((r) => r.url.endsWith('/rechnen') ? frage : /3000001$/.test(r.url) ? fest : undefined)
    seite(VERTRIEB)
    fireEvent.click(await screen.findByRole('button', { name: 'Ändern' }))
    fireEvent.change(screen.getByLabelText('Menge, Position 10'), { target: { value: '80' } })
    expect(await screen.findByText(/15,50 statt 18,32/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Neuen Preis nehmen' }))
    await waitFor(() => expect(rufe.filter((r) => r.url.endsWith('/rechnen')).at(-1)?.inhalt).toMatchObject({ positionen: [{ id: 'p10', menge: 80, preisBleibt: false }] }))
  })

  it('Rest storniert nach einer Teillieferung: Auch die Preisfrage zur gelieferten Menge lässt sich beantworten', async () => {
    const teil = { ...position, status: 'Teilgeliefert' as const, einteilungen: [einteilung({ geliefert: 40 })] }
    const x = antrag({ nummer: 0, storno: true, positionen: [{ position: { ...teil, menge: 40, fundpreis: 25 }, neu: false, preisBleibt: null, preisfrage: true, vonHand: false, storno: 'BedarfEntfallen' }], offen: [{ bei: 'Vertrieb', text: 'Preis entscheiden', position: 10, feld: 'preis', sprungziel: null }] })
    const offen = { ...fest, status: 'Teilgeliefert', positionen: [teil], aenderung: x }
    const rufe = server((r) => r.url.endsWith('/rechnen') ? x : /3000001$/.test(r.url) ? offen : undefined)
    seite(VERTRIEB)
    fireEvent.click(await screen.findByRole('button', { name: 'Bearbeiten' }))
    expect(await screen.findByText(/25,00 statt 18,32/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Alten Preis behalten' }))
    await waitFor(() => expect(rufe.filter((r) => r.url.endsWith('/rechnen')).at(-1)?.inhalt).toMatchObject({ positionen: [{ id: 'p10', storno: 'BedarfEntfallen', preisBleibt: true }] }))
  })

  it('inzwischen alles geliefert: Der offene Antrag lässt sich nur noch verwerfen', async () => {
    server((r) => /3000001$/.test(r.url) ? { ...fest, status: 'Geliefert', positionen: [{ ...position, status: 'Geliefert' }], aenderung: antrag({ positionen: [], darfBestaetigen: false }) } : undefined)
    seite(VERTRIEB)
    expect(await screen.findByRole('button', { name: 'Verwerfen …' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Bearbeiten' })).toBeNull()
    expect(screen.queryByRole('link', { name: 'Vorschau' })).toBeNull()
  })

  it('AV: ein Klick meldet „nicht begonnen“; ohne Vorschlag bleibt der Termin leer, Preise fehlen', async () => {
    const offen = antrag({ brauchtStand: true, darfBestaetigen: false, positionen: [{ position: { ...position, preis: undefined, einteilungen: [einteilung({ bestaetigterTermin: null, vorschlag: null })] }, neu: false, storno: null }] })
    const rufe = server((r) => r.url.endsWith('/stand') ? { ...fest, aenderung: antrag({ standVon: 'av', darfBestaetigen: false }) } : /3000001$/.test(r.url) ? { ...fest, aenderung: offen } : undefined)
    seite(AV)
    const feld = await screen.findByLabelText<HTMLInputElement>('Versand Position 10')
    expect(feld.value).toBe('')
    fireEvent.click(screen.getByRole('button', { name: 'Stand und Termine melden' }))
    await screen.findByText('Stand und Termine gemeldet.')
    expect(rufe.find((r) => r.url.endsWith('/stand'))?.inhalt).toEqual({ version: 5, stand: null, termine: [] })
    expect(screen.queryByRole('button', { name: 'Änderung bestätigen' })).toBeNull()
  })

  it('AV: Früher als möglich verlangt gleich einen Grund, der früheste Termin steht daneben', async () => {
    const offen = antrag({ brauchtStand: true, darfBestaetigen: false, positionen: [{ position: { ...position, preis: undefined, einteilungen: [einteilung({ wunschtermin: '2099-03-20', bestaetigterTermin: null, fruehester: '2099-03-25', vorschlag: '2099-03-25' })] }, neu: false, storno: null }] })
    server((r) => /3000001$/.test(r.url) ? { ...fest, aenderung: offen } : undefined)
    seite(AV)
    const feld = await screen.findByLabelText<HTMLInputElement>('Versand Position 10')
    expect(feld.value).toBe('2099-03-25')
    expect(screen.getByText('gewünscht 20.03.2099, frühestens 25.03.2099')).toBeTruthy()
    fireEvent.change(feld, { target: { value: '2099-03-20' } })
    expect(screen.getByLabelText('Grund für den frühen Termin, Position 10')).toBeTruthy()
    fireEvent.change(feld, { target: { value: '2099-03-26' } })
    expect(screen.getByLabelText('Hinweis an den Vertrieb, Position 10')).toBeTruthy()
  })

  it('AV: nach dem Stand geht es zum nächsten Auftrag, der auf sie wartet', async () => {
    const offen = antrag({ brauchtStand: true, wartetAuf: 'Arbeitsvorbereitung', darfBestaetigen: false })
    server((r) => r.url.endsWith('/stand') ? { ...fest, aenderung: antrag({ standVon: 'av', darfBestaetigen: false }) } : /3000001$/.test(r.url) ? { ...fest, aenderung: offen }
      : r.url.includes('wartetAuf=Arbeitsvorbereitung') ? { zeilen: [{ nummer: '3000001' }, { nummer: '3000007' }], treffer: 2, gesamt: 2, seite: 1, groesse: 2 } : undefined)
    seite(AV)
    const knopf = await screen.findByRole('button', { name: 'Stand und Termine melden' })
    expect(knopf.className).toContain('tw-btn-emphasized')
    fireEvent.click(knopf)
    expect((await screen.findByRole('link', { name: 'Nächster Auftrag 3000007' })).getAttribute('href')).toContain('3000007')
  })

  it('betont nur, wer dran ist: Freigeben geht schon vorher, die Gründe stehen einzeln da', async () => {
    const x = antrag({ brauchtStand: true, wartetAuf: 'Arbeitsvorbereitung', freigabepflichtig: true, darfFreigeben: true, freigabegruende: ['Position 10: 8,68 % unter dem ursprünglich vereinbarten Preis'], offen: [{ bei: 'Freigabe', text: 'Freigeben', position: null, feld: 'freigabe', sprungziel: null }] })
    const a = { ...fest, bestaetigungen: [{ nummer: 1, art: 'Bestaetigung', datum: '2027-01-04', ausgegebenVon: 'demo', ausgegebenAm: '2027-01-04T08:00:00Z', versendetAm: null, versandweg: null, versandempfaenger: null, versendetVon: null, freigabeVon: null, beleg: null, aenderungen: [] }], grenzenstand: { von: 'chef', am: '2027-01-02T08:00:00Z' } }
    let dran: Auftragsaenderung = x
    server((r) => /3000001$/.test(r.url) ? { ...a, aenderung: dran } : undefined)
    const betont = () => screen.getAllByRole('button').filter((b) => b.className.includes('tw-btn-emphasized')).map((b) => b.textContent)
    seite([...VERTRIEB, 'auftrag.preis.freigeben'])
    await screen.findByRole('button', { name: 'Änderung freigeben' })
    expect(betont()).toEqual([])
    expect(screen.getByText('Position 10: 8,68 % unter dem ursprünglich vereinbarten Preis').tagName).toBe('LI')
    expect(screen.getByText(/Freigabegrenzen hat chef/)).toBeTruthy()
    cleanup()
    dran = { ...x, wartetAuf: 'Freigabe' }
    seite([...VERTRIEB, 'auftrag.preis.freigeben'])
    await screen.findByRole('button', { name: 'Änderung freigeben' })
    expect(betont()).toEqual(['Änderung freigeben'])
  })

  it('Lieferung melden: offene Menge vorbelegt, nur der Lieferschein fehlt', async () => {
    const rufe = server((r) => r.url.endsWith('/lieferung') ? { ...fest, version: 6 } : /3000001$/.test(r.url) ? fest : undefined)
    seite(VERTRIEB)
    fireEvent.click(await screen.findByRole('button', { name: 'Lieferung melden' }))
    const formular = within(screen.getByRole('form', { name: 'Lieferung melden' }))
    fireEvent.click(formular.getByRole('button', { name: 'Lieferung melden' }))
    expect(await screen.findByText('Bitte die Nummer des Lieferscheins eintragen.')).toBeTruthy()
    fireEvent.change(formular.getByLabelText(/^Lieferschein/), { target: { value: 'LS-1' } })
    fireEvent.click(formular.getByRole('button', { name: 'Lieferung melden' }))
    await screen.findByText('Lieferung gemeldet.')
    expect(rufe.find((r) => r.url.endsWith('/lieferung'))?.inhalt).toMatchObject({ lieferschein: 'LS-1', zeilen: [{ position: 10, menge: 60 }] })
  })

  it('auf Halt: Grund steht oben, liefern geht nicht', async () => {
    server((r) => /3000001$/.test(r.url) ? { ...fest, halt: true, haltgrund: 'Zeichnung in Klärung' } : undefined)
    seite(VERTRIEB)
    expect(await screen.findByText('Zeichnung in Klärung')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Halt aufheben' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Lieferung melden' })).toBeNull()
  })

  it('Liste nennt Positionen, die eine Sperre trifft, und fragt nach der Entscheidung', async () => {
    const zeile = { auftrag: '3000001', kunde: 'Demokunde', partner: '100001', position: 10, bezeichnung: 'Lagerbuchse', artikel: '50000001', index: 'A', termin: null, anlass: 'Kundensperre', merkmal: 'k', text: 'Der Kunde ist gesperrt.', seit: null }
    const rufe = server((r) => r.url.endsWith('/pruefliste') ? (r.methode === 'POST' ? {} : [zeile]) : { zeilen: [], gesamt: 0, treffer: 0, seite: 1, seiten: 1 })
    render(<>{mitRechten(VERTRIEB, <AuftraegePage onOpen={() => undefined} />)}</>)
    fireEvent.click(await screen.findByRole('button', { name: 'Ansehen' }))
    fireEvent.click(screen.getByRole('button', { name: 'Weiter wie bestätigt, Auftrag 3000001, Position 10' }))
    await waitFor(() => expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toMatchObject({ auftrag: '3000001', position: 10, entscheidung: 'Weiter' }))
  })
})

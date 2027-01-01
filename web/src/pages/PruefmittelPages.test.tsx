// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import type { Plan, Pruefmittel, Pruefmittelzeile, Typ } from '../lib/pruefmittel'
import { mitRechten } from '../testdaten/ich'
import { MessprotokollPage } from './MessprotokollPage'
import { RueckfrageDialog } from '../components/RueckfrageDialog'
import { PruefmitteleinstellungPage } from './PruefmitteleinstellungPage'
import { PruefmittellistePage } from './PruefmittellistePage'
import { PruefmittelPage } from './PruefmittelPage'

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.location.hash = '' })
const SEHEN = 'pruefmittel.pruefmittel.sehen'
const PFLEGEN = [SEHEN, 'pruefmittel.pruefmittel.anlegen', 'pruefmittel.pruefmittel.aendern', 'pruefmittel.pruefmittel.sperren', 'pruefmittel.kalibrierung.erfassen', 'pruefmittel.kalibrierung.abschliessen', 'pruefmittel.einstellung.aendern']

const PLAN: Plan = { regel: 'Einfach', unsicherheit: null, temperaturVon: 18, temperaturBis: 22, feuchteBis: null, normale: ['ENDMASS'], punkte: [{ soll: 0, grenze: null, text: null }, { soll: 41.3, grenze: null, text: null }, { soll: 131.4, grenze: null, text: null }] }
const TYP: Typ = { schluessel: 'MESSSCHIEBER', version: 0, abWerk: true, bezeichnung: 'Messschieber', messgroesse: 'Länge', klasse: 'Ueberwacht', weg: 'Intern', intervallMonate: 12, einheit: 'mm', messbereichVon: 0, messbereichBis: 150, aufloesung: 0.01, fehlergrenzeFest: 0.03, fehlergrenzeJeLaenge: null, vorEinsatz: null, richtlinie: null, gesperrt: false, plan: PLAN }
const ZEILE = {
  nummer: 'PM-00001', version: 4, bezeichnung: 'Messschieber 0–150 mm', typ: 'MESSSCHIEBER', typText: 'Messschieber', klasse: 'Ueberwacht', status: 'Frei', einsetzbar: true, hindernis: null, frist: 'Ok', faelligAm: '2027-01-31', uebersteuertBis: null, seriennummer: 'S-1', ort: '2101', erfasst: null, fehlt: [],
  messbereichVon: 0, messbereichBis: 150, einheit: 'mm',
} as unknown as Pruefmittelzeile
const SATZ = {
  ...ZEILE, hersteller: null, modell: null, partner: null, kunde: null, mitarbeiter: null, eigentum: 'Eigen', fremdkennzeichnung: null, aufloesung: 0.01, fehlergrenzeFest: 0.03, fehlergrenzeJeLaenge: null, einschraenkung: null, weg: 'Intern', intervallMonate: 12, labor: null, arbeitsplatz: null, standort: null,
  angeschafftAm: null, bemerkung: null, vorEinsatz: null, richtlinie: null, umgezogen: false, uebersteuerbarBis: null, artVorschlag: 'Regel', pruefer: 'Prüfer A', vorgaenge: [], meldungen: [], plan: PLAN, inArbeit: null,
} as unknown as Pruefmittel
const EINSTELLUNG = { version: 0, vorlaufTage: 30, uebersteuernTage: 14, uebersteuernMax: 14, einheiten: ['mm', 'Nm'] }

type Antwort = (url: string, methode: string) => unknown
function server(antwort: Antwort) {
  const rufe: { url: string; methode: string; inhalt: unknown }[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const methode = init?.method ?? 'GET'
    rufe.push({ url, methode, inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) : null })
    const a = url.includes('/typen') ? [TYP] : url.includes('/einstellung') ? EINSTELLUNG : await antwort(url, methode)
    return a instanceof Response ? a : new Response(JSON.stringify(a ?? []), { status: 200, headers: { 'Content-Type': 'application/json' } })
  }))
  return rufe
}
const zeige = (kind: ReactNode, rechte: string[]) => render(<>{mitRechten(rechte, kind)}</>)
const wert = (id: string) => (document.getElementById(id) as HTMLInputElement).value
const tippe = (id: string, value: string) => fireEvent.change(document.getElementById(id) as HTMLInputElement, { target: { value } })
const satzserver = (anders: Antwort) => server((u, m) => anders(u, m) ?? (u.endsWith('/PM-00001') ? SATZ : []))

describe('Prüfmittel (PM02)', () => {
  it('Getipptes bleibt, wenn die Antwort auf das Sichern später kommt; das nächste Sichern trägt die neue Version', async () => {
    let fertig = (_: unknown) => undefined as void
    const spaet = new Promise((r) => { fertig = r as typeof fertig })
    const rufe = satzserver((_, m) => (m === 'PUT' ? spaet : undefined))
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    await waitFor(() => expect(wert('pm-bezeichnung')).toBe('Messschieber 0–150 mm'))
    tippe('pm-standort', 'A')
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    await waitFor(() => expect(rufe.some((r) => r.methode === 'PUT')).toBe(true))
    tippe('pm-standort', 'AB')
    fertig({ ...SATZ, version: 5, standort: 'A' })
    await screen.findByText('Prüfmittel PM-00001 gesichert.')
    expect(wert('pm-standort')).toBe('AB')
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    await waitFor(() => expect(rufe.filter((r) => r.methode === 'PUT').at(-1)?.inhalt).toMatchObject({ version: 5, standort: 'AB' }))
  })

  it('Sperren mit offenen Eingaben: Hat jemand den Stamm geändert, bleibt die alte Version und der Server lehnt ab', async () => {
    const rufe = satzserver((u, m) => (u.endsWith('/sperren') ? { ...SATZ, version: 9, hersteller: 'Von jemand anderem', status: 'Gesperrt', einsetzbar: false, hindernis: 'Heruntergefallen.' } : m === 'PUT' ? new Response(JSON.stringify({ title: 'Konflikt', detail: 'Inzwischen geändert.' }), { status: 409, headers: { 'Content-Type': 'application/problem+json' } }) : undefined))
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    await waitFor(() => expect(wert('pm-bezeichnung')).not.toBe(''))
    tippe('pm-standort', 'Messraum')
    fireEvent.click(screen.getByRole('button', { name: 'Sperren' }))
    fireEvent.click(screen.getByRole('button', { name: 'Heruntergefallen' }))
    await screen.findByText('Nicht benutzen.')
    expect(rufe.find((r) => r.url.endsWith('/sperren'))?.inhalt).toMatchObject({ grund: 'Heruntergefallen' })
    expect(wert('pm-standort')).toBe('Messraum')
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    expect(await screen.findByRole('button', { name: 'Neu laden' })).toBeTruthy()
    expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toMatchObject({ version: 4 })
  })

  it.each([['Ueberwacht', 'bis es kalibriert ist.'], ['Hilfsmittel', 'bis es wieder freigegeben ist.']])('Der Sperrdialog sagt, wie es wieder frei wird: %s', async (klasse, text) => {
    satzserver((u) => (u.endsWith('/PM-00001') ? { ...SATZ, klasse } : undefined))
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Sperren' }))
    expect(screen.getByRole('dialog').textContent).toContain(text)
  })

  it('Sperren wegen „Sonstiges“ verlangt einen Satz', async () => {
    const rufe = satzserver(() => undefined)
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Sperren' }))
    fireEvent.click(screen.getByRole('button', { name: 'Sonstiges' }))
    fireEvent.click(screen.getAllByRole('button', { name: 'Sperren' }).at(-1) as HTMLElement)
    expect((await screen.findByRole('alert')).textContent).toContain('was passiert ist')
    expect(rufe.some((r) => r.methode === 'POST')).toBe(false)
  })

  it('ohne Pflegerecht keine Felder, keine Kosten, aber Sperren geht', async () => {
    satzserver(() => undefined)
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, [SEHEN, 'pruefmittel.pruefmittel.sperren'])
    expect(await screen.findByRole('button', { name: 'Sperren' })).toBeTruthy()
    expect(document.getElementById('pm-bezeichnung')).toBeNull()
    expect(screen.queryByRole('button', { name: /Kalibrierung eintragen/ })).toBeNull()
    expect(document.body.textContent).not.toContain('Anschaffungswert')
  })

  it('eine abgelehnte Kalibrierung lässt die Eingaben stehen und zeigt den Fehler am Feld', async () => {
    satzserver((u, m) => (m === 'POST' && u.endsWith('/kalibrierungen') ? new Response(JSON.stringify({ title: 'Ungültig', errors: { datum: ['Das Datum liegt in der Zukunft.'] } }), { status: 400, headers: { 'Content-Type': 'application/problem+json' } }) : undefined))
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Kalibrierung eintragen' }))
    expect(wert('kv-pruefer')).toBe('Prüfer A')
    tippe('kv-groessteAbweichung', '0,02')
    fireEvent.click(screen.getAllByRole('radio', { name: 'Bestanden' })[0] as HTMLElement)
    fireEvent.click(screen.getByRole('button', { name: /Bewerten und abschließen/ }))
    expect(await screen.findByText('Das Datum liegt in der Zukunft.')).toBeTruthy()
    expect(wert('kv-groessteAbweichung')).toBe('0,02')
  })
})

describe('Kalibrierung eintragen und inzwischen geändert', () => {
  it('„Neu laden“ holt den neuen Stand, die Eingaben bleiben, das nächste Sichern geht', async () => {
    let version = 4
    const rufe = server((u, m) => {
      if (m === 'POST') return version === 4 ? (version = 5, new Response(JSON.stringify({ title: 'Prüfmittel wurde inzwischen geändert', detail: 'Neu laden und die Änderung erneut vornehmen.' }), { status: 409, headers: { 'Content-Type': 'application/problem+json' } })) : { vorgang: 'KV-2027-00001', pruefmittel: { ...SATZ, version: 6 } }
      return u.endsWith('/PM-00001') ? { ...SATZ, version, ...(version === 5 ? { status: 'Gesperrt', einsetzbar: false, hindernis: 'Gesperrt: Heruntergefallen' } : {}) } : []
    })
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Kalibrierung eintragen' }))
    tippe('kv-groessteAbweichung', '0,02')
    fireEvent.click(screen.getAllByRole('radio', { name: 'Bestanden' })[0] as HTMLElement)
    fireEvent.click(screen.getByRole('button', { name: /Bewerten und abschließen/ }))
    fireEvent.click(await screen.findByRole('button', { name: 'Neu laden' }))
    // Warum sich etwas geändert hat, steht gleich da.
    expect(await screen.findByText('Gesperrt: Heruntergefallen')).toBeTruthy()
    expect(wert('kv-groessteAbweichung')).toBe('0,02')
    fireEvent.click(screen.getByRole('button', { name: /Bewerten und abschließen/ }))
    await screen.findByText('Kalibrierung KV-2027-00001 abgeschlossen.')
    expect(rufe.filter((r) => r.methode === 'POST').map((r) => (r.inhalt as { version: number }).version)).toEqual([4, 5])
  })

  it('„Nur Zwischenprüfung“ steht nur zur Wahl, wenn das Prüfmittel so geplant ist', async () => {
    satzserver(() => undefined)
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Kalibrierung eintragen' }))
    fireEvent.click(document.getElementById('kv-weg') as HTMLElement)
    expect(await screen.findByRole('option', { name: 'Akkreditiertes Labor' })).toBeTruthy()
    expect(screen.queryByRole('option', { name: 'Nur Zwischenprüfung' })).toBeNull()
  })
})

describe('Liste (PM05) und Einstellungen (OPM1)', () => {
  it('Schalter filtert, Ankreuzen druckt die Etiketten', async () => {
    const rufe = server(() => ({ zeilen: [ZEILE, { ...ZEILE, nummer: 'PM-00002' }], treffer: 2, gesamt: 2, seite: 1, groesse: 50, aehnlich: false, zahlen: { Ueberfaellig: 3 } }))
    zeige(<PruefmittellistePage onOpen={vi.fn()} />, [SEHEN])
    const erstes = await screen.findByRole('checkbox', { name: 'Prüfmittel PM-00001 auswählen' })
    expect(screen.queryByRole('link', { name: 'Prüfmittel anlegen' })).toBeNull()
    const adresse = () => document.querySelector('a[href*="etiketten.pdf"]')?.getAttribute('href')
    fireEvent.click(screen.getByRole('checkbox', { name: 'Alle dieser Seite auswählen' }))
    expect(adresse()).toMatch(/nummern=PM-00001&nummern=PM-00002/)
    fireEvent.click(erstes)
    expect(adresse()).toMatch(/\?nummern=PM-00002$/)
    fireEvent.click(screen.getByRole('button', { name: /^Überfällig/ }))
    await waitFor(() => expect(rufe.at(-1)?.url).toContain('zustand=Ueberfaellig'))
  })

  it('legt einen Typ mit eigenem Schlüssel an', async () => {
    const rufe = server(() => [])
    zeige(<PruefmitteleinstellungPage />, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Typ hinzufügen' }))
    tippe('opm-t-bezeichnung', 'Prüfstift ⌀ groß')
    tippe('opm-t-messgroesse', 'Durchmesser')
    tippe('opm-t-messbereichBis', '25.001')
    fireEvent.click(screen.getAllByRole('button', { name: 'Sichern' }).at(-1) as HTMLElement)
    expect(await screen.findByText('Bitte Komma verwenden: 25,001.')).toBeTruthy()
    expect(rufe.some((r) => r.methode === 'PUT')).toBe(false)
    tippe('opm-t-messbereichBis', '25,001')
    fireEvent.click(screen.getAllByRole('button', { name: 'Sichern' }).at(-1) as HTMLElement)
    await waitFor(() => expect(rufe.find((r) => r.methode === 'PUT')).toMatchObject({ url: expect.stringMatching(/typen\/E_PRUEFSTIFT_GROSS$/) as string, inhalt: { version: 0, bezeichnung: 'Prüfstift ⌀ groß', intervallMonate: 12, messbereichVon: null, messbereichBis: 25.001 } }))
  })
})

describe('Messpunkte (PM02)', () => {
  it('gehen mit, eine Zahl mit Punkt wird an ihrer Zeile gemeldet', async () => {
    const rufe = satzserver((_, m) => (m === 'PUT' ? { ...SATZ, version: 5 } : undefined))
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    const zweiter = await screen.findByRole('textbox', { name: 'Soll für Messpunkt 2' })
    fireEvent.change(zweiter, { target: { value: '41.3' } })
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    await waitFor(() => expect(zweiter.getAttribute('aria-invalid')).toBe('true'))
    expect(rufe.some((r) => r.methode === 'PUT')).toBe(false)
    fireEvent.change(zweiter, { target: { value: '41,5' } })
    fireEvent.click(screen.getByRole('button', { name: 'Messpunkt 3 entfernen' }))
    fireEvent.keyDown(window, { key: 's', ctrlKey: true })
    await waitFor(() => expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toMatchObject({ plan: { normale: ['ENDMASS'], punkte: [{ soll: 0 }, { soll: 41.5 }] } }))
  })
  it('„Kalibrieren“ führt ans Messprotokoll, ohne Messpunkte bleibt nur das Eintragen', async () => {
    satzserver(() => undefined)
    const { unmount } = zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    expect((await screen.findByRole('link', { name: 'Kalibrieren' })).getAttribute('href')).toBe('#/messprotokoll/PM-00001')
    unmount()
    satzserver((u) => (u.endsWith('/PM-00001') ? { ...SATZ, plan: { ...PLAN, punkte: [] } } : undefined))
    zeige(<PruefmittelPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    await screen.findByRole('button', { name: 'Kalibrierung eintragen' })
    expect(screen.queryByRole('link', { name: 'Kalibrieren' })).toBeNull()
  })
})

describe('Kalibrieren (PM11)', () => {
  const scanne = (code: string) => { for (const key of [...code, 'Enter']) fireEvent.keyDown(document.activeElement ?? document.body, { key }) }
  const V = { nummer: 'KV-2027-00009', version: 1, status: 'InArbeit', art: 'Regel', weg: 'Intern', pruefer: 'A', einheit: 'mm', mitProtokoll: true, rueckwirkung: null, bemerkung: null, hinterlassen: null }
  const protokoll = {
    regel: 'Einfach', messunsicherheit: null, temperatur: null, temperaturVon: null, temperaturBis: null, feuchte: null, feuchteBis: null, justiert: false, entscheidungsgrund: null, vorgefunden: null, hinterlassen: null, hinweise: [], fehlt: ['Es fehlt 1 Messpunkt.'], gefordert: [],
    normale: [{ nummer: 'PM-00007', bezeichnung: 'Endmaßsatz', kalibrierung: 'KV-1', zeugnisnummer: 'Z-1', labor: null, kalibriertAm: '2026-05-01', gueltigBis: null, hindernis: null }], punkte: [{ nr: 1, text: null, soll: 25, grenze: 0.03, vorgefunden: null, hinterlassen: null }],
  }
  const ausgabe = { vorgang: V, protokoll, pruefmittel: 'PM-00001', bezeichnung: 'x', seriennummer: null, gesperrt: false }

  it('schon beim Laden gescanntes Normal zählt, und erst dieser Scan legt etwas an', async () => {
    let geladen = (_: unknown) => undefined as void
    const spaet = new Promise((r) => { geladen = r as typeof geladen })
    const rufe = satzserver((u, m) => (m === 'POST' ? ausgabe : u.endsWith('/PM-00001') ? spaet : undefined))
    const onOpen = vi.fn()
    zeige(<MessprotokollPage nummer="PM-00001" onOpen={onOpen} />, PFLEGEN)
    scanne('PMPM-00007')
    expect(rufe.some((r) => r.methode === 'POST')).toBe(false)
    geladen(SATZ)
    await screen.findByRole('list', { name: 'Messpunkte' })
    expect(rufe.filter((r) => r.methode === 'POST').map((r) => r.inhalt)).toEqual([{ normal: 'PM-00007' }])
    expect(onOpen).not.toHaveBeenCalled()
  })
  it('„Doch nicht justiert“ löscht gemessene Werte erst nach einer Rückfrage', async () => {
    const wertVon = (ist: number, urteil: string) => ({ ist, abweichung: 0, auslastung: 0, urteil, pruefen: false })
    const punkte = [{ nr: 1, text: null, soll: 25, grenze: 0.03, vorgefunden: wertVon(25.05, 'NichtBestanden'), hinterlassen: wertVon(25.01, 'Bestanden') }]
    const rufe = satzserver((u) => (u.includes('/kalibrierungen/') ? { ...ausgabe, protokoll: { ...protokoll, justiert: true, vorgefunden: 'NichtBestanden', hinterlassen: 'Bestanden', punkte } } : u.endsWith('/PM-00001') ? { ...SATZ, inArbeit: V.nummer } : undefined))
    zeige(<><MessprotokollPage nummer="PM-00001" onOpen={vi.fn()} /><RueckfrageDialog /></>, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Doch nicht justiert' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Abbrechen' }))
    expect(wert('mp-hinterlassen1')).toBe('25,01')
    expect(rufe.some((r) => r.methode === 'PUT')).toBe(false)
    fireEvent.click(screen.getByRole('button', { name: 'Doch nicht justiert' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Werte löschen' }))
    await waitFor(() => expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toMatchObject({ justiert: false, werte: [{ nr: 1, vorgefunden: 25.05, hinterlassen: null }] }))
  })
  const schlecht = { ist: 25.05, abweichung: 0.05, auslastung: 167, urteil: 'NichtBestanden', pruefen: false }
  const durchgefallen = { ...ausgabe, protokoll: { ...protokoll, vorgefunden: 'NichtBestanden', punkte: [{ nr: 1, text: null, soll: 25, grenze: 0.03, vorgefunden: schlecht, hinterlassen: null }] } }
  const offen = (a: object, post?: unknown) => satzserver((u, m) => (m === 'POST' ? post : u.includes('/kalibrierungen/') ? a : u.endsWith('/PM-00001') ? { ...SATZ, inArbeit: V.nummer } : undefined))

  it('„±“ wechselt das Vorzeichen im Feld; hinaus geht der Wert erst mit der Eingabetaste', async () => {
    const rufe = offen(ausgabe)
    zeige(<MessprotokollPage nummer="PM-00001" onOpen={vi.fn()} />, PFLEGEN)
    const knopf = await screen.findByRole('button', { name: 'Vorzeichen wechseln, Messpunkt 1' })
    // Die Karte hört erst kurz nach dem ersten Bild auf die Messsitzung; ein Klick davor erscheint verspätet (er geht nicht verloren).
    await act(async () => {})
    fireEvent.click(knopf)
    expect(wert('mp-vorgefunden1')).toBe('-')
    expect(document.activeElement?.id).toBe('mp-vorgefunden1')
    tippe('mp-vorgefunden1', '0,02')
    // Der Druck auf die Taste nimmt dem Feld den Fokus nicht.
    expect(fireEvent.mouseDown(knopf)).toBe(false)
    fireEvent.click(knopf)
    expect(wert('mp-vorgefunden1')).toBe('-0,02')
    expect(rufe.some((r) => r.methode === 'PUT')).toBe(false)
    fireEvent.keyDown(document.getElementById('mp-vorgefunden1') as HTMLElement, { key: 'Enter' })
    await waitFor(() => expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toMatchObject({ werte: [{ nr: 1, vorgefunden: -0.02 }] }))
  })

  it('Durchgefallenes verwerfen: Vorgabe ist Sperren', async () => {
    const rufe = offen(durchgefallen, { ...durchgefallen, gesperrt: true, vorgang: { ...V, status: 'Storniert' } })
    zeige(<><MessprotokollPage nummer="PM-00001" onOpen={vi.fn()} /><RueckfrageDialog /></>, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Verwerfen' }))
    expect(document.activeElement?.textContent).toBe('Verwerfen und sperren')
    fireEvent.click(screen.getByRole('button', { name: 'Verwerfen und sperren' }))
    await waitFor(() => expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toEqual({ version: 1, sperren: true }))
    expect(await screen.findByText('Protokoll verworfen.')).toBeTruthy()
  })

  it('Durchgefallenes verwerfen ohne Sperre verlangt einen Grund, auch wenn erst der Server fragt', async () => {
    const frage = new Response(JSON.stringify({ title: 'Ungültig', errors: { sperren: ['Bitte entscheiden.'] } }), { status: 400, headers: { 'Content-Type': 'application/problem+json' } })
    let gefragt = false
    // Die Seite kennt das Urteil zum letzten Wert noch nicht; der Server schon.
    const rufe = satzserver((u, m) => (m === 'POST' ? (gefragt ? { ...durchgefallen, vorgang: { ...V, status: 'Storniert' } } : (gefragt = true, frage)) : u.includes('/kalibrierungen/') ? ausgabe : u.endsWith('/PM-00001') ? { ...SATZ, inArbeit: V.nummer } : undefined))
    zeige(<><MessprotokollPage nummer="PM-00001" onOpen={vi.fn()} /><RueckfrageDialog /></>, PFLEGEN)
    fireEvent.click(await screen.findByRole('button', { name: 'Verwerfen' }))
    fireEvent.click((await screen.findAllByRole('button', { name: 'Verwerfen' })).at(-1) as HTMLElement)
    fireEvent.click(await screen.findByRole('button', { name: 'Nicht sperren …' }))
    fireEvent.click(screen.getByRole('button', { name: 'Verwerfen ohne Sperre' }))
    expect(screen.getByRole('alert').textContent).toContain('begründen')
    expect(rufe.filter((r) => r.methode === 'POST')).toHaveLength(1)
    tippe('mp-verwerfgrund', ' Falsch abgelesen ')
    fireEvent.click(screen.getByRole('button', { name: 'Verwerfen ohne Sperre' }))
    await waitFor(() => expect(rufe.filter((r) => r.methode === 'POST').at(-1)?.inhalt).toEqual({ version: 1, sperren: false, grund: 'Falsch abgelesen' }))
  })

  it('gesperrt nach dem Einreichen: Die Seite sagt, was es frei macht, und fragt beim Verwerfen nicht noch einmal nach der Sperre', async () => {
    const rufe = offen({ ...durchgefallen, gesperrt: true }, { ...durchgefallen, gesperrt: true, vorgang: { ...V, status: 'Storniert' } })
    zeige(<><MessprotokollPage nummer="PM-00001" onOpen={vi.fn()} /><RueckfrageDialog /></>, [SEHEN, 'pruefmittel.kalibrierung.erfassen'])
    expect(await screen.findByText(/Es bleibt gesperrt, bis die Kalibrierung bestanden und abgeschlossen ist\. Abschließen kann der Prüfmittelbeauftragte\./)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Verwerfen' }))
    expect((await screen.findByRole('alertdialog')).textContent).toContain('Das Prüfmittel bleibt gesperrt.')
    fireEvent.click(screen.getAllByRole('button', { name: 'Verwerfen' }).at(-1) as HTMLElement)
    await waitFor(() => expect(rufe.find((r) => r.methode === 'POST')?.inhalt).toEqual({ version: 1 }))
  })

  it('ohne Prüfmittel öffnet der Scan eines, nach dem Einreichen das nächste', async () => {
    server(() => [])
    const onOpen = vi.fn()
    const { unmount } = zeige(<MessprotokollPage onOpen={onOpen} />, PFLEGEN)
    await screen.findByText(/Kein angefangenes Protokoll/)
    scanne('PMPM-00003')
    expect(onOpen).toHaveBeenLastCalledWith({ page: 'messprotokoll', nummer: 'PM-00003' })
    unmount()
    satzserver((u) => (u.includes('/kalibrierungen/') ? { ...ausgabe, vorgang: { ...V, status: 'Erfasst' } } : u.endsWith('/PM-00001') ? { ...SATZ, vorgaenge: [{ ...V, status: 'Erfasst' }] } : undefined))
    zeige(<MessprotokollPage nummer="PM-00001" onOpen={onOpen} />, PFLEGEN)
    await screen.findByText('Wartet auf die Bewertung')
    scanne('PMPM-00004')
    expect(onOpen).toHaveBeenLastCalledWith({ page: 'messprotokoll', nummer: 'PM-00004' })
  })
})

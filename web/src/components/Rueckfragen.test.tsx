// @vitest-environment jsdom
import { cleanup, fireEvent, render, renderHook, screen, waitFor, within } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { AuftragPage } from '../pages/AuftragPage'
import { RueckmeldenPage } from '../pages/RueckmeldenPage'
import type { Auftrag } from '../lib/auftrag'
import { positionsfragen, useFragezeichen, type Frageblatt } from '../lib/objektfragen'
import { auftrag, auftragsposition, einteilung } from '../testdaten/auftrag'
import { fertigungsauftrag, GRUENDE, scan } from '../testdaten/fertigung'
import { mitRechten } from '../testdaten/ich'
import { frageblatt, objektfrage, WERKSTATTFRAGE } from '../testdaten/objektfragen'
import { Abwesenheitskarte } from './Abwesenheitskarte'
import { Aufgabenanlage } from './Aufgabenanlage'
import { Rueckfragenkarte } from './Rueckfragenkarte'

// jsdom kennt scrollIntoView nicht.
Element.prototype.scrollIntoView ??= () => undefined
afterEach(() => { cleanup(); vi.unstubAllGlobals(); localStorage.clear() })

interface Ruf { url: string; methode: string; inhalt: Record<string, unknown> }
type Antwort = { status: number; inhalt: unknown } | 'weg' | undefined
/** `antwort` je Aufruf; ohne sie kommt eine leere Liste. */
function server(antwort: (r: Ruf) => Antwort) {
  const rufe: Ruf[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const r = { url, methode: init?.method ?? 'GET', inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) as Record<string, unknown> : {} }
    rufe.push(r)
    const a = antwort(r)
    if (a === 'weg') return Promise.reject(new TypeError('Failed to fetch'))
    return Promise.resolve(new Response(JSON.stringify(a?.inhalt ?? []), { status: a?.status ?? 200, headers: { 'Content-Type': 'application/json' } }))
  }))
  return rufe
}
const ok = (inhalt: unknown): Antwort => ({ status: 200, inhalt })
const SEHEN = 'vorgang.rueckfrage.sehen'
const AM_AUFTRAG = { modul: 'auftrag', objektart: 'Auftrag', schluessel: '3000001' }
const karte = (rechte = [SEHEN]) => render(<>{mitRechten(rechte, <Rueckfragenkarte objekt={AM_AUFTRAG} />)}</>)
const posts = (rufe: Ruf[], ende: string) => rufe.filter((r) => r.methode === 'POST' && r.url.endsWith(ende))

describe('Karte „Rückfragen“', () => {
  it('fragen: Knopf, Text und Tag, Senden; nach verlorener Antwort zählt derselbe Versuch nur einmal', async () => {
    let weg = true
    const rufe = server((r) => {
      if (r.methode === 'GET') return ok(frageblatt())
      if (weg) { weg = false; return 'weg' }
      return ok(objektfrage({ meine: true, text: 'Bitte früher.' }))
    })
    karte()
    fireEvent.click(await screen.findByRole('button', { name: 'Termin vorziehen' }))
    const text = screen.getByRole('textbox', { name: /Termin vorziehen/ })
    fireEvent.click(screen.getByRole('button', { name: 'Senden' }))
    expect(await screen.findByText('Bitte die Frage schreiben.')).toBeTruthy()
    expect(posts(rufe, '/rueckfragen')).toHaveLength(0)
    fireEvent.change(text, { target: { value: 'Bitte früher.' } })
    fireEvent.change(screen.getByLabelText(/Wunschtermin/), { target: { value: '2099-03-10' } })
    fireEvent.click(screen.getByRole('button', { name: 'Senden' }))
    await screen.findByText('Nicht gesendet.')
    fireEvent.click(screen.getByRole('button', { name: 'Senden' }))
    await screen.findByText('RF-2027-0001 ist bei Arbeitsvorbereitung.')
    const [eins, zwei] = posts(rufe, '/rueckfragen')
    expect(eins?.inhalt).toMatchObject({ typ: 'auftrag.termin.vorziehen', schluessel: '3000001', text: 'Bitte früher.', datum: '2099-03-10' })
    expect(zwei?.inhalt).toEqual(eins?.inhalt)
  })

  it('entscheiden: ein Klick auf die Entscheidung; was der Server ablehnt, steht am Feld, der Text bleibt', async () => {
    let antworten = 0
    const rufe = server((r) => {
      if (r.methode === 'GET') return ok(frageblatt({ typen: [], rueckfragen: [objektfrage({ darf: { uebernehmen: true, antworten: true, nachfragen: true } })] }))
      if (++antworten === 1) return { status: 400, inhalt: { title: 'Rückfrage ungültig', errors: { datum: ['Der 10.03.2099 ist kein Arbeitstag.'] } } }
      return ok(objektfrage({ status: 'Beantwortet', entscheidung: 'Gegenvorschlag', entscheidungsdatum: '2099-03-11', version: 2 }))
    })
    karte()
    const text = await screen.findByRole('textbox', { name: 'Antwort' })
    fireEvent.change(text, { target: { value: 'Einen Tag später geht.' } })
    expect(screen.getByLabelText<HTMLInputElement>('Termin').value).toBe('2099-03-10')
    fireEvent.click(screen.getByRole('button', { name: 'Zugesagt' }))
    await screen.findByText('Der 10.03.2099 ist kein Arbeitstag.')
    expect((text as HTMLTextAreaElement).value).toBe('Einen Tag später geht.')
    fireEvent.change(screen.getByLabelText('Termin'), { target: { value: '2099-03-11' } })
    fireEvent.click(screen.getByRole('button', { name: 'Gegenvorschlag' }))
    await screen.findByText(/^Gegenvorschlag: 11\.03\.2099 ·/)
    expect(posts(rufe, '/antworten').map((r) => r.inhalt)).toMatchObject([
      { version: 1, option: 'zugesagt', datum: '2099-03-10', text: 'Einen Tag später geht.' }, { version: 1, option: 'gegenvorschlag', datum: '2099-03-11', text: 'Einen Tag später geht.' },
    ])
    expect(posts(rufe, '/antworten')[0]?.inhalt.eingabe).not.toBe(posts(rufe, '/antworten')[1]?.inhalt.eingabe)
  })

  it('zu spät entschieden: Der Grund steht da, „Neu laden“ zeigt den neuen Stand', async () => {
    let gezogen = false
    server((r) => {
      if (r.methode === 'GET') return ok(frageblatt({ typen: [], rueckfragen: [gezogen ? objektfrage({ status: 'Zurueckgezogen', version: 2 }) : objektfrage({ darf: { uebernehmen: true } })] }))
      gezogen = true
      return { status: 409, inhalt: { title: 'Nicht mehr offen', detail: 'Demo Vertrieb hat die Rückfrage zurückgezogen.' } }
    })
    karte()
    fireEvent.click(await screen.findByRole('button', { name: 'Ich kümmere mich' }))
    await screen.findByText(/hat die Rückfrage zurückgezogen/)
    fireEvent.click(screen.getByRole('button', { name: 'Neu laden' }))
    await screen.findByText('Frühere Rückfragen (1)')
    expect(screen.queryByRole('button', { name: 'Ich kümmere mich' })).toBeNull()
  })

  it('neue Antwort: gelesen ohne Klick, bleibt aber stehen; ältere sind eingeklappt', async () => {
    const neu = objektfrage({ meine: true, status: 'Beantwortet', antwort: 'Ja, bis Ring 40.', beantwortetVon: 'Demo AV', neu: true })
    const rufe = server((r) => ok(r.methode === 'GET' ? frageblatt({ rueckfragen: [neu, objektfrage({ id: 'r2', nummer: 'RF-2027-0002', status: 'Beantwortet' })] }) : { ...neu, neu: false }))
    karte()
    await waitFor(() => expect(posts(rufe, '/r1/gelesen')).toHaveLength(1))
    expect(within(screen.getByRole('list', { name: 'Aktuelle Rückfragen' })).getByText('Ja, bis Ring 40.')).toBeTruthy()
    expect(screen.getByText('Frühere Rückfragen (1)')).toBeTruthy()
  })

  it('ohne Recht keine Karte und keine Anfrage', () => {
    const rufe = server(() => undefined)
    karte([])
    expect(rufe).toEqual([])
    expect(screen.queryByRole('heading', { name: 'Rückfragen' })).toBeNull()
  })
})

describe('Zeichen in Listen', () => {
  it('eine Anfrage je 200 Zeilen, nicht je Zeile', async () => {
    const rufe = server((r) => ok(r.url.includes('1%2F201') || r.url.includes('1/201') ? [{ schluessel: '1/201', offen: 2, neu: 0 }] : []))
    const nummern = Array.from({ length: 201 }, (_, i) => `1/${i + 1}`)
    const { result } = renderHook(() => useFragezeichen(positionsfragen(0, 0), nummern), { wrapper: ({ children }: { children: ReactNode }) => mitRechten([SEHEN], <>{children}</>) })
    await waitFor(() => expect(result.current.get('1/201')?.offen).toBe(2))
    expect(rufe).toHaveLength(2)
  })
})

describe('Frage aus der Werkstatt (CO11)', () => {
  const co11 = async (blatt: Frageblatt, antwort: (r: Ruf) => Antwort) => {
    const rufe = server((r) => r.url.includes('/scan/') ? ok(scan(fertigungsauftrag())) : r.url.includes('/vorrat') ? ok({ plaetze: [], zeilen: [] }) : r.url.endsWith('/gruende') ? ok(GRUENDE)
      : r.methode === 'GET' ? ok(blatt) : antwort(r))
    render(<>{mitRechten(['fertigung.rueckmeldung.melden', SEHEN], <RueckmeldenPage />)}</>)
    const feld = screen.getByLabelText('Karte scannen oder Nummer eintippen')
    fireEvent.change(feld, { target: { value: 'FA4000001-01' } })
    fireEvent.submit(feld)
    await screen.findByRole('heading', { name: 'Lagerbuchse' })
    return rufe
  }

  it('„Frage“ und ein Stichwort genügen; Arbeitsgang und Zeichnung gehen von selbst mit', async () => {
    const rufe = await co11(frageblatt({ typen: [WERKSTATTFRAGE], belege: [{ dokument: 'd1', version: 2, bezeichnung: 'Z-1.pdf' }] }), () => ok(objektfrage({ meine: true, schluessel: '4000001', text: 'Arbeitsgang 0010 Drehen. Maß fehlt' })))
    fireEvent.click(await screen.findByRole('button', { name: 'Frage' }))
    expect(screen.queryByRole('button', { name: 'Start' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Maß fehlt' }))
    await screen.findByText('Frage gesendet.')
    expect(posts(rufe, '/rueckfragen')[0]?.inhalt).toMatchObject({ typ: 'fertigung.werkstatt.frage', schluessel: '4000001', text: 'Arbeitsgang 0010 Drehen. Maß fehlt', belege: [{ dokument: 'd1', version: 2 }] })
    expect(screen.getByRole('button', { name: 'Start' })).toBeTruthy()
  })

  it('bleibt die Antwort des Servers aus, zählt noch einmal antippen nur einmal; der Text steht noch da', async () => {
    let gesendet = 0
    const rufe = await co11(frageblatt({ typen: [WERKSTATTFRAGE] }), () => (++gesendet === 1 ? 'weg' : ok(objektfrage({ meine: true, schluessel: '4000001' }))))
    fireEvent.click(await screen.findByRole('button', { name: 'Frage' }))
    fireEvent.change(screen.getByLabelText(/Genauer/), { target: { value: 'Nut links' } })
    fireEvent.click(screen.getByRole('button', { name: 'Maß fehlt' }))
    await screen.findByText(/die Frage zählt nur einmal/)
    expect(screen.getByLabelText<HTMLInputElement>(/Genauer/).value).toBe('Nut links')
    fireEvent.click(screen.getByRole('button', { name: 'Maß fehlt' }))
    await screen.findByText('Frage gesendet.')
    const [eins, zwei] = posts(rufe, '/rueckfragen')
    expect(eins?.inhalt.eingabe).toBeTruthy()
    expect(zwei?.inhalt).toEqual(eins?.inhalt)
  })

  it('die Antwort steht beim nächsten Scan groß da und gilt als gelesen', async () => {
    const r = objektfrage({ meine: true, schluessel: '4000001', text: 'Maß fehlt', status: 'Beantwortet', antwort: 'Ø 40 h7', beantwortetVon: 'Demo AV', neu: true })
    const rufe = await co11(frageblatt({ typen: [WERKSTATTFRAGE], rueckfragen: [r] }), () => ok({ ...r, neu: false }))
    await screen.findByText('Antwort auf „Maß fehlt“')
    await waitFor(() => expect(posts(rufe, '/r1/gelesen')).toHaveLength(1))
    expect(screen.getByText('Ø 40 h7')).toBeTruthy()
  })

  it('eine Karte, die ins Textfeld gescannt wird, öffnet den nächsten Auftrag und wird keine Frage', async () => {
    const rufe = await co11(frageblatt({ typen: [WERKSTATTFRAGE] }), () => undefined)
    fireEvent.click(await screen.findByRole('button', { name: 'Frage' }))
    const feld = screen.getByLabelText(/Genauer/)
    fireEvent.change(feld, { target: { value: 'FA4000002-01' } })
    fireEvent.submit(feld)
    await waitFor(() => expect(rufe.some((r) => r.url.includes('/scan/FA4000002-01'))).toBe(true))
    expect(posts(rufe, '/rueckfragen')).toHaveLength(0)
  })
})

describe('Zugesagter Termin am Auftrag', () => {
  const vorschlag = { rueckfrage: 'RF-2027-0001', termin: '2099-03-10', von: 'Demo AV', am: '2027-01-05T08:00:00Z', gegenvorschlag: false }
  const zeige = (a: Auftrag, rechte: string[]) => {
    const rufe = server((r) => r.url.endsWith('/stamm') ? ok({ einheiten: [] }) : r.url.endsWith('/rechnen') ? { status: 400, inhalt: { title: 'Nicht gerechnet' } } : r.methode === 'GET' && /3000001$/.test(r.url) ? ok(a) : r.methode === 'GET' ? undefined : ok({ ...a, terminvorschlaege: [] }))
    render(<>{mitRechten(rechte, <AuftragPage nummer="3000001" onOpen={() => undefined} />)}</>)
    return rufe
  }

  it('vor der Bestätigung: „Übernehmen“ trägt ihn nur ein, erst die Zusage gilt und nennt die Rückfrage', async () => {
    const p = auftragsposition({ einteilung: einteilung({ wunschtermin: '2099-03-17', bestaetigterTermin: null, vorschlag: '2099-03-17' }) })
    const rufe = zeige(auftrag({ positionen: [p], terminvorschlaege: [vorschlag] }), ['auftrag.auftrag.sehen', 'auftrag.termin.zusagen'])
    await screen.findByText('Zugesagt zum 10.03.2099, noch nicht übernommen.')
    fireEvent.click(screen.getByRole('button', { name: 'Übernehmen' }))
    await screen.findByText('10.03.2099 ist eingetragen.')
    expect(rufe.filter((r) => r.methode !== 'GET')).toEqual([])
    fireEvent.click(screen.getByRole('button', { name: /^Termine zusagen/ }))
    await waitFor(() => expect(posts(rufe, '/termine')).toHaveLength(1))
    expect(posts(rufe, '/termine')[0]?.inhalt).toMatchObject({ rueckfrage: 'RF-2027-0001', zusagen: [{ position: 10, termin: '2099-03-10' }] })
  })

  it('nach der Bestätigung: steht im Änderungsantrag, auch wenn der Kunde sich genau diesen Tag gewünscht hatte', async () => {
    const p = auftragsposition({ status: 'Bestaetigt', einteilung: einteilung({ wunschtermin: '2099-03-10', bestaetigterTermin: '2099-03-17' }) })
    const rufe = zeige(auftrag({ status: 'Bestaetigt', wartetAuf: null, offen: [], version: 5, positionen: [p], terminvorschlaege: [vorschlag] }), ['auftrag.auftrag.sehen', 'auftrag.auftrag.aendern', 'auftrag.auftrag.bestaetigen'])
    fireEvent.click(await screen.findByRole('button', { name: 'Übernehmen' }))
    await waitFor(() => expect(posts(rufe, '/aenderung/rechnen')).toHaveLength(1))
    expect(posts(rufe, '/aenderung/rechnen')[0]?.inhalt).toMatchObject({ rueckfrage: 'RF-2027-0001', positionen: [{ id: 'p10', wunschtermin: '2099-03-10' }] })
  })

  it('ein Gegenvorschlag ist keine Zusage; liegt schon alles früher, öffnet „Übernehmen“ keinen leeren Antrag', async () => {
    const p = auftragsposition({ status: 'Bestaetigt', einteilung: einteilung({ wunschtermin: '2099-03-01', bestaetigterTermin: '2099-03-10' }) })
    const rufe = zeige(auftrag({ status: 'Bestaetigt', wartetAuf: null, offen: [], version: 5, positionen: [p], terminvorschlaege: [{ ...vorschlag, gegenvorschlag: true }] }), ['auftrag.auftrag.sehen', 'auftrag.auftrag.aendern'])
    await screen.findByText('Gegenvorschlag: 10.03.2099, noch nicht übernommen.')
    expect(screen.queryByText(/^Zugesagt zum/)).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Übernehmen' }))
    await screen.findByText('Keine Lieferung liegt später.')
    expect(posts(rufe, '/aenderung/rechnen')).toHaveLength(0)
  })

  it('vor der Bestätigung: Der Vertrieb kann ihn verwerfen; eintragen kann ihn nur, wer Termine zusagt', async () => {
    zeige(auftrag({ terminvorschlaege: [vorschlag] }), ['auftrag.auftrag.sehen', 'auftrag.auftrag.aendern'])
    await screen.findByText('Rückfrage RF-2027-0001, Demo AV. Die Arbeitsvorbereitung trägt ihn noch ein.')
    expect(screen.queryByRole('button', { name: 'Übernehmen' })).toBeNull()
    expect(screen.getByRole('button', { name: 'Verwerfen' })).toBeTruthy()
  })

  it('vor der Bestätigung: Ein Gegenvorschlag sagt dem Vertrieb, was er mit dem Kunden zu klären hat', async () => {
    zeige(auftrag({ terminvorschlaege: [{ ...vorschlag, gegenvorschlag: true }] }), ['auftrag.auftrag.sehen', 'auftrag.auftrag.aendern'])
    await screen.findByText('Rückfrage RF-2027-0001, Demo AV. Ist der Kunde einverstanden, den Tag als Wunschtermin eintragen. Zusagen kann ihn die Arbeitsvorbereitung.')
  })

  it('bei offenem Terminvorschlag nennt der Knopf den Tag aus der Position, nicht „wie vorgeschlagen“', async () => {
    zeige(auftrag({ terminvorschlaege: [{ ...vorschlag, gegenvorschlag: true }] }), ['auftrag.auftrag.sehen', 'auftrag.termin.zusagen'])
    await screen.findByRole('button', { name: '26.03.2099 zusagen' })
    expect(screen.queryByRole('button', { name: 'Termine wie vorgeschlagen zusagen' })).toBeNull()
  })

  it('wer weder zusagen noch ändern darf, sieht den Vorschlag ohne Knöpfe', async () => {
    zeige(auftrag({ terminvorschlaege: [vorschlag] }), ['auftrag.auftrag.sehen'])
    await screen.findByText('Zugesagt zum 10.03.2099, noch nicht übernommen.')
    expect(screen.queryByRole('button', { name: 'Übernehmen' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Verwerfen' })).toBeNull()
  })
})

describe('Aufgabe von Hand und Abwesenheit', () => {
  it('ohne Empfänger ist die Aufgabe für mich', async () => {
    const fertig = vi.fn()
    const rufe = server((r) => ok(r.methode === 'GET' ? { rollen: ['Kalkulator'], personen: [] } : { aufgabe: {} }))
    render(<Aufgabenanlage onFertig={fertig} onAbbrechen={() => undefined} />)
    fireEvent.change(screen.getByRole('textbox', { name: /Was ist zu tun/ }), { target: { value: 'Muster holen' } })
    fireEvent.click(screen.getByRole('button', { name: 'Anlegen' }))
    await waitFor(() => expect(fertig).toHaveBeenCalledOnce())
    const inhalt = posts(rufe, '/aufgaben')[0]?.inhalt ?? {}
    expect(Object.keys(inhalt).sort()).toEqual(['eingabe', 'text'])
  })

  it('Abwesenheit: Was fehlt, steht am Feld; gesendet wird erst vollständig', async () => {
    const rufe = server(() => ok({ ich: 'p1', fuerAndere: false, personen: [{ id: 'p1', name: 'Ich selbst', rollen: [] }, { id: 'p2', name: 'Demo Kollege', rollen: [] }], vertretungen: [] }))
    render(<Abwesenheitskarte onSchliessen={() => undefined} onGeaendert={() => undefined} />)
    await waitFor(() => expect(screen.getByRole<HTMLButtonElement>('button', { name: 'Eintragen' }).disabled).toBe(false))
    fireEvent.click(screen.getByRole('button', { name: 'Eintragen' }))
    expect(await screen.findByText('Bitte einen Kollegen wählen.')).toBeTruthy()
    expect(screen.getByText('Bitte den letzten Tag angeben.')).toBeTruthy()
    expect(rufe.every((r) => r.methode === 'GET')).toBe(true)
  })
})

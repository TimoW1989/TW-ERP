// @vitest-environment jsdom
import { cleanup, createEvent, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Positionszeile, Zeilenpruefung } from '../lib/anfragen'
import { mitRechten } from '../testdaten/ich'
import { AnfragePage } from './AnfragePage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
/** Vorhandener Artikel zu Zeichnungen mit „alt“; mit der Schreibweise „ALT-1“ ist er gefunden. */
const VORHANDEN = { artikel: '50000001', bezeichnung: 'Buchse', grund: 'Zeichnung anders geschrieben', zeichnungsnummer: 'ALT-1', index: null }
const pruefe = (z: Positionszeile): Partial<Zeilenpruefung> & { befund: string } => {
  const fehler = { ...(z.zeichnungsnummer ? {} : { zeichnungsnummer: 'Zeichnungsnummer fehlt.' }), ...(z.bezeichnung ? {} : { bezeichnung: 'Bezeichnung fehlt.' }) }
  return { befund: Object.keys(fehler).length ? 'Fehler' : 'Neu', erste: null, fehler, hinweise: [], index: z.index ?? 'A', indexOffen: !z.index, bezeichnung: z.bezeichnung ?? '', verfahren: 'drehteil', verfahrenVorgeschlagen: false, artikel: z.zeichnungsnummer === 'ALT-1' ? '50000001' : z.zeichnungsnummer === 'NEUIDX' ? '50000002' : null, bisherigerIndex: z.zeichnungsnummer === 'NEUIDX' ? 'B' : null, bekannt: null, ...(z.zeichnungsnummer?.startsWith('alt') ? { aehnliche: [VORHANDEN] } : {}) } as Partial<Zeilenpruefung> & { befund: string }
}
interface Anlage { kopf: { kunde: string }; zeilen: Positionszeile[] }
function seite({ tabelle = [], hinweise = [], nachricht, anhang = '' }: { tabelle?: Positionszeile[]; hinweise?: string[]; nachricht?: unknown; anhang?: string } = {}) {
  const gelesen: string[] = []
  const geprueft: Positionszeile[][] = []
  const angelegt: Anlage[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const inhalt = typeof init?.body === 'string' ? JSON.parse(init.body) as { text?: string } & Partial<Anlage> : {}
    let antwort: unknown = []
    if (url.endsWith('/anfragen/text')) antwort = nachricht ?? { stand: 'OhneAngaben', meldung: 'In dem Text stehen keine Angaben zu einer Anfrage.', kunden: [], kopf: {}, positionen: [], anhaenge: [], hinweise: [] }
    else if (url.includes('/vorgaben')) antwort = { aus: null, preiseinheiten: [1], rueckfragegruende: [], ablehnungsgruende: [], abschlussgruende: [], verfahren: [] }
    else if (url.endsWith('/dms/dokumente')) antwort = { id: 'd1', version: 1 }
    else if (url.includes('/anhang/')) return Promise.resolve(new Response(anhang))
    else if (init?.method === 'DELETE') return Promise.resolve(new Response(null, { status: 204 }))
    else if (inhalt.text !== undefined) {
      gelesen.push(inhalt.text)
      antwort = { trennung: 'Tabulator', mitKopf: true, spalten: [{ titel: null, feld: 'Zeichnungsnummer', beispiele: ['Z-1'] }], zeilen: tabelle, quellzeilen: tabelle.map((_, i) => i + 1), hinweise }
    } else if (url.endsWith('/pruefen')) {
      geprueft.push(inhalt.zeilen ?? [])
      const zeilen = (inhalt.zeilen ?? []).map(pruefe)
      const fehler = zeilen.filter((z) => z.befund === 'Fehler').length
      antwort = { neu: zeilen.length - fehler, nachgereicht: 0, uebersprungen: 0, fehler, zeilen }
    } else if (init?.method === 'POST') {
      angelegt.push(inhalt as Anlage)
      return Promise.resolve(new Response(JSON.stringify({ title: 'Test zu Ende' }), { status: 500, headers: { 'Content-Type': 'application/problem+json' } }))
    }
    return Promise.resolve(new Response(JSON.stringify(antwort), { headers: { 'Content-Type': 'application/json' } }))
  }))
  render(<>{mitRechten(['kalkulation.anfrage.sehen', 'kalkulation.anfrage.aendern'], <AnfragePage nummer={null} onOpen={() => undefined} />)}</>)
  return { gelesen, geprueft, angelegt }
}
const feld = (name: string, zeile = 1) => screen.getByLabelText<HTMLInputElement>(`${name}, Zeile ${zeile}`)
const tippe = (name: string, text: string, zeile = 1) => { feld(name, zeile).focus(); fireEvent.change(feld(name, zeile), { target: { value: text } }) }
const sichere = () => fireEvent.keyDown(window, { key: 's', ctrlKey: true })
const fuegeEin = (text: string) => {
  const e = createEvent.paste(feld('Zeichnung'), { clipboardData: { getData: () => text } })
  fireEvent(feld('Zeichnung'), e)
  return e
}

describe('Teile der Anfrage', () => {
  it('eine leere Zeile steht immer am Ende; Tippen legt nichts an, und Enter führt zum nächsten Teil', async () => {
    const { angelegt, geprueft } = seite()
    tippe('Zeichnung', 'Z-1')
    tippe('Bezeichnung', 'Buchse')
    expect(screen.queryByLabelText('Zeichnung, Zeile 3')).toBeNull()
    fireEvent.keyDown(feld('Bezeichnung'), { key: 'Enter' })
    expect(document.activeElement).toBe(feld('Zeichnung', 2))
    fireEvent.keyDown(feld('Zeichnung', 2), { key: 'ArrowUp' })
    expect(document.activeElement).toBe(feld('Zeichnung'))
    await screen.findByText(/Bis dahin ist nichts angelegt, auch kein Artikel/)
    // Die leere Zeile wird nie geprüft.
    await waitFor(() => expect(geprueft.at(-1)).toEqual([{ zeichnungsnummer: 'Z-1', bezeichnung: 'Buchse' }]))
    expect(angelegt).toEqual([])
  })

  it('Strg+S sichert Kopf und Teile zusammen, ohne auf die Prüfung im Hintergrund zu warten', async () => {
    const { angelegt } = seite()
    fireEvent.change(document.querySelector('#an-kunde')!, { target: { value: 'Kunde A' } })
    tippe('Zeichnung', 'Z-1')
    tippe('Bezeichnung', 'Buchse')
    tippe('Mengen', '10/50')
    sichere()
    await waitFor(() => expect(angelegt).toHaveLength(1))
    expect(angelegt[0]).toMatchObject({ kopf: { kunde: 'Kunde A' }, zeilen: [{ zeichnungsnummer: 'Z-1', bezeichnung: 'Buchse', menge: '10/50' }] })
    // Der Server hat abgelehnt: Das Getippte steht noch da.
    await screen.findByText('Nicht gesichert.')
    expect(feld('Zeichnung').value).toBe('Z-1')
  })

  it('eine halb ausgefüllte Zeile hält das Sichern an und bekommt den Fokus am fehlenden Feld', async () => {
    const { angelegt } = seite()
    fireEvent.change(document.querySelector('#an-kunde')!, { target: { value: 'Kunde A' } })
    tippe('Zeichnung', 'Z-1')
    tippe('Bezeichnung', 'Buchse')
    tippe('Zeichnung', 'Z-2', 2)
    // Beim Tippen mahnt die Zeile noch nicht.
    await waitFor(() => expect(screen.queryByText('Wird geprüft …')).toBeNull())
    expect(screen.queryByText('Bezeichnung fehlt.')).toBeNull()
    sichere()
    await screen.findByText('Zeile 2: Bezeichnung fehlt. Ausfüllen oder die Zeile mit Strg+Entf herausnehmen.')
    await waitFor(() => expect(document.activeElement).toBe(feld('Bezeichnung', 2)))
    expect(feld('Bezeichnung', 2).getAttribute('aria-invalid')).toBe('true')
    expect(angelegt).toEqual([])
    fireEvent.keyDown(feld('Bezeichnung', 2), { key: 'Delete', ctrlKey: true })
    expect(feld('Zeichnung', 2).value).toBe('')
    sichere()
    await waitFor(() => expect(angelegt[0]?.zeilen).toHaveLength(1))
  })

  it('eine Zeile nur aus Zahlen fällt auf', async () => {
    seite()
    for (const [i, name] of ['Zeichnung', 'Index', 'Bezeichnung', 'Werkstoff'].entries()) tippe(name, String(i + 1))
    expect(await screen.findByText(/Zeile besteht nur aus Zahlen/)).toBeTruthy()
  })

  it('Eingefügtes steht als „nicht gesichert“ in der Tabelle, samt Bilanz, und lässt sich zurücknehmen', async () => {
    const { gelesen, angelegt } = seite({ tabelle: [{ zeichnungsnummer: 'Z-1', bezeichnung: 'a' }, { zeichnungsnummer: 'ALT-1', bezeichnung: 'b' }, { zeichnungsnummer: 'Z-3' }], hinweise: ['Nur Zahlen'] })
    expect(fuegeEin('Z-1\ta\nALT-1\tb\nZ-3').defaultPrevented).toBe(true)
    const bilanz = within(await screen.findByRole('region', { name: 'Letztes Einfügen' }))
    expect(await bilanz.findByText('3 Zeilen eingefügt: 1 neu, 1 vorhanden, 1 mit Fehler')).toBeTruthy()
    expect(bilanz.getByText('Nur Zahlen')).toBeTruthy()
    // Eingefügtes meldet Fehlendes sofort.
    expect(screen.getByText('Bezeichnung fehlt.')).toBeTruthy()
    expect(gelesen).toHaveLength(1)
    fireEvent.click(bilanz.getByRole('button', { name: 'Fehlerhafte herausnehmen' }))
    await bilanz.findByText('2 Zeilen eingefügt: 1 neu, 1 vorhanden, 0 mit Fehler')
    fireEvent.click(bilanz.getByRole('button', { name: 'Einfügen zurücknehmen' }))
    await waitFor(() => expect(screen.queryByRole('region', { name: 'Letztes Einfügen' })).toBeNull())
    expect(feld('Zeichnung').value).toBe('')
    expect(angelegt).toEqual([])
  })

  it('sagt vor dem Sichern, was aus jeder Zeile wird, und zählt es zusammen', async () => {
    seite({ tabelle: [{ zeichnungsnummer: 'Z-1', bezeichnung: 'a' }, { zeichnungsnummer: 'ALT-1', bezeichnung: 'b' }, { zeichnungsnummer: 'NEUIDX', index: 'C', bezeichnung: 'c' }] })
    fuegeEin('a\nb\nc')
    expect(await screen.findByText('wird neu angelegt')).toBeTruthy()
    expect(screen.getByText('vorhanden').textContent).toBe('vorhanden 50000001')
    expect(screen.getByText(/^neuer Index C/).textContent).toBe('neuer Index C (bisher B) an 50000002')
    expect(screen.getByText(/3 Teile: 1 neu, 1 vorhanden, 1 mit neuem Index\./)).toBeTruthy()
  })

  it('der Kopf zeigt nur, was jede Anfrage braucht; Weiteres klappt auf und sagt zugeklappt, was darin steht', async () => {
    seite()
    expect(screen.queryByLabelText('Bemerkung')).toBeNull()
    const mehr = screen.getByRole('button', { name: 'Weitere Kopfdaten' })
    expect(mehr.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(mehr)
    fireEvent.change(screen.getByLabelText('Bemerkung'), { target: { value: 'eilt' } })
    fireEvent.click(screen.getByRole('button', { name: 'Weitere Kopfdaten zuklappen' }))
    expect(await screen.findByText('ausgefüllt: Bemerkung')).toBeTruthy()
    expect(screen.getByLabelText('Mengen für alle Teile')).toBeTruthy()
    expect(screen.getByLabelText('Preis in der Liste bei')).toBeTruthy()
  })

  it('ein einzelner Text bleibt beim Einfügen im Feld; was keine Liste ist, wird gemeldet', async () => {
    const { gelesen } = seite()
    expect(fuegeEin('1 2 3 4').defaultPrevented).toBe(false)
    expect(gelesen).toEqual([])
    fuegeEin(';\n;')
    await screen.findByText('Keine Zeilen erkannt.')
  })

  it('stellt eine Zeile oder alle auf den vorhandenen Artikel um', async () => {
    const { geprueft } = seite({ tabelle: ['alt1', 'Z-2', 'alt 1'].map((zeichnungsnummer) => ({ zeichnungsnummer, bezeichnung: 'Buchse' })) })
    fuegeEin('a\nb')
    await screen.findByText('2 Teile gibt es vermutlich schon.')
    fireEvent.click(screen.getByRole('button', { name: 'Artikel 50000001 verwenden, Zeile 1' }))
    await screen.findByText('Ein Teil gibt es vermutlich schon.')
    expect(geprueft.at(-1)?.map((z) => z.zeichnungsnummer)).toEqual(['ALT-1', 'Z-2', 'alt 1'])
    fireEvent.click(screen.getByRole('button', { name: 'Vorhandenen Artikel verwenden' }))
    await waitFor(() => expect(geprueft.at(-1)?.map((z) => z.zeichnungsnummer)).toEqual(['ALT-1', 'Z-2', 'ALT-1']))
    await waitFor(() => expect(screen.queryByText(/vermutlich schon/)).toBeNull())
  })
})

/** Vorhandene Anfrage ohne Teile; das Sichern des Kopfs antwortet erst auf Zuruf. */
describe('Kopf der Anfrage', () => {
  it('was während des Sicherns in ein anderes Feld getippt wird, bleibt stehen und gilt als ungesichert', async () => {
    const mappe = { id: 'a1', nummer: 1000001, version: 1, status: 'Offen', kunde: 'Kunde A', partner: null, kundenhinweis: null, kundenreferenz: null, eingang: '2026-12-01', angebotsfrist: null, wunschtermin: null, vertriebId: null, vertrieb: null, kalkulatorId: null, kalkulator: null, bemerkung: null, vorgabe: { staffelmengen: [10], hauptmenge: 10, preiseinheit: 1, kalkulationsschema: null }, abschlussgrund: null, abschlusstext: null, abgeschlossenAm: null, erstelltAm: '2026-12-01T08:00:00Z', fortschritt: { gesamt: 0, offen: 0, inArbeit: 0, rueckfrage: 0, kalkuliert: 0, freigegeben: 0, nichtMachbar: 0 }, wertHauptmenge: 0, positionen: [] }
    const json = (x: unknown) => new Response(JSON.stringify(x), { headers: { 'Content-Type': 'application/json' } })
    let antworte: () => void = () => undefined
    vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
      if (init?.method === 'PUT') return new Promise<Response>((fertig) => { antworte = () => fertig(json({ ...mappe, version: 2, kundenreferenz: 'R-1' })) })
      return Promise.resolve(json(url.endsWith('/1000001') ? mappe : []))
    }))
    render(<>{mitRechten(['kalkulation.anfrage.sehen', 'kalkulation.anfrage.aendern'], <AnfragePage nummer={1000001} onOpen={() => undefined} />)}</>)
    const referenz = await waitFor(() => { const f = document.querySelector<HTMLInputElement>('#an-kundenreferenz'); expect(f?.closest('fieldset')?.disabled).toBe(false); return f! })
    const frist = document.querySelector<HTMLInputElement>('#an-angebotsfrist')!
    fireEvent.change(referenz, { target: { value: 'R-1' } })
    sichere()
    await waitFor(() => expect(vi.mocked(fetch).mock.calls.some(([, i]) => i?.method === 'PUT')).toBe(true))
    fireEvent.change(frist, { target: { value: '2027-01-15' } })
    antworte()
    await screen.findByText('Anfrage gesichert.')
    expect([referenz.value, frist.value]).toEqual(['R-1', '2027-01-15'])
    expect(document.querySelector<HTMLButtonElement>('#an-sichern')?.disabled).toBe(false)
  })
})

describe('Anfrage aus einer Nachricht', () => {
  const w = (wert: string, stufe = 'Sicher') => [{ wert, stufe, quelle: 'Mail, Zeile 7', zitat: `Text mit ${wert}`, hinweis: null }]
  const nachricht = {
    stand: 'Gelesen', meldung: null, kunden: [{ name: 'Muster GmbH', partner: null, stufe: 'Wahrscheinlich', quelle: 'Der Firmenname passt.' }],
    kopf: { kundenreferenz: w('AF-1'), angebotsfrist: w('22.01.2099', 'Wahrscheinlich') }, positionen: [{ felder: { zeichnungsnummer: w('ZB-1'), index: w('B'), bezeichnung: w('Buchse'), menge: w('10/50') } }],
    anhaenge: [], hinweise: ['Jahresbedarf 5000 genannt, nicht übernommen.'],
  }
  it('eingefügter Brieftext füllt Kopf und Teile; nichts ist angelegt, jeder Wert nennt seine Zeile', async () => {
    const { angelegt, gelesen } = seite({ nachricht })
    fuegeEin('Guten Tag,\nbitte 10 und 50 Stück ZB-1 anbieten.')
    await waitFor(() => { expect(feld('Zeichnung').value).toBe('ZB-1') })
    expect([gelesen.length, angelegt.length]).toEqual([0, 0])
    expect(document.querySelector<HTMLInputElement>('#an-kunde')?.value).toBe('Muster GmbH')
    expect(screen.getByLabelText<HTMLInputElement>('Kundenreferenz').value).toBe('AF-1')
    expect(screen.getByText(/Mail, Zeile 7: „Text mit AF-1“/)).toBeTruthy()
    expect(screen.getByText('Jahresbedarf 5000 genannt, nicht übernommen.')).toBeTruthy()
    // F7 geht zuerst durch den Kopf: der Kunde ist nur wahrscheinlich.
    ;(document.activeElement as HTMLElement).blur()
    fireEvent.keyDown(window, { key: 'F7' })
    expect(document.activeElement?.id).toBe('an-kunde')
    fireEvent.keyDown(window, { key: 'F7' })
    expect(document.activeElement?.id).toBe('an-angebotsfrist')
  })
  it('Getipptes bleibt stehen, der gelesene Wert ist ein Angebot für F4', async () => {
    seite({ nachricht })
    const referenz = screen.getByLabelText<HTMLInputElement>('Kundenreferenz')
    fireEvent.change(referenz, { target: { value: 'MEINE' } })
    fuegeEin('Guten Tag,\nbitte ZB-1 anbieten.')
    await screen.findByRole('button', { name: /^Kundenreferenz: AF-1 übernehmen/ })
    expect(referenz.value).toBe('MEINE')
    fireEvent.keyDown(referenz, { key: 'F4' })
    expect(referenz.value).toBe('AF-1')
  })
  it('was getippt wird, während der Text gelesen wird, bleibt stehen', async () => {
    seite({ nachricht })
    const weiter = vi.mocked(fetch).getMockImplementation()!
    let antworte: () => void = () => undefined
    vi.mocked(fetch).mockImplementation((url, init) => (String(url).endsWith('/text') ? new Promise((fertig) => { antworte = () => fertig(weiter(url, init)) }) : weiter(url, init)))
    fuegeEin('Guten Tag,\nbitte ZB-1 anbieten.')
    await screen.findByText(/Der Text wird gelesen/)
    const referenz = screen.getByLabelText<HTMLInputElement>('Kundenreferenz')
    fireEvent.change(referenz, { target: { value: 'MEINE' } })
    antworte()
    await screen.findByRole('button', { name: /^Kundenreferenz: AF-1 übernehmen/ })
    expect(referenz.value).toBe('MEINE')
  })
  it('nennt einen widersprüchlichen Index nicht fehlend, sondern nicht eindeutig', async () => {
    const [p] = nachricht.positionen
    seite({ nachricht: { ...nachricht, positionen: [{ felder: { ...p!.felder, index: [...w('B', 'Unsicher'), ...w('C', 'Unsicher')] } }] } as never })
    fuegeEin('Guten Tag,\nbitte ZB-1 anbieten.')
    await screen.findByText('Bei einem Teil ist der Index nicht eindeutig.')
    expect(screen.queryByText('Ein Teil hat keinen Index.')).toBeNull()
  })
  it('steht nichts darin, bleibt alles, wie es war', async () => {
    seite()
    fuegeEin('Guten Tag,\ndanke für das Gespräch.')
    await screen.findByText('Nichts übernommen.')
    expect(feld('Zeichnung').value).toBe('')
  })
})

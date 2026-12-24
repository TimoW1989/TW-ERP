// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { angebot } from '../../lib/angebot.test'
import type { Angebot, Freigabestand, Mengenzeile } from '../../lib/angebot'
import { Freigabehinweis } from './Abschlusskarten'
import { Annahmedialog, Vereinbarungsdialog } from './Abschlussdialoge'

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function () { this.open = true }
  HTMLDialogElement.prototype.close = function () { this.open = false }
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const zeile = (menge: number, preis: number): Mengenzeile => ({ id: `m${menge}`, menge, einheit: 'STK', einheitText: 'Stk', preiseinheit: 1, ausgangspreis: preis, nachlass: null, preis, stueckpreis: preis, wert: menge * preis, abweichung: null, hinweis: null })
/** Position 10 mit Staffel, 20 als Alternative dazu, 30 eigenständig. */
function offen(): Angebot {
  const a = angebot([zeile(50, 18.32), zeile(200, 15.5)])
  const p = a.positionen[0]
  if (!p) throw new Error('Position fehlt')
  return { ...a, status: 'Versendet', positionen: [p, { ...p, id: 'p2', nummer: 20, bezeichnung: 'Bolzen', zaehlweise: 'Alternative', bezug: 'p1', mengen: [zeile(50, 12)] }, { ...p, id: 'p3', nummer: 30, bezeichnung: 'Ring', mengen: [zeile(10, 4)] }] }
}
function server(warnungen: object[] = [], vorschau: object = { positionen: [], wert: 0, zuschlaege: [], mindermenge: null, warnungen: [] }) {
  const gesendet: unknown[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    if (url.endsWith('/annahme/pruefen')) return Promise.resolve(new Response(JSON.stringify(vorschau), { status: 200, headers: { 'Content-Type': 'application/json' } }))
    if (init?.method === 'POST') gesendet.push(JSON.parse(String(init.body)))
    const antwort = url.endsWith('/absagegruende') ? [{ schluessel: 'Preis', text: 'Preis', textPflicht: false }] : url.endsWith('/annahme') && init?.method !== 'POST' ? { warnungen } : offen()
    return Promise.resolve(new Response(JSON.stringify(antwort), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  }))
  return gesendet
}

describe('Annahmedialog', () => {
  it('wählt die Alternative statt der Hauptposition und fragt nach dem Rest', async () => {
    const gesendet = server()
    const fertig = vi.fn()
    render(<Annahmedialog a={offen()} onAbbruch={() => undefined} onFertig={fertig} />)
    expect(screen.queryByLabelText(/Warum bestellt der Kunde den Rest nicht/)).toBeNull()
    fireEvent.click(screen.getByLabelText(/^20 Bolzen/))
    expect(screen.getByLabelText<HTMLInputElement>(/^10 Buchse/).checked).toBe(false)
    expect(screen.queryByLabelText(/Warum bestellt der Kunde den Rest nicht/)).toBeNull()
    fireEvent.click(screen.getByLabelText(/^30 Ring/))
    expect(await screen.findByLabelText(/Warum bestellt der Kunde den Rest nicht/)).toBeTruthy()
    fireEvent.click(screen.getByLabelText(/^30 Ring/))
    fireEvent.change(screen.getByLabelText(/^Bestellnummer/), { target: { value: ' 4500-1 ' } })
    fireEvent.click(screen.getByRole('button', { name: 'Bestellt' }))
    await waitFor(() => expect(fertig).toHaveBeenCalled())
    expect(gesendet[0]).toMatchObject({ version: 3, bestellnummer: '4500-1', telefonisch: false, positionen: [{ position: 20, menge: 50 }, { position: 30, menge: 10 }], restgrund: null })
  })
  it('zeigt nur Warnungen zu gewählten Positionen und schickt mit, was zu sehen war', async () => {
    const gesendet = server([{ schluessel: 'abgelaufen', text: 'Das Angebot galt nur bis gestern.', position: null }, { schluessel: 'preis:20:2', text: 'Neuer Preisstand.', position: 20 }])
    render(<Annahmedialog a={offen()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    expect(await screen.findByText(/galt nur bis gestern/)).toBeTruthy()
    expect(screen.queryByText(/Neuer Preisstand/)).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: /^200 zu 15,50/ }))
    fireEvent.change(screen.getByLabelText(/Warum trotzdem/), { target: { value: 'Kulanz' } })
    fireEvent.click(screen.getByRole('button', { name: 'Bestellt' }))
    await waitFor(() => expect(gesendet).toHaveLength(1))
    expect(gesendet[0]).toMatchObject({ entscheidung: 'Kulanz', geseheneWarnungen: ['abgelaufen'], positionen: [{ position: 10, menge: 200 }, { position: 30, menge: 10 }] })
  })
})

describe('Annahmedialog, was bestellt wird', () => {
  const zuschnitt = (): Angebot => {
    const a = offen()
    const p = a.positionen[0]
    if (!p) throw new Error('Position fehlt')
    return { ...a, positionen: [{ ...p, art: 'Zuschnitt', bezeichnung: 'Zuschnitt aus Platte', werkstoff: 'PE1000', sorte: 'REIN', farbe: 'schwarz', laengeMm: 1000, breiteMm: 625, staerkeMm: 20, ausgangsdickeMm: null, mengen: [zeile(10, 72.08)] }] }
  }
  const text = () => document.body.textContent?.replace(/\u00a0/g, ' ') ?? ''
  it('zeigt Maße, Menge und Preis, noch bevor der Server gerechnet hat', () => {
    server()
    render(<Annahmedialog a={zuschnitt()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    expect(text()).toContain('1.000 × 625 × 20 mm, PE1000 REIN schwarz')
    expect(text()).toContain('10 Stk zu 72,08 € = 720,80 €')
  })
  it('zeigt den Preis für weniger als angeboten und schickt ihn erst nach dem Haken als bestätigt', async () => {
    const teil = { schluessel: 'teilmenge:10:6:79.05', text: '6 statt 10 Stk: Der Preis ist 79,05 € statt 72,08 € je Stk.', position: 10, nurBestaetigen: true }
    const gesendet = server([], { positionen: [{ position: 10, menge: 6, einheitText: 'Stk', preis: 79.05, preiseinheit: 1, wert: 474.3, hinweis: null }], wert: 474.3, zuschlaege: [], mindermenge: 'Der Warenwert liegt unter dem Mindestauftragswert.', warnungen: [teil] })
    render(<Annahmedialog a={zuschnitt()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    fireEvent.change(screen.getByLabelText(/^Menge, Position 10/), { target: { value: '6' } })
    expect(await screen.findByText('Andere Menge als angeboten')).toBeTruthy()
    expect(text()).toContain('6 Stk zu 79,05 € = 474,30 €')
    expect(text()).toContain('Bestellwert 474,30 €')
    expect(screen.getByText('Unter dem Mindestauftragswert.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Bestellt' }))
    await waitFor(() => expect(gesendet).toHaveLength(1))
    expect(gesendet[0]).toMatchObject({ geseheneWarnungen: [] })
    fireEvent.click(screen.getByLabelText('Der Kunde bestellt zu diesem Preis'))
    fireEvent.click(screen.getByRole('button', { name: 'Bestellt' }))
    await waitFor(() => expect(gesendet).toHaveLength(2))
    expect(gesendet[1]).toMatchObject({ geseheneWarnungen: [teil.schluessel], entscheidung: null })
  })
  it('fragt bei einer Auftragssperre nach der Sperre, nicht nach den Preisen', async () => {
    server([{ schluessel: 'sperre', text: 'Auftragssperre: Zahlungsrückstand.', position: null }])
    render(<Annahmedialog a={zuschnitt()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    expect(await screen.findByText('Der Kunde ist gesperrt.')).toBeTruthy()
    expect(screen.queryByText('Seit dem Angebot hat sich etwas geändert.')).toBeNull()
    expect(screen.getByLabelText(/Warum trotz der Sperre annehmen/)).toBeTruthy()
    expect(screen.queryByLabelText(/zu diesen Preisen/)).toBeNull()
  })
})

describe('Annahmedialog, was dagegen spricht', () => {
  const json = (inhalt: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(inhalt), { status, headers: { 'Content-Type': 'application/json' } }))
  it('sperrt das Bestellen, wenn schon eine andere Version bestellt ist, und nennt den Ausweg', async () => {
    vi.stubGlobal('fetch', vi.fn((url: string) => json(url.endsWith('/annahme') ? { warnungen: [], sperre: 'Version 1 ist schon bestellt. Dort die Bestellung wieder öffnen.' } : [])))
    render(<Annahmedialog a={offen()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    expect(await screen.findByText(/Dort die Bestellung wieder öffnen/)).toBeTruthy()
    expect(screen.getByRole<HTMLButtonElement>('button', { name: 'Bestellt' }).disabled).toBe(true)
  })
  it('zeigt, was der Server erst beim Bestellen findet, und verlangt dazu nur einen Haken', async () => {
    const doppelt = { schluessel: 'bestellnummer:2000009/1', text: 'Angebot 2000009/1 dieses Kunden ist schon mit 4500-1 angenommen.', position: null, nurBestaetigen: true }
    const gesendet: { geseheneWarnungen: string[]; entscheidung: string | null }[] = []
    vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
      if (url.endsWith('/pruefen')) return json({ positionen: [], wert: 0, zuschlaege: [], mindermenge: null, warnungen: [], fehler: {} })
      if (init?.method !== 'POST') return json(url.endsWith('/annahme') ? { warnungen: [], sperre: null } : [])
      const e = JSON.parse(String(init.body)) as (typeof gesendet)[number]
      gesendet.push(e)
      return e.geseheneWarnungen.includes(doppelt.schluessel) ? json(offen()) : json({ detail: 'Bitte die Hinweise prüfen und bestätigen.', errors: { entscheidung: ['Bitte die Hinweise prüfen und bestätigen.'] }, warnungen: [doppelt] }, 400)
    }))
    const fertig = vi.fn()
    render(<Annahmedialog a={offen()} onAbbruch={() => undefined} onFertig={fertig} />)
    fireEvent.change(screen.getByLabelText(/^Bestellnummer/), { target: { value: '4500-1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Bestellt' }))
    expect(await screen.findByText(/Angebot 2000009\/1 dieses Kunden/)).toBeTruthy()
    expect(screen.queryByLabelText(/Warum trotzdem/)).toBeNull()
    fireEvent.click(screen.getByRole('checkbox', { name: 'Geprüft, trotzdem bestellen' }))
    fireEvent.click(screen.getByRole('button', { name: 'Bestellt' }))
    await waitFor(() => expect(fertig).toHaveBeenCalled())
    expect(gesendet.at(-1)).toMatchObject({ entscheidung: null, geseheneWarnungen: [doppelt.schluessel] })
  })
  it('meldet eine unmögliche Menge gleich am Feld', async () => {
    server([], { positionen: [], wert: 0, zuschlaege: [], mindermenge: null, warnungen: [], fehler: { 30: 'Nur ganze Zahlen.' } })
    render(<Annahmedialog a={offen()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    fireEvent.change(screen.getByLabelText(/^Menge, Position 30/), { target: { value: '1,25' } })
    expect(await screen.findByText('Nur ganze Zahlen.')).toBeTruthy()
  })
})

describe('Vereinbarungsdialog', () => {
  it('zeigt die bestehende Vereinbarung neben den neuen Preisen, warnt und verdrängt sie nur mit Haken', async () => {
    const grund = { artikel: 'Z-1', index: null, einheit: 'STK', preismenge: 1, befund: 'Moeglich', vereinbarung: null, fehler: [], hinweise: [] }
    const bestehend = [{ nummer: 'PV-7', aus: 'Angebot 2000001/1', gueltigAb: '2027-01-02', gueltigBis: null, stufen: [{ abMenge: 1, bisher: 10, neu: 12 }, { abMenge: 100, bisher: 8, neu: 12 }], teurer: true, vergleichbar: true }]
    const vorschlag = { gueltigAb: '2027-02-01', gueltigBis: '2028-01-31', zeilen: [{ ...grund, position: 10, bezeichnung: 'Buchse', stufen: [{ abMenge: 1, preis: 12 }], bestehend }, { ...grund, position: 30, bezeichnung: 'Ring', stufen: [{ abMenge: 10, preis: 4 }], bestehend: [] }] }
    const gesendet: unknown[] = []
    vi.stubGlobal('fetch', vi.fn((_: string, init?: RequestInit) => {
      if (init?.method === 'POST') gesendet.push(JSON.parse(String(init.body)))
      return Promise.resolve(new Response(JSON.stringify(vorschlag), { headers: { 'Content-Type': 'application/json' } }))
    }))
    render(<Vereinbarungsdialog a={offen()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    const buchse = await screen.findByRole<HTMLInputElement>('checkbox', { name: /^10 Buchse/ })
    expect([buchse.checked, screen.getByRole<HTMLInputElement>('checkbox', { name: /^30 Ring/ }).checked]).toEqual([false, true])
    expect(screen.getByText('Für den Kunden wird es teurer.')).toBeTruthy()
    expect(screen.getAllByRole('row').map((r) => [...r.children].map((c) => c.textContent))).toEqual([['ab Menge', 'bisher', 'neu'], ['1', '10,00', '12,00'], ['100', '8,00', '12,00']])
    fireEvent.click(buchse)
    fireEvent.click(screen.getByRole('button', { name: 'Vereinbaren' }))
    await waitFor(() => expect(gesendet).toHaveLength(1))
    expect(gesendet[0]).toMatchObject({ positionen: [30, 10], verdraengt: ['PV-7'] })
  })
})

describe('Freigabehinweis', () => {
  const mit = (f: Partial<Freigabestand>) => { const a = angebot([]); return { ...a, freigabe: { ...a.freigabe, ...f } } }
  it.each([
    [{ sperrt: true, gruende: ['Preisabweichung'] }, 'Eine zweite Person muss freigeben.'],
    [{ sperrt: true, gruende: ['Preisabweichung'], status: 'Angefordert' as const, angefordertVon: 'demo.vertrieb' }, 'Wartet auf die Freigabe, angefordert von demo.vertrieb.'],
    [{ sperrt: true, status: 'Abgelehnt' as const, entschiedenVon: 'demo.admin', text: 'Zu billig' }, 'Zurückgegeben von demo.admin.'],
    [{ sperrt: true, status: 'Erteilt' as const, geaendert: ['Position 10: niedrigerer Preis'] }, 'Die Freigabe gilt nicht mehr.'],
    [{ status: 'Erteilt' as const, entschiedenVon: 'demo.admin' }, 'Freigegeben von demo.admin.'],
    [{ erstBeimSichern: true }, 'Preis unter dem kalkulierten: Ob eine zweite Person freigeben muss, zeigt sich beim Sichern.'],
  ])('%o', (f, titel) => {
    render(<Freigabehinweis a={mit(f)} ungesichert={false} />)
    expect(screen.getByText(titel)).toBeTruthy()
  })
  it('schweigt ohne Grund', () => {
    const { container } = render(<Freigabehinweis a={mit({})} ungesichert={false} />)
    expect(container.textContent).toBe('')
  })
})

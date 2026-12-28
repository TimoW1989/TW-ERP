// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { angebot } from '../../lib/angebot.test'
import type { Angebot, Freigabestand, Mengenzeile } from '../../lib/angebot'
import { Antwortkarte, Freigabehinweis, Nachfasskarte, OffenerWert } from './Abschlusskarten'
import { Absagedialog, Annahmedialog, Nachfassdialog, Vereinbarungsdialog } from './Abschlussdialoge'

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
    const antwort = url.endsWith('/absagegruende') ? [{ schluessel: 'Preis', text: 'Preis', textPflicht: false }] : url.includes('/annahme') && init?.method !== 'POST' ? { warnungen } : offen()
    return Promise.resolve(new Response(JSON.stringify(antwort), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  }))
  return gesendet
}

describe('Annahmedialog', () => {
  it('wählt die Alternative statt der Hauptposition und fragt nach dem Rest', async () => {
    const gesendet = server()
    const fertig = vi.fn()
    render(<Annahmedialog a={{ ...offen(), gueltigBis: '2999-12-31' }} onAbbruch={() => undefined} onFertig={fertig} />)
    expect(screen.queryByRole('group', { name: 'Was ist mit dem Rest?' })).toBeNull()
    fireEvent.click(screen.getByLabelText(/^20 Bolzen/))
    expect(screen.getByLabelText<HTMLInputElement>(/^10 Buchse/).checked).toBe(false)
    expect(screen.queryByRole('group', { name: 'Was ist mit dem Rest?' })).toBeNull()
    fireEvent.click(screen.getByLabelText(/^30 Ring/))
    fireEvent.click(screen.getByRole('radio', { name: 'Rest abgesagt' }))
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

describe('Rest der Bestellung', () => {
  const inZukunft = (): Angebot => ({ ...offen(), gueltigBis: '2999-12-31' })
  const bestellt = (bestellung: number) => ({ antwort: 'Bestellt' as const, menge: 50, preis: 12, preiseinheit: 1, wert: 600, grund: null, text: null, bestellung })
  /** Position 20, die Alternative zu 10, ist bestellt; 30 ist offen. */
  const teilbestellt = (): Angebot => {
    const a = inZukunft()
    return { ...a, status: 'TeilweiseAngenommen', restOffen: true, positionen: a.positionen.map((p) => (p.nummer === 20 ? { ...p, antwort: bestellt(1) } : p)),
      bestellungen: [{ nummer: 1, bestellart: 'Schriftlich', bestellnummer: 'RO-1', bestelldatum: '2027-01-20', dokument: null, positionen: [20], wert: 600, entscheidung: null, von: 'demo.vertrieb', am: '2027-01-20T08:00:00Z' }] }
  }
  it('lässt den Rest offen, solange das Angebot gilt, und fragt dann nach keinem Grund', async () => {
    const gesendet = server()
    render(<Annahmedialog a={inZukunft()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    expect(screen.queryByRole('radio')).toBeNull()
    fireEvent.click(screen.getByLabelText(/^30 Ring/))
    fireEvent.click(screen.getByRole('button', { name: /^50 zu 18,32/ }))
    expect(screen.getByRole<HTMLInputElement>('radio', { name: /^Rest noch offen/ }).checked).toBe(true)
    expect(document.body.textContent).toContain('31.12.2999')
    expect(screen.queryByLabelText(/Warum bestellt der Kunde den Rest nicht/)).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Bestellt' }))
    await waitFor(() => expect(gesendet).toHaveLength(1))
    expect(gesendet[0]).toMatchObject({ restOffen: true, restgrund: null })
    fireEvent.click(screen.getByRole('radio', { name: 'Rest abgesagt' }))
    fireEvent.click(await screen.findByLabelText(/Warum bestellt der Kunde den Rest nicht/))
    fireEvent.click(await screen.findByRole('option', { name: 'Preis' }))
    fireEvent.click(screen.getByRole('button', { name: 'Bestellt' }))
    await waitFor(() => expect(gesendet).toHaveLength(2))
    expect(gesendet[1]).toMatchObject({ restOffen: false, restgrund: 'Preis' })
  })
  it('bietet bei einem abgelaufenen Angebot nur die Absage des Rests an', () => {
    server()
    render(<Annahmedialog a={{ ...offen(), gueltigBis: '2020-01-31' }} onAbbruch={() => undefined} onFertig={() => undefined} />)
    fireEvent.click(screen.getByLabelText(/^30 Ring/))
    expect(screen.getByRole<HTMLInputElement>('radio', { name: /^Rest noch offen/ }).disabled).toBe(true)
    expect(screen.getByRole<HTMLInputElement>('radio', { name: 'Rest abgesagt' }).checked).toBe(true)
  })
  it('bietet bei der zweiten Bestellung nur an, was noch offen ist, auch nicht die Alternative zu Bestelltem', () => {
    server()
    render(<Annahmedialog a={teilbestellt()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    expect(screen.getAllByRole('checkbox').map((x) => x.closest('label')?.textContent)).toEqual(['Am Telefon bestellt', '30 Ring'])
    expect(screen.queryByRole('radio')).toBeNull()
  })
  it('sagt nur ab, was nicht bestellt ist', () => {
    server()
    render(<Absagedialog a={teilbestellt()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    expect(document.body.textContent).toContain('Rest von Angebot 2000001/1 absagen')
    expect(document.body.textContent).not.toContain('Buchse')
  })
  it('zeigt jede Bestellung mit ihren Positionen und den offenen Rest', () => {
    const a = teilbestellt()
    const zwei = { ...a, restOffen: false, status: 'Angenommen' as const, positionen: a.positionen.map((p) => (p.nummer === 30 ? { ...p, antwort: { ...bestellt(2), menge: 10, preis: 4, wert: 40 } } : p)),
      bestellungen: [...(a.bestellungen ?? []), { nummer: 2, bestellart: 'Telefonisch' as const, bestellnummer: null, besteller: 'Alex Beispiel', bestelldatum: '2027-02-03', dokument: null, positionen: [30], wert: 40, entscheidung: null, von: 'demo.vertrieb', am: '2027-02-03T08:00:00Z' }] }
    const { rerender } = render(<Antwortkarte a={a} />)
    const text = () => document.body.textContent?.replace(/\u00a0/g, ' ') ?? ''
    expect(text()).toContain('Rest noch offen')
    expect(text()).toContain('bis 31.12.2999 zu den Bedingungen des Angebots')
    rerender(<Antwortkarte a={zwei} />)
    expect(text()).not.toContain('Rest noch offen')
    expect(text()).toContain('Bestellung 1: RO-1')
    expect(text()).toContain('Bestellung 2: am Telefon')
    expect(text()).toContain('Position 30: 10 Stk zu 4,00')
  })
  it('hält den Rest im Nachfassen', () => {
    render(<Nachfasskarte a={{ ...teilbestellt(), nachfassenAm: '2027-01-29' }} />)
    expect(document.body.textContent).toContain('Nächster Termin: 29.01.2027')
  })
  it('nennt die günstigere größere Menge nur als Hinweis und lässt die bestellte stehen', async () => {
    server([], { positionen: [{ position: 10, menge: 180, einheitText: 'Stk', preis: 18.32, preiseinheit: 1, wert: 3297.6, hinweis: null, vorschlag: { menge: 200, text: '200 Stk wären 197,60 € günstiger' } }], wert: 3297.6, zuschlaege: [], mindermenge: null, warnungen: [] })
    render(<Annahmedialog a={inZukunft()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    fireEvent.change(screen.getByLabelText(/^Menge, Position 10/), { target: { value: '180' } })
    expect(await screen.findByText(/200 Stk wären 197,60 € günstiger/)).toBeTruthy()
    expect(screen.getByLabelText<HTMLInputElement>(/^Menge, Position 10/).value).toBe('180')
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
    vi.stubGlobal('fetch', vi.fn((url: string) => json(url.includes('/annahme') ? { warnungen: [], sperre: 'Version 1 ist schon bestellt. Dort die Bestellung wieder öffnen.' } : [])))
    render(<Annahmedialog a={offen()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    expect(await screen.findByText(/Dort die Bestellung wieder öffnen/)).toBeTruthy()
    expect(screen.getByRole<HTMLButtonElement>('button', { name: 'Bestellt' }).disabled).toBe(true)
  })
  it('zeigt, was der Server erst beim Bestellen findet, und verlangt dazu nur einen Haken', async () => {
    const doppelt = { schluessel: 'bestellnummer:2000009/1', text: 'Angebot 2000009/1 dieses Kunden ist schon mit 4500-1 angenommen.', position: null, nurBestaetigen: true }
    const gesendet: { geseheneWarnungen: string[]; entscheidung: string | null }[] = []
    vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
      if (url.endsWith('/pruefen')) return json({ positionen: [], wert: 0, zuschlaege: [], mindermenge: null, warnungen: [], fehler: {} })
      if (init?.method !== 'POST') return json(url.includes('/annahme') ? { warnungen: [], sperre: null } : [])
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

describe('Annahmedialog, Bestelldatum und Häkchen', () => {
  const fehler = { errors: { entscheidung: ['Bitte prüfen und bestätigen.'] }, warnungen: [] }
  /** Bis zum Ablauf bestellt: nur ein Hinweis; später: Warnung. */
  function nachDatum() {
    const gefragt: string[] = []
    vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
      const json = (x: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(x), { status, headers: { 'Content-Type': 'application/json' } }))
      if (url.endsWith('/annahme/pruefen')) return json({ positionen: [], wert: 0, zuschlaege: [], mindermenge: null, warnungen: [] })
      if (init?.method === 'POST') return json({ title: 'Prüfen', ...fehler }, 400)
      const tag = /bestelldatum=([\d-]+)/.exec(url)?.[1] ?? ''
      gefragt.push(tag)
      return json(tag === '2026-12-01' ? { warnungen: [], hinweise: ['Die Bestellung kam innerhalb der Frist.'] } : { warnungen: [{ schluessel: 'abgelaufen', text: 'Das Angebot galt nur bis 05.12.2026.', position: null }], hinweise: [] })
    }))
    return gefragt
  }
  it('fragt mit dem Bestelldatum: innerhalb der Frist bestellt braucht keinen Grund, nur einen Hinweis', async () => {
    const gefragt = nachDatum()
    render(<Annahmedialog a={offen()} onAbbruch={() => undefined} onFertig={() => undefined} />)
    expect(await screen.findByLabelText(/Warum trotzdem/)).toBeTruthy()
    fireEvent.change(screen.getByLabelText(/^Bestellt am/), { target: { value: '2026-12-01' } })
    expect(await screen.findByText(/innerhalb der Frist/)).toBeTruthy()
    expect(screen.queryByLabelText(/Warum trotzdem/)).toBeNull()
    expect(gefragt.at(-1)).toBe('2026-12-01')
    const anzahl = gefragt.length
    fireEvent.change(screen.getByLabelText(/^Bestellt am/), { target: { value: '' } })
    expect(gefragt).toHaveLength(anzahl)
  })
  it('meldet das fehlende Häkchen am Häkchen, auch wenn der Grund schon dasteht', async () => {
    vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
      const json = (x: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(x), { status, headers: { 'Content-Type': 'application/json' } }))
      const warnungen = [{ schluessel: 'abgelaufen', text: 'Das Angebot galt nur bis gestern.', position: null }, { schluessel: 'doppelt', text: 'Bestellnummer gibt es schon.', position: null, nurBestaetigen: true }]
      if (url.endsWith('/annahme/pruefen')) return json({ positionen: [], wert: 0, zuschlaege: [], mindermenge: null, warnungen: [] })
      return init?.method === 'POST' ? json({ title: 'Prüfen', errors: { entscheidung: ['Bitte prüfen und bestätigen.'] }, warnungen }, 400) : json({ warnungen })
    }))
    render(<main><Annahmedialog a={offen()} onAbbruch={() => undefined} onFertig={() => undefined} /></main>)
    fireEvent.change(await screen.findByLabelText(/Warum trotzdem/), { target: { value: 'Kulanz' } })
    fireEvent.click(screen.getByRole('button', { name: 'Bestellt' }))
    const haken = screen.getByLabelText(/Geprüft, trotzdem bestellen/)
    await waitFor(() => expect(haken.getAttribute('aria-invalid')).toBe('true'))
    expect(document.getElementById(haken.getAttribute('aria-describedby') ?? '')?.textContent).toContain('Bitte hier bestätigen')
    expect(screen.getByLabelText(/Warum trotzdem/).getAttribute('aria-invalid')).toBeNull()
    await waitFor(() => expect(document.activeElement).toBe(haken))
    fireEvent.click(haken)
    expect(haken.getAttribute('aria-invalid')).toBeNull()
  })
  it('zeigt Einmalkosten im Bestellwert als eigene Zeile', async () => {
    const a = offen()
    const p = a.positionen[0]
    if (!p) throw new Error('Position fehlt')
    const satz = { ...a, positionen: [{ ...p, mengen: [zeile(50, 18.32)] }, { ...p, id: 'w', nummer: 40, bezeichnung: 'Werkzeug', art: 'Einmalkosten' as const, bezug: p.id, mengen: [zeile(1, 198)] }] }
    server([], { positionen: [{ position: 10, menge: 50, einheitText: 'Stk', preis: 18.32, preiseinheit: 1, wert: 916, hinweis: null }, { position: 40, menge: 1, einheitText: 'Stk', preis: 198, preiseinheit: 1, wert: 198, hinweis: null }], wert: 1114, zuschlaege: [], mindermenge: null, warnungen: [] })
    render(<Annahmedialog a={satz} onAbbruch={() => undefined} onFertig={() => undefined} />)
    expect(await screen.findByText(/Bestellwert/)).toBeTruthy()
    const text = document.body.textContent?.replace(/\u00a0/g, ' ') ?? ''
    expect(text).toContain('40 Werkzeug')
    // 916,00 + 198,00 = 1.114,00
    expect(text).toContain('Einmalkosten zu Position 10: 1 Stk zu 198,00 € = 198,00 €')
    expect(screen.queryByRole('checkbox', { name: /Werkzeug/ })).toBeNull()
  })
})

describe('Absage und Nachfassen', () => {
  const abgesagt = (): Angebot => { const a = offen(); return { ...a, offenerWert: 40, positionen: a.positionen.map((p) => (p.nummer === 10 ? { ...p, antwort: { antwort: 'Abgesagt', menge: null, preis: null, preiseinheit: null, wert: null, grund: 'Preis', text: null } } : p)) } }
  it('nennt im Absagedialog das Maß, weil alle Zuschnitte gleich heißen', () => {
    server()
    const a = offen()
    render(<Absagedialog a={{ ...a, positionen: a.positionen.map((p, i) => ({ ...p, art: 'Zuschnitt', bezeichnung: 'Zuschnitt aus Platte', werkstoff: 'PE1000', sorte: null, farbe: null, laengeMm: 100 * (i + 1), breiteMm: 50, staerkeMm: 20, ausgangsdickeMm: null })) }} onAbbruch={() => undefined} onFertig={() => undefined} />)
    expect(screen.getByLabelText(/^20 Zuschnitt aus Platte.*200 × 50 × 20 mm, PE1000/)).toBeTruthy()
  })
  it('trennt in der Summe, was im Beleg steht, von dem, was noch offen ist', () => {
    const { rerender } = render(<OffenerWert a={abgesagt()} />)
    expect(document.body.textContent?.replace(/\u00a0/g, ' ')).toBe('Angebotssumme, wie ausgegebenNoch offen 40,00 € ohne die abgesagte Position 10 und ohne Zuschläge')
    rerender(<OffenerWert a={{ ...abgesagt(), offenerWert: null }} />)
    expect(document.body.textContent).toBe('')
  })
  it('hebt eine einzelne Absage direkt auf, solange das Angebot offen ist', () => {
    const zurueck = vi.fn()
    const { rerender } = render(<Antwortkarte a={abgesagt()} onZuruecknehmen={zurueck} />)
    fireEvent.click(screen.getByRole('button', { name: 'Absage zu Position 10 zurücknehmen' }))
    expect(zurueck).toHaveBeenCalledWith(10)
    rerender(<Antwortkarte a={abgesagt()} />)
    expect(screen.queryByRole('button')).toBeNull()
  })
  it('warnt, wenn der nächste Termin nach dem Ablauf liegt', () => {
    const a = { ...offen(), gueltigBis: '2027-02-10', nachfassenAm: '2027-02-11' }
    const { rerender } = render(<Nachfasskarte a={a} />)
    expect(document.body.textContent).toContain('erst nach dem Ablauf am 10.02.2027')
    rerender(<Nachfasskarte a={{ ...a, nachfassenAm: '2027-02-10' }} />)
    expect(document.body.textContent).not.toContain('nach dem Ablauf')
    cleanup()
    render(<Nachfassdialog a={a} onAbbruch={() => undefined} onFertig={() => undefined} />)
    fireEvent.change(screen.getByLabelText(/Wieder nachfassen am/), { target: { value: '2027-02-11' } })
    expect(document.body.textContent).toContain('erst nach dem Ablauf am 10.02.2027')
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

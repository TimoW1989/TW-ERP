// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { RueckfrageDialog } from '../components/RueckfrageDialog'
import type { Fertigungsauftrag } from '../lib/fertigung'
import { bestaetige, verwirfRueckfrage } from '../lib/rueckfrage'
import { fertigungsauftrag, gang, GRUENDE } from '../testdaten/fertigung'
import { mitRechten } from '../testdaten/ich'
import { FertigungsauftragPage } from './FertigungsauftragPage'

// jsdom kennt showModal und close nicht.
HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) { this.open = true }
HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) { this.open = false }
vi.mock('../lib/rueckfrage', async (original) => ({ ...(await original<object>()), bestaetige: vi.fn() }))
afterEach(() => { cleanup(); verwirfRueckfrage(); vi.unstubAllGlobals() })
const SEHEN = 'fertigung.auftrag.sehen'
const AV = [SEHEN, 'fertigung.vorgabezeit.sehen', 'fertigung.auftrag.aendern', 'fertigung.auftrag.freigeben', 'fertigung.halt.setzen', 'fertigung.rueckmeldung.korrigieren']

function server(a: Fertigungsauftrag, artikel?: object) {
  const rufe: { url: string; methode: string; inhalt: unknown }[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    rufe.push({ url, methode: init?.method ?? 'GET', inhalt: typeof init?.body === 'string' ? JSON.parse(init.body) : null })
    const inhalt = artikel && url.includes('/material/artikel') ? { zeilen: [artikel], treffer: 1, gesamt: 1, seite: 1, groesse: 20 } : url.endsWith('/gruende') ? GRUENDE : url.endsWith('/freigeben') ? { freigegeben: [a.nummer], abgelehnt: [] } : /\/(meldungen|aenderungen)/.test(url) || url.includes('/arbeitsplatz') ? [] : a
    return Promise.resolve(new Response(JSON.stringify(inhalt), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  }))
  return rufe
}
const zeige = (rechte: string[], nurAnzeigen?: boolean) => render(<>{mitRechten(rechte, <FertigungsauftragPage nummer="4000001" nurAnzeigen={nurAnzeigen} onOpen={vi.fn()} />)}<RueckfrageDialog /></>)

describe('Fertigungsauftrag (CO02/CO03)', () => {
  it('ein Klick gibt frei und öffnet die Karte', async () => {
    const rufe = server(fertigungsauftrag({ status: 'Angelegt', karten: [], pruefung: [{ merkmal: 'Material', text: 'Kein Material eingetragen.', sperrt: false }] }))
    const fenster = { location: { href: '' }, close: vi.fn() }
    vi.stubGlobal('open', vi.fn(() => fenster))
    zeige(AV)
    expect(await screen.findByText('Kein Material eingetragen.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Freigeben und Karte drucken' }))
    await screen.findByText('Freigegeben.')
    expect(rufe.find((r) => r.url.endsWith('/freigeben'))?.inhalt).toEqual({ auftraege: [{ nummer: '4000001', version: 5 }] })
    expect(fenster.location.href).toContain('/karten.pdf?nummern=4000001')
    // Nichts geändert: Es wird nicht nebenbei gesichert.
    expect(rufe.some((r) => r.methode === 'PUT')).toBe(false)
  })

  it('nach der Freigabe verlangt eine Änderung einen Grund', async () => {
    const rufe = server(fertigungsauftrag())
    zeige(AV)
    fireEvent.change(await screen.findByLabelText('Menge'), { target: { value: '80' } })
    fireEvent.click(screen.getByRole('button', { name: /^Sichern/ }))
    expect(await screen.findByText('Bitte kurz angeben, warum sich der Auftrag ändert.')).toBeTruthy()
    expect(rufe.some((r) => r.methode === 'PUT')).toBe(false)
    fireEvent.change(screen.getByLabelText(/Warum ändert sich/), { target: { value: 'Kunde braucht weniger' } })
    fireEvent.click(screen.getByRole('button', { name: /^Sichern/ }))
    await waitFor(() => expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toMatchObject({ version: 5, menge: 80, grund: 'Kunde braucht weniger' }))
  })

  it('Material anfügen: Der gewählte Artikel füllt die Zeile und geht mit an den Server', async () => {
    const rufe = server(fertigungsauftrag({ status: 'Angelegt', karten: [] }), { nummer: '20000001', bezeichnung: 'Rundstahl 42CrMo4', werkstoff: '42CrMo4', masskurz: 'Ø 40', basiseinheit: 'MM', gesperrt: false })
    zeige([...AV, 'material.artikel.sehen'])
    fireEvent.click(await screen.findByRole('button', { name: 'Material anfügen' }))
    const feld = screen.getByRole('combobox', { name: 'Artikel, Zeile 1' })
    expect(document.activeElement).toBe(feld)
    fireEvent.change(feld, { target: { value: '20000001' } })
    await waitFor(() => expect(screen.getByLabelText<HTMLInputElement>('Material, Zeile 1').value).toBe('Rundstahl 42CrMo4'))
    fireEvent.change(screen.getByLabelText('Menge je Teil, Zeile 1'), { target: { value: '52' } })
    fireEvent.click(screen.getByRole('button', { name: /^Sichern/ }))
    await waitFor(() => expect(rufe.find((r) => r.methode === 'PUT')?.inhalt).toMatchObject({ material: [{ id: null, artikel: '20000001', bezeichnung: 'Rundstahl 42CrMo4', werkstoff: '42CrMo4', masse: 'Ø 40', mengeJeTeil: 52, einheit: 'MM' }] }))
  })

  it('Material anfügen im selben Augenblick, in dem die Tabelle erscheint: Der Fokus sitzt trotzdem in der neuen Zeile', async () => {
    server(fertigungsauftrag({ status: 'Angelegt', karten: [] }))
    // Klickt sofort nach dem Einhängen, noch bevor React die Effekte der ersten Anzeige nachholt.
    const beobachter = new MutationObserver(() => {
      const knopf = screen.queryByRole('button', { name: 'Material anfügen' })
      if (knopf) { beobachter.disconnect(); knopf.click() }
    })
    beobachter.observe(document.body, { childList: true, subtree: true })
    zeige([...AV, 'material.artikel.sehen'])
    const feld = await screen.findByRole('combobox', { name: 'Artikel, Zeile 1' })
    await waitFor(() => expect(document.activeElement).toBe(feld))
  })

  it('Artikel an einer gesicherten Zeile nachtragen: Maße, Menge und Einheit bleiben', async () => {
    const zeile = { id: 'm1', zeile: 1, bezeichnung: 'Rundstahl', artikel: null, werkstoff: null, masse: 'Ø 40 × 125', teileJeZuschnitt: null, kgJeZuschnitt: null, mengeJeTeil: 1, einheit: 'STK', verschnittProzent: 0, beigestellt: false, bedarf: 120, bedarfKg: null, einsaetze: [], zuschnitte: false, zugeordnetKg: 0, mehrKg: null, mehrProzent: null } as unknown as Fertigungsauftrag['material'][number]
    server(fertigungsauftrag({ status: 'Angelegt', karten: [], material: [zeile] }), { nummer: '20000001', bezeichnung: 'Rundstahl C45', werkstoff: '1.0503', masskurz: 'Ø 40, L 6.000', basiseinheit: 'KG', gesperrt: false })
    zeige([...AV, 'material.artikel.sehen'])
    fireEvent.change(await screen.findByRole('combobox', { name: 'Artikel, Zeile 1' }), { target: { value: '20000001' } })
    const wert = (name: string) => screen.getByLabelText<HTMLInputElement>(`${name}, Zeile 1`).value
    await waitFor(() => expect(wert('Material')).toBe('Rundstahl C45'))
    expect([wert('Werkstoff'), wert('Maße'), wert('Menge je Teil'), wert('Einheit')]).toEqual(['1.0503', 'Ø 40 × 125', '1', 'STK'])
  })

  it('kurz nach Mitternacht freigegeben und begonnen: der neue Tag, nicht der Vortag', async () => {
    server(fertigungsauftrag({ status: 'InArbeit', freigegebenAm: '2026-06-30T22:30:00Z', arbeitsgaenge: [gang({ status: 'Laeuft', phase: 'Fertigen', laeuftSeit: '2026-12-31T23:30:00Z' })] }))
    zeige(AV)
    expect(await screen.findByText('seit 01.01.2027, 00:30')).toBeTruthy()
    expect(document.body.textContent).toContain('01.07.2026')
    expect(document.body.textContent).not.toContain('30.06.2026')
  })

  describe('Arbeitsplan übernehmen', () => {
    const quelle = (nummer: string, index: string) => ({ nummer, index, freigegebenAm: '2027-02-11T09:00:00Z', arbeitsgaenge: 3 })
    const leer = (): Partial<Fertigungsauftrag> => ({ status: 'Angelegt', karten: [], arbeitsgaenge: [], planquellen: [quelle('4000007', 'B'), quelle('4000009', 'A')] })
    const auf = async () => { fireEvent.click(await screen.findByRole('button', { name: 'Arbeitsplan übernehmen aus …' })) }

    it('der letzte Auftrag des Teils steht schon da: zwei Klicks', async () => {
      const rufe = server(fertigungsauftrag(leer()))
      zeige(AV)
      await auf()
      expect(screen.getByText(/4000007, Index B, 3 Arbeitsgänge, freigegeben 11.02.2027/)).toBeTruthy()
      expect(screen.queryByText(/Anderer Zeichnungsindex/)).toBeNull()
      fireEvent.click(screen.getByRole('button', { name: 'Übernehmen', hidden: true }))
      await screen.findByText('Arbeitsplan aus 4000007 übernommen.')
      expect(rufe.find((r) => r.url.endsWith('/arbeitsplan'))?.inhalt).toEqual({ version: 5, von: '4000007', ersetzen: false })
    })

    it('anderer Index und vorhandene Arbeitsgänge stehen vorher da; ein gesperrter Arbeitsplatz danach', async () => {
      const rufe = server(fertigungsauftrag({ status: 'Angelegt', karten: [], planquellen: [quelle('4000009', 'A')], pruefung: [{ merkmal: 'Arbeitsplatz', text: 'Arbeitsplatz 2101 ist gesperrt.', sperrt: false }] }))
      zeige(AV)
      await auf()
      expect(screen.getByText('Anderer Zeichnungsindex: dort A, hier B.')).toBeTruthy()
      expect(screen.getByText('1 Arbeitsgang ist schon da.')).toBeTruthy()
      expect(rufe.some((r) => r.methode === 'POST')).toBe(false)
      fireEvent.click(screen.getByRole('button', { name: 'Ersetzen', hidden: true }))
      expect(await screen.findByText('Arbeitsplatz 2101 ist gesperrt. Bitte an den Arbeitsgängen ändern.')).toBeTruthy()
      expect(rufe.find((r) => r.url.endsWith('/arbeitsplan'))?.inhalt).toEqual({ version: 5, von: '4000009', ersetzen: true })
    })

    it('ohne früheren Auftrag oder ohne Recht gibt es die Taste nicht, mit ungesicherten Eingaben ist sie gesperrt', async () => {
      server(fertigungsauftrag({ status: 'Angelegt' }))
      zeige(AV)
      await screen.findByRole('button', { name: 'Arbeitsgang anfügen' })
      expect(screen.queryByRole('button', { name: /Arbeitsplan übernehmen/ })).toBeNull()
      cleanup()
      server(fertigungsauftrag(leer()))
      zeige([SEHEN])
      await screen.findByRole('heading', { name: 'Arbeitsgänge' })
      expect(screen.queryByRole('button', { name: /Arbeitsplan übernehmen/ })).toBeNull()
      cleanup()
      zeige(AV)
      fireEvent.change(await screen.findByLabelText('Menge'), { target: { value: '80' } })
      expect(screen.getByRole<HTMLButtonElement>('button', { name: /Arbeitsplan übernehmen/ }).disabled).toBe(true)
    })
  })

  it('nennt, was von Hand angelegte schon decken', async () => {
    server(fertigungsauftrag({ menge: 40, angerechnet: [{ nummer: '4000007', menge: 60 }] }))
    zeige(AV)
    expect((await screen.findByText('Hier entsteht nur der Rest.')).closest('.tw-message, [role]')?.textContent).toMatch(/60\sSt deckt schon 4000007/)
    expect(screen.getByRole('link', { name: '4000007' }).getAttribute('href')).toContain('4000007')
  })

  it('Kundenwunsch: Übernehmen geht mit einem Klick', async () => {
    const rufe = server(fertigungsauftrag({ wunsch: { menge: 80 } }))
    zeige(AV)
    fireEvent.click(await screen.findByRole('button', { name: 'Übernehmen' }))
    await screen.findByText('Kundenänderung übernommen.')
    expect(rufe.find((r) => r.url.endsWith('/kundenaenderung'))?.inhalt).toEqual({ version: 5, uebernehmen: true })
  })

  it('mehr eingeplant als bestellt: steht da, solange nichts zu entscheiden ist', async () => {
    const bestellung = { bestellt: 100, geliefert: 20, abweichung: 15 }
    server(fertigungsauftrag({ bestellung }))
    zeige(AV)
    expect(await screen.findByText(/^15 St mehr eingeplant als bestellt/)).toBeTruthy()
    expect(screen.getByText(/Bestellt sind 100 St, geliefert 20 St/)).toBeTruthy()
    cleanup()
    server(fertigungsauftrag({ bestellung, wunsch: { menge: 85, bestellt: 100 } }))
    zeige(AV)
    expect(await screen.findByText(/Dieser Auftrag braucht davon 85/)).toBeTruthy()
    expect(screen.queryByText(/mehr eingeplant/)).toBeNull()
  })

  it('abschließen mit Fehlmenge oder Nacharbeit fragt zuerst, sonst nicht', async () => {
    const fertig = (gut: number, nacharbeit: number) => fertigungsauftrag({ status: 'Fertig', menge: 120, arbeitsgaenge: [gang({ status: 'Fertig', mengen: { gut, ausschuss: 0, nacharbeit, klaerung: 0 } })] })
    const abschluss = (rufe: { url: string }[]) => rufe.filter((r) => r.url.endsWith('/abschliessen')).length
    let rufe = server(fertig(116, 3))
    zeige(AV)
    vi.mocked(bestaetige).mockResolvedValueOnce(false).mockResolvedValueOnce(true)
    fireEvent.click(await screen.findByRole('button', { name: 'Abschließen' }))
    await waitFor(() => expect(bestaetige).toHaveBeenCalledTimes(1))
    expect(vi.mocked(bestaetige).mock.calls[0]?.[0].text).toMatch(/^Gut sind 116.St von 120.St\. 3.St sind noch in Nacharbeit\. /)
    expect(abschluss(rufe)).toBe(0)
    fireEvent.click(screen.getByRole('button', { name: 'Abschließen' }))
    await screen.findByText('Abgeschlossen.')
    expect(abschluss(rufe)).toBe(1)

    cleanup()
    rufe = server(fertig(120, 0))
    zeige(AV)
    fireEvent.click(await screen.findByRole('button', { name: 'Abschließen' }))
    await screen.findByText('Abgeschlossen.')
    expect(abschluss(rufe)).toBe(1)
    expect(bestaetige).toHaveBeenCalledTimes(2)
  })

  it('Kundenwunsch ohne Recht zu ändern: sagt, wer entscheidet', async () => {
    server(fertigungsauftrag({ wunsch: { menge: 80 } }))
    zeige([SEHEN])
    expect(await screen.findByText(/Das entscheidet die Arbeitsvorbereitung/)).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Übernehmen' })).toBeNull()
  })

  it('nur Lesen: keine Aktion, keine Vorgabezeit', async () => {
    server(fertigungsauftrag({ sollGesamtMin: undefined, arbeitsgaenge: [gang({ ruestzeitMin: undefined, stueckzeitMin: undefined, sollMin: undefined })] }))
    zeige([SEHEN])
    await screen.findByRole('heading', { name: 'Arbeitsgänge' })
    for (const name of [/^Sichern/, /^Anhalten/, /^Abbrechen/, 'Neu drucken']) expect(screen.queryByRole('button', { name })).toBeNull()
    expect(screen.queryByText(/Rüst(zeit|en)/)).toBeNull()
  })

  it('umstellen mitten im Los fragt nach Teilen mit altem Index; ohne gemeldete genügt die Rückfrage', async () => {
    let rufe = server(fertigungsauftrag({ status: 'InArbeit', neuerIndex: 'C', schonGemeldet: 5 }))
    zeige(AV)
    fireEvent.click(await screen.findByRole('button', { name: 'Auf C umstellen' }))
    fireEvent.change(await screen.findByLabelText(/^Stück nach Index B/), { target: { value: '0' } })
    expect(rufe.some((r) => r.url.endsWith('/index'))).toBe(false)
    fireEvent.click(screen.getByRole('button', { name: 'Weiter', hidden: true }))
    await screen.findByText('Umgestellt. Bitte prüfen und die neue Karte drucken.')
    expect(rufe.find((r) => r.url.endsWith('/index'))?.inhalt).toEqual({ version: 5, umstellen: true, nachAltemIndex: 0 })
    cleanup()
    rufe = server(fertigungsauftrag({ neuerIndex: 'C' }))
    zeige(AV)
    vi.mocked(bestaetige).mockResolvedValueOnce(true)
    fireEvent.click(await screen.findByRole('button', { name: 'Auf C umstellen' }))
    await screen.findByText('Umgestellt. Bitte prüfen und die neue Karte drucken.')
    expect(rufe.find((r) => r.url.endsWith('/index'))?.inhalt).toEqual({ version: 5, umstellen: true })
  })

  it('Kundenwunsch mit anderem Index fragt bei gemeldeten Stück dasselbe', async () => {
    const rufe = server(fertigungsauftrag({ status: 'InArbeit', schonGemeldet: 5, wunsch: { artikel: fertigungsauftrag().artikel, index: 'C' } }))
    zeige(AV)
    fireEvent.click(await screen.findByRole('button', { name: 'Übernehmen' }))
    fireEvent.change(await screen.findByLabelText(/^Stück nach Index B/), { target: { value: '5' } })
    fireEvent.click(screen.getByRole('button', { name: 'Weiter', hidden: true }))
    await waitFor(() => expect(rufe.find((r) => r.url.endsWith('/kundenaenderung'))?.inhalt).toEqual({ version: 5, uebernehmen: true, nachAltemIndex: 5 }))
  })

  it('zeigt, was dem Abgleich im Weg steht und wofür Material fehlt, auch am abgeschlossenen Auftrag', async () => {
    server(fertigungsauftrag({ status: 'Abgeschlossen', schonGemeldet: 30, abgleichhindernis: 'Die Chargennummer 26-000040 ist schon vergeben.', materialhinweis: 'Rundstahl ist nur für 10 von 30 Stück zugeordnet.' }))
    zeige([SEHEN], true)
    expect(await screen.findByText(/26-000040 ist schon vergeben/)).toBeTruthy()
    expect(screen.getByText(/nur für 10 von 30 Stück/)).toBeTruthy()
  })

  it('Fehlmenge: wer ändern darf, liest den Weg zum Nachfertigen, andere nur die Zahl', async () => {
    server(fertigungsauftrag({ status: 'Fertig', menge: 21, fehlmenge: 3 }))
    zeige(AV)
    expect(await screen.findByText('3 von 21 St fehlen.')).toBeTruthy()
    expect(screen.getByText(/„Einstellteile“ um mindestens 3 erhöhen .* Sonst den Kunden fragen und abschließen\./)).toBeTruthy()
    cleanup()
    server(fertigungsauftrag({ status: 'Fertig', menge: 21, fehlmenge: 3 }))
    zeige([SEHEN], true)
    expect(await screen.findByText('3 von 21 St fehlen.')).toBeTruthy()
    expect(screen.queryByText(/Einstellteile“/)).toBeNull()
  })

  it('neuer Zeichnungsindex: bleiben mit einem Klick; ist der alte gesperrt, gibt es nur Umstellen', async () => {
    const rufe = server(fertigungsauftrag({ status: 'InArbeit', neuerIndex: 'C', schonGemeldet: 5 }))
    zeige(AV)
    fireEvent.click(await screen.findByRole('button', { name: 'Bei B bleiben' }))
    await screen.findByText('Der Auftrag läuft mit dem bisherigen Index weiter.')
    expect(rufe.find((r) => r.url.endsWith('/index'))?.inhalt).toEqual({ version: 5, umstellen: false })
    cleanup()
    server(fertigungsauftrag({ status: 'InArbeit', neuerIndex: 'C', indexGesperrt: true, halte: [{ grund: 'Zeichnungsindex B ist gesperrt.', seit: '2027-03-15T08:00:00Z', vonHand: false }] }))
    zeige(AV)
    await screen.findByRole('button', { name: 'Auf C umstellen' })
    expect(screen.queryByRole('button', { name: 'Bei B bleiben' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Halt aufheben' })).toBeNull()
    expect(screen.getByRole('link', { name: 'Sperrkarte drucken' }).getAttribute('href')).toBe('/api/fertigung/auftraege/4000001/sperrkarte.pdf')
  })
})

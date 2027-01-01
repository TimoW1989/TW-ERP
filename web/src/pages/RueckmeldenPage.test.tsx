// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { RueckfrageDialog } from '../components/RueckfrageDialog'
import type { Einsatz, Fertigungsauftrag, Gang, Material, Rueckmeldung, Scan } from '../lib/fertigung'
import { verwirfRueckfrage } from '../lib/rueckfrage'
import { fertigungsauftrag, gang, GRUENDE, scan } from '../testdaten/fertigung'
import { mitRechten } from '../testdaten/ich'
import { RueckmeldenPage } from './RueckmeldenPage'

// jsdom kennt showModal und close nicht.
HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) { this.open = true }
HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) { this.open = false }
beforeEach(() => { localStorage.clear() })
afterEach(() => { cleanup(); verwirfRueckfrage(); vi.unstubAllGlobals() })

const LAEUFT = { status: 'Laeuft', phase: 'Fertigen', laeuftSeit: '2027-03-15T08:00:00Z' } as const
/** `melden` antwortet je Aufruf: Statuscode mit Inhalt oder ein Netzabbruch. */
function server(karte: () => Scan, melden: (() => { status: number; inhalt: unknown } | 'weg')[] = []) {
  const meldungen: Rueckmeldung[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    const antworte = (inhalt: unknown, status = 200) => Promise.resolve(new Response(JSON.stringify(inhalt), { status, headers: { 'Content-Type': 'application/json' } }))
    if (url.includes('/scan/')) return antworte(karte())
    if (url.includes('/vorrat')) return antworte({ plaetze: [], zeilen: [] })
    if (url.endsWith('/gruende')) return antworte(GRUENDE)
    meldungen.push(JSON.parse(typeof init?.body === 'string' ? init.body : '{}') as Rueckmeldung)
    const a = melden[meldungen.length - 1]?.() ?? { status: 200, inhalt: { meldung: 'm1', stand: 4, schongebucht: false } }
    return a === 'weg' ? Promise.reject(new TypeError('Failed to fetch')) : antworte(a.inhalt, a.status)
  }))
  return meldungen
}
const zeige = (...dazu: string[]) => render(<>{mitRechten(['fertigung.rueckmeldung.melden', ...dazu], <RueckmeldenPage />)}<RueckfrageDialog /></>)
const scanfeld = () => screen.getByLabelText<HTMLInputElement>('Karte scannen oder Nummer eintippen')
async function scanne(code = 'FA4000001-01') {
  fireEvent.change(scanfeld(), { target: { value: code } })
  fireEvent.submit(scanfeld())
  await screen.findByRole('heading', { name: 'Lagerbuchse' })
}

describe('Rückmelden (CO11)', () => {
  it('Scan und Enter: Start liegt unter dem Fokus, danach steht er wieder im Scanfeld', async () => {
    const meldungen = server(() => scan(fertigungsauftrag()))
    zeige()
    await scanne()
    const start = screen.getByRole('button', { name: 'Start' })
    await waitFor(() => expect(document.activeElement).toBe(start))
    fireEvent.click(start)
    await screen.findByText('4000001: Gestartet.')
    expect(meldungen).toHaveLength(1)
    expect(meldungen[0]).toMatchObject({ arbeitsgang: 'g1', stand: 3, art: 'Start', karte: 1 })
    await waitFor(() => expect(document.activeElement).toBe(scanfeld()))
  })

  it('Arbeitsvorrat: Überfälliges steht mit dem Wort beim Termin, anderes nicht', async () => {
    localStorage.setItem('tw-erp.rueckmelden.arbeitsplatz', '2101')
    const zeile = (nummer: string, ueberfaellig: boolean) => ({ nummer, gang: nummer, gangnummer: '0010', gangbezeichnung: 'Drehen', arbeitsplatz: '2101', artikel: null, index: null, bezeichnung: 'Lagerbuchse', offen: 5, endtermin: '2027-03-15', ueberfaellig, status: 'Offen', laeuftSeit: null, halt: false })
    vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(new Response(JSON.stringify(url.includes('/vorrat') ? { plaetze: [], zeilen: [zeile('4000001', true), zeile('4000002', false)] } : []), { headers: { 'Content-Type': 'application/json' } }))))
    zeige()
    expect((await screen.findByRole('button', { name: /4000001/ })).textContent).toContain('bis 15.03.2027, überfällig')
    expect(screen.getByRole('button', { name: /4000002/ }).textContent).not.toContain('überfällig')
    expect(screen.getByText('überfällig').className).toContain('tw-dringend')
  })

  it('kurz nach Mitternacht begonnen: der neue Tag, nicht der Vortag', async () => {
    server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang({ ...LAEUFT, laeuftSeit: '2026-12-21T23:30:00Z' })] })))
    zeige()
    await scanne()
    expect(screen.getByText('Fertigen seit 22.12.2026, 00:30')).toBeTruthy()
  })

  it('Ausschuss: Grund antippen genügt, die Gutmenge rechnet sich', async () => {
    const meldungen = server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang(LAEUFT)] })))
    zeige()
    await scanne()
    fireEvent.click(screen.getByRole('button', { name: 'Abweichung' }))
    fireEvent.change(screen.getByLabelText('Stück'), { target: { value: '2' } })
    expect(screen.queryByRole('button', { name: 'Alter Grund' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Maß nicht erreicht' }))
    expect(screen.getByLabelText<HTMLInputElement>('Gut').value).toBe('98')
    fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
    await screen.findByText('4000001: Fertig gemeldet: 98 gut, 2 Ausschuss.')
    expect(meldungen[0]?.zeilen).toEqual([{ topf: 'Gut', menge: 98 }, { topf: 'Ausschuss', menge: 2, grund: 'AUS_MASS' }])
  })

  it('Unterbrechen mit getippten Mengen: Es steht da, was noch nicht gemeldet ist, und ein Druck meldet nur das', async () => {
    const meldungen = server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang(LAEUFT)] })))
    zeige()
    await scanne()
    fireEvent.click(screen.getByRole('button', { name: 'Unterbrechen' }))
    // Nichts getippt: Die vorgeschlagenen 100 sind keine Eingabe.
    expect(screen.queryByText('Noch nicht gemeldet.')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Zurück' }))
    fireEvent.change(screen.getByLabelText('Gut'), { target: { value: '40' } })
    fireEvent.click(screen.getByRole('button', { name: 'Störung' }))
    expect(screen.getByText(/^40 gut\. /)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Als Teilmenge melden' }))
    await screen.findByText('4000001: Teilmenge gebucht.')
    expect(meldungen).toEqual([expect.objectContaining({ art: 'Teilmenge', zeilen: [{ topf: 'Gut', menge: 40 }] })])
  })

  it('Unterbrechen nach eingetragenem Ausschuss: Gemeldet wird nur der Ausschuss, nicht der Rest als gut', async () => {
    const meldungen = server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang(LAEUFT)] })))
    zeige()
    await scanne()
    fireEvent.click(screen.getByRole('button', { name: 'Abweichung' }))
    fireEvent.change(screen.getByLabelText('Stück'), { target: { value: '2' } })
    fireEvent.click(screen.getByRole('button', { name: 'Maß nicht erreicht' }))
    fireEvent.click(screen.getByRole('button', { name: 'Unterbrechen' }))
    expect(screen.getByText(/^2 Ausschuss\. /)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Als Teilmenge melden' }))
    await waitFor(() => expect(meldungen).toHaveLength(1))
    expect(meldungen[0]).toMatchObject({ art: 'Teilmenge', zeilen: [{ topf: 'Ausschuss', menge: 2, grund: 'AUS_MASS' }] })
  })

  describe('Nächste Karte vor dem Melden', () => {
    const laufend = (nummer: string) => scan(fertigungsauftrag({ nummer, status: 'InArbeit', arbeitsgaenge: [gang({ ...LAEUFT, id: `g-${nummer}` })] }))
    /** Jede Karte zeigt ihren Auftrag; 4000009 gibt es nicht. */
    function karten(melden: () => Promise<Response> = () => Promise.resolve(json({ meldung: 'm1', stand: 4, schongebucht: false })), zeige = laufend) {
      const meldungen: Rueckmeldung[] = []
      vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
        const nummer = /\/scan\/(?:FA)?(\d{7})/.exec(url)?.[1]
        if (nummer) return Promise.resolve(nummer === '4000009' ? json({ title: 'Nicht gefunden' }, 404) : json(zeige(nummer)))
        if (url.includes('/vorrat')) return Promise.resolve(json({ plaetze: [], zeilen: [] }))
        if (url.endsWith('/gruende')) return Promise.resolve(json(GRUENDE))
        meldungen.push(JSON.parse(typeof init?.body === 'string' ? init.body : '{}') as Rueckmeldung)
        return melden()
      }))
      return meldungen
    }
    const json = (inhalt: unknown, status = 200) => new Response(JSON.stringify(inhalt), { status, headers: { 'Content-Type': 'application/json' } })
    const karte = async (nummer: string) => { fireEvent.change(scanfeld(), { target: { value: `FA${nummer}-01` } }); fireEvent.submit(scanfeld()); await screen.findByText(nummer) }
    const feld = () => screen.getByLabelText<HTMLInputElement>('Gut')

    it('die neue Karte öffnet ohne Rückfrage und nennt, was liegen blieb; ein Druck führt zurück, die Zahlen stehen wieder da', async () => {
      const meldungen = karten()
      zeige()
      await karte('4000001')
      fireEvent.click(screen.getByRole('button', { name: 'Abweichung' }))
      fireEvent.change(screen.getByLabelText('Stück'), { target: { value: '2' } })
      fireEvent.click(screen.getByRole('button', { name: 'Maß nicht erreicht' }))
      fireEvent.change(feld(), { target: { value: '40' } })
      await karte('4000002')
      expect(screen.getByText('4000001: nicht gemeldet, 40 gut, 2 Ausschuss.')).toBeTruthy()
      // Die neue Karte fängt frisch an und lässt sich gleich melden.
      expect(feld().value).toBe('100')
      expect(screen.getByRole('button', { name: 'Fertig' }).hasAttribute('disabled')).toBe(false)
      fireEvent.click(screen.getByRole('button', { name: 'Zurück zum Auftrag' }))
      await screen.findByText('4000001')
      expect(feld().value).toBe('40')
      expect(screen.queryByText(/nicht gemeldet/)).toBeNull()
      fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
      await waitFor(() => expect(meldungen).toHaveLength(1))
      expect(meldungen[0]).toMatchObject({ arbeitsgang: 'g-4000001', karte: 1, zeilen: [{ topf: 'Gut', menge: 40 }, { topf: 'Ausschuss', menge: 2, grund: 'AUS_MASS' }] })
    })

    it('nichts getippt oder dieselbe Karte noch einmal: kein Hinweis, die Zahl bleibt stehen', async () => {
      karten()
      zeige()
      await karte('4000001')
      await karte('4000002')
      expect(screen.queryByText(/nicht gemeldet/)).toBeNull()
      fireEvent.change(feld(), { target: { value: '7' } })
      fireEvent.change(scanfeld(), { target: { value: 'FA4000002-01' } })
      fireEvent.submit(scanfeld())
      await waitFor(() => expect(vi.mocked(fetch).mock.calls.filter(([u]) => String(u).includes('FA4000002'))).toHaveLength(2))
      await new Promise((f) => { setTimeout(f, 0) })
      expect(feld().value).toBe('7')
      expect(screen.queryByText(/nicht gemeldet/)).toBeNull()
    })

    it('einmal: die übernächste Karte nennt es nicht mehr; eine unbekannte dazwischen zählt nicht', async () => {
      karten()
      zeige()
      await karte('4000001')
      fireEvent.change(feld(), { target: { value: '40' } })
      fireEvent.change(scanfeld(), { target: { value: '4000009' } })
      fireEvent.submit(scanfeld())
      await screen.findByText('„4000009“ gibt es nicht.')
      expect(screen.getByText('4000001: nicht gemeldet, 40 gut.')).toBeTruthy()
      fireEvent.click(screen.getByRole('button', { name: 'Zurück zum Auftrag' }))
      await screen.findByText('4000001')
      expect(feld().value).toBe('40')
      await karte('4000002')
      expect(screen.getByText('4000001: nicht gemeldet, 40 gut.')).toBeTruthy()
      await karte('4000003')
      expect(screen.queryByText(/nicht gemeldet/)).toBeNull()
    })

    it('eine Abweichung ohne Grund geht auch nicht verloren', async () => {
      karten()
      zeige()
      await karte('4000001')
      fireEvent.click(screen.getByRole('button', { name: 'Abweichung' }))
      fireEvent.change(screen.getByLabelText('Stück'), { target: { value: '3' } })
      await karte('4000002')
      expect(screen.getByText('4000001: nicht gemeldet, 3 Ausschuss ohne Grund.')).toBeTruthy()
      fireEvent.click(screen.getByRole('button', { name: 'Zurück zum Auftrag' }))
      expect((await screen.findByLabelText<HTMLInputElement>('Stück')).value).toBe('3')
    })

    it('gemeldet und weitergescannt, bevor die Antwort da ist: nichts blieb liegen', async () => {
      let antworte: (r: Response) => void = () => undefined
      const meldungen = karten(() => new Promise((f) => { antworte = f }))
      zeige()
      await karte('4000001')
      fireEvent.change(feld(), { target: { value: '40' } })
      fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
      await karte('4000002')
      expect(screen.queryByText(/nicht gemeldet/)).toBeNull()
      antworte(json({ meldung: 'm1', stand: 4, schongebucht: false }))
      await waitFor(() => expect(screen.getByRole('button', { name: 'Fertig' }).hasAttribute('disabled')).toBe(false))
      expect(screen.queryByText(/nicht gemeldet/)).toBeNull()
      expect(meldungen).toHaveLength(1)
    })

    it('inzwischen hat ein anderer fertig gemeldet: Die Seite sagt es und nennt die getippte Zahl', async () => {
      let fertig = false
      karten(undefined, (n) => (n === '4000001' && fertig ? scan(fertigungsauftrag({ nummer: n, status: 'Fertig', arbeitsgaenge: [gang({ id: `g-${n}`, status: 'Fertig' })] }), { naechster: null }) : laufend(n)))
      zeige()
      await karte('4000001')
      fireEvent.change(feld(), { target: { value: '40' } })
      await karte('4000002')
      fertig = true
      fireEvent.click(screen.getByRole('button', { name: 'Zurück zum Auftrag' }))
      expect(await screen.findByText('4000001: 0010 Drehen läuft nicht mehr.')).toBeTruthy()
      expect(screen.getByText('Nicht gemeldet: 40 gut.')).toBeTruthy()
    })
  })

  it('Arbeitsplatz gewählt, dann die Karte gescannt: Der Code landet im Scanfeld, nicht in der Liste', async () => {
    server(() => scan(fertigungsauftrag()))
    zeige()
    const liste = screen.getByRole('combobox', { name: 'Arbeitsplatz' })
    liste.focus()
    fireEvent.keyDown(liste, { key: 'F' })
    expect(document.activeElement).toBe(scanfeld())
  })

  it('Nummer mit Arbeitsgang eingetippt: genau dieser Arbeitsgang, auch nach dem Zuordnen von Material', async () => {
    const lage = (naechster: string, hinweis: string | null) => scan(fertigungsauftrag({ arbeitsgaenge: [gang(), gang({ id: 'g2', nummer: '0020', bezeichnung: 'Fräsen' })] }), { karte: null, naechster, hinweis })
    const lagen = [lage('g2', 'Arbeitsgang 0010 Drehen ist noch nicht fertig gemeldet.'), lage('g1', null)]
    server(() => lagen.shift() ?? lage('g1', null), [() => ({ status: 200, inhalt: { buchung: 'b1', text: 'Charge zugeordnet.', schongebucht: false } })])
    zeige()
    await scanne('4000001/0020')
    expect(screen.getByRole('heading', { name: '0020 Fräsen' })).toBeTruthy()
    expect(screen.getByText('Arbeitsgang 0010 Drehen ist noch nicht fertig gemeldet.')).toBeTruthy()
    fireEvent.change(scanfeld(), { target: { value: 'CH26-000013' } })
    fireEvent.submit(scanfeld())
    await screen.findByText('4000001: Charge zugeordnet.')
    await waitFor(() => expect(lagen).toHaveLength(0))
    expect(await screen.findByRole('heading', { name: '0020 Fräsen' })).toBeTruthy()
  })

  it('Netzabbruch: dieselbe Meldung geht mit demselben Schlüssel noch einmal hinaus, eine neue ist so lange gesperrt', async () => {
    const meldungen = server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang(LAEUFT)] })), [() => 'weg', () => ({ status: 200, inhalt: { meldung: 'm1', stand: 4, schongebucht: true } })])
    zeige()
    await scanne()
    fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
    const nochmal = await screen.findByRole('button', { name: 'Noch einmal senden' })
    await waitFor(() => expect(nochmal.hasAttribute('disabled')).toBe(false))
    expect(screen.getByRole('button', { name: 'Fertig' }).hasAttribute('disabled')).toBe(true)
    fireEvent.click(nochmal)
    await screen.findByText('Die Meldung war schon angekommen und zählt nur einmal.')
    expect(meldungen).toHaveLength(2)
    expect(meldungen[1]).toEqual(meldungen[0])
  })

  it('der nächste Scan landet im Scanfeld, auch wenn der Fokus auf „Fertig“ steht', async () => {
    server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang(LAEUFT)] })))
    zeige()
    await scanne()
    const fertig = screen.getByRole('button', { name: 'Fertig' })
    // Die Seite setzt den Fokus erst nach dem Zeichnen; vorher getippt, holte sie ihn sich zurück.
    await waitFor(() => expect(document.activeElement).toBe(fertig))
    fireEvent.keyDown(fertig, { key: 'F' })
    expect(document.activeElement).toBe(scanfeld())
    // Ziffern im Mengenfeld bleiben dort, der erste Buchstabe einer Karte nicht.
    const gut = screen.getByLabelText('Gut')
    gut.focus()
    fireEvent.keyDown(gut, { key: '5' })
    expect(document.activeElement).toBe(gut)
    fireEvent.keyDown(gut, { key: 'F' })
    expect(document.activeElement).toBe(scanfeld())
  })

  it('die Antwort zur vorigen Karte leert das Scanfeld nicht, während die nächste schon einläuft', async () => {
    server(() => scan(fertigungsauftrag()))
    zeige()
    await scanne()
    expect(scanfeld().value).toBe('')
    fireEvent.click(screen.getByRole('button', { name: 'Start' }))
    fireEvent.change(scanfeld(), { target: { value: 'FA400' } })
    await screen.findByText('4000001: Gestartet.')
    await waitFor(() => expect(vi.mocked(fetch).mock.calls.filter(([u]) => String(u).includes('/scan/'))).toHaveLength(2))
    await new Promise((f) => { setTimeout(f, 0) })
    expect(scanfeld().value).toBe('FA400')
  })

  describe('der nächste Scan beginnt, während die Karte erscheint', () => {
    /** Ein Anschlag des Scanners: Die Taste geht dorthin, wo der Fokus steht, das Zeichen danach auch. `dazwischen` passiert, bevor das Zeichen da ist. */
    const taste = (key: string, dazwischen?: () => void) => {
      fireEvent.keyDown(document.activeElement ?? document.body, { key })
      dazwischen?.()
      const feld = document.activeElement
      if (feld instanceof HTMLInputElement) fireEvent.change(feld, { target: { value: feld.value + key } })
      fireEvent.keyUp(feld ?? document.body, { key })
    }
    /** Karte gescannt; `antworte` lässt die Antwort des Servers los. */
    const karteUnterwegs = (status = 200) => {
      let antworte = () => undefined as void
      const gescannt: string[] = []
      const meldungen = server(() => scan(fertigungsauftrag()))
      const sonst = fetch
      vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
        if (!url.includes('/scan/')) return sonst(url, init)
        gescannt.push(url)
        if (gescannt.length === 1) await new Promise<void>((f) => { antworte = f })
        return status === 200 ? sonst(url, init) : new Response(JSON.stringify({ title: 'Nicht gefunden', status }), { status, headers: { 'Content-Type': 'application/problem+json' } })
      }))
      zeige()
      scanfeld().focus()
      for (const z of 'FA4000001-01') taste(z)
      fireEvent.submit(scanfeld())
      return { meldungen, gescannt, antworte: () => antworte() }
    }
    const rest = async (code: string, meldungen: Rueckmeldung[], gescannt: string[]) => {
      for (const z of code) taste(z)
      expect(scanfeld().value).toBe('CHFT-1')
      fireEvent.submit(scanfeld())
      await waitFor(() => expect(meldungen).toEqual([expect.objectContaining({ charge: 'CHFT-1', karte: 1 })]))
      expect(gescannt.filter((u) => !u.includes('FA4000001-01'))).toEqual([])
    }

    it('die Taste ist unten, das Zeichen kommt erst nach der Karte an', async () => {
      const { meldungen, gescannt, antworte } = karteUnterwegs()
      await waitFor(() => expect(gescannt).toHaveLength(1))
      fireEvent.keyDown(scanfeld(), { key: 'C' })
      antworte()
      await screen.findByRole('button', { name: 'Start' })
      await new Promise((f) => { setTimeout(f, 0) })
      expect(document.activeElement).toBe(scanfeld())
      fireEvent.change(scanfeld(), { target: { value: `${scanfeld().value}C` } })
      fireEvent.keyUp(scanfeld(), { key: 'C' })
      await rest('HFT-1', meldungen, gescannt)
    })

    it('das Zeichen kommt in dem Augenblick an, in dem die Karte gezeichnet ist', async () => {
      const { meldungen, gescannt, antworte } = karteUnterwegs()
      await waitFor(() => expect(gescannt).toHaveLength(1))
      const getippt = new Promise<void>((f) => {
        const wache = new MutationObserver(() => {
          if (!screen.queryByRole('button', { name: 'Start' })) return
          wache.disconnect()
          taste('C')
          f()
        })
        wache.observe(document.body, { childList: true, subtree: true })
      })
      antworte()
      await getippt
      await new Promise((f) => { setTimeout(f, 0) })
      await rest('HFT-1', meldungen, gescannt)
    })

    it('eine falsche Nummer steht markiert da; wer schon weiterscannt, schreibt nicht hinter sie', async () => {
      const ruhig = karteUnterwegs(404)
      await waitFor(() => expect(ruhig.gescannt).toHaveLength(1))
      ruhig.antworte()
      await screen.findByText('„FA4000001-01“ gibt es nicht.')
      await waitFor(() => expect([scanfeld().value, scanfeld().selectionStart, scanfeld().selectionEnd]).toEqual(['FA4000001-01', 0, 12]))
      cleanup()
      const eilig = karteUnterwegs(404)
      await waitFor(() => expect(eilig.gescannt).toHaveLength(1))
      fireEvent.keyDown(scanfeld(), { key: 'F' })
      eilig.antworte()
      await screen.findByText('„FA4000001-01“ gibt es nicht.')
      expect(scanfeld().value).toBe('')
    })
  })

  it('ungültige Karte und Halt: Es gibt nichts zu buchen, der Grund steht da', async () => {
    let antwort = scan(fertigungsauftrag(), { kartenfehler: 'Es gibt eine neuere Karte.' })
    server(() => antwort)
    zeige()
    await scanne()
    expect(screen.getByText('Es gibt eine neuere Karte.')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Start' })).toBeNull()
    antwort = scan(fertigungsauftrag({ halte: [{ grund: 'Kunde prüft die Zeichnung', seit: '2027-03-15T08:00:00Z', vonHand: true }] }))
    await scanne()
    expect(await screen.findByText('Kunde prüft die Zeichnung')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Start' }).hasAttribute('disabled')).toBe(true)
  })

  it('gemeinsames Gerät: Der Name gilt nur für die eigene Meldung, und eine Karte im Namensfeld bucht nichts', async () => {
    const meldungen = server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang({ ...LAEUFT, personErfassen: true })] })))
    zeige()
    await scanne()
    fireEvent.change(screen.getByLabelText('Ihr Name'), { target: { value: 'Erika Beispiel' } })
    fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
    await screen.findByText(/Fertig gemeldet/)
    expect(meldungen[0]?.person).toBe('Erika Beispiel')
    await scanne()
    const name = screen.getByLabelText<HTMLInputElement>('Ihr Name')
    expect(name.value).toBe('')
    fireEvent.change(name, { target: { value: 'MaxFA4000002-01' } })
    fireEvent.submit(name)
    await waitFor(() => expect(vi.mocked(fetch).mock.calls.some(([u]) => String(u).includes('FA4000002-01'))).toBe(true))
    expect(meldungen).toHaveLength(1)
  })

  it('höchstens sechs Tasten je Schritt', async () => {
    server(() => scan(fertigungsauftrag({ status: 'InArbeit', zeichnung: { dokument: 'd1', version: 1, dateiname: 'z.pdf' }, arbeitsgaenge: [gang({ ...LAEUFT, phase: 'Ruesten' })] })))
    zeige()
    await scanne()
    const tasten = () => [...document.querySelectorAll('.tw-rm-knoepfe > *')].map((k) => k.textContent)
    expect(tasten()).toEqual(['Fertig', 'Abweichung', 'Rüsten fertig', 'Unterbrechen', 'Störung'])
    fireEvent.change(screen.getByLabelText('Gut'), { target: { value: '40' } })
    expect(tasten()).toEqual(['Fertig', 'Abweichung', 'Teilmenge, läuft weiter', 'Unterbrechen', 'Störung'])
  })

  describe('Fehlmenge vor dem Melden', () => {
    const hinweis = () => document.querySelector('#rm-fehlen')?.textContent ?? null
    const laeuft = async (menge: number, teil: Partial<Gang>) => {
      const meldungen = server(() => scan(fertigungsauftrag({ status: 'InArbeit', menge, arbeitsgaenge: [gang({ ...LAEUFT, ...teil })] })))
      zeige()
      await scanne()
      return meldungen
    }
    const gut = (wert: string) => fireEvent.change(screen.getByLabelText('Gut'), { target: { value: wert } })

    it('18 von 21: „3 fehlen“ steht am Feld, „Fertig“ meldet ohne weiteren Klick', async () => {
      const meldungen = await laeuft(21, { eingang: 21, offen: 21 })
      expect(hinweis()).toBeNull()
      gut('18')
      expect(hinweis()).toBe('3 fehlen zu 21 guten.')
      expect(screen.getByLabelText('Gut').getAttribute('aria-describedby')).toBe('rm-fehlen')
      fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
      await waitFor(() => expect(meldungen).toMatchObject([{ art: 'Fertig', zeilen: [{ topf: 'Gut', menge: 18 }] }]))
    })

    // 100 bestellt, 2 Einstellteile und 3 % Zuschlag: 105 zu fertigen. 105 − 4 Ausschuss = 101 gut, das reicht; 105 − 7 = 98, 2 fehlen.
    it('Zuschlag für Einstellteile und Ausschuss fehlt niemandem', async () => {
      await laeuft(100, { eingang: 105, offen: 105 })
      gut('101')
      expect(hinweis()).toBeNull()
      gut('98')
      expect(hinweis()).toBe('2 fehlen zu 100 guten.')
    })

    // 100 bestellt, aus dem vorigen Arbeitsgang kamen 97, 40 sind hier schon gut gemeldet: 57 offen. 57 gut → 97, mehr geht hier nicht. 55 gut → 95, 2 fehlen.
    it('zählt Teilmengen mit und nicht, was schon davor fehlte', async () => {
      await laeuft(100, { eingang: 97, offen: 57, mengen: { gut: 40, ausschuss: 0, nacharbeit: 0, klaerung: 0 } })
      expect(hinweis()).toBeNull()
      gut('55')
      expect(hinweis()).toBe('2 fehlen zu 97 guten.')
      gut('abc')
      expect(hinweis()).toBeNull()
    })
  })

  it('mehr als offen verlangt einen Grund', async () => {
    const meldungen = server(() => scan(fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang(LAEUFT)] })))
    zeige()
    await scanne()
    fireEvent.change(screen.getByLabelText('Gut'), { target: { value: '103' } })
    fireEvent.change(screen.getByLabelText(/Warum mehr\?/), { target: { value: 'Stange aufgebraucht' } })
    fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
    await waitFor(() => expect(meldungen[0]).toMatchObject({ mehrgrund: 'Stange aufgebraucht', zeilen: [{ topf: 'Gut', menge: 103 }] }))
  })

  describe('Material', () => {
    const material: Material = {
      id: 'm1', zeile: 1, bezeichnung: 'Rundstahl Ø 40 C45', artikel: '20000001', index: null, werkstoff: '1.0503', masse: 'Ø 40 × 123', teileJeZuschnitt: 1, kgJeZuschnitt: 2.85, mengeJeTeil: 0, einheit: 'STK', verschnittProzent: 0, beigestellt: false, unterteil: null,
      bedarf: 27, bedarfKg: 76.95, chargenpflichtig: true, zuschnitte: true, bedarfseinheit: 'STK', zugeordnetKg: 0, offen: 27, mehrKg: null, mehrProzent: null, einsaetze: [],
    }
    const einsatz: Einsatz = {
      id: 'e1', art: 'Einsatz', charge: '26-000013', menge: 27, einheit: 'STK', masseKg: 76.95, restcharge: null, masse: null, zeit: '2027-03-15T08:00:00Z', grund: null, schmelze: 'S-1', lieferantenCharge: null, zeugnisse: [], sperre: null,
      restart: 'stange', resteinheit: 'M', restBreiteMm: null, restDickeMm: null, aufkleberFehlt: false,
    }
    const auftrag = (teil: Partial<Fertigungsauftrag> = {}) => fertigungsauftrag({ status: 'InArbeit', arbeitsgaenge: [gang(LAEUFT)], material: [material], materialhinweis: 'Noch keine Charge zugeordnet: Rundstahl Ø 40 C45.', ...teil })
    const mitCharge = (teil: Partial<Fertigungsauftrag> = {}) => auftrag({ material: [{ ...material, einsaetze: [einsatz], zugeordnetKg: 76.95, offen: 0 }], materialhinweis: null, ...teil })
    const klebe = (code: string) => { fireEvent.change(scanfeld(), { target: { value: code } }); fireEvent.submit(scanfeld()) }
    const gebucht = (text: string) => () => ({ status: 200, inhalt: { buchung: 'b1', text, schongebucht: false } })

    it('Aufkleber scannen genügt; angefangene Eingaben bleiben stehen', async () => {
      let da = false
      const meldungen = server(() => scan(da ? mitCharge() : auftrag()), [() => { da = true; return gebucht('Charge 26-000013 zugeordnet: 27 Zuschnitte, 76,95 kg.')() }])
      zeige()
      await scanne()
      expect(screen.getByText('Charge fehlt')).toBeTruthy()
      fireEvent.change(screen.getByLabelText('Gut'), { target: { value: '90' } })
      klebe('CH26-000013')
      await screen.findByText('4000001: Charge 26-000013 zugeordnet: 27 Zuschnitte, 76,95 kg.')
      expect(meldungen[0]).toMatchObject({ charge: 'CH26-000013', karte: 1 })
      await waitFor(() => expect(screen.queryByText('Charge fehlt')).toBeNull())
      expect(screen.getByLabelText<HTMLInputElement>('Gut').value).toBe('90')
    })

    it('mit „Rest zurück“ bleiben es sechs Tasten; Ändern steht eingeklappt', async () => {
      server(() => scan(mitCharge()))
      zeige()
      await scanne()
      fireEvent.change(screen.getByLabelText('Gut'), { target: { value: '40' } })
      expect([...document.querySelectorAll('form .tw-rm-knoepfe > *')].map((k) => k.textContent)).toEqual(['Fertig', 'Abweichung', 'Teilmenge, läuft weiter', 'Unterbrechen', 'Störung', 'Rest zurück'])
      expect(document.querySelector('details .tw-rm-knoepfe')?.closest('details')?.open).toBe(false)
    })

    it('beschädigter Code: die getippte Nummer ist Material, kein Auftrag', async () => {
      const meldungen = server(() => scan(auftrag()), [gebucht('Charge 26-000013 zugeordnet: 27 Zuschnitte, 76,95 kg.')])
      zeige()
      await scanne()
      klebe('26-000013')
      await screen.findByText('4000001: Charge 26-000013 zugeordnet: 27 Zuschnitte, 76,95 kg.')
      expect(meldungen[0]).toMatchObject({ charge: '26-000013', karte: 1 })
    })

    it('ohne Auftragskarte bucht der Aufkleber nichts', async () => {
      const meldungen = server(() => scan(auftrag()))
      zeige()
      klebe('CH26-000013')
      await screen.findByText('Bitte zuerst die Auftragskarte scannen.')
      expect(meldungen).toHaveLength(0)
    })

    it('Karte und Aufkleber schnell nacheinander: gebucht wird auf die neue Karte', async () => {
      const meldungen = server(() => scan(auftrag()), [gebucht('Zugeordnet.')])
      zeige()
      klebe('FA4000001-01')
      klebe('CH26-000013')
      await screen.findByText('4000001: Zugeordnet.')
      expect(meldungen).toHaveLength(1)
    })

    it('Bedarf gedeckt: fragt nach der Menge und schickt sie mit', async () => {
      const meldungen = server(() => scan(mitCharge()), [() => ({ status: 400, inhalt: { title: 'x', errors: { menge: ['Der Bedarf ist schon zugeordnet.'] } } }), gebucht('Zugeordnet.')])
      zeige()
      await scanne()
      klebe('CH26-000014')
      await screen.findByText('Der Bedarf ist schon zugeordnet.')
      expect(screen.getByLabelText<HTMLInputElement>('Chargennummer').value).toBe('26-000014')
      fireEvent.change(screen.getByLabelText(/^Menge in Zuschnitte/), { target: { value: '2' } })
      fireEvent.click(screen.getByRole('button', { name: 'Zuordnen' }))
      await screen.findByText('4000001: Zugeordnet.')
      expect(meldungen[1]).toMatchObject({ charge: '26-000014', menge: 2 })
    })

    it('Rest zurück: Länge eintragen, der Aufkleber druckt und gilt dann als gedruckt', async () => {
      const fenster = { location: { href: '' }, close: vi.fn() }
      vi.stubGlobal('open', () => fenster)
      const meldungen = server(() => scan(mitCharge()), [gebucht('Reststück 26-000020 angelegt.'), () => ({ status: 200, inhalt: null })])
      zeige()
      await scanne()
      fireEvent.click(screen.getByRole('button', { name: 'Rest zurück' }))
      fireEvent.click(screen.getByRole('button', { name: 'Zurücklegen und Aufkleber drucken' }))
      expect(screen.getByText('Bitte eine Zahl über 0.')).toBeTruthy()
      fireEvent.change(screen.getByLabelText(/^Länge in mm/), { target: { value: '1200' } })
      fireEvent.click(screen.getByRole('button', { name: 'Zurücklegen und Aufkleber drucken' }))
      await screen.findByText('4000001: Reststück 26-000020 angelegt.')
      expect(meldungen[0]).toMatchObject({ charge: '26-000013', laengeMm: 1200 })
      await waitFor(() => expect(fenster.location.href).toBe('/api/fertigung/materialbuchungen/b1/aufkleber.pdf'))
      await waitFor(() => expect(meldungen).toHaveLength(2))
    })

    it('Netzabbruch beim Zuordnen: dieselbe Buchung geht noch einmal hinaus', async () => {
      const meldungen = server(() => scan(auftrag()), [() => 'weg', gebucht('Zugeordnet.')])
      zeige()
      await scanne()
      klebe('CH26-000013')
      const nochmal = await screen.findByRole('button', { name: 'Noch einmal senden' })
      await waitFor(() => expect(nochmal.hasAttribute('disabled')).toBe(false))
      fireEvent.click(nochmal)
      await screen.findByText('4000001: Zugeordnet.')
      expect(meldungen[1]).toEqual(meldungen[0])
    })

    it('derselbe Aufkleber noch einmal: fragt, wie viel dazukommt, und bucht vorher nichts', async () => {
      const meldungen = server(() => scan(mitCharge()), [() => ({ status: 400, inhalt: { title: 'x', errors: { menge: ['Charge 26-000013 ist schon zugeordnet; der Scan hat nichts gebucht.'] } } }), gebucht('Zugeordnet.')])
      zeige()
      await scanne()
      klebe('CH26-000013')
      await screen.findByText(/der Scan hat nichts gebucht/)
      await waitFor(() => expect(screen.getByLabelText<HTMLInputElement>('Chargennummer').value).toBe('26-000013'))
      // Gefragt ist die Menge: Dort steht der Fokus, und nichts behauptet mehr, ohne Zahl gelte der offene Bedarf.
      await waitFor(() => expect(document.activeElement).toBe(screen.getByLabelText(/^Menge in Zuschnitte/)))
      expect(screen.queryByText(/Ohne Menge gilt/)).toBeNull()
      fireEvent.change(screen.getByLabelText(/^Menge in Zuschnitte/), { target: { value: '17' } })
      fireEvent.click(screen.getByRole('button', { name: 'Zuordnen' }))
      await screen.findByText('4000001: Zugeordnet.')
      expect(meldungen[1]).toMatchObject({ charge: '26-000013', menge: 17 })
    })

    it('mehr Stück als Material: fragt nach dem Grund und schickt ihn mit; die Menge bleibt stehen', async () => {
      const text = 'Rundstahl Ø 40 C45 ist nur für 10 von 90 Stück zugeordnet.'
      const meldungen = server(() => scan(mitCharge()), [() => ({ status: 400, inhalt: { title: 'x', errors: { materialgrund: [text] } } })])
      zeige()
      await scanne()
      expect(screen.queryByLabelText(/Woraus sind die übrigen/)).toBeNull()
      fireEvent.change(screen.getByLabelText('Gut'), { target: { value: '90' } })
      fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
      await screen.findByText(text)
      expect(meldungen[0]).not.toHaveProperty('materialgrund')
      fireEvent.change(screen.getByLabelText(/Woraus sind die übrigen/), { target: { value: 'Zweite Stange ohne Aufkleber' } })
      fireEvent.click(screen.getByRole('button', { name: 'Fertig' }))
      await waitFor(() => expect(meldungen[1]).toMatchObject({ materialgrund: 'Zweite Stange ohne Aufkleber', zeilen: [{ topf: 'Gut', menge: 90 }] }))
    })

    it('Tausch mitten im Los: fragt, wie viele Teile aus der alten Charge sind, dann nach dem Grund', async () => {
      const meldungen = server(() => scan(mitCharge({ schonGemeldet: 12 })), [gebucht('Zurückgenommen bis auf 34,2 kg für 12 Stück.')])
      zeige('fertigung.rueckmeldung.korrigieren')
      await scanne()
      fireEvent.click(screen.getByRole('button', { name: '26-000013 zurücknehmen', hidden: true }))
      const feld = await screen.findByLabelText(/^Stück aus Charge 26-000013/)
      for (const [text, fehler] of [['', /fehlt/], ['13', /von 0 bis 12/], ['1,5', /von 0 bis 12/]] as const) {
        fireEvent.change(feld, { target: { value: text } })
        fireEvent.click(screen.getByRole('button', { name: 'Weiter', hidden: true }))
        expect(screen.getByText(fehler)).toBeTruthy()
      }
      fireEvent.change(feld, { target: { value: '12' } })
      fireEvent.click(screen.getByRole('button', { name: 'Weiter', hidden: true }))
      fireEvent.change(await screen.findByLabelText(/^Grund/), { target: { value: 'gesperrt' } })
      fireEvent.click(screen.getByRole('button', { name: 'Zurücknehmen', hidden: true }))
      await screen.findByText('4000001: Zurückgenommen bis auf 34,2 kg für 12 Stück.')
      expect(meldungen).toEqual([expect.objectContaining({ grund: 'gesperrt', verbraucht: 12, gemeldet: 12 })])
    })

    it('sind Teile gemeldet, nimmt der Werker nichts mehr zurück', async () => {
      server(() => scan(mitCharge({ schonGemeldet: 5 })))
      zeige()
      await scanne()
      expect(screen.queryByRole('button', { name: /zurücknehmen$/ })).toBeNull()
      expect(screen.getByText(/nur noch der Meister/)).toBeTruthy()
    })
  })
})

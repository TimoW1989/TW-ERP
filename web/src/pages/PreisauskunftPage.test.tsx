// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mitRechten } from '../testdaten/ich'
import { PreisauskunftPage } from './PreisauskunftPage'

const json = (inhalt: unknown) => Promise.resolve(new Response(JSON.stringify(inhalt), { headers: { 'Content-Type': 'application/json' } }))
const WERKSTOFF = { nummer: 'PE1000', bezeichnung: 'Polyethylen', kurzname: null, gesperrt: false, sorten: [{ bezeichnung: 'REIN', gesperrt: false, farben: ['natur'] }] }
const ERGEBNIS = {
  preis: { betrag: 20.24, ungerundet: 20.2368, preismenge: 1, einheit: 'STK', waehrung: 'EUR', positionswert: 667.92, gewichtKg: 98.208, mindestpreis: null, herkunft: { quelle: 'StandardPreisgruppe', liste: '500000', version: 1, text: 'Preisliste 500000/1, Zeile 2' } },
  keinPreis: null, hinweise: [], rechenweg: [],
  zuschnitt: { platte: '20000001', ausgangsdickeMm: 20, staerkeMm: 20, abtragMm: 0, zuschnitte: 33, teileJeZuschnitt: 1, freiePlaetze: 0, kgJeZuschnitt: 2.976, fertiggewichtKg: 98.208, wertJeTeil: 20.24 },
  ware: { werkstoff: 'PE1000', sorte: 'REIN', farbe: 'natur', rezyklat: 'Neuware', laengeMm: 400, breiteMm: 400, staerkeMm: 20, dickentoleranzMm: null, oberflaeche: 'Gehobelt', kante: null, stueck: 33, flaecheJeStueckM2: 0.16, kgJeStueck: 2.976, text: 'PE1000 REIN natur, Neuware, 400 × 400 × 20 mm, gehobelt' },
  beleg: { zeilen: [], warenwert: 667.92, summe: 667.92, hinweise: [], mengenvorteile: [{ position: 1, menge: 34, einheit: 'STK', gesamtpreis: 627.3, ersparnis: 40.62, waehrung: 'EUR' }] },
}
let fragen: { menge: number; zuschnitt: unknown }[] = []

beforeEach(() => {
  fragen = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    if (url.endsWith('/auskunft')) {
      const frage = JSON.parse(init?.body as string) as { menge: number; zuschnitt: unknown }
      fragen.push(frage)
      const z = frage.zuschnitt as { sorte: string | null; rezyklat: string | null } | null
      if (z?.rezyklat === 'Neuware' && z.sorte !== 'REIN') return json({ ...ERGEBNIS, preis: null, beleg: null, zuschnitt: null, ware: null, keinPreis: 'Die Sorte Schwarz ist Regenerat, verlangt ist Neuware.', vorschlag: { platte: '30000039', bezeichnung: 'Platte PE 1000 schwarz 20 mm', dickeMm: 20, sorte: 'REIN', farbe: 'natur', rezyklat: 'Neuware' } })
      return json(frage.menge === 33 ? ERGEBNIS : { ...ERGEBNIS, beleg: { ...ERGEBNIS.beleg, mengenvorteile: [] } })
    }
    if (url.endsWith('/toleranzen')) return json({ gehobelt: { minusMm: 0.2, plusMm: 0.2 }, pressblank: { minusMm: 0, plusMm: 4 }, laengeBreite: 'DIN ISO 2768-m', version: 0 })
    return json(url.includes('/werkstoffe') ? [WERKSTOFF] : url.includes('/stamm') ? { formen: [], einheiten: { feste: [{ kennung: 'STK', anzeige: 'Stk' }] } } : [])
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

describe('Gewicht (VK33)', () => {
  const mit = async (ergebnis: unknown) => {
    vi.stubGlobal('fetch', vi.fn((url: string) => {
      if (url.endsWith('/auskunft')) return json(ergebnis)
      if (url.includes('/artikel?')) return json({ zeilen: [{ nummer: '30000001', bezeichnung: 'Platte', form: 'Platte', verkaufseinheit: 'STK', lagereinheit: 'STK', basiseinheit: 'STK', einheiten: [], indizes: [] }], treffer: 1 })
      return json(url.includes('/stamm') ? { formen: [], einheiten: { feste: [{ kennung: 'STK', anzeige: 'Stk', nachkommastellen: 0 }], eigene: [] } } : [])
    }))
    render(mitRechten(['preise.liste.sehen'], <PreisauskunftPage onOpen={() => undefined} />))
    fireEvent.change(screen.getByRole('combobox', { name: /^Artikel/ }), { target: { value: '30000001' } })
    return (await screen.findByText(/^Position:/)).textContent?.replaceAll('\u00A0', ' ')
  }
  // 14 Zuschnitte: vor dem Hobeln 4,94016 kg je Stück, 69,16224 kg zusammen; fertig 4,446 kg, 62,244 kg.
  const preis = { ...ERGEBNIS.preis, gewichtKg: 69.16224 }
  it('nennt am Preis das Fertiggewicht und das Gewicht vor dem Hobeln nur beschriftet', async () => {
    expect(await mit({ ...ERGEBNIS, preis, zuschnitt: { ...ERGEBNIS.zuschnitt, abtragMm: 2, staerkeMm: 18, zuschnitte: 14, kgJeZuschnitt: 4.94016, fertiggewichtKg: 62.244 } })).toMatch(/ · Fertiggewicht 62,24 kg$/)
    expect(screen.getByText(/4,94016 kg je Zuschnitt vor dem Hobeln/)).toBeTruthy()
    expect(document.body.textContent).not.toContain('69,16')
  })
  it('rechnet es beim gehobelten Zuschnittartikel aus der Ware, sonst steht „Gewicht“', async () => {
    expect(await mit({ ...ERGEBNIS, preis, zuschnitt: null, ware: { ...ERGEBNIS.ware, stueck: 14, kgJeStueck: 4.446 } })).toMatch(/ · Fertiggewicht 62,24 kg$/)
    cleanup()
    expect(await mit({ ...ERGEBNIS, preis: { ...preis, gewichtKg: 0.0125 }, zuschnitt: null, ware: null })).toMatch(/ · Gewicht 0,013 kg$/)
  })
})

describe('Menge (VK33)', () => {
  it('verlangt bei zählbaren Einheiten ganze Zahlen und fragt sonst nicht nach dem Preis', async () => {
    vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
      if (url.endsWith('/auskunft')) { fragen.push(JSON.parse(init?.body as string) as (typeof fragen)[number]); return json(ERGEBNIS) }
      if (url.includes('/artikel?')) return json({ zeilen: [{ nummer: '30000001', bezeichnung: 'Platte', form: 'Platte', verkaufseinheit: 'STK', lagereinheit: 'STK', basiseinheit: 'STK', einheiten: [], indizes: [] }], treffer: 1 })
      return json(url.includes('/stamm') ? { formen: [], einheiten: { feste: [{ kennung: 'STK', anzeige: 'Stk', nachkommastellen: 0 }], eigene: [] } } : [])
    }))
    render(mitRechten(['preise.liste.sehen'], <PreisauskunftPage onOpen={() => undefined} />))
    fireEvent.change(screen.getByRole('combobox', { name: /^Artikel/ }), { target: { value: '30000001' } })
    await waitFor(() => expect(fragen).toHaveLength(1))
    fireEvent.change(screen.getByLabelText(/^Menge/), { target: { value: '9,99' } })
    expect(await screen.findByText('Eine ganze Zahl größer als 0.')).toBeTruthy()
    await new Promise((r) => { setTimeout(r, 400) })
    expect(fragen).toHaveLength(1)
  })
})

describe('Kunde schneller getippt als gefunden (VK33)', () => {
  const zeige = (ms: number) => {
    const kunden: (string | null)[] = []
    const kunde = { nummer: '100001', kurzname: 'Demokunde', name: 'Demokunde GmbH', plz: null, ort: null, land: 'DE', rollen: [], sperren: [] }
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      if (url.endsWith('/auskunft')) {
        const k = (JSON.parse(init?.body as string) as { kunde: string | null }).kunde
        kunden.push(k)
        return json({ ...ERGEBNIS, zuschnitt: null, ware: null, beleg: null, preis: { ...ERGEBNIS.preis, betrag: k ? 60.45 : 63.24 } })
      }
      if (url.includes('/artikel?')) return json({ zeilen: [{ nummer: '30000001', bezeichnung: 'Platte', form: 'Platte', verkaufseinheit: 'STK', lagereinheit: 'STK', basiseinheit: 'STK', einheiten: [], indizes: [] }], treffer: 1 })
      if (url.startsWith('/api/partner')) { await new Promise((r) => { setTimeout(r, ms) }); const zeilen = url.includes('100001') ? [kunde] : []; return json({ zeilen, treffer: zeilen.length, gesamt: 1, seite: 1, groesse: 20 }) }
      return json(url.includes('/stamm') ? { formen: [], einheiten: { feste: [{ kennung: 'STK', anzeige: 'Stk', nachkommastellen: 0 }], eigene: [] } } : [])
    }))
    render(mitRechten(['preise.liste.sehen', 'partner.stamm.sehen'], <PreisauskunftPage onOpen={() => undefined} />))
    const tippe = (text: string) => {
      const feld = screen.getByRole('combobox', { name: /^Kunde/ })
      fireEvent.focus(feld)
      fireEvent.change(feld, { target: { value: text } })
      fireEvent.keyDown(feld, { key: 'Tab' })
      fireEvent.blur(feld)
    }
    return { kunden, tippe }
  }

  it.each([50, 1000])('Antwort nach %i ms: bis der Kunde feststeht kein Preis, dann seiner', async (ms) => {
    const { kunden, tippe } = zeige(ms)
    fireEvent.change(screen.getByRole('combobox', { name: /^Artikel/ }), { target: { value: '30000001' } })
    expect(await screen.findByText(/63,24/)).toBeTruthy()
    tippe('100001')
    expect(screen.queryByText(/63,24/)).toBeNull()
    expect(screen.getByText('Kunde wird gesucht …')).toBeTruthy()
    expect(await screen.findByText(/60,45/, undefined, { timeout: 3000 })).toBeTruthy()
    expect(kunden).toEqual([null, '100001'])
    expect(screen.queryByText('Standardpreis ohne Kunde.')).toBeNull()
  })

  it('bleibt er unbekannt, steht am Preis deutlich „Standardpreis ohne Kunde“', async () => {
    const { tippe } = zeige(50)
    fireEvent.change(screen.getByRole('combobox', { name: /^Artikel/ }), { target: { value: '30000001' } })
    tippe('Unbekannt')
    expect(await screen.findByText('Standardpreis ohne Kunde.')).toBeTruthy()
    expect(await screen.findByText(/63,24/)).toBeTruthy()
  })
})

describe('Zuschnitt nach Maß (VK33)', () => {
  it('zeigt die Farbe neben der Sorte, sobald es mehrere gibt, sonst unter den weiteren Angaben', async () => {
    const farben = WERKSTOFF.sorten[0]?.farben ?? []
    const waehle = async () => {
      render(mitRechten(['preise.liste.sehen'], <PreisauskunftPage onOpen={() => undefined} />))
      fireEvent.click(screen.getByRole('button', { name: 'Zuschnitt nach Maß' }))
      const werkstoff = screen.getByRole('combobox', { name: /^Werkstoff/ })
      fireEvent.focus(werkstoff)
      fireEvent.change(werkstoff, { target: { value: 'PE1000' } })
      fireEvent.click(await screen.findByRole('option', { name: /PE1000/ }))
      return screen.getByRole('combobox', { name: 'Farbe' })
    }
    expect((await waehle()).closest('details')).not.toBeNull()
    cleanup()
    farben.push('schwarz')
    // Ohne Farbe gibt es dann keinen Preis; zugeklappt fand man das Feld nicht.
    try { expect((await waehle()).closest('details')).toBeNull() } finally { farben.pop() }
  })
  it('nimmt verlangte Neuware nie aus einer Regeneratsorte und bietet die passende Platte an', async () => {
    WERKSTOFF.sorten.push({ bezeichnung: 'Schwarz', gesperrt: false, farben: ['schwarz'] })
    try {
      render(mitRechten(['preise.liste.sehen'], <PreisauskunftPage onOpen={() => undefined} />))
      fireEvent.click(screen.getByRole('button', { name: 'Zuschnitt nach Maß' }))
      const waehle = async (feld: RegExp, eintrag: RegExp) => { fireEvent.click(screen.getByRole('combobox', { name: feld })); fireEvent.click(await screen.findByRole('option', { name: eintrag })) }
      const werkstoff = screen.getByRole('combobox', { name: /^Werkstoff/ })
      fireEvent.focus(werkstoff)
      fireEvent.change(werkstoff, { target: { value: 'PE1000' } })
      fireEvent.click(await screen.findByRole('option', { name: /PE1000/ }))
      await waehle(/^Sorte/, /^Schwarz$/)
      await waehle(/^Neuware oder Regenerat/, /^Neuware$/)
      for (const [feld, value] of [[/^Länge/, '400'], [/^Breite/, '400'], [/^Stärke/, '20'], [/^Menge/, '33']] as const) fireEvent.change(screen.getByLabelText(feld), { target: { value } })
      expect(await screen.findByText('Die Sorte Schwarz ist Regenerat, verlangt ist Neuware.')).toBeTruthy()
      fireEvent.click(screen.getByRole('button', { name: 'Platte 30000039 übernehmen' }))
      await waitFor(() => expect(fragen.at(-1)?.zuschnitt).toMatchObject({ sorte: 'REIN', farbe: 'natur', rezyklat: 'Neuware' }))
      await waitFor(() => expect(screen.queryByText(/verlangt ist Neuware/)).toBeNull())
    } finally { WERKSTOFF.sorten.pop() }
  })
  it('fragt erst mit vollständigen Maßen und übernimmt die günstigere Menge nur auf Klick', async () => {
    render(mitRechten(['preise.liste.sehen'], <PreisauskunftPage onOpen={() => undefined} />))
    fireEvent.click(screen.getByRole('button', { name: 'Zuschnitt nach Maß' }))
    const werkstoff = screen.getByRole('combobox', { name: /^Werkstoff/ })
    fireEvent.focus(werkstoff)
    fireEvent.change(werkstoff, { target: { value: 'PE1000' } })
    fireEvent.click(await screen.findByRole('option', { name: /PE1000/ }))
    const setze = (feld: RegExp, value: string) => fireEvent.change(screen.getByLabelText(feld), { target: { value } })
    setze(/^Länge/, '400')
    setze(/^Breite/, '400')
    setze(/^Menge/, '33')
    expect(screen.getByText(/^Werkstoff, Maße und Menge angeben/)).toBeTruthy()
    setze(/^Stärke/, '20')
    const knopf = await screen.findByRole('button', { name: /^34.Stk übernehmen$/ })
    // Die einzige Sorte steht schon da.
    expect(fragen).toEqual([expect.objectContaining({ artikel: null, menge: 33, einheit: 'STK', zuschnitt: expect.objectContaining({ werkstoff: 'PE1000', sorte: 'REIN', laengeMm: 400, staerkeMm: 20, teileJeZuschnitt: 1 }) as unknown })])
    expect(screen.getByText('PE1000 REIN natur, Neuware, 400 × 400 × 20 mm, gehobelt')).toBeTruthy()
    // Offenes bleibt sichtbar, es wird nichts angenommen.
    expect(screen.getByText('Nicht festgelegt: Dickentoleranz, Kanten')).toBeTruthy()
    expect((fragen[0]?.zuschnitt as { oberflaeche: unknown }).oberflaeche).toBeNull()
    expect(screen.getByText(/627,30.€, also 40,62.€ gespart/)).toBeTruthy()
    fireEvent.click(knopf)
    await waitFor(() => expect(fragen.at(-1)?.menge).toBe(34))
    await waitFor(() => expect(screen.queryByRole('button', { name: /übernehmen$/ })).toBeNull())
  })
})

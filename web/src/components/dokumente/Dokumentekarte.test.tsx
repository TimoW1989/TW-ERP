// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Dokument, Dokumentliste } from '../../lib/dokumente'
import { mitRechten } from '../../testdaten/ich'
import { Dokumentekarte } from './Dokumentekarte'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const OBJEKT = { modul: 'material', objektart: 'Artikelindex', schluessel: '50000001/B' }
const dokument = (x: Partial<Dokument>): Dokument => ({
  id: 'd1', art: 'Zeichnung', dateiname: 'Halter.pdf', stand: 1, entfernt: null,
  versionen: [{ nummer: 1, dateiname: 'Halter.pdf', groesse: 2048, ansicht: true, abgelegtAm: '2026-12-22T10:00:00Z', abgelegtVon: 'demo.av', grund: null }], ...x,
})
const step = dokument({ id: 'd2', art: 'Sonstiges', dateiname: 'Notiz.txt', versionen: [{ nummer: 1, dateiname: 'Notiz.txt', groesse: 10, ansicht: false, abgelegtAm: '2026-12-22T10:00:00Z', abgelegtVon: 'demo.av', grund: null }] })

function stelle(objekt: Partial<Dokumentliste['objekt']>, dokumente: Dokument[], rechte = ['dms.dokument.sehen'], nurLesen = false) {
  const aufrufe: string[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    aufrufe.push(`${init?.method ?? 'GET'} ${url}`)
    const inhalt = url.includes('/stamm') ? { maxMegabyte: 1, endungen: ['.pdf', '.txt'] }
      : { objekt: { bezeichnung: 'x', darfAblegen: true, darfEntfernen: true, festgeschrieben: null, darfFestesAendern: false, ...objekt }, dokumente }
    return Promise.resolve(new Response(JSON.stringify(inhalt), { status: 200 }))
  }))
  const onAnzahl = vi.fn()
  render(mitRechten(rechte, <Dokumentekarte objekt={OBJEKT} nurLesen={nurLesen} onAnzahl={onAnzahl} />))
  return { aufrufe, onAnzahl }
}

describe('Dokumentekarte', () => {
  it('ohne Recht fehlt die Karte und es wird nichts gefragt', () => {
    const { aufrufe } = stelle({}, [], [])
    expect(screen.queryByText('Dokumente')).toBeNull()
    expect(aufrufe).toEqual([])
  })

  it('Ansicht nur für PDF und Bilder, sonst Herunterladen; Zahl für den Seitenkopf', async () => {
    const { onAnzahl } = stelle({}, [dokument({}), step])
    expect(await screen.findByRole('button', { name: 'Halter.pdf' })).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Notiz.txt' }).getAttribute('download')).toBe('Notiz.txt')
    await waitFor(() => expect(onAnzahl).toHaveBeenLastCalledWith(2))
  })

  it('festgeschriebene Zeichnung ohne Recht: weder ersetzen noch entfernen, anderes schon', async () => {
    stelle({ festgeschrieben: 'Index B ist freigegeben' }, [dokument({}), step])
    const [zeichnung, notiz] = await screen.findAllByRole('listitem') as [HTMLElement, HTMLElement]
    expect(within(zeichnung).queryByRole('button', { name: /Neue Version|entfernen/ })).toBeNull()
    expect(within(zeichnung).queryByRole('combobox')).toBeNull()
    expect(within(notiz).getByRole('button', { name: 'Neue Version von Notiz.txt' })).toBeTruthy()
    expect(within(notiz).getByRole('button', { name: 'Notiz.txt entfernen' })).toBeTruthy()
    expect(screen.getByText(/^Index B ist freigegeben: Zeichnung und STEP sind festgeschrieben\. Ein geänderter Stand/)).toBeTruthy()
  })

  it('nur Anzeige: keine Fläche zum Ablegen, auch wenn das Recht da wäre', async () => {
    stelle({}, [dokument({})], ['dms.dokument.sehen'], true)
    await screen.findByRole('button', { name: 'Halter.pdf' })
    expect(screen.queryByTestId('dokumente')).toBeNull()
    expect(screen.queryByRole('checkbox')).toBeNull()
  })

  it('ein einzelnes Dokument auf der Zeile wird deren neue Version, daneben ein neues', async () => {
    const { aufrufe } = stelle({}, [dokument({})])
    const zeile = await screen.findByRole('listitem')
    await waitFor(() => expect(aufrufe.some((a) => a.endsWith('/stamm'))).toBe(true))
    const koerper: string[] = []
    vi.stubGlobal('fetch', vi.fn(async (_: string, init?: RequestInit) => {
      if (init?.method === 'POST') koerper.push(await new Promise<string>((ok) => { const r = new FileReader(); r.onload = () => ok(String(r.result)); r.readAsText(init.body as Blob) }))
      return new Response(JSON.stringify(init?.method === 'POST' ? { befund: 'NeueVersion', id: 'd1', art: 'Zeichnung', version: 2, dateiname: 'Neu.pdf' } : { objekt: { bezeichnung: 'x', darfAblegen: true, darfEntfernen: false, festgeschrieben: null, darfFestesAendern: false }, dokumente: [dokument({})] }))
    }))
    fireEvent.drop(zeile, { dataTransfer: { types: ['Files'], files: [new File(['%PDF-'], 'Neu.pdf')] } })
    expect(await screen.findByText('Neu.pdf ist jetzt Version 2.')).toBeTruthy()
    fireEvent.drop(screen.getByTestId('dokumente'), { dataTransfer: { types: ['Files'], files: [new File(['%PDF-'], 'Zweite.pdf')] } })
    await waitFor(() => expect(koerper).toHaveLength(2))
    expect(JSON.parse(koerper[0] ?? '')).toMatchObject({ dokument: 'd1', stand: 1 })
    expect(JSON.parse(koerper[1] ?? '')).not.toHaveProperty('dokument')
  })
})

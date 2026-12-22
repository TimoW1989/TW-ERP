// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { leeresArtikelformular, type Artikel, type ArtikelFormular, type Artikelvorlagen } from '../../lib/material'
import { Artikelartkarte } from './Artikelartkarte'
import { Freigabekarte } from './Freigabekarte'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

const antworte = (antworten: Record<string, unknown>) => {
  const aufrufe: string[] = []
  vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) => {
    aufrufe.push(`${init?.method ?? 'GET'} ${url}`)
    const treffer = Object.entries(antworten).find(([teil]) => url.includes(teil))
    return Promise.resolve(new Response(JSON.stringify(treffer?.[1] ?? {}), { status: 200, headers: { 'Content-Type': 'application/json' } }))
  }))
  return aufrufe
}

const vorlagen: Artikelvorlagen = {
  arten: [
    { art: 'Eigenhalbzeug', ziffer: 3, bezeichnung: 'Eigenhalbzeug', beschreibung: 'gepresste Platten', kreis: 'k3' },
    { art: 'Fertigteil', ziffer: 5, bezeichnung: 'Fertigteil', beschreibung: 'Zeichnungsteile', kreis: 'k5' },
    { art: 'Handelsware', ziffer: 7, bezeichnung: 'Handelsware', beschreibung: 'zugekauft', kreis: 'k7' },
  ],
  vorlagen: [
    { kennung: 'pressplatte', art: 'Eigenhalbzeug', bezeichnung: 'Pressplatte', formen: ['Platte'], basiseinheit: 'KG', lagereinheit: 'STK', vorartikel: false, felder: { oberflaeche: 'Vorbelegt' } },
    { kennung: 'extrusionsprofil', art: 'Eigenhalbzeug', bezeichnung: 'Extrusionsprofil', formen: ['Profil'], basiseinheit: 'KG', lagereinheit: 'KG', vorartikel: false, felder: {} },
    { kennung: 'drehteil', art: 'Fertigteil', bezeichnung: 'Drehteil', formen: ['Teil'], basiseinheit: 'STK', lagereinheit: 'STK', vorartikel: true, felder: {} },
    { kennung: 'fraesteil', art: 'Fertigteil', bezeichnung: 'Frästeil', formen: ['Teil'], basiseinheit: 'STK', lagereinheit: 'STK', vorartikel: true, felder: {} },
    { kennung: 'handelsware', art: 'Handelsware', bezeichnung: 'Handelsware', formen: ['Teil'], basiseinheit: 'STK', lagereinheit: 'STK', vorartikel: false, felder: {} },
  ],
  oberflaechen: ['Gehobelt', 'Pressblank'],
}

function Karte({ artikel, melde, start = {} }: { artikel: Artikel | null; melde: (f: ArtikelFormular) => void; start?: Partial<ArtikelFormular> }) {
  const [form, setForm] = useState({ ...leeresArtikelformular(), ...start })
  melde(form)
  return <Artikelartkarte vorlagen={vorlagen} form={form} setForm={setForm} fehler={{}} artikel={artikel} />
}
const artikel = (x: Partial<Artikel>) => ({ id: 'a1', nummer: '50000007', ziffer: 5, artBezeichnung: 'Fertigteil', vorlage: 'drehteil', vorlageBezeichnung: 'Drehteil', status: 'Freigegeben', version: 3, ...x }) as Artikel
const waehle = (feld: string, eintrag: RegExp) => {
  fireEvent.click(screen.getByRole('combobox', { name: feld }))
  fireEvent.click(screen.getByRole('option', { name: eintrag }))
}

describe('Artikelartkarte', () => {
  it('neu: Art zeigt die voraussichtliche Nummer, Vorlage belegt vor, einzige Vorlage wählt sich selbst', async () => {
    antworte({ 'art=Eigenhalbzeug': { nummer: '30000006', frei: 5, warnung: false }, 'art=Handelsware': { nummer: null, frei: 0, warnung: true } })
    let form = leeresArtikelformular()
    render(<Karte artikel={null} melde={(f) => { form = f }} />)
    expect(screen.queryByLabelText('Nummer')).toBeNull()
    waehle('Artikelart', /Eigenhalbzeug/)
    expect(await screen.findByText(/voraussichtlich 30000006/)).toBeTruthy()
    expect(form.vorlage).toBe('')
    waehle('Vorlage', /Pressplatte/)
    expect(form).toMatchObject({ vorlage: 'pressplatte', form: 'Platte', oberflaeche: 'Gehobelt', lagereinheit: 'STK' })
    waehle('Artikelart', /Handelsware/)
    expect(form.vorlage).toBe('handelsware')
    expect(await screen.findByText(/Nummernkreis dieser Art ist voll/)).toBeTruthy()
  })
  it('gesichert: Art und Vorlage fest; am Vorartikel wechselt nur die Vorlage, Eingaben bleiben', () => {
    const { unmount } = render(<Karte artikel={artikel({})} melde={() => undefined} start={{ art: 'Fertigteil', vorlage: 'drehteil' }} />)
    expect((screen.getByLabelText('Artikelart') as HTMLInputElement).readOnly).toBe(true)
    expect(screen.queryByRole('combobox')).toBeNull()
    unmount()
    let form = leeresArtikelformular()
    render(<Karte artikel={artikel({ status: 'Vorartikel' })} melde={(f) => { form = f }} start={{ art: 'Fertigteil', vorlage: 'drehteil', werkstoff: 'C45', basiseinheit: 'STK' }} />)
    waehle('Vorlage', /Frästeil/)
    expect(form).toMatchObject({ vorlage: 'fraesteil', werkstoff: 'C45' })
  })
})

describe('Freigabekarte', () => {
  it('zeigt, was fehlt; der Knopf bleibt gesperrt, ohne Recht fehlt er', async () => {
    antworte({ '/freigabe': { freigebbar: false, fehlend: { werkstoff: 'Der Werkstoff fehlt (Drehteil).', index: 'Kein Zeichnungsindex ist freigegeben.' }, hinweise: ['Gleiche Zeichnungsnummer bei Kunde B.'] } })
    const { rerender } = render(<Freigabekarte artikel={artikel({})} darfFreigeben geaendert={false} onFreigegeben={vi.fn()} onFehler={vi.fn()} />)
    expect((await screen.findByRole('list', { name: 'Zur Freigabe fehlt' })).children).toHaveLength(2)
    expect(screen.getByText('2 offen')).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Artikel freigeben' }) as HTMLButtonElement).disabled).toBe(true)
    rerender(<Freigabekarte artikel={artikel({})} darfFreigeben={false} geaendert={false} onFreigegeben={vi.fn()} onFehler={vi.fn()} />)
    expect(screen.queryByRole('button')).toBeNull()
  })
  it('vollständig: gibt mit der gelesenen Version frei, mit ungesicherten Eingaben nicht', async () => {
    const aufrufe = antworte({ '/freigabe': { freigebbar: true, fehlend: {}, hinweise: [] }, '/freigeben': { nummer: '50000007', status: 'Freigegeben' } })
    const fertig = vi.fn()
    const { rerender } = render(<Freigabekarte artikel={artikel({})} darfFreigeben geaendert onFreigegeben={fertig} onFehler={vi.fn()} />)
    await screen.findByText('vollständig')
    expect((screen.getByRole('button', { name: 'Artikel freigeben' }) as HTMLButtonElement).disabled).toBe(true)
    rerender(<Freigabekarte artikel={artikel({})} darfFreigeben geaendert={false} onFreigegeben={fertig} onFehler={vi.fn()} />)
    fireEvent.click(screen.getByRole('button', { name: 'Artikel freigeben' }))
    await waitFor(() => expect(fertig).toHaveBeenCalledOnce())
    expect(aufrufe).toContain('POST /api/material/artikel/a1/freigeben')
  })
})

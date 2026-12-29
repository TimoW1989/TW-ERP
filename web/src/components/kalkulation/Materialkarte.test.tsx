// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Materialpreis } from '../../lib/api'
import { leereMatZeile, type MatZeile } from '../../lib/materialFormular'
import { Materialkarte } from './Materialkarte'

vi.mock('../../lib/kalkulationsteil', async (echt) => ({ ...(await echt<object>()), getTeile: () => Promise.resolve([]) }))

afterEach(cleanup)

const HINWEIS = 'Der Materialpreis Artikel 30000039 gilt je Stk und lässt sich hier nicht auf kg umrechnen. Es gilt der allgemeinere Preis PE1000.'
const zeige = (teil: Partial<MatZeile>, details = true) => {
  const z: MatZeile = { ...leereMatZeile(), bezeichnung: 'Platte 20 mm', preis: '5,00', herkunft: 'Materialpreis', einheit: 'KG', ...teil }
  const heute = { preisEuro: 5, einheit: 'KG', preisstand: '2026-12-01', gueltigBis: null, preisherkunft: 'Materialpreis', preisstichtag: '2026-12-24', preisnachweis: 'Materialpreis PE1000', meldung: null, hinweis: HINWEIS } as unknown as Materialpreis
  render(<Materialkarte zeilen={[z]} aendern={() => undefined} onMaterial={() => undefined} auswahl={null} bedarf={[]} rohteil={null} onRohteil={() => undefined} feldfehler={{}} details={details} nurLesen={false} preise={{ [z.key]: heute }} materialpreise={false} />)
}

describe('Materialkarte', () => {
  it('warnt vor dem übergangenen Artikelpreis, auch wenn der Preis schon gesichert ist', () => {
    // Nach Neuladen und nach „Übernehmen“ folgt die Zeile dem Stamm nicht mehr; der Hinweis stand bisher nur bis dahin da.
    zeige({ folgt: null })
    expect(screen.getByText(/Der genauere Materialpreis gilt hier nicht/)).toBeTruthy()
    expect(screen.getByText(new RegExp(HINWEIS.slice(0, 60)))).toBeTruthy()
  })
  it('warnt nicht bei einem Preis von Hand, bei Beistellung und ohne Kostenrecht', () => {
    zeige({ folgt: null, herkunft: 'Manuell' })
    zeige({ folgt: null, beigestellt: true })
    zeige({ folgt: null }, false)
    expect(screen.queryByText(/genauere Materialpreis/)).toBeNull()
  })
})

describe('Kurzname eines Werkstoffs', () => {
  const stoff = (nummer: string, bezeichnung: string, kurzname: string | null = null) => ({ nummer, bezeichnung, kurzname, dichteGcm3: 7.85, zerspanungsgruppe: 'P2' })
  function Probe() {
    const [zeilen, setZeilen] = useState<MatZeile[]>(() => [leereMatZeile()])
    return <Materialkarte zeilen={zeilen} aendern={setZeilen} onMaterial={(key, t) => setZeilen((alle) => alle.map((z) => (z.key === key ? { ...z, material: t, quelle: null } : z)))}
      auswahl={{ werkstoffe: [stoff('1.0503', 'C45', 'Vergütungsstahl'), stoff('1.0038', 'S235JR'), stoff('A', 'Doppelt'), stoff('B', 'Doppelt')], formen: [] }}
      bedarf={[]} rohteil={null} onRohteil={() => undefined} feldfehler={{}} details nurLesen={false} preise={{}} materialpreise={false} />
  }
  const tippe = (text: string) => {
    render(<Probe />)
    const feld = screen.getByRole<HTMLInputElement>('combobox', { name: 'Artikel oder Werkstoff, Material 1' })
    fireEvent.change(feld, { target: { value: text } })
    expect(feld.value).toBe(text)
    fireEvent.keyDown(feld, { key: 'Tab' })
    fireEvent.blur(feld)
    return feld
  }
  it.each([['C45', '1.0503'], ['c45', '1.0503'], ['S235JR', '1.0038']])('%s mit Tab wird %s', (text, nummer) => {
    expect(tippe(text).value).toBe(nummer)
    expect(screen.getByDisplayValue(nummer === '1.0503' ? 'C45' : 'S235JR')).toBeTruthy()
  })
  it.each(['verguetungsstahl', 'VERGÜTUNG stahl', 'c45 vergue'])('schlägt den Werkstoff auch zu „%s“ vor', async (text) => {
    render(<Probe />)
    const feld = screen.getByRole<HTMLInputElement>('combobox', { name: 'Artikel oder Werkstoff, Material 1' })
    fireEvent.focus(feld)
    fireEvent.change(feld, { target: { value: text } })
    expect(await screen.findByRole('option', { name: /1\.0503/ }, { timeout: 2000 })).toBeTruthy()
  })
  it('meldet am Feld, was es nicht gibt oder was mehrdeutig ist', async () => {
    const feld = tippe('C99')
    await waitFor(() => expect(screen.getByText('„C99“ ist weder Artikel noch Werkstoff: aus der Liste wählen oder das Feld leeren.')).toBeTruthy(), { timeout: 2000 })
    expect(feld.getAttribute('aria-invalid')).toBe('true')
    cleanup()
    tippe('Doppelt')
    await waitFor(() => expect(screen.getByText(/passt zu mehreren Werkstoffen \(A, B\)/)).toBeTruthy(), { timeout: 2000 })
  })
})

// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { formularAus, type Angebot, type Mengenzeile, type PositionFormular } from '../../lib/angebot'
import { Angebotspositionen } from './Angebotspositionen'

afterEach(cleanup)

const zeile = (teil: Partial<Mengenzeile>): Mengenzeile => ({ id: 'z1', menge: 50, einheit: 'STK', einheitText: 'Stk', preiseinheit: 1, ausgangspreis: 18.32, nachlass: null, preis: 18.32, stueckpreis: 18.32, wert: 916, abweichung: null, hinweis: null, ...teil })
const stand = {
  summe: { netto: 916 }, positionen: [
    { id: 'p1', nummer: 10, art: 'Kalkulation', artikel: 'Z-1', index: 'B', zeichnungsnummer: 'Z-1', kundenSachnummer: null, bezeichnung: 'Buchse', text: null, lieferzeitAt: 15, kalkulation: 7, kalkulationsversion: 1, preisgrund: null, neuer: { version: 2, text: 'neuere Version 2 verfügbar, Preis 18,32 → 19,00' }, hinweise: [], werkstoff: 'C45 (1.0503)', oberflaeche: null, gewichtKg: 0.15, bezeichnungEn: null, beistellung: false, eigentum: null, bezug: null, zaehlweise: 'Normal', zaehlt: true, nachkalkulation: null, sorte: null, farbe: null, rezyklat: null, laengeMm: null, breiteMm: null, staerkeMm: null, ausgangsdickeMm: null, dickentoleranzMm: null, masstoleranzMm: null, kante: null, belegzeilen: ['C45 (1.0503)'], abweichungen: [{ feld: 'werkstoff', angebot: 'C45 (1.0503)', stamm: '42CrMo4' }],
      mengen: [zeile({}), zeile({ id: 'z2', menge: 200, preis: 15, abweichung: 18.12, wert: 3000 })] },
  ],
} as unknown as Angebot

function Rahmen({ von = stand, start = stand, nurLesen = false, preise = true, onNeu = vi.fn(), sieh }: { von?: Angebot; start?: Angebot; nurLesen?: boolean; preise?: boolean; onNeu?: (p: string) => void; sieh?: (p: PositionFormular[]) => void }) {
  const [positionen, setPositionen] = useState(() => formularAus(start).positionen)
  sieh?.(positionen)
  return (
    <>
      <h2 id="card-va-positionen">Positionen</h2>
      <Angebotspositionen positionen={positionen} stand={von} gesendet={[]} stamm={null} fehler={{}} waehrung="EUR" nurLesen={nurLesen} preise={preise} rechnet={false} onAendern={setPositionen} onNeueKalkulation={onNeu} />
    </>
  )
}
const wert = (label: string) => screen.getByLabelText<HTMLInputElement>(label).value

describe('Angebotspositionen', () => {
  it('nennt die Abweichung vom Artikel; Übernehmen leert das Feld', () => {
    let letzte: PositionFormular[] = []
    render(<Rahmen sieh={(p) => { letzte = p }} />)
    expect(screen.getByText(/Werkstoff weicht vom Artikel ab: hier „C45 \(1\.0503\)“, am Artikel „42CrMo4“/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Werkstoff vom Artikel übernehmen, Position 10' }))
    expect(letzte[0]?.werkstoff).toBe('')
  })

  it('Dickentoleranz am Lagerartikel nur bei Platten, die Vorgabe steht als Hinweis da', () => {
    const platte = { ...stand, positionen: stand.positionen.map((p) => ({ ...p, art: 'Artikel', dickenvorgabe: { minusMm: 0.3, plusMm: 0.3 } })) } as unknown as Angebot
    const { unmount } = render(<Rahmen von={platte} start={platte} />)
    fireEvent.click(screen.getByRole('button', { name: 'Mehr Angaben, Position 10' }))
    expect(screen.getByLabelText<HTMLInputElement>('Dickentoleranz (mm), Position 10').placeholder).toBe('± 0,3')
    unmount()
    const andere = { ...platte, positionen: platte.positionen.map((p) => ({ ...p, dickenvorgabe: null })) }
    render(<Rahmen von={andere} start={andere} />)
    fireEvent.click(screen.getByRole('button', { name: 'Mehr Angaben, Position 10' }))
    expect(screen.queryByLabelText('Dickentoleranz (mm), Position 10')).toBeNull()
  })

  it('verlangt der Kunde Neuware und die Sorte ist Regenerat, übernimmt ein Klick Sorte und Farbe der passenden Platte', () => {
    let letzte: PositionFormular[] = []
    const vorschlag = { platte: '30000039', bezeichnung: 'Platte PE 1000 schwarz 20 mm', dickeMm: 20, sorte: 'REIN', farbe: 'schwarz', rezyklat: 'Neuware' }
    const von = { ...stand, positionen: stand.positionen.map((p) => ({ ...p, art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'Schwarz', rezyklat: 'Neuware', plattenvorschlag: vorschlag })) } as unknown as Angebot
    const { unmount } = render(<Rahmen von={von} start={von} sieh={(p) => { letzte = p }} />)
    expect(screen.getByText(/Passende Platte: Neuware REIN schwarz 20 mm \(30000039/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Platte 30000039 übernehmen, Position 10' }))
    expect(letzte[0]).toMatchObject({ sorte: 'REIN', farbe: 'schwarz', rezyklat: 'Neuware' })
    unmount()
    render(<Rahmen von={von} start={von} nurLesen />)
    expect(screen.queryByRole('button', { name: /30000039/ })).toBeNull()
  })

  it('trennt Nachlass und Preis von Hand: das eine löscht das andere', () => {
    let letzte: PositionFormular[] = []
    render(<Rahmen sieh={(p) => { letzte = p }} />)
    expect(wert('Preis, Position 10, Menge 1')).toBe('18,32')
    fireEvent.change(screen.getByLabelText('Preis, Position 10, Menge 1'), { target: { value: '17' } })
    expect(letzte[0]?.mengen[0]).toMatchObject({ preis: '17', nachlass: '' })
    fireEvent.change(screen.getByLabelText('Nachlass in Prozent, Position 10, Menge 1'), { target: { value: '3' } })
    expect(letzte[0]?.mengen[0]).toMatchObject({ preis: null, nachlass: '3' })
    // Leeres Preisfeld heißt „wie kalkuliert“.
    fireEvent.change(screen.getByLabelText('Preis, Position 10, Menge 2'), { target: { value: '' } })
    fireEvent.blur(screen.getByLabelText('Preis, Position 10, Menge 2'))
    expect(letzte[0]?.mengen[1]?.preis).toBeNull()
  })

  it('stellt die Preiseinheit für alle Mengen der Position um, ein Preis von Hand bleibt derselbe je Stück', () => {
    let letzte: PositionFormular[] = []
    render(<Rahmen sieh={(p) => { letzte = p }} />)
    fireEvent.change(screen.getByLabelText('Preis, Position 10, Menge 2'), { target: { value: '5,35' } })
    const waehle = (menge: number, pe: string) => {
      fireEvent.click(screen.getByRole('combobox', { name: `Preis je, Position 10, Menge ${menge}` }))
      fireEvent.click(screen.getByRole('option', { name: pe }))
    }
    waehle(1, '100')
    expect(letzte[0]?.mengen.map((z) => [z.preiseinheit, z.preis])).toEqual([['100', null], ['100', '535,00']])
    waehle(2, '10')
    expect(letzte[0]?.mengen.map((z) => [z.preiseinheit, z.preis])).toEqual([['10', null], ['10', '53,50']])
  })

  it('zeigt Abweichung, Herkunft und neuere Kalkulation', () => {
    const onNeu = vi.fn()
    render(<Rahmen onNeu={onNeu} />)
    expect(screen.getByText(/18,12\s% Nachlass/)).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Kalkulation 7/1' }).getAttribute('href')).toBe('#/kalkulationen/7/1')
    fireEvent.click(screen.getByRole('button', { name: 'Neue Preise übernehmen, Position 10' }))
    expect(onNeu).toHaveBeenCalledWith('p1')
  })

  it('fügt mit Einfg eine freie Position darunter ein und öffnet mit F2 die Angaben', () => {
    render(<Rahmen />)
    const feld = screen.getByLabelText('Bezeichnung, Position 10')
    fireEvent.keyDown(feld, { key: 'F2' })
    expect(wert('Lieferzeit (Arbeitstage), Position 10')).toBe('15')
    expect(screen.queryByLabelText('Zeichnung, Position 10')).toBeNull()
    fireEvent.keyDown(feld, { key: 'Insert' })
    expect(document.activeElement).toBe(screen.getByLabelText('Bezeichnung, neue Position 2'))
  })

  it('setzt einen Nachlass für alle Mengen und übernimmt den Mengenvorschlag nur auf Klick', () => {
    let letzte: PositionFormular[] = []
    const mitVorschlag = { ...stand, positionen: stand.positionen.map((p) => ({ ...p, mengen: p.mengen.map((z) => (z.id === 'z1' ? { ...z, vorschlag: { menge: 60, text: '60 statt 50 Stk kosten insgesamt 3,20 EUR weniger.' } } : z)) })) }
    render(<Rahmen sieh={(p) => { letzte = p }} von={mitVorschlag} />)
    fireEvent.change(screen.getByLabelText('Nachlass in Prozent für alle Mengen, Position 10'), { target: { value: '4' } })
    expect(letzte[0]?.mengen.map((z) => [z.nachlass, z.preis])).toEqual([['4', null], ['4', null]])
    expect(letzte[0]?.mengen[0]?.menge).toBe('50')
    fireEvent.click(screen.getByRole('button', { name: '60 Stk übernehmen, Position 10' }))
    expect(letzte[0]?.mengen[0]?.menge).toBe('60')
  })

  it('beim Anzeigen kein Mengenvorschlag', () => {
    const mitVorschlag = { ...stand, positionen: stand.positionen.map((p) => ({ ...p, mengen: p.mengen.map((z) => ({ ...z, vorschlag: { menge: 60, text: 'weniger' } })) })) }
    render(<Rahmen nurLesen von={mitVorschlag} />)
    expect(screen.queryByText(/Nur intern/)).toBeNull()
  })

  it('ohne Preisrecht keine Preisfelder, beim Anzeigen gar keine Eingabe', () => {
    const { unmount } = render(<Rahmen preise={false} />)
    expect(screen.queryByLabelText('Preis, Position 10, Menge 1')).toBeNull()
    expect(screen.queryByRole('button', { name: /Freie Position/ })).toBeNull()
    expect(screen.getByLabelText('Menge, Position 10, Menge 1')).toBeTruthy()
    unmount()
    render(<Rahmen nurLesen />)
    expect(screen.queryAllByRole('textbox')).toHaveLength(0)
    expect(screen.queryByRole('button', { name: /Übernehmen|entfernen/ })).toBeNull()
  })
})

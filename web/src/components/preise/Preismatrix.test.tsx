// @vitest-environment jsdom
import { cleanup, createEvent, fireEvent, render, screen } from '@testing-library/react'
import { useEffect, useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { neueStufe, neueZeile, type Feldfehler, type ZeileFormular } from '../../lib/preise'
import { Preismatrix, Preismatrixansicht } from './Preismatrix'
import { Preiszeilen } from './Preiszeilen'

afterEach(cleanup)
const zeile = (sorte: string, von: string, bis: string, preis: string): ZeileFormular => ({ ...neueZeile('gruppe', 'KG'), id: `${sorte}${von}`, werkstoff: 'PE1000', sorte, dickeVon: von, dickeBis: bis, staffel: [neueStufe('0', preis)] })
let stand: ZeileFormular[] = []
function Probe({ start, fehler = {} }: { start: ZeileFormular[]; fehler?: Feldfehler }) {
  const [zeilen, setZeilen] = useState(start)
  useEffect(() => { stand = zeilen }, [zeilen])
  return <Preismatrix zeilen={zeilen} fehler={fehler} waehrung="EUR" basis="KG" werkstoffe={[]} onAendern={(f) => setZeilen(f)} />
}
const START = [zeile('REIN', '1', '19,9', '7,40'), zeile('REIN', '20', '30', '6,80'), zeile('Schwarz', '20', '30', '4,90')]
const feld = (name: string) => screen.getByRole<HTMLInputElement>('textbox', { name: name.replace(' mm', '\u00A0mm') })

describe('Preismatrix', () => {
  it('führt mit Pfeilen und Enter von Zelle zu Zelle', () => {
    render(<Probe start={START} />)
    const erste = feld('PE1000 REIN, 1–19,9 mm')
    erste.focus()
    fireEvent.keyDown(erste, { key: 'ArrowRight' })
    expect(document.activeElement).toBe(feld('PE1000 REIN, 20–30 mm'))
    fireEvent.keyDown(feld('PE1000 REIN, 20–30 mm'), { key: 'Enter' })
    expect(document.activeElement).toBe(feld('PE1000 Schwarz, 20–30 mm'))
    fireEvent.keyDown(feld('PE1000 Schwarz, 20–30 mm'), { key: 'ArrowLeft' })
    expect(document.activeElement).toBe(feld('PE1000 Schwarz, 1–19,9 mm'))
  })
  it('behält Reihe und Fokus, wenn die letzte Zelle geleert wird', () => {
    render(<Probe start={START} />)
    const z = feld('PE1000 Schwarz, 20–30 mm')
    z.focus()
    fireEvent.change(z, { target: { value: '' } })
    expect(stand).toHaveLength(2)
    expect(document.activeElement).toBe(feld('PE1000 Schwarz, 20–30 mm'))
    fireEvent.change(z, { target: { value: '5' } })
    expect(stand[2]).toMatchObject({ id: 'Schwarz20', staffel: [{ preis: '5' }] })
  })
  it('öffnet mit F2 Staffel und Mindestpreis der Zelle', () => {
    render(<Probe start={START} />)
    fireEvent.keyDown(feld('PE1000 Schwarz, 1–19,9 mm'), { key: 'F2' })
    expect(screen.getByText(/^Zuerst den Preis eintragen/)).toBeTruthy()
    fireEvent.keyDown(feld('PE1000 REIN, 20–30 mm'), { key: 'F2' })
    fireEvent.click(screen.getByRole('button', { name: 'Stufe hinzufügen' }))
    fireEvent.change(feld('Stufe 2 ab Menge, PE1000 REIN, 20–30 mm'), { target: { value: '100' } })
    fireEvent.change(feld('Preis Stufe 2, PE1000 REIN, 20–30 mm'), { target: { value: '6,20' } })
    fireEvent.change(feld('Mindestpreis je Position, PE1000 REIN, 20–30 mm'), { target: { value: '50' } })
    expect(stand[1]).toMatchObject({ mindestpreis: '50', staffel: [{ preis: '6,80' }, { ab: '100', preis: '6,20' }] })
    expect(screen.getByText('2 Stufen, mind. 50')).toBeTruthy()
  })
  it('nennt eingefügte Werte, die mehrdeutig oder keine deutsche Zahl sind, und lässt sie stehen', () => {
    render(<Probe start={START} />)
    const ziel = feld('PE1000 REIN, 20–30 mm')
    fireEvent(ziel, createEvent.paste(ziel, { clipboardData: { getData: () => '1.250\n0.016' } }))
    expect(stand.map((z) => z.staffel[0]?.preis)).toEqual(['7,40', '1.250', '0.016'])
    expect(screen.getByText(/„1\.250“ zählt als 1250, nicht als 1,250\. „0\.016“: Bitte Komma verwenden: 0,016\./)).toBeTruthy()
  })
  it('fügt einen Block ein und nennt, was nicht passte', () => {
    render(<Probe start={START} />)
    const ziel = feld('PE1000 REIN, 20–30 mm')
    const e = createEvent.paste(ziel, { clipboardData: { getData: () => '6,90\t1\n5,10' } })
    fireEvent(ziel, e)
    expect(stand.map((z) => z.staffel[0]?.preis)).toEqual(['7,40', '6,90', '5,10'])
    expect(screen.getByText(/^1 Wert passte nicht/)).toBeTruthy()
  })
  it('ändert eine Dicke erst beim Verlassen und lehnt eine vorhandene ab', () => {
    render(<Probe start={START} />)
    const bis = screen.getByRole<HTMLInputElement>('textbox', { name: 'Dicke bis mm, Spalte 2' })
    fireEvent.change(bis, { target: { value: '35' } })
    expect(stand[1]?.dickeBis).toBe('30')
    fireEvent.keyDown(bis, { key: 'Enter' })
    expect(stand.map((z) => z.dickeBis)).toEqual(['19,9', '35', '35'])
    fireEvent.change(screen.getByRole('textbox', { name: 'Neue Dicke von mm' }), { target: { value: '20' } })
    fireEvent.change(screen.getByRole('textbox', { name: 'Neue Dicke bis mm' }), { target: { value: '35' } })
    fireEvent.click(screen.getByRole('button', { name: 'Dicke hinzufügen' }))
    expect(screen.getByText(/gibt es schon\.$/)).toBeTruthy()
  })
  it('zeigt Fehler an der Zelle', () => {
    render(<Probe start={START} fehler={{ 'zeilen[1].staffel': 'Der Preis fehlt.' }} />)
    expect(feld('PE1000 REIN, 20–30 mm').getAttribute('aria-invalid')).toBe('true')
    expect(screen.getByRole('alert').textContent).toMatch(/^PE1000 REIN, 20–30.mm: Der Preis fehlt\.$/)
  })
})

describe('Preismenge steht am Preis', () => {
  const je100 = START.map((z) => ({ ...z, preismenge: '100' }))
  const wahl = (name: string) => { const x = screen.getByRole('combobox', { name }); return (x instanceof HTMLInputElement ? x.value : x.textContent).replaceAll('\u00A0', ' ') }
  it('in der Matrix, bearbeitet und gelesen', () => {
    render(<Probe start={je100} />)
    expect(wahl('Preis je, PE1000 REIN')).toBe('100 kg')
    cleanup()
    render(<Preismatrixansicht zeilen={je100} waehrung="EUR" />)
    expect(screen.getAllByText(/^100\skg$/)).toHaveLength(2)
  })
  it('in der Tabelle, auch bei zugeklappter Zeile und in der Staffel', () => {
    vi.stubGlobal('fetch', () => new Promise(() => undefined))
    const artikel: ZeileFormular = { ...neueZeile('artikel', 'STK'), artikel: '70000001', artikelBezeichnung: 'Distanzstück', preismenge: '100', staffel: [neueStufe('0', '12,50')] }
    render(<Preiszeilen zeilen={[artikel]} fehler={{}} waehrung="EUR" basis="KG" onAendern={() => undefined} />)
    expect(wahl('Preis je, Zeile 1')).toBe('100 Stk')
    fireEvent.click(screen.getByRole('button', { name: 'Mehr Angaben, Zeile 1' }))
    expect(screen.getByRole('group', { name: 'Staffel, Zeile 1' }).textContent.replaceAll('\u00A0', ' ')).toContain('Staffel je 100 Stk')
    vi.unstubAllGlobals()
  })
})

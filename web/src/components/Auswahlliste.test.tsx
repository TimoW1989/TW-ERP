// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { Auswahlliste, filtereEintraege, gruppiere, naechsterEintrag, type Auswahleintrag } from './Auswahlliste'
import { klappenlage } from './Klappe'
import { Menueknopf } from './Menueknopf'

afterEach(() => cleanup())

const PLAETZE: Auswahleintrag[] = [
  { wert: '2101', text: '2101', zellen: ['2101', 'Drehen CNC', 'Zerspanung', '123,00'] },
  { wert: '2201', text: '2201', zellen: ['2201', 'Fräsen 5-Achs', 'Zerspanung', '138,00'] },
  { wert: '3101', text: '3101', zellen: ['3101', 'Laser 3030', 'Blech', '145,00'] },
]
const SPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Gruppe' }, { kopf: 'Satz €/h', ende: true }]
const FORMEN: Auswahleintrag[] = [{ wert: 'P', text: 'Platte' }, { wert: 'B', text: 'Blech', gesperrt: true }, { wert: 'R', text: 'Rohr' }]

/** Feld mit eigenem Zustand wie in einer Seite; `aussen` sieht jede Änderung, `taste` jede durchgereichte Taste. */
function Feld({ start = '', aussen, taste, ...rest }: { start?: string; aussen?: (w: string) => void; taste?: (k: string) => void } & Partial<Parameters<typeof Auswahlliste>[0]>) {
  const [wert, setWert] = useState(start)
  return (
    <div onKeyDown={(e) => taste?.(e.key)}>
      <Auswahlliste aria-label="Feld" eintraege={PLAETZE} {...rest} value={wert} onChange={(e) => { setWert(e.target.value); aussen?.(e.target.value) }} />
    </div>
  )
}
const feld = () => screen.getByRole('combobox', { name: 'Feld' })
const optionen = () => screen.queryAllByRole('option').map((o) => o.getAttribute('data-wert'))
const aktiv = () => document.getElementById(feld().getAttribute('aria-activedescendant') ?? '')?.getAttribute('data-wert') ?? null

describe('Auswahlliste mit Filter', () => {
  it('öffnet per Klick mit Spaltenköpfen, tippen filtert mit der gemeinsamen Suchlogik, Enter übernimmt', () => {
    const aussen = vi.fn()
    render(<Feld filter spalten={SPALTEN} aussen={aussen} />)
    expect(feld().getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(feld())
    expect(feld().getAttribute('aria-expanded')).toBe('true')
    expect(optionen()).toEqual(['2101', '2201', '3101'])
    expect(screen.getByText('Satz €/h')).toBeTruthy()
    // Mehrere Wörter in verschiedenen Spalten, Groß-/Kleinschreibung egal.
    fireEvent.change(feld(), { target: { value: 'zerspanung FRÄS' } })
    expect(optionen()).toEqual(['2201'])
    expect(aussen).not.toHaveBeenCalled()
    fireEvent.keyDown(feld(), { key: 'Enter' })
    expect(aussen).toHaveBeenCalledWith('2201')
    expect(feld()).toHaveProperty('value', '2201')
    expect(optionen()).toEqual([])
  })

  it('Pfeile, Pos1 und Ende bewegen, gesperrte Einträge werden übersprungen', () => {
    render(<Feld filter eintraege={FORMEN} start="P" />)
    fireEvent.keyDown(feld(), { key: 'ArrowDown' })
    expect(aktiv()).toBe('P')
    fireEvent.keyDown(feld(), { key: 'ArrowDown' })
    expect(aktiv()).toBe('R')
    fireEvent.keyDown(feld(), { key: 'ArrowDown' })
    expect(aktiv()).toBe('R')
    fireEvent.keyDown(feld(), { key: 'Home' })
    expect(aktiv()).toBe('P')
    fireEvent.keyDown(feld(), { key: 'End' })
    expect(aktiv()).toBe('R')
    fireEvent.click(screen.getByRole('option', { name: 'Blech' }))
    expect(feld()).toHaveProperty('value', 'Platte')
  })

  it('Esc schließt nur die Liste und stellt die Auswahl wieder her; erst das nächste Esc geht an die Seite', () => {
    const taste = vi.fn()
    render(<Feld filter eintraege={FORMEN} start="P" taste={taste} />)
    fireEvent.change(feld(), { target: { value: 'roh' } })
    fireEvent.keyDown(feld(), { key: 'Escape' })
    expect(feld()).toHaveProperty('value', 'Platte')
    expect(optionen()).toEqual([])
    expect(taste).not.toHaveBeenCalled()
    fireEvent.keyDown(feld(), { key: 'Escape' })
    expect(taste).toHaveBeenCalledWith('Escape')
  })

  it('Tab übernimmt den markierten Eintrag und hält den Fokuswechsel nicht auf', () => {
    render(<Feld filter eintraege={FORMEN} />)
    fireEvent.change(feld(), { target: { value: 'roh' } })
    expect(fireEvent.keyDown(feld(), { key: 'Tab' })).toBe(true)
    expect(feld()).toHaveProperty('value', 'Rohr')
  })

  it('Verlassen ohne Übernahme: unvollständiger Text verfällt, vollständiger gilt', () => {
    render(<Feld filter eintraege={FORMEN} start="P" />)
    fireEvent.change(feld(), { target: { value: 'ro' } })
    fireEvent.blur(feld())
    expect(feld()).toHaveProperty('value', 'Platte')
    fireEvent.change(feld(), { target: { value: 'rohr' } })
    fireEvent.blur(feld())
    expect(feld()).toHaveProperty('value', 'Rohr')
  })

  it('ohne Treffer steht der Hinweis statt einer leeren Liste; leere Auswahl ist ein Eintrag', () => {
    const aussen = vi.fn()
    render(<Feld filter eintraege={FORMEN} start="P" leer="Alle Formen" keineTreffer="Keine Form gefunden." aussen={aussen} />)
    fireEvent.change(feld(), { target: { value: 'xyz' } })
    expect(screen.getByRole('status').textContent).toBe('Keine Form gefunden.')
    expect(feld().getAttribute('aria-expanded')).toBe('false')
    fireEvent.change(feld(), { target: { value: '' } })
    fireEvent.click(screen.getByRole('option', { name: 'Alle Formen' }))
    expect(aussen).toHaveBeenCalledWith('')
  })
})

describe('Auswahlliste mit freiem Text (Nummernfeld)', () => {
  it('jede Eingabe ist der Wert, die genaue Nummer ist vorgewählt', () => {
    const aussen = vi.fn()
    render(<Feld freitext spalten={SPALTEN} aussen={aussen} eintraege={[...PLAETZE, { wert: '21', text: '21', zellen: ['21', 'Bohrwerk', 'Zerspanung', ''] }]} />)
    fireEvent.change(feld(), { target: { value: '21' } })
    expect(aussen).toHaveBeenLastCalledWith('21')
    expect(optionen()).toEqual(['2101', '21'])
    expect(aktiv()).toBe('21')
    fireEvent.change(feld(), { target: { value: 'laser' } })
    fireEvent.keyDown(feld(), { key: 'Enter' })
    expect(aussen).toHaveBeenLastCalledWith('3101')
  })

  it('geleertes Feld bleibt leer: Tab übernimmt dann nichts', () => {
    const aussen = vi.fn()
    render(<Feld freitext start="3101" aussen={aussen} />)
    fireEvent.change(feld(), { target: { value: '' } })
    fireEvent.keyDown(feld(), { key: 'Tab' })
    expect(aussen.mock.calls).toEqual([['']])
  })
})

describe('Auswahlliste ohne Filter', () => {
  it('Knopf öffnet mit Leertaste, Buchstaben springen, Leertaste übernimmt', () => {
    const aussen = vi.fn()
    render(<Feld eintraege={FORMEN} start="P" aussen={aussen} />)
    expect(feld().tagName).toBe('BUTTON')
    fireEvent.keyDown(feld(), { key: ' ' })
    expect(aktiv()).toBe('P')
    fireEvent.keyDown(feld(), { key: 'r' })
    expect(aktiv()).toBe('R')
    fireEvent.keyDown(feld(), { key: ' ' })
    expect(aussen).toHaveBeenCalledWith('R')
    expect(feld().textContent).toBe('Rohr')
  })

  it('gesperrt und ungültig wie jedes Feld', () => {
    render(<fieldset disabled><Feld eintraege={FORMEN} aria-invalid /></fieldset>)
    expect(feld().matches(':disabled')).toBe(true)
    expect(feld().getAttribute('aria-invalid')).toBe('true')
    fireEvent.click(feld())
    expect(optionen()).toEqual([])
  })

  it('Gruppen als role=group mit Überschrift', () => {
    render(<Feld eintraege={[{ wert: 'a', text: 'Alu', gruppe: 'Metall' }, { wert: 's', text: 'Stahl', gruppe: 'Metall' }, { wert: 'p', text: 'PE', gruppe: 'Kunststoff' }]} />)
    fireEvent.click(feld())
    expect(screen.getByRole('group', { name: 'Metall' }).querySelectorAll('[role="option"]')).toHaveLength(2)
    expect(screen.getByRole('group', { name: 'Kunststoff' })).toBeTruthy()
  })
})

describe('Menueknopf', () => {
  const eintraege = [
    { wert: 'plan', text: 'Plandrehen', kuerzel: 'PD', gruppe: 'Drehen' },
    { wert: 'laengs', text: 'Längsdrehen', kuerzel: 'LD', gruppe: 'Drehen' },
    { wert: 'bohren', text: 'Bohren', kuerzel: 'BO', gruppe: 'Bohren' },
  ]
  const fokus = () => document.activeElement?.getAttribute('data-wert')

  it('Fokus im Menü, Kürzel springt, Klick führt aus und gibt den Fokus zurück, Esc schließt nur das Menü', () => {
    const onWahl = vi.fn()
    const taste = vi.fn()
    render(<div onKeyDown={(e) => taste(e.key)}><Menueknopf text="Element hinzufügen" taste="Einfg" eintraege={eintraege} onWahl={onWahl} /></div>)
    const knopf = screen.getByRole('button', { name: 'Element hinzufügen' })
    fireEvent.click(knopf)
    expect(fokus()).toBe('plan')
    fireEvent.keyDown(screen.getByRole('menuitem', { name: /Plandrehen/ }), { key: 'b' })
    expect(fokus()).toBe('bohren')
    fireEvent.keyDown(screen.getByRole('menuitem', { name: /Bohren/ }), { key: 'Escape' })
    expect(screen.queryByRole('menu')).toBeNull()
    expect(document.activeElement).toBe(knopf)
    expect(taste).not.toHaveBeenCalledWith('Escape')
    fireEvent.click(knopf)
    fireEvent.click(screen.getByRole('menuitem', { name: /Längsdrehen/ }))
    expect(onWahl).toHaveBeenCalledExactlyOnceWith('laengs')
    expect(document.activeElement).toBe(knopf)
  })
})

describe('Rechnungen', () => {
  it('filtereEintraege sucht auch in versteckten Begriffen', () => {
    expect(filtereEintraege([{ wert: 'PA6', text: 'PA6', suche: 'Handelsname' }, { wert: 'POM', text: 'POM' }], 'handelsname').map((e) => e.wert)).toEqual(['PA6'])
  })

  it('naechsterEintrag und gruppiere', () => {
    expect(naechsterEintrag(FORMEN, 1, 1)).toBe(2)
    expect(naechsterEintrag(FORMEN, 1, -1)).toBe(0)
    expect(naechsterEintrag([{ wert: 'x', text: 'x', gesperrt: true }], 0, 1)).toBe(-1)
    expect(gruppiere([{ gruppe: 'a' }, { gruppe: 'a' }, {}, { gruppe: 'a' }]).map((g) => [g.gruppe, g.start, g.eintraege.length])).toEqual([['a', 0, 2], [undefined, 2, 1], ['a', 3, 1]])
  })

  it('klappenlage: unter dem Feld, am unteren Rand darüber, nie aus dem Fenster', () => {
    const fenster = { width: 1280, height: 800 }
    expect(klappenlage({ left: 100, top: 100, bottom: 128, width: 64 }, { width: 460, height: 300 }, fenster)).toEqual({ left: 100, top: 130, bottom: null, maxHeight: 380 })
    expect(klappenlage({ left: 1200, top: 700, bottom: 728, width: 64 }, { width: 460, height: 300 }, fenster)).toEqual({ left: 1280 - 460 - 8, top: null, bottom: 102, maxHeight: 380 })
    // Schmales Handy: volle Breite mit Rand, Höhe auf den Platz begrenzt.
    expect(klappenlage({ left: 20, top: 300, bottom: 330, width: 200 }, { width: 460, height: 900 }, { width: 360, height: 640 })).toEqual({ left: 8, top: 332, bottom: null, maxHeight: 300 })
  })
})

// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { testIch } from '../testdaten/ich'
import { Befehlsfeld } from './Befehlsfeld'

const onEnter = vi.fn()
const onOpen = vi.fn()
const RECHTE = ['kalkulation.schnittwerte.sehen', 'kalkulation.verschnitt.rechnen', 'kalkulation.anfrage.sehen', 'kalkulation.anfrage.aendern', 'pruefmittel.pruefmittel.sehen']
const ich = testIch(RECHTE)

function Probe() {
  const [wert, setWert] = useState('')
  return <Befehlsfeld ich={ich} wert={wert} fehler={undefined} onWert={setWert} onEnter={() => onEnter(wert)} onOpen={onOpen} />
}
const feld = () => screen.getByRole('combobox', { name: 'Transaktionscode' })
const tippe = (value: string) => fireEvent.change(feld(), { target: { value } })
const taste = (key: string) => fireEvent.keyDown(feld(), { key })
const liste = () => screen.queryAllByRole('option').map((o) => o.textContent)
const gewaehlt = () => screen.queryAllByRole('option', { selected: true }).map((o) => o.textContent)

beforeEach(() => { onEnter.mockClear(); onOpen.mockClear(); render(<Probe />) })
afterEach(() => cleanup())

describe('Befehlsfeld', () => {
  it('zeigt Funktionen nach Namen, Pfeil und Enter öffnen; das Feld nennt den gewählten Eintrag', () => {
    tippe('schn')
    expect(liste()).toEqual(['KA11Schnittwerte', 'KA31Verschnittplan'])
    expect(gewaehlt()).toEqual([])
    taste('ArrowDown'); taste('ArrowDown')
    expect(gewaehlt()).toEqual(['KA31Verschnittplan'])
    expect(document.getElementById(feld().getAttribute('aria-activedescendant') ?? '')?.textContent).toBe('KA31Verschnittplan')
    taste('Enter')
    expect(onOpen).toHaveBeenCalledExactlyOnceWith({ page: 'verschnittplan' })
    expect(onEnter).not.toHaveBeenCalled()
    expect(liste()).toEqual([])
  })

  it('Enter ohne Pfeil geht immer den alten Weg, auch bei offener Liste und mit der Maus darüber', () => {
    for (const eingabe of ['schn', 'KA22', 'PM-00001', '50000005', '/nKA22', 'VA05 Halteplatte']) {
      tippe(eingabe)
      const erster = screen.queryAllByRole('option')[0]
      if (erster) { fireEvent.pointerEnter(erster); fireEvent.mouseOver(erster) }
      taste('Enter')
      expect(onEnter).toHaveBeenLastCalledWith(eingabe)
      expect(liste()).toEqual([])
    }
    expect(onOpen).not.toHaveBeenCalled()
  })

  it('ein Scan nach einer Wahl mit dem Pfeil gilt trotzdem', () => {
    tippe('pr'); taste('ArrowDown')
    tippe('PM-00001'); taste('Enter')
    expect(onEnter).toHaveBeenCalledExactlyOnceWith('PM-00001')
    expect(onOpen).not.toHaveBeenCalled()
  })

  it('↑ über den ersten hinaus führt zurück ins Feld; Esc schließt, die Eingabe bleibt', () => {
    tippe('schn'); taste('ArrowDown'); taste('ArrowUp')
    expect(gewaehlt()).toEqual([])
    taste('ArrowUp')
    expect(gewaehlt()).toEqual(['KA31Verschnittplan'])
    taste('Escape')
    expect(liste()).toEqual([])
    expect((feld() as HTMLInputElement).value).toBe('schn')
    taste('Enter')
    expect(onEnter).toHaveBeenCalledExactlyOnceWith('schn')
  })

  it('die Fußzeile sagt, was Enter jetzt tut, Vorleser hören dasselbe', () => {
    const fuss = () => document.querySelector('.tw-klappe-fuss')?.textContent ?? ''
    const ansage = () => screen.getByRole('status').textContent
    tippe('schn')
    expect(fuss()).toContain('Enter sucht „schn“ als Nummer')
    expect(ansage()).toBe('2 Funktionen, mit Pfeil nach unten wählen. Enter sucht „schn“ als Nummer.')
    taste('ArrowDown')
    expect(fuss()).toContain('Enter öffnet KA11')
    taste('ArrowUp')
    expect(fuss()).toContain('Enter sucht „schn“ als Nummer')
    // Erst mit dem letzten Zeichen ist es ein Kürzel.
    tippe('ka2')
    expect(fuss()).toContain('Enter sucht „ka2“ als Nummer')
    tippe('ka22')
    expect(fuss()).toContain('Enter öffnet KA22')
    expect(ansage()).toBe('1 Funktion, mit Pfeil nach unten wählen. Enter öffnet KA22.')
    tippe('50000005')
    expect(ansage()).toBe('')
  })

  it('nach Esc holt ein Pfeil die Liste zurück, sonst müsste man neu tippen', () => {
    tippe('schn'); taste('Escape')
    taste('ArrowDown')
    expect(liste()).toHaveLength(2)
    expect(gewaehlt()).toEqual(['KA11Schnittwerte'])
  })

  it('Klick öffnet; nach dem Verlassen des Feldes ist die Liste zu', () => {
    tippe('anfrage')
    expect(liste()).toEqual(['KA22Anfragen', 'KA21Anfrage anlegen'])
    fireEvent.click(screen.getByRole('option', { name: /KA21/ }))
    expect(onOpen).toHaveBeenCalledExactlyOnceWith({ page: 'anfrage-anlegen' })
    tippe('schn')
    fireEvent.blur(feld())
    expect(liste()).toEqual([])
  })
})

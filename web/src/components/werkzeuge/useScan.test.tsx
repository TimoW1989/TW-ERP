// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useEffect, useRef, useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { Auswahlliste } from '../Auswahlliste'
import { scancode, scannertext, scannummer, useScan, useUmlenken } from './useScan'

afterEach(cleanup)
const gebucht = vi.fn()
function Seite({ onNummer }: { onNummer: (n: string) => void }) {
  const [text, setText] = useState('Hallo')
  useScan(onNummer)
  return <form onSubmit={(e) => { e.preventDefault(); gebucht() }}><input aria-label="Bemerkung" value={text} onChange={(e) => setText(e.target.value)} /><button type="submit">Buchen</button></form>
}
/** Tippt wie ein Scanner: jedes Zeichen ein Anschlag, das Feld bekommt es, am Ende Enter. */
function scanne(ziel: HTMLElement, code: string) {
  for (const z of code) {
    fireEvent.keyDown(ziel, { key: z })
    if (ziel instanceof HTMLInputElement) fireEvent.change(ziel, { target: { value: ziel.value + z } })
  }
  return fireEvent.keyDown(ziel, { key: 'Enter' })
}

describe('Fachetikett scannen', () => {
  it('nur der Code am Ende zählt, getippte Nummern nicht', () => {
    expect([scannummer('WKWK-000001'), scannummer('abcwkwk-000012'), scannummer('WK-000001'), scannummer('WKWK-000001x'), scannummer('FA4000001-01')]).toEqual(['WK-000001', 'WK-000012', null, null, null])
  })
  it('Werkstattseiten: Halter, Fach und Auftragskarte, ganz am Ende', () => {
    expect([scancode('WHH-00003'), scancode('125WHH-00003'), scancode('WKWK-000001'), scancode('fa4000003-02'), scancode('H-00003'), scancode('CH26-000013'), scancode('WHAT')]).toEqual(['WHH-00003', 'WHH-00003', 'WKWK-000001', 'FA4000003-02', null, null, null])
  })
  it('Scanner mit englischer Belegung: „ß“ vor einer Ziffer ist der Bindestrich', () => {
    expect([scancode('WHHß00003'), scancode('FA4000003ß02'), scannummer('WKWKß000001'), scannertext('Maß groß')]).toEqual(['WHH-00003', 'FA4000003-02', 'WK-000001', 'Maß groß'])
  })
  it('in ein Textfeld gescannt: der Text bleibt, wie er war, und das Enter bucht nichts', () => {
    const onNummer = vi.fn()
    render(<Seite onNummer={onNummer} />)
    const feld = screen.getByLabelText<HTMLInputElement>('Bemerkung')
    expect(scanne(feld, 'WKWK-000001')).toBe(false)
    expect(onNummer.mock.calls).toEqual([['WK-000001']])
    expect(feld.value).toBe('Hallo')
    expect(gebucht).not.toHaveBeenCalled()
  })
  it('auf einem Knopf gescannt löst ihn nicht aus; gewöhnliches Enter bleibt', () => {
    const onNummer = vi.fn()
    render(<Seite onNummer={onNummer} />)
    const knopf = screen.getByRole('button', { name: 'Buchen' })
    expect(scanne(knopf, 'WKWK-000002')).toBe(false)
    expect(onNummer).toHaveBeenCalledWith('WK-000002')
    expect(scanne(screen.getByLabelText('Bemerkung'), 'WK-000001')).toBe(true)
    expect(onNummer).toHaveBeenCalledTimes(1)
  })
})

describe('Der erste Scan öffnet eine andere Seite, der zweite läuft schon', () => {
  const Wechsel = ({ onNummer }: { onNummer: (n: string) => void }) => {
    const [seite, setSeite] = useState('leer')
    useUmschalten(setSeite)
    return <Seite key={seite} onNummer={(n) => { onNummer(`${seite}: ${n}`) }} />
  }
  let schalte: (seite: string) => void = () => undefined
  const useUmschalten = (setSeite: (s: string) => void) => { useEffect(() => { schalte = setSeite }, [setSeite]) }

  it.each([0, 1, 5, 10])('nach %i Zeichen gewechselt: Der Code kommt ganz an, und kein Feld behält etwas davon', (davor) => {
    const onNummer = vi.fn()
    render(<Wechsel onNummer={onNummer} />)
    const code = 'WKWK-000002'
    const tippe = (teil: string) => { const feld = screen.getByLabelText<HTMLInputElement>('Bemerkung'); for (const z of teil) { fireEvent.keyDown(feld, { key: z }); fireEvent.change(feld, { target: { value: feld.value + z } }) } }
    tippe(code.slice(0, davor))
    act(() => schalte('WK-000001'))
    tippe(code.slice(davor))
    fireEvent.keyDown(screen.getByLabelText('Bemerkung'), { key: 'Enter' })
    expect(onNummer.mock.calls).toEqual([['WK-000001: WK-000002']])
    expect(screen.getByLabelText<HTMLInputElement>('Bemerkung').value).toBe('Hallo')
  })
})

describe('Scan neben einer Auswahlliste', () => {
  function Werkstatt() {
    const [platz, setPlatz] = useState('2101')
    const feld = useRef<HTMLInputElement>(null)
    useUmlenken(() => feld.current)
    return <><input ref={feld} aria-label="Scanfeld" /><Auswahlliste id="platz" wirktSofort aria-label="Arbeitsplatz" value={platz} onChange={(e) => setPlatz(e.target.value)} eintraege={[{ wert: '2101', text: '2101 Drehen' }, { wert: '3101', text: '3101 Fräsen' }]} /></>
  }
  const liste = () => screen.getByRole('combobox')
  it('steht der Fokus auf der geschlossenen Liste, landet der Code im Scanfeld und die Liste bleibt zu', () => {
    render(<Werkstatt />)
    liste().focus()
    fireEvent.keyDown(liste(), { key: 'F' })
    expect(document.activeElement).toBe(screen.getByLabelText('Scanfeld'))
    expect(liste().getAttribute('aria-expanded')).toBe('false')
  })
  it('in der offenen Liste springt Tippen weiter zum Eintrag', () => {
    render(<Werkstatt />)
    liste().focus()
    fireEvent.keyDown(liste(), { key: 'ArrowDown' })
    fireEvent.keyDown(liste(), { key: '3' })
    expect(document.activeElement).toBe(liste())
    fireEvent.keyDown(liste(), { key: 'Enter' })
    expect(liste().textContent).toContain('3101')
  })
})

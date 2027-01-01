// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterAll, afterEach, expect, it, vi } from 'vitest'
import { Messsitzung } from '../../lib/messprotokoll'
import type { Pruefmittel, Vorgangsausgabe } from '../../lib/pruefmittel'
import { gruppiereZahlenfelder } from '../../lib/zahlenfeld'
import { mitRechten } from '../../testdaten/ich'
import { Messkarte } from './Messkarte'

const ab = gruppiereZahlenfelder()
afterEach(() => { cleanup(); localStorage.clear() })
afterAll(ab)

const ausgabe = (version: number, ist: number | null): Vorgangsausgabe => ({
  pruefmittel: 'PM-00003', bezeichnung: 'Stahlmaßstab', seriennummer: null,
  vorgang: { nummer: 'KV-2027-00009', version, status: 'InArbeit', art: 'Regel', pruefer: 'A', rueckwirkung: null, bemerkung: null, einheit: 'mm', mitProtokoll: true },
  protokoll: {
    regel: 'Einfach', messunsicherheit: null, temperatur: null, temperaturVon: null, temperaturBis: null, feuchte: null, feuchteBis: null, justiert: false, entscheidungsgrund: null, normale: [], gefordert: [], hinterlassen: null, hinweise: [], fehlt: [], vorgefunden: null,
    punkte: [{ nr: 1, text: null, soll: 1314, grenze: 0.5, vorgefunden: ist === null ? null : { ist, abweichung: 0.1, auslastung: 20, urteil: 'Bestanden', pruefen: false }, hinterlassen: null }],
  },
} as unknown as Vorgangsausgabe)

it('Messwert ab 1000: Das Feld setzt keinen Tausenderpunkt, der Wert geht hinaus', async () => {
  const werte: unknown[] = []
  const sitzung = new Messsitzung(ausgabe(1, null), 1, (_, e) => { werte.push((e as { werte: unknown }).werte); return Promise.resolve(ausgabe(2, 1314.1)) })
  render(<>{mitRechten([], <Messkarte p={{ nummer: 'PM-00003', bezeichnung: 'Stahlmaßstab', einheit: 'mm', aufloesung: 0.1, weg: 'Intern', vorgaenge: [] } as unknown as Pruefmittel} sitzung={sitzung} zumScan={vi.fn()} />)}</>)
  const feld = screen.getByLabelText<HTMLInputElement>(/Messpunkt 1/, { selector: 'input' })
  feld.focus()
  fireEvent.change(feld, { target: { value: '1314,1' } })
  feld.blur()
  await waitFor(() => expect(werte).toEqual([[{ nr: 1, vorgefunden: 1314.1, hinterlassen: null }]]))
  expect(feld.value).toBe('1314,1')
  expect(await screen.findByText('alles gesichert')).toBeTruthy()
})

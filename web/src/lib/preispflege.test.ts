import { describe, expect, it } from 'vitest'
import { neueStufe } from './preise'
import { aenderungText, belegziel, einlesehindernis, stufenAus, type Einlesevorschau } from './preispflege'

describe('Stufen einer Vereinbarung', () => {
  it('lassen eine Mindestmenge zu und lesen deutsche Zahlen', () => {
    expect(stufenAus([neueStufe('', '6,10')])).toEqual({ stufen: [{ abMenge: 0, preis: 6.1 }], fehler: {} })
    expect(stufenAus([neueStufe('50', '12,34'), neueStufe('1.000', '11,34')]).stufen).toEqual([{ abMenge: 50, preis: 12.34 }, { abMenge: 1000, preis: 11.34 }])
  })
  it('melden, was fehlt oder mehrdeutig ist, statt still 0 zu senden', () => {
    expect(stufenAus([neueStufe('0', '5'), neueStufe('50', '')]).fehler).toEqual({ stufen: 'Der Preis fehlt.', 'stufe1.preis': 'Der Preis fehlt.' })
    expect(stufenAus([neueStufe('0', '5'), neueStufe('', '4')]).fehler.stufen).toBe('Die Menge der Stufe fehlt.')
    expect(stufenAus([neueStufe('0', '6.80')])).toMatchObject({ stufen: [], fehler: { stufen: expect.any(String) as string } })
  })
})

it('Sammeländerung nennt Richtung, Wert und Einheit', () => {
  expect(aenderungText({ art: 'Prozent', wert: 4, einheit: null })).toBe('+4 %')
  expect(aenderungText({ art: 'Prozent', wert: -2.5, einheit: null })).toBe('−2,5 %')
  expect(aenderungText({ art: 'Betrag', wert: -0.2, einheit: 'KG' })).toBe('−0,20 je kg')
})

it('Der Sprung zum Beleg nutzt die Transaktion des Servers, sonst das Angebot, sonst nichts', () => {
  expect(belegziel({ transaktion: 'VK13 500001', objekt: null })).toEqual({ page: 'preisliste', nummer: '500001', nurAnzeigen: true })
  expect(belegziel({ transaktion: null, objekt: { modul: 'angebot', objektart: 'Angebot', schluessel: '2000001' } })).toEqual({ page: 'angebot', nummer: '2000001', nurAnzeigen: true })
  expect(belegziel({ transaktion: null, objekt: { modul: 'fremd', objektart: 'Auftrag', schluessel: '1' } })).toBeNull()
  expect(belegziel({ transaktion: null, objekt: null })).toBeNull()
})

it('Einlesen geht erst ohne mehrdeutige Zahlen und mit einer Entscheidung zu Fehlerzeilen', () => {
  const zeile = { dateizeilen: [2], text: 'x', artikel: null, basis: 'KG' as const, preismenge: 1, staffel: [], mindestpreis: null, meldungen: [] }
  const v: Einlesevorschau = { spalten: [], gemerkt: false, zeilen: [zeile, zeile], mitFehlern: 1, dateizeilenMitFehlern: 1, anzahlMehrdeutig: 1, mehrdeutig: [], hinweise: [], fehler: null }
  expect(einlesehindernis(v, true)).toContain('Punkt')
  expect(einlesehindernis({ ...v, anzahlMehrdeutig: 0 }, false)).toContain('Eine Zeile hat Fehler')
  expect(einlesehindernis({ ...v, anzahlMehrdeutig: 0 }, true)).toBeNull()
  expect(einlesehindernis({ ...v, anzahlMehrdeutig: 0, mitFehlern: 2 }, true)).toBe('Keine Zeile lässt sich einlesen.')
  expect(einlesehindernis({ ...v, fehler: 'Die Spalte fehlt.' }, true)).toBe('Die Spalte fehlt.')
})

import { describe, expect, it } from 'vitest'
import { SCHON_ENTNOMMEN, ablagevorschlag, bereiche, deute, freiePlaetze, haltercode, lagetext, messwert, orttext, quellvorschlag, resttext, teilangabe, type Halterzeile, type Ruestzeile } from './ruesten'
import type { Bestandszeile, Lagerort } from './werkzeuge'

const H = { kennzeichen: 'H-1', zustand: 'Bereit', rest: 35, standgroessenart: 'Zeit', arbeitsplatz: null, platz: null, ort: 'Wagen 1' } as Halterzeile
const Z = { lage: 'Fehlt', fehlen: 1, bedarf: 30.6, rest: null, standgroessenart: 'Zeit' } as Ruestzeile
const da = (lagerortId: string, zustand: Bestandszeile['zustand'], menge: number): Bestandszeile => ({ lagerortId, lagerort: lagerortId, zustand, menge })

describe('Scancodes', () => {
  it.each([
    ['WHH-00003', { art: 'halter', kennzeichen: 'H-00003' }], ['h-00003', { art: 'halter', kennzeichen: 'H-00003' }], ['WHSK40-17', { art: 'halter', kennzeichen: 'SK40-17' }], ['WHEEL', { art: 'halter', kennzeichen: 'WHEEL' }],
    ['WKWK-000001', { art: 'komponente', nummer: 'WK-000001' }], [' wk-000001 ', { art: 'komponente', nummer: 'WK-000001' }],
    ['FA4000003-02', { art: 'karte', code: 'FA4000003-02' }], ['4000003', { art: 'karte', code: '4000003' }], ['4000003/0010', { art: 'karte', code: '4000003/0010' }],
    ['  ', null],
  ])('%s', (text, ziel) => { expect(deute(text)).toEqual(ziel) })
  it('das Kennzeichen selbst bleibt, wie es ist', () => { expect([haltercode('WH-00003'), haltercode('H-00003')]).toEqual(['WH-00003', 'H-00003']) })
})

describe('Anzeige', () => {
  it('Maße mit drei Stellen, Unbekanntes als Strich', () => { expect([messwert(125.012), messwert(6), messwert(null)]).toEqual(['125,012', '6,000', '–']) })
  it('Reststand wird nie geraten', () => { expect([resttext(H), resttext({ ...H, rest: null }), resttext({ ...H, zustand: 'Verschlissen' })]).toEqual([expect.stringMatching(/^noch 35\smin$/), 'Rest unbekannt', 'verbraucht']) })
  it('Ort', () => { expect([orttext(H), orttext({ ...H, arbeitsplatz: '2101', platz: 4 })]).toEqual(['Wagen 1', '2101, Platz 4']) })
  it('warum eine Zeile noch Arbeit macht', () => {
    const glatt = (z: Partial<Ruestzeile>) => lagetext({ ...Z, ...z }).replace(/\s/g, ' ')
    expect([glatt({}), glatt({ bedarf: null, fehlen: 2 }), glatt({ lage: 'ReichtNicht', fehlen: 3, bedarf: 122.4, rest: 20 }), glatt({ lage: 'Steckt', bedarf: null }), glatt({ lage: 'Steckt' })])
      .toEqual(['eines einsetzen, gebraucht werden 30,6 min', '2 einsetzen', 'noch 3 einsetzen: gebraucht werden 122,4 min, im Magazin sind 20 min', 'im Magazin', 'reicht für 30,6 min'])
    // Ohne Reststand steht nie da, dass es reicht.
    expect([glatt({ lage: 'RestUnbekannt', fehlen: 0 }), glatt({ lage: 'ReichtNicht' })]).toEqual(['gebraucht werden 30,6 min, der Rest im Magazin ist unbekannt', 'noch eines einsetzen: gebraucht werden 30,6 min, der Rest im Magazin ist unbekannt'])
  })
  it('freie Plätze als Bereiche', () => {
    const frei = freiePlaetze({ plaetze: 9, belegt: [{ ...H, platz: 3 }, { ...H, platz: 6 }] })
    expect([frei, bereiche(frei), bereiche([]), bereiche([4])]).toEqual([[1, 2, 4, 5, 7, 8, 9], '1, 2, 4, 5, 7–9', '', '4'])
    expect(freiePlaetze({ plaetze: null, belegt: [] })).toEqual([])
  })
})

describe('Vorbelegung', () => {
  it('Schneiden neu, Halter zuerst gebraucht; nur wo genug liegt', () => {
    const orte = [da('a', 'Neu', 1), da('b', 'Neu', 4), da('c', 'Gebraucht', 2), da('d', 'ZumSchleifen', 9)]
    expect([quellvorschlag(orte, 1, true), quellvorschlag(orte, 2, true), quellvorschlag(orte, 1, false), quellvorschlag(orte, 5, true)]).toEqual(['a|Neu', 'b|Neu', 'c|Gebraucht', ''])
    // Eine gebrauchte Schneide nimmt niemand aus Versehen; ein neues Futter ist in Ordnung.
    expect([quellvorschlag([da('c', 'Gebraucht', 2)], 1, true), quellvorschlag([da('a', 'Neu', 1)], 1, false)]).toEqual(['', 'a|Neu'])
  })
  it('„war schon entnommen“ bucht keinen Platz', () => {
    expect([teilangabe('WK-1', SCHON_ENTNOMMEN), teilangabe('WK-1', 'a|Gebraucht')]).toEqual([{ komponente: 'WK-1', lagerortId: null, zustand: null }, { komponente: 'WK-1', lagerortId: 'a', zustand: 'Gebraucht' }])
  })
  it('Ablage: zuletzt gewählte, sonst der Wagen, nie eine gesperrte', () => {
    const orte = [{ id: 'f', art: 'Fach', gesperrt: false }, { id: 'w0', art: 'Wagen', gesperrt: true }, { id: 'w', art: 'Wagen', gesperrt: false }] as Lagerort[]
    expect([ablagevorschlag(orte, 'f'), ablagevorschlag(orte, 'w0'), ablagevorschlag(orte, ''), ablagevorschlag([], 'f')]).toEqual(['f', 'w', 'w', ''])
  })
})

import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import type { Position, Positionszeile } from './anfragen'
import { angebote, belege, bestaetigt, lageAus, naechstesAngebot, reiheEin, stelleZu, zeileZuDatei, zuPruefen, type Ausleseergebnis, type Feldergebnis, type Feldwert, type Zeichnungsdatei, type Zeichnungsfeld, type Zeilenzusatz } from './zeichnungen'

const STELLE = { seite: 1, x: 0.6, y: 0.9, breite: 0.1, hoehe: 0.02 }
const wert = (w: string, verlaesslichkeit: Feldwert['verlaesslichkeit'] = 'Sicher', hinweis: string | null = null): Feldwert => ({ wert: w, verlaesslichkeit, herkunft: 'Text', fundstelle: STELLE, hinweis })
const NAMEN: Zeichnungsfeld[] = ['Zeichnungsnummer', 'Index', 'Benennung', 'Werkstoff', 'Gewicht', 'Oberflaeche', 'Allgemeintoleranz', 'Massstab']
type Angaben = Partial<Record<Zeichnungsfeld, Feldwert | 'leer' | { weitere: Feldwert[]; vorschlag?: Feldwert }>>
const ergebnis = (a: Angaben, gewichtKg: number | null = null): Ausleseergebnis => ({
  stand: 'Gelesen', meldung: null, seiten: 1, gewichtKg, hinweise: [],
  felder: NAMEN.map((feld): Feldergebnis => {
    const x = a[feld]
    if (x === undefined) return { feld, stand: 'NichtGefunden', vorschlag: null, weitere: [] }
    if (x === 'leer') return { feld, stand: 'LeerAufZeichnung', vorschlag: null, weitere: [] }
    return 'weitere' in x ? { feld, stand: 'Gelesen', vorschlag: x.vorschlag ?? null, weitere: x.weitere } : { feld, stand: 'Gelesen', vorschlag: x, weitere: [] }
  }),
})
const datei = (name: string, e: Ausleseergebnis | null, id = name): Zeichnungsdatei => ({ id, datei: new File(['x'], name), stand: 'fertig', verweis: { id, version: 1 }, ergebnis: e, meldung: e ? null : 'Zu lange.' })
const position = (nr: number, zeichnungsnummer: string, index: string, indexOffen = false) => ({ id: `p${nr}`, position: nr, zeichnungsnummer, index, indexOffen }) as Position
interface Zeile extends Zeilenzusatz { werte: Positionszeile }
const zeile = (werte: Positionszeile, mehr: Partial<Zeile> = {}): Zeile => ({ werte, ...mehr })

describe('Lage je Feld', () => {
  it('sicher belegt vor, wahrscheinlich belegt vor und ist markiert, unsicher steht nur zur Wahl', () => {
    const l = lageAus([datei('a.pdf', ergebnis({ Zeichnungsnummer: wert('Z-1'), Index: wert('B', 'Unsicher', 'schlecht lesbar'), Werkstoff: wert('C45', 'Wahrscheinlich', 'Aus einem Scan gelesen.') }))])
    expect(l.zeichnungsnummer).toMatchObject({ wert: 'Z-1', pruefen: null, angebote: [], fundstelle: STELLE })
    expect(l.werkstoff).toMatchObject({ wert: 'C45', pruefen: 'Aus einem Scan gelesen.' })
    expect(l.index?.wert).toBeNull()
    expect(l.index?.angebote.map((a) => a.wert)).toEqual(['B', 'offen'])
    expect([zuPruefen(l.zeichnungsnummer, 'Z-1'), zuPruefen(l.werkstoff, 'C45'), zuPruefen(l.werkstoff, 'C60'), zuPruefen(l.index, ''), zuPruefen(l.index, 'B')]).toEqual([false, true, false, true, false])
  })
  it('kein unsicherer Wert steht je im Feld', () => {
    const stufe = fc.constantFrom<Feldwert['verlaesslichkeit']>('Sicher', 'Wahrscheinlich', 'Unsicher')
    fc.assert(fc.property(fc.array(fc.tuple(fc.stringMatching(/^[A-Z]{2}-\d{2}$/), stufe), { minLength: 1, maxLength: 3 }), (l) => {
      const lage = lageAus(l.map(([w, s], i) => datei(`${i}.pdf`, ergebnis({ Zeichnungsnummer: wert(w, s) }))))
      const vorbelegt = lage.zeichnungsnummer?.wert
      return vorbelegt === null || l.some(([w, s]) => w === vorbelegt && s !== 'Unsicher')
    }))
  })
  it('leerer Index: „offen“ zuerst, aber nie vorbelegt; nicht gefunden: zuletzt', () => {
    expect(lageAus([datei('a.pdf', ergebnis({ Zeichnungsnummer: wert('Z-1'), Index: 'leer' }))]).index).toMatchObject({ wert: null, angebote: [{ wert: 'offen', hinweis: 'Das Indexfeld der Zeichnung ist leer.' }] })
    expect(lageAus([datei('a.pdf', ergebnis({ Index: { weitere: [wert('C', 'Unsicher')] } }))]).index?.angebote.map((a) => a.wert)).toEqual(['C', 'offen'])
  })
  it('ein Gewicht mit unklarem Komma belegt nicht vor', () => {
    expect(lageAus([datei('a.pdf', ergebnis({ Gewicht: wert('1.250 kg') }))]).gewicht).toMatchObject({ wert: null, angebote: [{ wert: '1.250 kg' }] })
    expect(lageAus([datei('a.pdf', ergebnis({ Gewicht: wert('1,250 kg') }, 1.25))]).gewicht?.wert).toBe('1,250 kg')
  })
  it('nicht gelesen: Dateiname mit Hinweis, eine Position mit dieser Nummer geht vor', () => {
    expect(lageAus([datei('4711-10_A.pdf', null)])).toMatchObject({ zeichnungsnummer: { wert: '4711-10', pruefen: 'Aus dem Dateinamen; die Zeichnung wurde nicht gelesen.' }, index: { wert: 'A' } })
    expect(lageAus([datei('sm88120.pdf', null)], [position(1, 'SM/88-120', 'C')])).toMatchObject({ zeichnungsnummer: { wert: 'SM/88-120' }, index: { wert: 'C' } })
  })
  it('Index aus der vorhandenen Position: beim Modell vorbelegt, bei einer Zeichnung nur angeboten', () => {
    const l = [position(3, 'Z 1', 'B')]
    expect(lageAus([datei('a.stp', ergebnis({ Zeichnungsnummer: wert('Z-1', 'Wahrscheinlich') }))], l).index).toMatchObject({ wert: 'B', pruefen: 'Index der Position 3; im Modell steht keiner.' })
    expect(lageAus([datei('a.pdf', ergebnis({ Zeichnungsnummer: wert('Z-1') }))], l).index).toMatchObject({ wert: null, angebote: [{ wert: 'B' }, { wert: 'offen' }] })
  })
  it('Dateiname nennt eine andere Position als die Zeichnung: vorbelegt bleibt die Zeichnung, aber markiert und mit der Position zur Wahl', () => {
    const l = [position(1, '4711-01', 'B')]
    expect(lageAus([datei('4711-01_B.pdf', ergebnis({ Zeichnungsnummer: wert('Z-9') }))], l).zeichnungsnummer).toMatchObject({ wert: 'Z-9', pruefen: 'Der Dateiname nennt Position 1 (4711-01).', angebote: [{ wert: '4711-01' }] })
    expect(lageAus([datei('4711-01_B.pdf', ergebnis({ Zeichnungsnummer: wert('4711 01') }))], l).zeichnungsnummer).toMatchObject({ pruefen: null, angebote: [] })
    expect(lageAus([datei('4711-01_B.pdf', ergebnis({}))], l).zeichnungsnummer).toMatchObject({ wert: null, angebote: [{ wert: '4711-01', hinweis: 'Position 1 nach dem Dateinamen.' }] })
  })
  it('PDF und STEP: Die Zeichnung geht vor, Widersprüche stehen zur Wahl', () => {
    const l = lageAus([datei('a.stp', ergebnis({ Zeichnungsnummer: wert('MODELL-1', 'Wahrscheinlich') })), datei('a.pdf', ergebnis({ Zeichnungsnummer: wert('Z-1') }))])
    expect(l.zeichnungsnummer).toMatchObject({ wert: 'Z-1', pruefen: null, datei: 'a.pdf', angebote: [{ wert: 'MODELL-1' }] })
  })
})

describe('Angebote', () => {
  const l = lageAus([datei('a.pdf', ergebnis({ Index: { vorschlag: wert('B', 'Wahrscheinlich'), weitere: [wert('8', 'Unsicher'), wert('E', 'Unsicher')] } }))]).index
  it('F4 geht der Reihe nach durch alle Werte und wieder zurück', () => {
    expect(naechstesAngebot(l, 'x')).toBe('B')
    expect(naechstesAngebot(l, 'B')).toBe('8')
    expect(naechstesAngebot(l, '8')).toBe('E')
    expect(naechstesAngebot(l, 'E')).toBe('B')
    expect(naechstesAngebot(undefined, '')).toBeNull()
  })
  it('zeigt, was nicht im Feld steht; „offen“ nur, solange der Index fehlt', () => {
    expect(angebote(l, 'E').map((a) => a.wert)).toEqual(['B', '8'])
    const ohne = lageAus([datei('a.pdf', ergebnis({ Index: 'leer' }))]).index
    expect([angebote(ohne, '').length, angebote(ohne, 'C').length]).toEqual([1, 0])
  })
  it('Fundstelle folgt dem Wert im Feld, sonst dem ersten Angebot', () => {
    const andere = { ...STELLE, x: 0.1 }
    const f = lageAus([datei('a.pdf', ergebnis({ Index: { weitere: [wert('B', 'Unsicher'), { ...wert('C', 'Unsicher'), fundstelle: andere }] } }))]).index
    expect(stelleZu(f, 'c')?.fundstelle).toEqual(andere)
    expect(stelleZu(f, '')?.fundstelle).toEqual(STELLE)
  })
})

describe('Datei zur Zeile', () => {
  const pdf = datei('Buchse.pdf', ergebnis({ Zeichnungsnummer: wert('Z-1'), Index: wert('B') }))
  const mit = (d: Zeichnungsdatei) => belege(zeile({}, { dateien: [d.id] }), [d], [])
  const finde = (d: Zeichnungsdatei, zeilen: Zeile[], dateien: Zeichnungsdatei[]) => zeilen.indexOf(zeileZuDatei(d, zeilen, dateien) as Zeile)

  it('gleiche Nummer und gleicher Index in anderer Schreibweise ist dasselbe Teil, ein anderer Index nicht', () => {
    expect(finde(datei('x.pdf', ergebnis({ Zeichnungsnummer: wert('z 1'), Index: wert('b') })), [mit(pdf)], [pdf])).toBe(0)
    expect(finde(datei('x.pdf', ergebnis({ Zeichnungsnummer: wert('Z-1'), Index: wert('C') })), [mit(pdf)], [pdf])).toBe(-1)
    expect(finde(datei('x.pdf', ergebnis({ Zeichnungsnummer: wert('Z-1') })), [mit(pdf)], [pdf])).toBe(-1)
  })
  it('ein unsicherer Wert führt zwei Zeichnungen nicht zusammen', () => {
    expect(finde(datei('x.pdf', ergebnis({ Zeichnungsnummer: wert('Z-1', 'Unsicher'), Index: wert('B') })), [mit(pdf)], [pdf])).toBe(-1)
  })
  it('das Modell gehört zur Zeichnung mit gleichem Namen oder gleicher Nummer, egal was zuerst kommt', () => {
    const gleichnamig = datei('buchse.stp', ergebnis({}))
    const modell = datei('export.step', ergebnis({ Zeichnungsnummer: wert('Z-1', 'Unsicher') }))
    for (const m of [gleichnamig, modell]) {
      expect(finde(m, [mit(pdf)], [pdf])).toBe(0)
      expect(finde(pdf, [mit(m)], [m])).toBe(0)
    }
  })
  it('zur Zeile aus der Liste des Kunden; ohne Index dort zählt die Nummer', () => {
    expect(finde(pdf, [zeile({ zeichnungsnummer: 'Z-2', index: 'B' }), zeile({ zeichnungsnummer: 'Z-1', index: '' })], [])).toBe(1)
    expect(finde(pdf, [zeile({ zeichnungsnummer: 'Z-1', index: 'A' })], [])).toBe(-1)
  })
  it('füllt nur, was der Benutzer nicht selbst eingetragen hat', () => {
    const z = belege(zeile({ zeichnungsnummer: 'Z-1', index: 'A', bezeichnung: 'Von Hand' }, { dateien: ['Buchse.pdf'], eigene: ['bezeichnung'] }), [pdf], [])
    expect(z.werte).toMatchObject({ zeichnungsnummer: 'Z-1', index: 'B', bezeichnung: 'Von Hand' })
  })
  it('neue Zeilen stehen in der Reihenfolge der Dateien', () => {
    const alle = ['a', 'b', 'c'].map((n) => datei(n, null))
    const [a, b, c] = alle.map((d) => zeile({}, { dateien: [d.id] })) as [Zeile, Zeile, Zeile]
    expect(reiheEin(reiheEin([c], a, alle), b, alle)).toEqual([a, b, c])
    expect(reiheEin([zeile({ zeichnungsnummer: 'Liste' })], a, alle)[1]).toBe(a)
  })
})

it('gelernt wird, was auf der Zeichnung stehen kann', () => expect(bestaetigt({ zeichnungsnummer: ' Z-1 ', index: 'offen', werkstoff: '', gewicht: '1 kg', menge: '5' })).toEqual({ Zeichnungsnummer: 'Z-1', Gewicht: '1 kg' }))

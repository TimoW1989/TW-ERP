import { describe, expect, it } from 'vitest'
import type { Detailkopf, Elementtypinfo } from './api'
import { detailFormularAus, detailFormularZu, elementAusEingabe, elementeFuerBaustein, fuegeEin, kopiereElement, neueAufspannung, neuesElement, verschiebe } from './detailFormular'

const vorgabe: Detailkopf = { werkstoffgruppe: 'P', schneidstoff: 'HM', ausgangsdurchmesserMm: null, verteilzeitProzent: 10, grundruestzeitMin: 30, ruestzeitJeWerkzeugMin: 5, nebenzeitJeSchnittS: 2 }
const typen: Elementtypinfo[] = [{
  typ: 'laengsdrehen', kuerzel: 'LD', bezeichnung: 'Längsdrehen/Absatz', technologie: 'Drehen',
  parameter: [{ name: 'dBis', bezeichnung: 'Ø bis', einheit: 'mm', typ: 'Zahl', standard: null, min: 0.01, max: 5000, optional: false, hinweis: null, gruppe: 'Geometrie' }],
}]

describe('Detailformular', () => {
  it('beginnt leer mit einer Aufspannung ohne Werkstückwechsel (Pflichtangabe)', () => {
    const f = detailFormularAus(null, vorgabe)
    expect(f.aufspannungen).toHaveLength(1)
    expect(f.aufspannungen[0]).toMatchObject({ bezeichnung: 'Aufspannung 1', wechsel: '', elemente: [] })
    expect(f.kopf).toMatchObject({ verteilzeit: '10', grundruesten: '30', jeSchnitt: '2', ausgangsdurchmesser: '' })
    expect(neueAufspannung(2).bezeichnung).toBe('Aufspannung 2 (umspannen)')
  })

  it('wandelt deutsche Zahlen um, leer bleibt null (Standard des Typs)', () => {
    const f = detailFormularAus(null, vorgabe)
    const a = f.aufspannungen[0]!
    a.wechsel = '20'
    a.elemente.push({ ...neuesElement('laengsdrehen'), bezeichnung: ' Absatz ', werte: { dBis: '24,5', laenge: '' } })
    f.kopf.ausgangsdurchmesser = '40'
    const { detail, fehler } = detailFormularZu(f, typen)
    expect(fehler).toEqual({})
    expect(detail?.kopf.ausgangsdurchmesserMm).toBe(40)
    expect(detail?.aufspannungen[0]).toMatchObject({ werkstueckwechselS: 20, ruestzeitMin: 0 })
    expect(detail?.aufspannungen[0]?.elemente[0]).toEqual({ typ: 'laengsdrehen', bezeichnung: 'Absatz', werkzeug: null, werte: { dBis: 24.5, laenge: null } })
  })

  it('meldet Texte, die keine Zahl sind, am Feld und rechnet dann nicht', () => {
    const f = detailFormularAus(null, vorgabe)
    const e = { ...neuesElement('laengsdrehen'), werte: { dBis: 'abc' } }
    f.aufspannungen[0]!.elemente.push(e)
    const { detail, fehler } = detailFormularZu(f, typen)
    expect(detail).toBeNull()
    expect(fehler[`e-${e.key}-dBis`]).toBe('Ø bis: keine Zahl.')
  })

  it('liest ein gespeichertes Detail wieder ein', () => {
    const f = detailFormularAus({ kopf: { ...vorgabe, ausgangsdurchmesserMm: 25 }, aufspannungen: [{ bezeichnung: 'Futter', werkstueckwechselS: 20.5, ruestzeitMin: 0, elemente: [{ typ: 'laengsdrehen', bezeichnung: null, werkzeug: null, werte: { dBis: 12, x: null } }] }] }, vorgabe)
    expect(f.kopf.ausgangsdurchmesser).toBe('25')
    expect(f.aufspannungen[0]).toMatchObject({ bezeichnung: 'Futter', wechsel: '20,5' })
    expect(f.aufspannungen[0]?.elemente[0]?.werte).toEqual({ dBis: '12' })
  })

  it('verschiebt, kopiert und fügt nach dem gewählten Element ein', () => {
    const [a, b, c] = [neuesElement('a'), neuesElement('b'), neuesElement('c')]
    expect(verschiebe([a, b, c], 2, -1).map((x) => x.typ)).toEqual(['a', 'c', 'b'])
    expect(verschiebe([a, b, c], 0, -1).map((x) => x.typ)).toEqual(['a', 'b', 'c'])
    const kopie = kopiereElement({ ...a, werte: { d: '8' } })
    expect(kopie.key).not.toBe(a.key)
    expect(fuegeEin([a, b], a.key, [c]).map((x) => x.typ)).toEqual(['a', 'c', 'b'])
    expect(fuegeEin([a, b], null, [c]).map((x) => x.typ)).toEqual(['a', 'b', 'c'])
  })

  it('macht aus markierten Elementen einen Baustein und zurück', () => {
    const e = elementAusEingabe({ typ: 'laengsdrehen', bezeichnung: 'Zapfen', werkzeug: null, werte: { dBis: 12 } })
    expect(elementeFuerBaustein([e], typen)).toEqual([{ typ: 'laengsdrehen', bezeichnung: 'Zapfen', werkzeug: null, werte: { dBis: 12 } }])
    expect(elementeFuerBaustein([{ ...e, werte: { dBis: 'x' } }], typen)).toBeNull()
  })
})

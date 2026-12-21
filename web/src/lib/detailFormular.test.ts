import { describe, expect, it } from 'vitest'
import type { Detailkopf, Elementtypinfo } from './api'
import { detailFormularAus, detailFormularZu, elementAusEingabe, elementeFuerBaustein, fuegeEin, kopiereElement, neueAufspannung, neuesElement, verschiebe } from './detailFormular'

const vorgabe: Detailkopf = { werkstoffgruppe: 'P2', schneidstoff: 'HM', ausgangsdurchmesserMm: null, verteilzeitProzent: null, grundruestzeitMin: null, ruestzeitJeWerkzeugMin: null, nebenzeitJeSchnittS: null }
const typen: Elementtypinfo[] = [{
  typ: 'laengsdrehen', kuerzel: 'LD', bezeichnung: 'Längsdrehen/Absatz', technologie: 'Drehen',
  parameter: [{ name: 'dBis', bezeichnung: 'Ø bis', einheit: 'mm', typ: 'Zahl', standard: null, min: 0.01, max: 5000, optional: false, hinweis: null, gruppe: 'Geometrie' }],
}]

describe('Detailformular', () => {
  it('beginnt leer mit einer Aufspannung ohne Werkstückwechsel (Pflichtangabe)', () => {
    const f = detailFormularAus(null, vorgabe)
    expect(f.aufspannungen).toHaveLength(1)
    expect(f.aufspannungen[0]).toMatchObject({ bezeichnung: 'Aufspannung 1', wechsel: '', elemente: [] })
    // Leere Kopfzeiten = Vorgabe des Arbeitsplatzes bzw. Standard (Platzhalter in der Maske)
    expect(f.kopf).toMatchObject({ verteilzeit: '', grundruesten: '', jeSchnitt: '', ausgangsdurchmesser: '' })
    expect(f.schnittwertstand).toBeNull()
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
    expect(detail?.kopf).toMatchObject({ ausgangsdurchmesserMm: 40, verteilzeitProzent: null, nebenzeitJeSchnittS: null })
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

  it('behält den Schnittwertstand vom Übernehmen, bis neu gerechnet wird', () => {
    const stand = [{ werkstoffgruppe: 'P2', bearbeitung: 'schruppen', schneidstoff: 'HM', vcMMin: 250, fMmU: 0.3, apMm: 2.5, fzMm: null, zaehne: null, aeProzent: null, herkunft: 'Firma', hinweis: null }]
    const f = detailFormularAus({ kopf: { ...vorgabe, verteilzeitProzent: 12 }, aufspannungen: [], schnittwertstand: stand }, vorgabe)
    expect(f.kopf.verteilzeit).toBe('12')
    expect(detailFormularZu(f, typen).detail?.schnittwertstand).toEqual(stand)
    expect(detailFormularZu({ ...f, schnittwertstand: null }, typen).detail?.schnittwertstand).toBeNull()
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

import { describe, expect, it } from 'vitest'
import { drehen, leererKopf } from '../testdaten/technologien'
import type { Detailauftrag } from './api'
import { detailFormularAus, detailFormularZu, elementAusEingabe, elementeFuerBaustein, fuegeEin, kopiereElement, neueAufspannung, neuesElement, technologielage, verschiebe } from './detailFormular'

const auftrag = (teil: Partial<Detailauftrag>): Detailauftrag => ({ technologie: 'drehen', regelwerk: 2, kopf: leererKopf, aufspannungen: [], schnittwertstand: null, richtwertstand: null, ...teil })

describe('Detailformular', () => {
  it('beginnt leer: nichts im Kopf vorbelegt, eine Aufspannung ohne Werkstückwechsel (Pflichtangabe)', () => {
    const f = detailFormularAus(null, drehen)
    expect(f.kopf.auswahl).toEqual({})
    expect(f.kopf.werte).toEqual({})
    // Leere Kopfzeiten = Vorgabe des Arbeitsplatzes bzw. Standard (Platzhalter in der Maske)
    expect(Object.values(f.kopf.zeiten)).toEqual(['', '', '', ''])
    expect(f.aufspannungen).toHaveLength(1)
    expect(f.aufspannungen[0]).toMatchObject({ bezeichnung: 'Aufspannung 1', wechsel: '', elemente: [] })
    expect([f.schnittwertstand, f.richtwertstand]).toEqual([null, null])
    expect(neueAufspannung(2, { bezeichnung: 'Zyklus', weitere: 'weiterer' }).bezeichnung).toBe('Zyklus 2 (weiterer)')
  })

  it('wandelt deutsche Zahlen um, leer bleibt null (Standard des Typs), Technologie und Regelwerk stehen dabei', () => {
    const f = detailFormularAus(null, drehen)
    const a = f.aufspannungen[0]!
    a.wechsel = '20'
    a.elemente.push({ ...neuesElement('laengsdrehen'), bezeichnung: ' Absatz ', werte: { dBis: '24,5', laenge: '' } })
    f.kopf.werte.ausgangsdurchmesserMm = '40'
    f.kopf.auswahl.schneidstoff = 'HM'
    f.kopf.auswahl.werkstoffgruppe = ''
    f.kopf.zeiten.verteilzeitProzent = '12,5'
    const { detail, fehler } = detailFormularZu(f, drehen)
    expect(fehler).toEqual({})
    expect(detail).toMatchObject({ technologie: 'drehen', regelwerk: 2 })
    expect(detail?.kopf).toEqual({ werte: { ausgangsdurchmesserMm: 40 }, auswahl: { schneidstoff: 'HM', werkstoffgruppe: null }, verteilzeitProzent: 12.5, grundruestzeitMin: null, ruestzeitJeWerkzeugMin: null, nebenzeitJeSchnittS: null })
    expect(detail?.aufspannungen[0]).toMatchObject({ werkstueckwechselS: 20, ruestzeitMin: 0 })
    expect(detail?.aufspannungen[0]?.elemente[0]).toEqual({ typ: 'laengsdrehen', bezeichnung: 'Absatz', werkzeug: null, werte: { dBis: 24.5, laenge: null } })
  })

  it('meldet Texte, die keine Zahl sind, am Feld und rechnet dann nicht', () => {
    const f = detailFormularAus(null, drehen)
    const e = { ...neuesElement('laengsdrehen'), werte: { dBis: 'abc' } }
    f.aufspannungen[0]!.elemente.push(e)
    f.kopf.werte.ausgangsdurchmesserMm = 'x'
    f.kopf.zeiten.grundruestzeitMin = 'y'
    const { detail, fehler } = detailFormularZu(f, drehen)
    expect(detail).toBeNull()
    expect(fehler).toEqual({ [`e-${e.key}-dBis`]: 'Ø bis: keine Zahl.', 'kopf-ausgangsdurchmesserMm': 'Ausgangs-Ø: keine Zahl.', 'kopf-grundruestzeitMin': 'Grundrüsten: keine Zahl.' })
  })

  it('behält Schnitt- und Richtwertstand vom Übernehmen, bis neu gerechnet wird', () => {
    const stand = [{ werkstoffgruppe: 'P2', bearbeitung: 'schruppen', schneidstoff: 'HM', vcMMin: 250, fMmU: 0.3, apMm: 2.5, fzMm: null, zaehne: null, aeProzent: null, herkunft: 'Firma', hinweis: null }]
    const richt = [{ technologie: 'drehen', tabelle: 't', schluessel: ['a'], werte: { x: 1 }, herkunft: 'Firma', hinweis: null }]
    const f = detailFormularAus(auftrag({ kopf: { ...leererKopf, verteilzeitProzent: 12 }, schnittwertstand: stand, richtwertstand: richt }), drehen)
    expect(f.kopf.zeiten.verteilzeitProzent).toBe('12')
    expect(detailFormularZu(f, drehen).detail).toMatchObject({ schnittwertstand: stand, richtwertstand: richt })
    expect(detailFormularZu({ ...f, schnittwertstand: null }, drehen).detail?.schnittwertstand).toBeNull()
  })

  it('liest ein gespeichertes Detail wieder ein', () => {
    const f = detailFormularAus(auftrag({
      kopf: { ...leererKopf, werte: { ausgangsdurchmesserMm: 25 }, auswahl: { werkstoffgruppe: 'P2', schneidstoff: null } },
      aufspannungen: [{ bezeichnung: 'Futter', werkstueckwechselS: 20.5, ruestzeitMin: 0, elemente: [{ typ: 'laengsdrehen', bezeichnung: null, werkzeug: null, werte: { dBis: 12, x: null } }] }],
    }), drehen)
    expect(f.kopf).toMatchObject({ werte: { ausgangsdurchmesserMm: '25' }, auswahl: { werkstoffgruppe: 'P2', schneidstoff: '' } })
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
    expect(elementeFuerBaustein([e], drehen.elementtypen)).toEqual([{ typ: 'laengsdrehen', bezeichnung: 'Zapfen', werkzeug: null, werte: { dBis: 12 } }])
    expect(elementeFuerBaustein([{ ...e, werte: { dBis: 'x' } }], drehen.elementtypen)).toBeNull()
  })
})

describe('Technologie am Arbeitsgang', () => {
  const alle = ['drehen', 'fraesen', 'lasern']
  it('ohne Arbeitsplatz oder ohne Technologie daran: erst wählen, nichts vorgeschlagen', () => {
    expect(technologielage(null, [], alle)).toEqual({ start: null, wahl: alle, passtNicht: false })
  })
  it('eine Technologie steht fest, bei mehreren ist die Haupttechnologie vorgeschlagen', () => {
    expect(technologielage(null, ['drehen'], alle)).toEqual({ start: 'drehen', wahl: [], passtNicht: false })
    expect(technologielage(null, ['fraesen', 'drehen'], alle)).toEqual({ start: 'fraesen', wahl: ['fraesen', 'drehen'], passtNicht: false })
  })
  it('ein gespeichertes Detail behält seine Technologie, auch wenn sie nicht mehr zum Arbeitsplatz passt', () => {
    expect(technologielage({ technologie: 'drehen' }, ['fraesen', 'drehen'], alle)).toEqual({ start: 'drehen', wahl: ['fraesen', 'drehen'], passtNicht: false })
    expect(technologielage({ technologie: 'drehen' }, ['lasern'], alle)).toEqual({ start: 'drehen', wahl: ['drehen', 'lasern'], passtNicht: true })
    expect(technologielage({ technologie: 'drehen' }, [], alle)).toMatchObject({ start: 'drehen', passtNicht: false })
  })
})

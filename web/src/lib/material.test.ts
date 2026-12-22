import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import {
  artikelformularAus,
  artikelformularZuEingabe,
  artikelUrl,
  bezeichnungsvorschlag,
  brueckeText,
  listenbruecke,
  dimensionText,
  indexText,
  einheitenauswahl,
  leeresArtikelformular,
  masskurz,
  werkstoffeZu,
  werkstoffformularAus,
  werkstoffformularZuEingabe,
  zahlText,
  type Artikel,
  type ArtikelStamm,
  type Form,
  type Werkstoff,
} from './material'
import { parseNumber } from './format'

const platte: Form = {
  form: 'Platte', bezeichnung: 'Platte', basiseinheit: 'KG', formel: 'kg/m² = d · ρ', brauchtDichte: true,
  felder: [{ feld: 'mass1', bezeichnung: 'Dicke d', pflicht: true }, { feld: 'laenge', bezeichnung: 'L', pflicht: false }, { feld: 'breite', bezeichnung: 'B', pflicht: false }],
}

describe('Zahlen', () => {
  it('zahlText ohne Tausenderpunkt, ohne überflüssige Nullen', () => {
    expect(zahlText(2.81)).toBe('2,81')
    expect(zahlText(20)).toBe('20')
    expect(zahlText(3050)).toBe('3050')
    expect(zahlText(null)).toBe('')
  })
  it('zahlText und parseNumber sind zueinander umkehrbar (bis 4 Stellen)', () => {
    fc.assert(fc.property(fc.integer({ min: 0, max: 99_999_999 }), fc.integer({ min: 0, max: 4 }), (ganz, stellen) => {
      const n = ganz / 10 ** stellen
      expect(parseNumber(zahlText(n))).toBeCloseTo(n, 6)
    }))
  })
})

describe('Werkstoffformular', () => {
  const w: Werkstoff = {
    id: '1', nummer: 'EN AW-7075', bezeichnung: 'EN AW-AlZn5,5MgCu', kurzname: null, art: 'Aluminium', dichteGcm3: 2.81, zerspanungsgruppe: 'N1',
    zerspanungsgruppeBezeichnung: 'Aluminium', norm: 'EN 573-3', werkstoffnummer: '3.4365', gesperrt: false, anzahlArtikel: 0, version: 1, geaendertAm: '2026-12-21T00:00:00Z',
  }
  it('Hin und zurück ergibt dieselben Werte', () => {
    const { eingabe, fehler } = werkstoffformularZuEingabe(werkstoffformularAus(w), false, 1)
    expect(fehler).toEqual({})
    expect(eingabe).toMatchObject({ nummer: 'EN AW-7075', dichteGcm3: 2.81, zerspanungsgruppe: 'N1', kurzname: null, art: 'Aluminium', version: 1 })
  })
  it('unlesbare Dichte ist ein Feldfehler, leere ist null (Server meldet Pflicht)', () => {
    expect(werkstoffformularZuEingabe({ ...werkstoffformularAus(w), dichteGcm3: '2,8x' }, false, 0).fehler.dichteGcm3).toContain('Zahl')
    expect(werkstoffformularZuEingabe({ ...werkstoffformularAus(w), dichteGcm3: '' }, false, 0).eingabe.dichteGcm3).toBeNull()
  })
})

describe('Artikelformular', () => {
  it('Platte 20 mm 2000 × 1000: Maße der Form, leere Werte als null', () => {
    const f = { ...leeresArtikelformular(), nummer: ' 900100 ', bezeichnung: 'Platte', werkstoff: 'EN AW-7075', mass1: '20', laenge: '2000', breite: '1000', mass2: '5', lagereinheit: 'STK', verkaufseinheit: 'M2' }
    const { eingabe, fehler } = artikelformularZuEingabe(f, platte, false, 0)
    expect(fehler).toEqual({})
    expect(eingabe).toMatchObject({ nummer: '900100', zeichnungsteil: false, zeichnungsnummer: null, zeichnungsindex: null, mass1: 20, mass2: null, laenge: 2000, breite: 1000, dichteGcm3: null, chargenpflichtig: null, einkaufseinheit: null, verkaufseinheit: 'M2', einheiten: [] })
  })
  it('Brücken von Hand: leere Zeilen entfallen, halbe Zeilen sind Fehler mit Index', () => {
    const f = { ...leeresArtikelformular(), einheiten: [{ einheit: 'SACK', zaehler: '1', nenner: '25' }, { einheit: '', zaehler: '', nenner: '' }, { einheit: 'GBOX', zaehler: '1', nenner: '' }] }
    const { eingabe, fehler } = artikelformularZuEingabe(f, undefined, false, 0)
    expect(eingabe.einheiten).toEqual([{ einheit: 'SACK', zaehler: 1, nenner: 25 }])
    expect(Object.keys(fehler)).toEqual(['einheiten[2]'])
  })
  it('Chargenpflicht: Standard, ja, nein', () => {
    const e = (c: '' | 'ja' | 'nein') => artikelformularZuEingabe({ ...leeresArtikelformular(), chargenpflicht: c }, platte, false, 0).eingabe.chargenpflichtig
    expect([e(''), e('ja'), e('nein')]).toEqual([null, true, false])
  })
  it('vom Server gelesen: nur die Brücken von Hand kommen ins Formular', () => {
    const a = {
      nummer: '100005', bezeichnung: 'Platte', art: 'Halbzeug', werkstoff: 'PE1000', form: 'Platte', mass1: 20, mass2: null, mass3: null, laenge: 3050, breite: 1250,
      dichteGcm3: null, farbe: 'natur', sorte: null, rezyklat: 'Neuware', chargenpflichtig: true, basiseinheit: 'KG', lagereinheit: 'STK', einkaufseinheit: null, verkaufseinheit: 'M2',
      einheiten: [
        { einheit: 'STK', anzeige: 'Stk', zaehler: 1, nenner: 70.9125, herkunft: 'Berechnet', einsInBasis: 70.9125, basisInEinheit: 0.014, rechenweg: null },
        { einheit: 'PLATTE', anzeige: 'PLATTE', zaehler: 1, nenner: 70.9125, herkunft: 'Manuell', einsInBasis: 70.9125, basisInEinheit: 0.014, rechenweg: null },
      ],
    } as unknown as Artikel
    const f = artikelformularAus(a)
    expect(f.einheiten).toEqual([{ einheit: 'PLATTE', zaehler: '1', nenner: '70,9125' }])
    expect([f.mass1, f.laenge, f.chargenpflicht]).toEqual(['20', '3050', 'ja'])
  })
})

describe('Zeichnungsindex', () => {
  it('aktueller Index mit Zahl weiterer freigegebener', () => {
    expect(indexText({ zeichnungsindex: 'B', weitereFreigegebene: 1 })).toBe('B (+1 freigegeben)')
    expect(indexText({ zeichnungsindex: 'A', weitereFreigegebene: 0 })).toBe('A')
    expect(indexText({ zeichnungsindex: null, weitereFreigegebene: 0 })).toBe('')
  })
  it('Zeichnung geht in die Eingabe', () => {
    const a = { ...leeresArtikelformular(), zeichnungsteil: true, zeichnungsnummer: 'Z-1', zeichnungsindex: 'B' }
    expect(artikelformularZuEingabe(a, undefined, false, 0).eingabe).toMatchObject({ zeichnungsteil: true, zeichnungsnummer: 'Z-1', zeichnungsindex: 'B' })
  })
})

describe('Maße und Bezeichnungsvorschlag', () => {
  const m = (form: string, x: Partial<Record<'mass1' | 'mass2' | 'mass3' | 'laenge' | 'breite', string>>) =>
    masskurz(form, { mass1: '', mass2: '', mass3: '', laenge: '', breite: '', ...x })
  it.each([
    ['StangeRund', { mass1: '40', laenge: '6000' }, 'Ø 40, L 6000'],
    ['Rohr', { mass1: '60,3', mass2: '5' }, 'Ø 60,3 × 5'],
    ['Flach', { mass1: '50', mass2: '10' }, '50 × 10'],
    ['StangeVierkant', { mass1: '30' }, '30 × 30'],
    ['Platte', { mass1: '20', laenge: '2000', breite: '1000' }, '20 mm, 2000 × 1000'],
    ['Blech', { mass1: '3' }, '3 mm'],
    ['Granulat', { mass1: '3' }, ''],
    ['Rohr', { mass1: '60' }, ''],
  ])('%s %o → %s', (form, x, erwartet) => {
    expect(m(form, x)).toBe(erwartet)
  })
  it('Vorschlag aus Form, Werkstoff, Maßen und Farbe', () => {
    const f = { ...leeresArtikelformular(), mass1: '20', laenge: '2000', breite: '1000', farbe: 'natur' }
    expect(bezeichnungsvorschlag('Platte', 'EN AW-7075', f)).toBe('Platte EN AW-7075 20 mm, 2000 × 1000 natur')
    expect(bezeichnungsvorschlag(undefined, '', { ...leeresArtikelformular(), form: 'Granulat' })).toBe('')
    expect(bezeichnungsvorschlag('Teil', 'POM-C', { ...leeresArtikelformular(), form: 'Teil' })).toBe('')
  })
})

describe('Einheiten', () => {
  const stamm: ArtikelStamm = {
    arten: [], rezyklat: [], formen: [],
    einheiten: {
      feste: [{ kennung: 'KG', anzeige: 'kg', dimension: 'Masse', faktor: 1000, kleinste: 'g', nachkommastellen: 3 }, { kennung: 'M2', anzeige: 'm²', dimension: 'Flaeche', faktor: 1_000_000, kleinste: 'mm²', nachkommastellen: 3 }],
      eigene: [{ kennung: 'SACK', bezeichnung: 'Sack', gesperrt: false }, { kennung: 'ALT', bezeichnung: 'Alt', gesperrt: true }],
    },
  }
  it('gesperrte Zähleinheiten nur, wenn schon gewählt', () => {
    expect(einheitenauswahl(stamm).map((e) => e.kennung)).toEqual(['KG', 'M2', 'SACK'])
    expect(einheitenauswahl(stamm, ['ALT']).map((e) => e.kennung)).toEqual(['KG', 'M2', 'SACK', 'ALT'])
    expect(einheitenauswahl(stamm)[1]?.text).toBe('m² (Fläche)')
  })
  it('Text der Brücke und Dimension', () => {
    expect(brueckeText({ anzeige: 'Stk', einsInBasis: 70.9125 }, 'kg')).toBe('1 Stk = 70,9125 kg')
    const kg = { einheit: 'KG', anzeige: 'kg', zaehler: 0.0324, nenner: 1, herkunft: 'Manuell' as const, einsInBasis: 30.864198, basisInEinheit: 0.0324, rechenweg: null }
    expect(listenbruecke({ lagereinheit: 'STK', einheiten: [kg] }, 'Stk')).toBe('1 Stk = 0,0324 kg')
    expect(listenbruecke({ lagereinheit: 'STK', einheiten: [] }, 'Stk')).toBe('–')
    expect(dimensionText('Laenge')).toBe('Länge')
  })
  it('Werkstoff über Nummer oder Kurznamen, mehrdeutig alle Treffer, gesperrte nur ohne freien', () => {
    const w = (nummer: string, bezeichnung: string, kurzname: string | null, gesperrt = false) => ({ nummer, bezeichnung, kurzname, werkstoffnummer: nummer, gesperrt }) as Werkstoff
    const liste = [w('1.0503', 'C45', 'Vergütungsstahl'), w('1.1191', 'C45E', 'C45'), w('PE1000', 'PE-UHMW', 'PE 1000'), w('ALT', 'Alt', 'PE 1000', true), w('1.0', 'Gesperrt', null, true)]
    const nummern = (s: string) => werkstoffeZu(liste, s).map((x) => x.nummer)
    expect(nummern(' 1.0503 ')).toEqual(['1.0503'])
    expect(nummern('c45')).toEqual(['1.0503', '1.1191'])
    expect(nummern('c45e')).toEqual(['1.1191'])
    expect(nummern('pe 1000')).toEqual(['PE1000'])
    expect(nummern('gesperrt')).toEqual(['1.0'])
    expect([nummern(''), nummern('C4')]).toEqual([[], []])
  })
  it('Filter der Artikelliste in der Adresse', () => {
    expect(artikelUrl({})).toBe('/api/material/artikel')
    expect(artikelUrl({ suche: ' Platte ', werkstoff: 'EN AW-6082', form: 'Platte' })).toBe('/api/material/artikel?suche=Platte&werkstoff=EN+AW-6082&form=Platte')
  })
})

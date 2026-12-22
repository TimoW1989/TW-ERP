import { describe, expect, it } from 'vitest'
import { filterChargen } from '../pages/ChargenlistePage'
import {
  chargenformularAus,
  chargenformularAusEltern,
  chargenformularZuEingabe,
  chargenUrl,
  kgText,
  leeresChargenformular,
  prozentText,
  restText,
  type Charge,
  type ChargeKurz,
} from './chargen'

const kurz = (x: Partial<ChargeKurz>): ChargeKurz => ({
  id: '1', nummer: '26-000001', artikel: '10000001', artikelBezeichnung: 'Granulat PE 1000 natur', artikelRezyklat: 'Neuware', artikelIndex: null,
  stufe: 'Zukauf', stufeText: 'Zukauf', herkunft: 'Zugang', menge: 500, einheit: 'KG', einheitAnzeige: 'kg', masseKg: 500, rezyklatAnteilProzent: 0,
  status: 'Frei', entstandenAm: '2026-11-02', schmelze: null, anzahlEltern: 0, anzahlKinder: 3,
  werkstoff: 'PE1000', werkstoffBezeichnung: 'PE-UHMW (PE 1000)', lieferantenCharge: null, verwendetKg: 0, nichtVerwendetKg: 500, nichtVerwendeteMenge: 500, ...x,
})

const charge = (x: Partial<Charge>): Charge => ({
  ...kurz({}),
  artikelSorte: 'REIN', chargenpflichtig: true, zeichnungsteil: false, laengeMm: null, breiteMm: null, dickeMm: null,
  masseHerkunft: 'Umrechnung', masseRechenweg: '500 kg', rezyklatEingabe: null,
  rezyklatweg: { art: 'Kennzeichen', zeilen: [], summeMasseKg: 0, summeRezyklatKg: 0, anteilProzent: 0, text: '' },
  haltbarBis: null, lieferant: 'Kunststoffhandel (Demo)', lieferantenCharge: 'G-4711', sperrgrund: null, herkunftsbeleg: null,
  eltern: [], kinder: [], verwendetKg: 0, hinweise: [], gesperrteVorfahren: [], zeugnisse: [], version: 3, geaendertAm: '2026-12-21T10:00:00Z', ...x,
})

describe('Anzeige', () => {
  it('Prozent und Masse deutsch, ohne überflüssige Nullen', () => {
    expect(prozentText(20)).toBe('20\u00A0%')
    expect(prozentText(12.345)).toBe('12,35\u00A0%')
    expect(kgText(27.9)).toBe('27,9\u00A0kg')
    expect(kgText(1141.825)).toBe('1.141,825\u00A0kg')
    expect(restText({ nichtVerwendetKg: 291.005753, nichtVerwendeteMenge: 29.5, einheit: 'M', einheitAnzeige: 'm' })).toBe('29,5\u00A0m (291,006\u00A0kg)')
    expect(restText({ nichtVerwendetKg: 40, nichtVerwendeteMenge: 40, einheit: 'KG', einheitAnzeige: 'kg' })).toBe('40\u00A0kg')
  })

  it('Listen-URL nur mit gesetzten Filtern', () => {
    expect(chargenUrl({})).toBe('/api/material/chargen')
    expect(chargenUrl({ suche: ' 26-0 ', stufe: '', status: 'Gesperrt' })).toBe('/api/material/chargen?suche=26-0&status=Gesperrt')
  })

  it('Liste filtert nach Suche, Stufe und Status', () => {
    const liste = [kurz({}), kurz({ id: '2', nummer: '26-000013', artikel: '20000001', artikelBezeichnung: 'Rundstahl Ø 40 C45', schmelze: 'S-26-04417', werkstoff: '1.0503', werkstoffBezeichnung: 'C45' }), kurz({ id: '3', nummer: '26-000005', stufe: 'Platte', status: 'Gesperrt' })]
    expect(filterChargen(liste, 's-26', '', '').map((c) => c.nummer)).toEqual(['26-000013'])
    for (const suche of ['rundstahl 40', 'Ø40', 'rund c45', '1.0503', 'c45 s-26']) expect(filterChargen(liste, suche, '', '').map((c) => c.nummer)).toEqual(['26-000013'])
    expect(filterChargen(liste, '', 'Platte', '').map((c) => c.nummer)).toEqual(['26-000005'])
    expect(filterChargen(liste, '', '', 'Frei')).toHaveLength(2)
  })
})

describe('Chargenformular', () => {
  it('leeres Formular ist Zukauf, frei, heute', () => {
    const f = leeresChargenformular('2026-12-21')
    expect([f.stufe, f.status, f.entstandenAm, f.eltern]).toEqual(['Zukauf', 'Frei', '2026-12-21', []])
  })

  it('Eingabe mit deutschen Zahlen, leere Bezugszeilen fallen weg, Masse leer = berechnet', () => {
    const f = { ...leeresChargenformular('2026-12-21'), nummer: '', artikel: '30000003', stufe: 'Pressung', menge: '2', einheit: 'STK',
      eltern: [{ charge: '26-000001', art: 'Einsatz' as const, menge: '113,46', einheit: 'KG', masseKg: '', grund: ' Messdifferenz ' }, { charge: ' ', art: 'Einsatz' as const, menge: '', einheit: 'KG', masseKg: '', grund: '' }] }
    const { eingabe, fehler } = chargenformularZuEingabe(f, 0)
    expect(fehler).toEqual({})
    expect(eingabe.nummer).toBeNull()
    expect(eingabe.eltern).toEqual([{ charge: '26-000001', art: 'Einsatz', menge: 113.46, einheit: 'KG', masseKg: null, ueberbuchungsgrund: 'Messdifferenz' }])
    expect([eingabe.masseKg, eingabe.rezyklatAnteilProzent, eingabe.sperrgrund]).toEqual([null, null, null])
  })

  it('Pflichtfelder, Zahlen, Anteil 0–100 und Sperrgrund', () => {
    const f = { ...leeresChargenformular(''), menge: '0', laengeMm: 'abc', rezyklatAnteilProzent: '101', status: 'Gesperrt' as const,
      eltern: [{ charge: '', art: 'Teilung' as const, menge: '1', einheit: 'STK', masseKg: '-1', grund: '' }] }
    const { fehler } = chargenformularZuEingabe(f, 0)
    expect(Object.keys(fehler).sort()).toEqual(['artikel', 'einheit', 'eltern[0].charge', 'eltern[0].masseKg', 'laengeMm', 'menge', 'rezyklatAnteilProzent', 'sperrgrund'])
    expect(chargenformularZuEingabe({ ...leeresChargenformular(''), rezyklatAnteilProzent: 'x' }, 0).fehler.rezyklatAnteilProzent).toBeDefined()
  })

  it('aus gespeicherter Charge: berechnete Masse bleibt leer, eingegebene steht im Feld', () => {
    expect(chargenformularAus(charge({})).masseKg).toBe('')
    expect(chargenformularAus(charge({ masseHerkunft: 'Eingegeben', masseKg: 3.5 })).masseKg).toBe('3,5')
    expect(chargenformularAus(charge({ rezyklatEingabe: 12.5 })).rezyklatAnteilProzent).toBe('12,5')
  })

  it('Folgecharge aus Platte: Zuschnitt mit Teilung über den nicht verwendeten Rest', () => {
    const f = chargenformularAusEltern(charge({ nummer: '26-000004', stufe: 'Platte', artikel: '30000003', menge: 3, nichtVerwendeteMenge: 1, einheit: 'STK' }), '2026-12-21')
    expect([f.stufe, f.artikel, f.nummer]).toEqual(['Zuschnitt', '30000003', ''])
    expect(f.eltern).toEqual([{ charge: '26-000004', art: 'Teilung', menge: '1', einheit: 'STK', masseKg: '', grund: '' }])
    // Nichts übrig (oder überbucht): keine Menge vorschlagen.
    expect(chargenformularAusEltern(charge({ nichtVerwendeteMenge: -2 }), '').eltern[0]?.menge).toBe('')
    expect(chargenformularAusEltern(charge({ stufe: 'Zukauf' }), '').eltern[0]?.art).toBe('Einsatz')
  })
})

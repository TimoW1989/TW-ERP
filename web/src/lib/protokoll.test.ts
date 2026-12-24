import { describe, expect, it } from 'vitest'
import { ANGEBOTSPROTOKOLL, feldname, protokollwert, protokollzeilen } from './protokoll'

/** Zwischen Zahl und Einheit steht ein geschütztes Leerzeichen. */
const nb = (t: string) => t.replace(/(?<=\d) (?=[%€a-zA-Z])/g, '\u00A0')
const namen = { zeilen: { '100': { text: 'Vertriebsgemeinkosten', einheit: '%' }, '120': { text: 'Gewinn', einheit: '%' }, '125': { text: 'Verpackung', einheit: '€' } }, ids: { 'a-1': 'BLE · Blech' } }

describe('Änderungsprotokoll: Bezeichnungen und Einheiten', () => {
  it.each([
    ['Losgroesse', 'Losgröße'],
    ['Preiseinheit', 'Preis je'],
    ['Material.EinzelkostenJeStueck', 'Material je Stück'],
    ['Arbeitsgang 0010.RuestzeitMin', 'Arbeitsgang 0010 · Rüstzeit tr'],
    ['Arbeitsgang 0010.VerbrauchJeStueckEuro', 'Arbeitsgang 0010 · Verbrauch'],
    ['Einmalkosten Fräser 3.5 mm.BetragEuro', 'Einmalkosten Fräser 3.5 mm · Betrag'],
    ['Zuschlaege.GewinnProzent', 'Zuschläge · Gewinn %'],
    ['MaschinenstundensatzEuro', 'Maschinenstundensatz'],
    ['Zeile 120.SatzProzent', 'Zeile 120 Gewinn · Satz'],
    ['Zeile 77.SatzProzent', 'Zeile 77 · Satz'],
  ])('%s → %s', (feld, text) => expect(feldname(feld, namen)).toBe(text))

  it.each([
    ['AusschussProzent', '2.5', '2,5 %'],
    ['Arbeitsgang 0010.StueckzeitMin', '0.62', '0,62 min'],
    ['Losgroesse', '1500', '1.500 Stk'],
    ['LohnstundensatzEuro', '35', '35 €/h'],
    ['Arbeitsgang 0050.FremdBasis', 'JeKg', 'je kg'],
    ['Zeile 40.Kostenarten', 'RuestenLohn,LaufenLohn', 'Rüsten Lohn, Laufen Lohn'],
    ['Zeile 80.Basis', '10,20', '10 + 20'],
    ['Zeile 80.Rolle', 'Keine', 'keine'],
    ['Status', 'Abgeloest', 'Abgelöst'],
    ['GueltigAb', '2026-12-22', '22.12.2026'],
    ['GruppeId', 'a-1', 'BLE · Blech'],
    ['Kostenstelle', '3200', '3200'],
    ['x', '', '–'],
  ])('%s: %s → %s', (feld, wert, text) => expect(protokollwert({ feld, alt: 'vorher', neu: wert }, 'neu', namen)).toBe(nb(text)))

  it('Angebot: Beträge mit Cent und die Wörter der Seite', () => {
    const feld = (name: string, wert: string) => protokollwert({ feld: name, alt: null, neu: wert }, 'neu', ANGEBOTSPROTOKOLL)
    expect(feld('Mengenzeile 10/10.Ausgangspreis', '186.2')).toBe(nb('186,20 €'))
    expect(feld('Netto', '1862')).toBe(nb('1.862,00 €'))
    expect(feld('Status', 'TeilweiseAngenommen')).toBe('teilweise bestellt')
    expect(feld('Status', 'Freigegeben')).toBe('ausgegeben')
    expect(feld('Freigabe', 'Abgelehnt')).toBe('zurückgegeben')
    expect(protokollwert({ feld: 'Status', alt: null, neu: 'Freigegeben' }, 'neu')).not.toBe('ausgegeben')
  })

  it('übersteuerte Sätze je Schemazeile, nur geänderte', () => {
    const f = { feld: 'Saetze', alt: '[{"zeile":"100","wert":7}]', neu: '[{"zeile":"120","wert":13.5},{"zeile":"100","wert":7},{"zeile":"125","wert":2}]' }
    expect(protokollzeilen(f, namen)).toEqual([
      { feld: 'Zeile 120 Gewinn', alt: 'aus dem Schema', neu: nb('13,5 %') },
      { feld: 'Zeile 125 Verpackung', alt: 'aus dem Schema', neu: nb('2 €') },
    ])
    expect(protokollzeilen({ ...f, neu: '[]' })).toEqual([{ feld: 'Zeile 100', alt: nb('7 %'), neu: 'aus dem Schema' }])
    expect(protokollzeilen({ feld: 'Saetze', alt: null, neu: 'kaputt' })).toEqual([{ feld: 'Sätze', alt: '–', neu: 'kaputt' }])
  })

  it('ohne Wert: „geändert“; leere Felder neuer Kindzeilen aus alten Einträgen entfallen', () => {
    expect(protokollzeilen({ feld: 'Energiebedarf Strom.LeistungBetrieb', alt: null, neu: null })).toEqual([])
    expect(protokollzeilen({ feld: 'Arbeitsgang 0010.Detail', alt: null, neu: null })).toEqual([{ feld: 'Arbeitsgang 0010 · Detailkalkulation', alt: '', neu: 'geändert' }])
    expect(protokollzeilen({ feld: 'Schnappschuss', alt: null, neu: null })).toEqual([{ feld: 'Ergebnis', alt: '', neu: 'neu gerechnet' }])
  })
})

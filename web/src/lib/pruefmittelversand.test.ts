import { describe, expect, it } from 'vitest'
import { kalibrierungZuEingabe, laborkalibrierung, type Pruefmittel } from './pruefmittel'
import { ausgabenUrl, brauchtZeugnis, kostenZuEingabe, sendungenUrl, werHat, zeugnisvorschlag, type Position } from './pruefmittelversand'

const AB = [{ pruefmittel: 'PM-00003', seriennummer: 'HX-4711' }, { pruefmittel: 'PM-00030', seriennummer: '47110' }, { pruefmittel: 'PM-00005', seriennummer: '12' }, { pruefmittel: 'PM-00006', seriennummer: null }]

describe('Zeugnis zuordnen: Vorschlag aus dem Dateinamen', () => {
  it.each([
    ['Zeugnis PM-00003.pdf', 'PM-00003', 'Nummer'],
    ['zeugnis_pm00030_2027.pdf', 'PM-00030', 'Nummer ohne Strich und klein geschrieben'],
    ['Kalibrierschein hx 4711 vom 05.01.pdf', 'PM-00003', 'Seriennummer mit Leerzeichen statt Strich'],
    ['SN47110.pdf', 'PM-00030', 'Seriennummer, die ähnlich in einer anderen steckt'],
    ['PM-00003 und PM-00005.pdf', '', 'zwei Prüfmittel: kein Vorschlag'],
    ['12 Zeugnisse.pdf', '', 'eine Seriennummer mit zwei Zeichen zählt nicht'],
    ['scan.pdf', '', 'nichts erkannt'],
  ])('%s → „%s“ (%s)', (datei, erwartet) => { expect(zeugnisvorschlag(datei, AB)).toBe(erwartet) })

  it('die Endung zählt nicht mit', () => { expect(zeugnisvorschlag('scan.4711', [{ pruefmittel: 'PM-00001', seriennummer: '4711' }])).toBe('') })
})

describe('Kosten', () => {
  it('Beträge mit Komma, leer ist kein Betrag, Text ist ein Fehler', () => {
    expect(kostenZuEingabe({ 'PM-00001': '1.234,50', 'PM-00002': ' ' })).toEqual({ positionen: [{ pruefmittel: 'PM-00001', kostenEuro: 1234.5 }, { pruefmittel: 'PM-00002', kostenEuro: null }], fehler: {} })
    expect(Object.keys(kostenZuEingabe({ 'PM-00001': 'zwölf' }).fehler)).toEqual(['PM-00001'])
  })
})

describe('Sendung', () => {
  it('ein Zeugnis fehlt, solange nichts eingetragen und das Prüfmittel nicht verloren oder storniert ist', () => {
    const p = (stand: Position['stand'], kalibrierung: string | null) => ({ stand, kalibrierung }) as Position
    expect([p('Unterwegs', null), p('Zurueck', null), p('Zurueck', 'KV-2027-00001'), p('NichtZurueck', null), p('Storniert', null), p('Vorgesehen', null)].map(brauchtZeugnis)).toEqual([true, true, false, false, false, false])
  })
  it('die Laborkalibrierung bringt Labor, Weg und Kosten mit, das Datum steht erst im Zeugnis', () => {
    const p = { artVorschlag: 'Regel', weg: 'Intern', pruefer: 'Prüfer A', labor: 'Altes Labor' } as unknown as Pruefmittel
    const f = laborkalibrierung(p, { nummer: 'PS-2027-00001', labor: 'Labor B' }, 'ExternAkkreditiert', 82.5)
    expect(f).toMatchObject({ weg: 'ExternAkkreditiert', pruefer: 'Labor B', datum: '', kostenEuro: '82,5', sendung: 'PS-2027-00001' })
    expect(kalibrierungZuEingabe(f, 3, true).eingabe).toMatchObject({ sendung: 'PS-2027-00001', kostenEuro: 82.5, datum: null })
    // Doch im Haus gemessen: Dann gehört sie nicht zur Sendung.
    expect(kalibrierungZuEingabe({ ...f, weg: 'Intern' }, 3, true).eingabe).toMatchObject({ sendung: null })
  })
  it('Adressen lassen Vorgaben weg', () => {
    expect(sendungenUrl({ suche: '', alle: false, seite: 1 })).toBe('/api/pruefmittel/sendungen')
    expect(sendungenUrl({ alle: true, seite: 2 })).toBe('/api/pruefmittel/sendungen?alle=true&seite=2')
    expect(ausgabenUrl({ nummern: ['PM-00001'] })).toBe('/api/pruefmittel/ausgaben?nummern=PM-00001')
  })
  it('wer es hat, mit und ohne Platz', () => { expect([werHat({ an: 'A. Muster', arbeitsplatz: '2101' }), werHat({ an: 'A. Muster', arbeitsplatz: null })]).toEqual(['A. Muster an Platz 2101', 'A. Muster']) })
})

import { describe, expect, it } from 'vitest'
import { alsFirmenformular, alsFormular, bankunterschiede, DRUCKFELDER, ibanLesbar, logoVorpruefung, musterUrl, type Bankangaben } from './druck'
import { DOKUMENTART, istBeleg } from './dokumente'
import { feldname } from './protokoll'
import { berechtigungFuer, hrefFor, parseHash, routeForTcode, tcodeFuer } from './router'

describe('Belegvorlagen', () => {
  it('Transaktionscode, Adresse und Recht gehören zusammen', () => {
    const r = routeForTcode('/nOVT1')
    if (!r) throw new Error('OVT1 fehlt')
    expect([hrefFor(r), parseHash('#/belegvorlagen'), tcodeFuer(r), berechtigungFuer(r)]).toEqual(['#/belegvorlagen', r, 'OVT1', 'druck.vorlage.aendern'])
  })

  it('OX02: Transaktionscode, Adresse mit Sprungziel und Recht gehören zusammen', () => {
    const r = routeForTcode('OX02')
    if (!r) throw new Error('OX02 fehlt')
    expect([hrefFor(r), parseHash('#/t/OX02?feld=sitz'), parseHash('#/firmendaten?feld=sitz'), tcodeFuer(r), berechtigungFuer(r)]).toEqual(['#/firmendaten', r, r, 'OX02', 'druck.vorlage.aendern'])
  })

  it('leerer Briefkopf und leere Firmendaten sind leer, nur die Rechtsform ist vorbelegt', () => {
    expect(alsFormular(null)).toEqual({ absenderzeile: '', kopfzeilen: '', zusatz: '', zusatzEn: '' })
    const { rechtsform, vertretung, komplementaerin, ...felder } = alsFirmenformular(null)
    expect([rechtsform, vertretung, new Set(Object.values(komplementaerin)), new Set(Object.values(felder))]).toEqual(['GmbH', [], new Set(['']), new Set([''])])
  })

  it('stellt nur geänderte Angaben einer Bankverbindung alt und neu gegenüber', () => {
    const alt: Bankangaben = { iban: 'DE09000000000000000001', bic: null, bank: 'Musterbank', inhaber: null, waehrung: 'EUR', standard: true, immerNennen: false, gueltigAb: null, gueltigBis: null, belegarten: [] }
    expect(bankunterschiede(alt, { ...alt, iban: 'de09 0000 0000 0000 0000 01', standard: false, belegarten: ['Rechnung'] })).toEqual([])
    expect(bankunterschiede(alt, { ...alt, iban: 'DE79000000000000000002', gueltigAb: '2026-04-01' })).toEqual(['IBAN: DE09 0000 0000 0000 0000 01 → DE79 0000 0000 0000 0000 02', 'Gültig ab: offen → 01.04.2026'])
    expect(ibanLesbar('at611904300234573201')).toBe('AT61 1904 3002 3457 3201')
  })

  it('weist ein unpassendes Logo vor dem Übertragen ab', () => {
    const stamm = { belegarten: [], rechtsformen: [], funktionen: [], platzhalter: [], saetze: [], logo: { maxBytes: 1024 * 1024, maxKante: 2000 } }
    expect(logoVorpruefung({ name: 'logo.svg', size: 10 }, stamm)).toContain('PNG- oder JPEG')
    expect(logoVorpruefung({ name: 'logo.png', size: 0 }, stamm)).toContain('leer')
    expect(logoVorpruefung({ name: 'logo.JPG', size: 1024 * 1024 + 1 }, stamm)).toContain('1 MB')
    expect(logoVorpruefung({ name: 'logo.jpeg', size: 1024 * 1024 }, stamm)).toBeNull()
  })

  it('Adresse des Musters und Feldnamen im Protokoll', () => {
    expect(musterUrl('En', 'Lang')).toBe('/api/druck/muster?sprache=En&umfang=Lang&belegart=Angebot')
    expect(feldname('FussEn2', DRUCKFELDER)).toBe('Seitenfuß englisch, Spalte 2')
    expect(feldname('Vorgabe', DRUCKFELDER)).toBe('Vorgabe')
  })

  it('nur ausgegebene Belege sind unveränderlich', () => {
    expect((Object.keys(DOKUMENTART) as (keyof typeof DOKUMENTART)[]).filter(istBeleg)).toEqual(['Angebot', 'Auftragsbestaetigung', 'Reklamationsbericht'])
  })
})

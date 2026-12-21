import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import type { Detailauftrag, Detailergebnis, Kalkulationsauftrag } from './api'
import {
  agHinweis,
  feldwert,
  formularAusAuftrag,
  formularZuAuftrag,
  leereAgZeile,
  leeresKalkulationsFormular,
  naechsteAgNummer,
  parseStaffel,
  setzeZeit,
  uebernimmDetail,
  setzeSatz,
  stammAus,
  uebernimmStammsatz,
  waehleArbeitsplatz,
} from './kalkulationFormular'
import { parseNumber } from './format'

const stamm = stammAus(
  [
    { nummer: '3101', bezeichnung: 'Laser TruLaser 3030', gruppe: 'BLE', stundensatzEuro: 145, gesperrt: false },
    { nummer: '3201', bezeichnung: 'Kantpresse TruBend 5130', gruppe: 'BLE', stundensatzEuro: 95, gesperrt: false },
  ],
  [{ index: 0, arbeitsgang: '0010', arbeitsplatz: '9001', bekannt: true, bezeichnung: 'Alte Stanze', stammsatzEuro: 60, gesperrt: true, abweichung: false }],
)

const beispiel: Kalkulationsauftrag = {
  bezeichnung: 'Konsole 3 mm',
  losgroesse: 50,
  materialeinzelkostenJeStueck: 4.64,
  materialHinweis: 'S235JR 3 mm',
  arbeitsgaenge: [{ nummer: '0010', bezeichnung: 'Laser', ruestzeitMin: 15, stueckzeitMin: 0.62, stundensatzEuro: 145, arbeitsplatz: '3101', satzUebersteuert: false }],
  sondereinzelkostenFertigungJeLos: 45,
  fremdleistungen: [{ bezeichnung: 'Pulvern', preisJeStueck: 3.99 }],
  zuschlaege: { materialgemeinkostenProzent: 8, fremdleistungszuschlagProzent: 10, verwaltungsgemeinkostenProzent: 9, vertriebsgemeinkostenProzent: 6, gewinnProzent: 12, skontoProzent: 2 },
}

describe('feldwert', () => {
  it.each([[145, '145'], [0.62, '0,62'], [0, '0'], [1234.5, '1.234,5'], [100, '100']])('%d → %s', (n, t) => expect(feldwert(n)).toBe(t))
  it('liest sich mit parseNumber zurück (4 Nachkommastellen)', () => {
    fc.assert(fc.property(fc.integer({ min: 0, max: 10_000_000 }), (z) => {
      const n = z / 10_000
      expect(parseNumber(feldwert(n))).toBeCloseTo(n, 4)
    }))
  })
})

describe('Arbeitsplatz wählen', () => {
  it('belegt Satz und Bezeichnung aus dem Stamm vor, nicht übersteuert', () => {
    const z = waehleArbeitsplatz(leereAgZeile(), '3101', stamm)
    expect(z).toMatchObject({ arbeitsplatz: '3101', bezeichnung: 'Laser TruLaser 3030', satz: '145', uebersteuert: false })
  })
  it('ersetzt die vorbelegte Bezeichnung beim Wechsel, eigene Bezeichnung bleibt', () => {
    const laser = waehleArbeitsplatz(leereAgZeile(), '3101', stamm)
    expect(waehleArbeitsplatz(laser, '3201', stamm).bezeichnung).toBe('Kantpresse TruBend 5130')
    expect(waehleArbeitsplatz({ ...laser, bezeichnung: 'Laser 5 mm' }, '3201', stamm)).toMatchObject({ bezeichnung: 'Laser 5 mm', satz: '95' })
  })
  it('übernimmt bei Teileingabe, unbekannten oder gesperrten Plätzen nur den Text', () => {
    expect(waehleArbeitsplatz(leereAgZeile(), '31', stamm)).toMatchObject({ arbeitsplatz: '31', satz: '' })
    expect(waehleArbeitsplatz(leereAgZeile(), '9001', stamm)).toMatchObject({ arbeitsplatz: '9001', satz: '' })
  })
})

describe('Satz übersteuern und Hinweise', () => {
  const laser = waehleArbeitsplatz(leereAgZeile(), '3101', stamm)
  it('anderer Satz ist übersteuert, gleicher nicht', () => {
    expect(setzeSatz(laser, '130', stamm).uebersteuert).toBe(true)
    expect(setzeSatz(laser, '145,00', stamm).uebersteuert).toBe(false)
    expect(agHinweis(setzeSatz(laser, '130', stamm), stamm)).toEqual({ art: 'uebersteuert', stammsatz: 145 })
  })
  it('nicht übersteuerter, abweichender Satz meldet Stammänderung; Übernahme behebt sie', () => {
    const alt = { ...laser, satz: '140' }
    expect(agHinweis(alt, stamm)).toEqual({ art: 'abweichung', stammsatz: 145 })
    expect(agHinweis(uebernimmStammsatz(alt, stamm), stamm)).toEqual({ art: 'keiner' })
  })
  it('gesperrt, unbekannt, ohne Arbeitsplatz', () => {
    expect(agHinweis({ ...leereAgZeile(), arbeitsplatz: '9001' }, stamm).art).toBe('gesperrt')
    expect(agHinweis({ ...leereAgZeile(), arbeitsplatz: '7777' }, stamm).art).toBe('unbekannt')
    expect(agHinweis({ ...leereAgZeile(), satz: '50' }, stamm).art).toBe('keiner')
  })
})

describe('Formular und Auftrag', () => {
  it('Rundreise Auftrag → Formular → Auftrag', () => {
    expect(formularZuAuftrag(formularAusAuftrag(beispiel)).auftrag).toEqual(beispiel)
  })
  it('leeres Formular nennt die Pflichtfelder', () => {
    const { auftrag, fehler } = formularZuAuftrag(leeresKalkulationsFormular())
    expect(auftrag).toBeNull()
    expect(fehler.bezeichnung).toBe('Bezeichnung fehlt.')
    expect(fehler.losgroesse).toBe('Losgröße fehlt.')
    expect(Object.values(fehler)).toContain('Arbeitsgang 0010: Bezeichnung fehlt.')
  })
  it('Losgröße muss ganzzahlig sein; Zahlen deutsch', () => {
    const f = formularAusAuftrag(beispiel)
    expect(formularZuAuftrag({ ...f, losgroesse: '2,5' }).fehler.losgroesse).toBe('Losgröße muss eine ganze Zahl sein.')
    expect(formularZuAuftrag({ ...f, mek: '1.234,5' }).auftrag?.materialeinzelkostenJeStueck).toBe(1234.5)
    expect(formularZuAuftrag({ ...f, mek: 'abc' }).fehler.mek).toBe('Materialeinzelkosten: keine Zahl.')
  })
  it('ohne Arbeitsplatz entfällt das Kennzeichen übersteuert', () => {
    const f = formularAusAuftrag(beispiel)
    const ag = f.arbeitsgaenge.map((z) => ({ ...z, arbeitsplatz: ' ', uebersteuert: true }))
    expect(formularZuAuftrag({ ...f, arbeitsgaenge: ag }).auftrag?.arbeitsgaenge[0]).toMatchObject({ arbeitsplatz: null, satzUebersteuert: false })
  })
})

describe('Hilfen', () => {
  it('nächste AG-Nummer im Zehnerschritt', () => {
    expect(naechsteAgNummer([])).toBe('0010')
    expect(naechsteAgNummer([{ ...leereAgZeile('0010') }, { ...leereAgZeile('0035') }])).toBe('0040')
  })
  it.each([['50 200 500', [50, 200, 500]], ['500;50, 50', [50, 500]], ['1.000 x 0 -5', [1000]], ['', []]])('Staffel „%s“', (t, n) => expect(parseStaffel(t)).toEqual(n))
})

describe('Detail am Arbeitsgang', () => {
  const ergebnis = { trMin: 50, teMin: 2.53 } as Detailergebnis
  const detail = { kopf: {}, aufspannungen: [] } as unknown as Detailauftrag

  it('übernimmt tr/te aus dem Detail und gibt es mit dem Auftrag weiter', () => {
    const z = uebernimmDetail(leereAgZeile(), detail, ergebnis)
    expect(z).toMatchObject({ tr: '50', te: '2,53', zeitenUebersteuert: false, detail })
    const f = { ...leeresKalkulationsFormular(), bezeichnung: 'Welle', losgroesse: '50', arbeitsgaenge: [{ ...z, bezeichnung: 'Drehen', satz: '88' }] }
    expect(formularZuAuftrag(f).auftrag?.arbeitsgaenge[0]).toMatchObject({ detail, zeitenUebersteuert: false, stueckzeitMin: 2.53 })
  })

  it('markiert von Hand geänderte Zeiten mit Detail als übersteuert, ohne Detail nicht', () => {
    const mit = setzeZeit(uebernimmDetail(leereAgZeile(), detail, ergebnis), 'te', '3')
    expect(mit).toMatchObject({ te: '3', zeitenUebersteuert: true })
    expect(setzeZeit(leereAgZeile(), 'tr', '10').zeitenUebersteuert).toBe(false)
  })
})


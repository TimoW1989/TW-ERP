import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import type { Detailauftrag, Detailergebnis, Kalkulationsauftrag } from './api'
import {
  agHinweis,
  feldwert,
  formularAusAuftrag,
  formularZuAuftrag,
  laufsatz,
  leereAgZeile,
  leereEkZeile,
  leererFremdarbeitsgang,
  leeresKalkulationsFormular,
  setzeEinmalkostenart,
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
    { nummer: '3101', bezeichnung: 'Laser TruLaser 3030', gruppe: 'BLE', maschinenstundensatzEuro: 110, lohnstundensatzEuro: 35, energieGetrennt: false, gesperrt: false },
    { nummer: '3201', bezeichnung: 'Kantpresse TruBend 5130', gruppe: 'BLE', maschinenstundensatzEuro: 58, lohnstundensatzEuro: 37, energieGetrennt: false, gesperrt: false },
    { nummer: '2101', bezeichnung: 'Drehmaschine', gruppe: 'DRE', maschinenstundensatzEuro: 52, lohnstundensatzEuro: 36, energieGetrennt: true, energieBetriebEuro: 2.4, energieBereitschaftEuro: 0.6, gesperrt: false },
    { nummer: '7000', bezeichnung: 'ohne Sätze (Feldrecht)', gruppe: 'X', energieGetrennt: false, gesperrt: false },
  ],
  [{ index: 0, arbeitsgang: '0010', arbeitsplatz: '9001', bekannt: true, bezeichnung: 'Alte Stanze', stammsatzEuro: 60, stammMaschinensatzEuro: 40, stammLohnsatzEuro: 20, energieGetrennt: false, gesperrt: true, abweichung: false, ungeteilt: false }],
)

const beispiel: Kalkulationsauftrag = {
  bezeichnung: 'Konsole 3 mm',
  losgroesse: 50,
  materialeinzelkostenJeStueck: 4.64,
  materialHinweis: 'S235JR 3 mm',
  arbeitsgaenge: [
    { nummer: '0010', bezeichnung: 'Laser', ruestzeitMin: 15, stueckzeitMin: 0.62, maschinensatzEuro: 110, lohnsatzEuro: 35, ruestlohnsatzEuro: null, bedienanteil: 1, energieBetriebEuro: 0, energieBereitschaftEuro: 0, verbrauchJeStueckEuro: 0, arbeitsplatz: '3101', satzUebersteuert: false, satzUngeteilt: false },
    { nummer: '0050', bezeichnung: 'Pulvern', ruestzeitMin: 0, stueckzeitMin: 0, maschinensatzEuro: 0, fremd: { basis: 'JeKg', preisEuro: 0.95, mindestpreisEuro: 85, transportEuro: 25, lieferzeitAt: 5, lieferant: null } },
  ],
  einmalkosten: [
    { art: 'Programmierung', bezeichnung: 'Laserprogramm', betragEuro: 45, verrechnung: 'Umlegen', amortisationsmenge: null, jeLos: true, eigentum: 'Eigen', betriebsmittel: null },
    { art: 'Vorrichtung', bezeichnung: 'Schweißvorrichtung', betragEuro: 800, verrechnung: 'Amortisation', amortisationsmenge: 2000, jeLos: false, eigentum: 'Kunde', betriebsmittel: null },
  ],
  zuschlaege: { materialgemeinkostenProzent: 8, fremdleistungszuschlagProzent: 10, verwaltungsgemeinkostenProzent: 9, vertriebsgemeinkostenProzent: 6, gewinnProzent: 12, skontoProzent: 2, einmalkostenSeparatProzent: 10 },
  preiseinheit: 100,
  fertiggewichtKg: 0.82,
  oberflaecheM2: null,
  einstellteile: 2,
  ausschussProzent: 1.5,
}

describe('feldwert', () => {
  it.each([[145, '145'], [0.62, '0,62'], [0, '0'], [1234.5, '1.234,5'], [100, '100']])('%d → %s', (n, t) => expect(feldwert(n)).toBe(t))
  it('null und undefined bleiben leer', () => {
    expect(feldwert(null)).toBe('')
    expect(feldwert(undefined)).toBe('')
  })
  it('liest sich mit parseNumber zurück (4 Nachkommastellen)', () => {
    fc.assert(fc.property(fc.integer({ min: 0, max: 10_000_000 }), (z) => {
      const n = z / 10_000
      expect(parseNumber(feldwert(n))).toBeCloseTo(n, 4)
    }))
  })
})

describe('Arbeitsplatz wählen', () => {
  it('belegt Maschinen- und Lohnsatz und Bezeichnung aus dem Stamm vor, nicht übersteuert', () => {
    const z = waehleArbeitsplatz(leereAgZeile(), '3101', stamm)
    expect(z).toMatchObject({ arbeitsplatz: '3101', bezeichnung: 'Laser TruLaser 3030', ms: '110', ls: '35', rl: '', eb: '0', es: '0', uebersteuert: false })
  })
  it('Energie nur mit Schalter „Energie getrennt“', () => {
    expect(waehleArbeitsplatz(leereAgZeile(), '2101', stamm)).toMatchObject({ ms: '52', ls: '36', eb: '2,4', es: '0,6' })
  })
  it('ersetzt die vorbelegte Bezeichnung beim Wechsel, eigene Bezeichnung bleibt', () => {
    const laser = waehleArbeitsplatz(leereAgZeile(), '3101', stamm)
    expect(waehleArbeitsplatz(laser, '3201', stamm).bezeichnung).toBe('Kantpresse TruBend 5130')
    expect(waehleArbeitsplatz({ ...laser, bezeichnung: 'Laser 5 mm' }, '3201', stamm)).toMatchObject({ bezeichnung: 'Laser 5 mm', ms: '58' })
  })
  it('übernimmt bei Teileingabe, unbekannten, gesperrten oder satzlosen Plätzen nur den Text', () => {
    expect(waehleArbeitsplatz(leereAgZeile(), '31', stamm)).toMatchObject({ arbeitsplatz: '31', ms: '' })
    expect(waehleArbeitsplatz(leereAgZeile(), '9001', stamm)).toMatchObject({ arbeitsplatz: '9001', ms: '' })
  })
  it('ohne Feldrecht auf Sätze: Platz bekannt, Bezeichnung vorbelegt, keine Sätze und kein Hinweis', () => {
    const z = waehleArbeitsplatz(leereAgZeile(), '7000', stamm)
    expect(z).toMatchObject({ arbeitsplatz: '7000', bezeichnung: 'ohne Sätze (Feldrecht)', ms: '' })
    expect(agHinweis({ ...z, ms: '99' }, stamm)).toEqual({ art: 'keiner' })
  })
})

describe('Sätze übersteuern und Hinweise', () => {
  const laser = waehleArbeitsplatz(leereAgZeile(), '3101', stamm)
  it('anderer Satz ist übersteuert, gleicher nicht; Rüstlohn zählt als Abweichung', () => {
    expect(setzeSatz(laser, 'ms', '100', stamm).uebersteuert).toBe(true)
    expect(setzeSatz(laser, 'ls', '35,00', stamm).uebersteuert).toBe(false)
    expect(setzeSatz(laser, 'rl', '40', stamm).uebersteuert).toBe(true)
    expect(agHinweis(setzeSatz(laser, 'ls', '30', stamm), stamm)).toMatchObject({ art: 'uebersteuert', stamm: { ms: 110, ls: 35 } })
  })
  it('nicht übersteuerte, abweichende Sätze melden Stammänderung; Übernahme behebt sie', () => {
    const alt = { ...laser, ms: '100' }
    expect(agHinweis(alt, stamm).art).toBe('abweichung')
    expect(agHinweis(uebernimmStammsatz(alt, stamm), stamm)).toEqual({ art: 'keiner' })
  })
  it('Altbestand ungeteilt: Hinweis, Aufteilen nach Stamm, Eingabe von Hand teilt ebenfalls', () => {
    const alt = { ...laser, ms: '145', ls: '0', ungeteilt: true }
    expect(agHinweis(alt, stamm).art).toBe('ungeteilt')
    expect(uebernimmStammsatz(alt, stamm)).toMatchObject({ ms: '110', ls: '35', ungeteilt: false })
    expect(setzeSatz(alt, 'ls', '35', stamm)).toMatchObject({ ungeteilt: false, uebersteuert: true })
  })
  it('gesperrt, unbekannt, ohne Arbeitsplatz, Fremdarbeitsgang', () => {
    expect(agHinweis({ ...leereAgZeile(), arbeitsplatz: '9001' }, stamm).art).toBe('gesperrt')
    expect(agHinweis({ ...leereAgZeile(), arbeitsplatz: '7777' }, stamm).art).toBe('unbekannt')
    expect(agHinweis({ ...leereAgZeile(), ms: '50' }, stamm).art).toBe('keiner')
    expect(agHinweis({ ...leererFremdarbeitsgang('0020'), arbeitsplatz: '7777' }, stamm).art).toBe('keiner')
  })
  it('Laufsatz = Maschine + Energie Betrieb + Lohn × Bedienanteil', () => {
    expect(laufsatz({ ...leereAgZeile(), ms: '52', ls: '36', bed: '0,5', eb: '2,4' })).toBeCloseTo(72.4, 10)
  })
})

describe('Einmalkosten', () => {
  it('Vorgabe je Art: Werkzeug und Vorrichtung separat, Programmierung umgelegt', () => {
    expect(leereEkZeile('Werkzeug').verrechnung).toBe('Separat')
    expect(leereEkZeile('Programmierung').verrechnung).toBe('Umlegen')
  })
  it('Art wechseln: Verrechnung folgt der Vorgabe, eigene Wahl bleibt', () => {
    expect(setzeEinmalkostenart(leereEkZeile('Werkzeug'), 'Erstmuster').verrechnung).toBe('Umlegen')
    expect(setzeEinmalkostenart({ ...leereEkZeile('Werkzeug'), verrechnung: 'Amortisation' }, 'Erstmuster').verrechnung).toBe('Amortisation')
  })
  it('Amortisation braucht eine ganze Menge; je Los nur beim Umlegen', () => {
    const f = { ...formularAusAuftrag(beispiel) }
    const ek = f.einmalkosten.map((z) => ({ ...z, amortisation: '', jeLos: true }))
    const { fehler } = formularZuAuftrag({ ...f, einmalkosten: ek })
    expect(Object.values(fehler)).toContain('Einmalkosten Schweißvorrichtung: Amortisationsmenge fehlt.')
    const sep = f.einmalkosten.map((z) => ({ ...z, verrechnung: 'Separat' as const, jeLos: true }))
    expect(formularZuAuftrag({ ...f, einmalkosten: sep }).auftrag?.einmalkosten.every((e) => !e.jeLos && e.amortisationsmenge === null)).toBe(true)
  })
})

describe('Formular und Auftrag', () => {
  it('Rundreise Auftrag → Formular → Auftrag (eigener und Fremdarbeitsgang, Einmalkosten, Kopf)', () => {
    expect(formularZuAuftrag(formularAusAuftrag(beispiel)).auftrag).toEqual(beispiel)
  })
  it('leeres Formular nennt die Pflichtfelder', () => {
    const { auftrag, fehler } = formularZuAuftrag(leeresKalkulationsFormular())
    expect(auftrag).toBeNull()
    expect(fehler.bezeichnung).toBe('Bezeichnung fehlt.')
    expect(fehler.losgroesse).toBe('Losgröße fehlt.')
    expect(Object.values(fehler)).toContain('Arbeitsgang 0010: Bezeichnung fehlt.')
    expect(Object.values(fehler)).toContain('Arbeitsgang 0010: Maschinensatz fehlt.')
  })
  it('Losgröße und Einstellteile ganzzahlig; Zahlen deutsch', () => {
    const f = formularAusAuftrag(beispiel)
    expect(formularZuAuftrag({ ...f, losgroesse: '2,5' }).fehler.losgroesse).toBe('Losgröße muss eine ganze Zahl sein.')
    expect(formularZuAuftrag({ ...f, einstellteile: '1,5' }).fehler.einstellteile).toBe('Einstellteile muss eine ganze Zahl sein.')
    expect(formularZuAuftrag({ ...f, mek: '1.234,5' }).auftrag?.materialeinzelkostenJeStueck).toBe(1234.5)
    expect(formularZuAuftrag({ ...f, mek: 'abc' }).fehler.mek).toBe('Materialeinzelkosten: keine Zahl.')
  })
  it('leeres Fertiggewicht ist null, leerer Rüstlohn heißt „wie Lohn“, leerer Bedienanteil 1', () => {
    const f = formularAusAuftrag(beispiel)
    const ag = f.arbeitsgaenge.map((z) => ({ ...z, rl: '', bed: '' }))
    const a = formularZuAuftrag({ ...f, fertiggewicht: '', arbeitsgaenge: ag }).auftrag
    expect(a?.fertiggewichtKg).toBeNull()
    expect(a?.arbeitsgaenge[0]).toMatchObject({ ruestlohnsatzEuro: null, bedienanteil: 1 })
  })
  it('Fremdarbeitsgang: Preis Pflicht, Zeiten und Sätze 0, ohne Arbeitsplatz', () => {
    const z = { ...leererFremdarbeitsgang('0020'), bezeichnung: 'Verzinken' }
    const f = { ...leeresKalkulationsFormular(), bezeichnung: 'Buchse', losgroesse: '500', arbeitsgaenge: [z] }
    expect(Object.values(formularZuAuftrag(f).fehler)).toEqual(['Arbeitsgang 0020: Preis fehlt.'])
    const a = formularZuAuftrag({ ...f, arbeitsgaenge: [{ ...z, fremd: { ...z.fremd!, preis: '0,95', basis: 'JeKg' as const } }] }).auftrag
    expect(a?.arbeitsgaenge[0]).toEqual({ nummer: '0020', bezeichnung: 'Verzinken', ruestzeitMin: 0, stueckzeitMin: 0, maschinensatzEuro: 0, fremd: { basis: 'JeKg', preisEuro: 0.95, mindestpreisEuro: 0, transportEuro: 0, lieferzeitAt: null, lieferant: null } })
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
    const f = { ...leeresKalkulationsFormular(), bezeichnung: 'Welle', losgroesse: '50', arbeitsgaenge: [{ ...z, bezeichnung: 'Drehen', ms: '88' }] }
    expect(formularZuAuftrag(f).auftrag?.arbeitsgaenge[0]).toMatchObject({ detail, zeitenUebersteuert: false, stueckzeitMin: 2.53 })
  })

  it('markiert von Hand geänderte Zeiten mit Detail als übersteuert, ohne Detail nicht', () => {
    const mit = setzeZeit(uebernimmDetail(leereAgZeile(), detail, ergebnis), 'te', '3')
    expect(mit).toMatchObject({ te: '3', zeitenUebersteuert: true })
    expect(setzeZeit(leereAgZeile(), 'tr', '10').zeitenUebersteuert).toBe(false)
  })
})


import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import type { Detailauftrag, Detailergebnis, Kalkulationsauftrag, Unterteil } from './api'
import {
  abweichendeNebenwerte,
  agHinweis,
  agNummerNach,
  behalteSchluessel,
  feldwert,
  formularAusAuftrag,
  formularZuAuftrag,
  holeStammNach,
  fuegeAgEin,
  istLeereZeile,
  laufsatz,
  leereAgZeile,
  leereEkZeile,
  leereUtZeile,
  leererFremdarbeitsgang,
  leeresKalkulationsFormular,
  setzeEinmalkostenart,
  naechsteAgNummer,
  ohneDetail,
  detailPasstNicht,
  parseStaffel,
  setzeZeit,
  uebernimmBaustein,
  uebernimmDetail,
  setzeSatz,
  stammAus,
  uebernimmStammsatz,
  waehleArbeitsplatz,
  weitereAngaben,
} from './kalkulationFormular'
import { parseNumber } from './format'

const stamm = stammAus(
  [
    { nummer: '3101', bezeichnung: 'Laser TruLaser 3030', gruppe: 'BLE', technologien: [{ kennung: 'lasern', bezeichnung: 'Lasern' }], maschinenstundensatzEuro: 110, lohnstundensatzEuro: 35, energieGetrennt: false, gesperrt: false },
    { nummer: '3201', bezeichnung: 'Kantpresse TruBend 5130', gruppe: 'BLE', technologien: [{ kennung: 'kanten', bezeichnung: 'Kanten' }], maschinenstundensatzEuro: 58, lohnstundensatzEuro: 37, energieGetrennt: false, gesperrt: false },
    { nummer: '2101', bezeichnung: 'Drehmaschine', gruppe: 'DRE', technologien: [{ kennung: 'drehen', bezeichnung: 'Drehen' }], maschinenstundensatzEuro: 52, lohnstundensatzEuro: 36, energieGetrennt: true, energieBetriebEuro: 2.4, energieBereitschaftEuro: 0.6, gesperrt: false },
    { nummer: '7000', bezeichnung: 'ohne Sätze (Feldrecht)', gruppe: 'X', technologien: [], energieGetrennt: false, gesperrt: false },
  ],
  [{ index: 0, arbeitsgang: '0010', arbeitsplatz: '9001', bekannt: true, bezeichnung: 'Alte Stanze', stammsatzEuro: 60, stammMaschinensatzEuro: 40, stammLohnsatzEuro: 20, energieGetrennt: false, gesperrt: true, abweichung: false, ungeteilt: false }],
)

const beispiel: Kalkulationsauftrag = {
  bezeichnung: 'Konsole 3 mm',
  losgroesse: 50,
  materialeinzelkostenJeStueck: 4.64,
  materialHinweis: 'S235JR 3 mm',
  arbeitsgaenge: [
    { nummer: '0010', bezeichnung: 'Laser', ruestzeitMin: 15, stueckzeitMin: 0.62, maschinensatzEuro: 110, lohnsatzEuro: 35, ruestlohnsatzEuro: null, bedienanteil: 1, energieBetriebEuro: 0, energieBereitschaftEuro: 0, verbrauchJeStueckEuro: 0, arbeitsplatz: '3101', satzUebersteuert: false, satzUngeteilt: false, zeitbezug: 'JeTeil', teileJeAufspannung: null },
    { nummer: '0050', bezeichnung: 'Pulvern', ruestzeitMin: 0, stueckzeitMin: 0, maschinensatzEuro: 0, fremd: { basis: 'JeKg', preisEuro: 0.95, mindestpreisEuro: 85, transportEuro: 25, lieferzeitAt: 5, lieferant: null } },
  ],
  einmalkosten: [
    { art: 'Programmierung', bezeichnung: 'Laserprogramm', betragEuro: 45, verrechnung: 'Umlegen', amortisationsmenge: null, jeLos: true, eigentum: 'Eigen', betriebsmittel: null },
    { art: 'Vorrichtung', bezeichnung: 'Schweißvorrichtung', betragEuro: 800, verrechnung: 'Amortisation', amortisationsmenge: 2000, jeLos: false, eigentum: 'Kunde', betriebsmittel: null },
  ],
  saetze: [{ zeile: '100', wert: 7.5 }],
  schema: { kennung: 'STANDARD', version: 1 },
  materialpositionen: [],
  teil: { artikel: null, index: null, zeichnungsnummer: null, kunde: 'Demokunde', ohneArtikel: true },
  staffelmengen: [10, 200],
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
  it('Nummer vor dem Laden der Arbeitsplätze eingetippt: Stamm kommt nach, eigene Angaben bleiben', () => {
    const frueh = waehleArbeitsplatz(leereAgZeile(), '3101', {})
    expect(frueh).toMatchObject({ arbeitsplatz: '3101', bezeichnung: '', ms: '' })
    expect(holeStammNach(frueh, stamm)).toEqual({ ...waehleArbeitsplatz(leereAgZeile(), '3101', stamm), key: frueh.key })
    expect(holeStammNach({ ...frueh, bezeichnung: 'Zuschnitt' }, stamm).bezeichnung).toBe('Zuschnitt')
    const mitSatz = { ...frueh, ms: '99' }
    expect(holeStammNach(mitSatz, stamm)).toBe(mitSatz)
    const leer = leereAgZeile()
    expect(holeStammNach(leer, stamm)).toBe(leer)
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

describe('Baugruppe und Kostenbaustein', () => {
  const rippe: Unterteil = { nummer: 12, versionsnummer: 2, menge: 2, status: 'Freigegeben', uebernommenAm: '2026-12-23T06:00:00+00:00', auftrag: { ...beispiel, bezeichnung: 'Rippe' }, teilschema: { kennung: 'STANDARD' }, kalkulation: 'k-12' }
  it('Unterteile und Baustein überstehen die Rundreise unverändert; geändert wird nur die Menge', () => {
    const auftrag = { ...beispiel, unterteile: [rippe], arbeitsgaenge: [{ ...beispiel.arbeitsgaenge[0]!, baustein: { typ: 'pulverbeschichtung', werte: { oberflaecheM2: 0.12, taktMin: 4 } } }] }
    const f = formularAusAuftrag(auftrag)
    expect(f.unterteile[0]).toMatchObject({ nummer: '12/2', menge: '2' })
    expect(formularZuAuftrag(f).auftrag).toEqual(auftrag)
    expect(formularZuAuftrag({ ...f, unterteile: f.unterteile.map((z) => ({ ...z, menge: '4' })) }).auftrag?.unterteile).toEqual([{ ...rippe, menge: 4 }])
  })
  it('Teil ohne Kalkulation, Menge 0 und gebrochene Menge sind Feldfehler', () => {
    const f = formularAusAuftrag({ ...beispiel, unterteile: [rippe] })
    const mit = (menge: string) => formularZuAuftrag({ ...f, unterteile: [{ ...f.unterteile[0]!, menge }, leereUtZeile()] })
    expect(Object.values(mit('0').fehler)).toEqual(['Teil 1: Menge je Baugruppe muss größer 0 sein.', 'Teil 2: Kalkulation wählen.'])
    expect(Object.values(mit('1,5').fehler)[0]).toBe('Teil 1: Menge je Baugruppe muss eine ganze Zahl sein.')
  })
  it('Kostenbaustein setzt Zeiten und Verbrauch; das Detail gilt danach als übersteuert, ein neues Detail löst ihn ab', () => {
    const z = uebernimmBaustein({ ...leereAgZeile(), zeitbezug: 'JeAufspannung', jeAufspannung: '4' }, { typ: 'pulverbeschichtung', werte: { taktMin: 4 } }, { trMin: 20, teMin: 0.6667, verbrauchJeStueckEuro: 0.156 })
    expect(z).toMatchObject({ tr: '20', te: '0,6667', verbrauch: '0,156', zeitbezug: 'JeTeil', jeAufspannung: '', baustein: { typ: 'pulverbeschichtung' } })
    expect(abweichendeNebenwerte(z, { art: 'keiner' })).toContain('mit Kostenbaustein')
  })
  it('Lieferantennummer steht hinter dem Namen, nur bei Bezug zum Stamm', () => {
    const z = leererFremdarbeitsgang('0020')
    const mit = (lieferant: string, lieferantennummer: string | null) => abweichendeNebenwerte({ ...z, fremd: { ...z.fremd!, lieferant, lieferantennummer } }, { art: 'keiner' })
    expect(mit('Demo Galvanik', '70001')).toContain('Lieferant Demo Galvanik (70001)')
    expect(mit('Demo Galvanik', null)).toContain('Lieferant Demo Galvanik')
    expect(mit('Demo Galvanik (70001)', '70001')).toContain('Lieferant Demo Galvanik (70001)')
  })
})

describe('Formular und Auftrag', () => {
  it('Rundreise Auftrag → Formular → Auftrag (eigener und Fremdarbeitsgang, Einmalkosten, Kopf)', () => {
    expect(formularZuAuftrag(formularAusAuftrag({ ...beispiel, unterteile: [] })).auftrag).toEqual({ ...beispiel, unterteile: [] })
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
    expect(formularZuAuftrag({ ...f, losgroesse: '99999999999' }).fehler.losgroesse).toBe('Losgröße darf höchstens 10.000.000 Stück sein.')
    expect(formularZuAuftrag({ ...f, staffel: '50 99999999999' }).fehler.staffel).toBe('Staffelmengen dürfen höchstens 10.000.000 Stück sein.')
    expect(formularZuAuftrag({ ...f, losgroesse: '10.000.000' }).fehler.losgroesse).toBeUndefined()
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
  const ergebnis = { trMin: 50, teMin: 2.53, bedienanteil: null } as Detailergebnis
  const detail = { technologie: 'drehen', kopf: {}, aufspannungen: [] } as unknown as Detailauftrag

  it('übernimmt tr/te aus dem Detail und gibt es mit dem Auftrag weiter', () => {
    const z = uebernimmDetail(leereAgZeile(), detail, ergebnis)
    expect(z).toMatchObject({ tr: '50', te: '2,53', zeitenUebersteuert: false, detail })
    const f = { ...leeresKalkulationsFormular(), bezeichnung: 'Welle', losgroesse: '50', arbeitsgaenge: [{ ...z, bezeichnung: 'Drehen', ms: '88' }] }
    expect(formularZuAuftrag(f).auftrag?.arbeitsgaenge[0]).toMatchObject({ detail, zeitenUebersteuert: false, stueckzeitMin: 2.53 })
  })

  it('Bedienanteil: bleibt, wenn die Technologie nicht trennt (Preis unverändert), sonst kommt er aus dem Detail', () => {
    const halb = { ...leereAgZeile(), bed: '0,5' }
    expect(uebernimmDetail(halb, detail, ergebnis).bed).toBe('0,5')
    expect(uebernimmDetail(halb, detail, { ...ergebnis, bedienanteil: 0.25 }).bed).toBe('0,25')
    expect(uebernimmDetail(halb, detail, { ...ergebnis, bedienanteil: 0 }).bed).toBe('0')
  })

  it('Detail entfernen lässt die Zeiten stehen', () => {
    expect(ohneDetail(setzeZeit(uebernimmDetail(leereAgZeile(), detail, ergebnis), 'tr', '40'))).toMatchObject({ detail: null, tr: '40', te: '2,53', zeitenUebersteuert: false })
  })

  it('passt nicht: nur mit Detail und wenn der Arbeitsplatz andere Technologien hat', () => {
    const platz = (nummer: string, ...kennungen: string[]) => ({ nummer, bezeichnung: '', gruppe: '', technologien: kennungen.map((kennung) => ({ kennung, bezeichnung: kennung })), energieGetrennt: false, gesperrt: false })
    const auswahl = [platz('1', 'drehen', 'fraesen'), platz('2', 'lasern'), platz('3')]
    const z = uebernimmDetail(leereAgZeile(), detail, ergebnis)
    expect(['1', '2', '3', '9', ''].map((arbeitsplatz) => detailPasstNicht({ ...z, arbeitsplatz }, auswahl))).toEqual([false, true, false, false, false])
    expect(detailPasstNicht({ ...leereAgZeile(), arbeitsplatz: '2' }, auswahl)).toBe(false)
  })

  it('markiert von Hand geänderte Zeiten mit Detail als übersteuert, ohne Detail nicht', () => {
    const mit = setzeZeit(uebernimmDetail(leereAgZeile(), detail, ergebnis), 'te', '3')
    expect(mit).toMatchObject({ te: '3', zeitenUebersteuert: true })
    expect(setzeZeit(leereAgZeile(), 'tr', '10').zeitenUebersteuert).toBe(false)
  })
})

describe('Abweichende Werte sind ohne Aufklappen sichtbar', () => {
  it('Weitere Angaben: nur was vom Standard abweicht', () => {
    const f = leeresKalkulationsFormular()
    expect(weitereAngaben(f)).toEqual([])
    expect(weitereAngaben({ ...f, einstellteile: '', ausschuss: '0,0' })).toEqual([])
    expect(weitereAngaben({ fertiggewicht: '0,59', oberflaeche: '0,1', einstellteile: '2', ausschuss: '3' })).toEqual(['Fertiggewicht 0,59 kg', 'Oberfläche 0,1 m²', 'Einstellteile 2 Stk', 'Ausschuss 3 %'])
    // Auch eine ungültige Eingabe bleibt sichtbar.
    expect(weitereAngaben({ ...f, ausschuss: 'viel' })).toEqual(['Ausschuss viel %'])
  })
  it('Nebenwerte: Standard leer, sonst mit Einheit; übersteuerte Sätze und Zeiten', () => {
    const z = waehleArbeitsplatz(leereAgZeile(), '3101', stamm)
    expect(abweichendeNebenwerte(z, agHinweis(z, stamm))).toEqual([])
    const ab = setzeSatz({ ...z, bed: '0,5', verbrauch: '0,1' }, 'rl', '40', stamm)
    expect(abweichendeNebenwerte(ab, agHinweis(ab, stamm))).toEqual(['Bedienanteil 0,5', 'Rüstlohn 40 €/h', 'Verbrauch 0,1 € je Stk', 'Sätze übersteuert'])
    const energie = waehleArbeitsplatz(leereAgZeile(), '2101', stamm)
    expect(abweichendeNebenwerte(energie, agHinweis(energie, stamm))).toEqual(['Energie 2,4 / 0,6 €/h'])
    const fremd = leererFremdarbeitsgang('0020')
    expect(abweichendeNebenwerte(fremd, { art: 'keiner' })).toEqual([])
    expect(abweichendeNebenwerte({ ...fremd, fremd: { ...fremd.fremd!, transport: '25', lieferzeit: '5', lieferant: 'Verzinkerei' } }, { art: 'keiner' })).toEqual(['Transport 25 € je Los', 'Lieferzeit 5 AT', 'Lieferant Verzinkerei'])
  })
})

describe('Arbeitsgang einfügen', () => {
  const zeilen = (...nr: string[]) => nr.map((n) => leereAgZeile(n))
  it('am Ende der nächste Zehner, dazwischen die Mitte, ohne freie Nummer null', () => {
    expect(agNummerNach(zeilen('0010', '0020'), 1)).toBe('0030')
    expect(agNummerNach(zeilen('0010', '0020'), 0)).toBe('0015')
    expect(agNummerNach(zeilen('0010', '0011'), 0)).toBeNull()
    // Vergebene und absteigende Nummern
    expect(agNummerNach(zeilen('0010', '0020', '0015'), 0)).toBeNull()
    expect(agNummerNach(zeilen('0020', '0010'), 0)).toBeNull()
  })
  it('hinter der Zeile, sonst ans Ende; Nummern bleiben eindeutig (Eigenschaft)', () => {
    fc.assert(fc.property(fc.array(fc.nat(12), { maxLength: 12 }), (orte) => {
      let alle = zeilen('0010')
      for (const ort of orte) {
        const i = ort % (alle.length + 1) - 1
        const { zeilen: neu, neu: zeile } = fuegeAgEin(alle, i < 0 ? null : i, leereAgZeile)
        expect(neu).toHaveLength(alle.length + 1)
        expect(neu).toContain(zeile)
        alle = neu
      }
      expect(new Set(alle.map((z) => z.nummer)).size).toBe(alle.length)
      const nummern = alle.map((z) => Number(z.nummer))
      expect(nummern).toEqual([...nummern].sort((a, b) => a - b))
    }))
  })
  it('leere Zeile erkennt nur Vorgabewerte', () => {
    expect(istLeereZeile(leereAgZeile())).toBe(true)
    expect(istLeereZeile({ ...leereAgZeile(), te: '1' })).toBe(false)
    expect(istLeereZeile(leererFremdarbeitsgang('0020'))).toBe(true)
    expect(istLeereZeile({ ...leereAgZeile(), arbeitsplatz: '3101' })).toBe(false)
  })
})

it('nach dem Sichern behalten die Zeilen ihren Schlüssel (Fokus), bei anderer Zeilenzahl nicht', () => {
  const bisher = formularAusAuftrag(beispiel)
  const neu = formularAusAuftrag(beispiel)
  const keys = (f: typeof bisher) => f.arbeitsgaenge.map((z) => z.key)
  expect(keys(neu)).not.toEqual(keys(bisher))
  expect(keys(behalteSchluessel(neu, bisher))).toEqual(keys(bisher))
  expect(keys(behalteSchluessel(neu, { ...bisher, arbeitsgaenge: [] }))).toEqual(keys(neu))
})

import { describe, expect, it } from 'vitest'
import { grenztext, kalibrierungZuEingabe, leererStamm, messbereich, mitTyp, neueKalibrierung, stammZuEingabe, type Typ } from './pruefmittel'

const glatt = (t: string) => t.replace(/\u00A0/g, ' ')
const typ = (teil: Partial<Typ>): Typ => ({ schluessel: 'MESSSCHIEBER', version: 0, abWerk: true, bezeichnung: 'Messschieber', messgroesse: 'Länge', klasse: 'Ueberwacht', weg: 'Intern', intervallMonate: 12, einheit: 'mm', messbereichVon: 0, messbereichBis: 150, aufloesung: 0.01, fehlergrenzeFest: 0.03, fehlergrenzeJeLaenge: null, vorEinsatz: null, richtlinie: null, gesperrt: false, ...teil })
const schraube = typ({ schluessel: 'BUEGELMESSSCHRAUBE', bezeichnung: 'Bügelmessschraube', weg: 'Extern', messbereichBis: 25, aufloesung: 0.001, fehlergrenzeFest: 0.004 })
const massband = typ({ schluessel: 'MASSBAND', bezeichnung: 'Maßband, Stahlmaßstab', klasse: 'Hilfsmittel', weg: 'Keiner', intervallMonate: null, messbereichVon: null, messbereichBis: null, aufloesung: null, fehlergrenzeFest: null })

describe('Anzeige der Prüfmittel', () => {
  it.each([[0, 150, '0–150 mm'], [-20, 60, '-20 bis 60 mm'], [null, 25, 'bis 25 mm'], [5, null, 'ab 5 mm'], [null, null, '']])('Messbereich %s bis %s', (von, bis, text) => expect(glatt(messbereich({ messbereichVon: von, messbereichBis: bis, einheit: 'mm' }))).toBe(text))
  it('nennt die erlaubte Abweichung, auch mit Anteil je Länge', () => {
    expect(glatt(grenztext({ fehlergrenzeFest: 0.03, fehlergrenzeJeLaenge: null, einheit: 'mm' }))).toBe('± 0,03 mm')
    expect(glatt(grenztext({ fehlergrenzeFest: 0.02, fehlergrenzeJeLaenge: 0.0005, einheit: 'mm' }))).toBe('± (0,02 mm + 0,0005 · L)')
    expect(grenztext({ fehlergrenzeFest: null, fehlergrenzeJeLaenge: null, einheit: 'mm' })).toBe('')
  })
})

describe('Typ belegt vor', () => {
  it('füllt Bezeichnung, Messbereich, Grenze und Intervall', () =>
    expect(mitTyp(leererStamm(), typ({}), undefined)).toMatchObject({ typ: 'MESSSCHIEBER', bezeichnung: 'Messschieber 0–150 mm', messbereichBis: '150', aufloesung: '0,01', fehlergrenzeFest: '0,03', intervallMonate: '12', einheit: 'mm', weg: 'Intern', klasse: 'Ueberwacht', seriennummer: '' }))
  it('ersetzt beim Wechsel nur, was vom alten Typ stammt', () => {
    const form = { ...mitTyp(leererStamm(), typ({}), undefined), messbereichBis: '300', seriennummer: 'S-1' }
    expect(mitTyp(form, schraube, typ({}))).toMatchObject({ bezeichnung: 'Bügelmessschraube 0–25 mm', messbereichBis: '300', seriennummer: 'S-1', aufloesung: '0,001', weg: 'Extern' })
  })
  it('leert beim Wechsel zum Hilfsmittel die Werte des alten Typs', () => {
    const form = mitTyp(mitTyp(leererStamm(), typ({}), undefined), massband, typ({}))
    expect(form).toMatchObject({ klasse: 'Hilfsmittel', bezeichnung: 'Maßband', messbereichBis: '', fehlergrenzeFest: '', intervallMonate: '' })
    expect(stammZuEingabe(form, 0).eingabe).toMatchObject({ weg: 'Keiner', intervallMonate: null, partner: null })
  })
})

describe('Eingaben', () => {
  it('meldet je Feld, was keine Zahl ist', () => {
    const { fehler } = stammZuEingabe({ ...leererStamm(), messbereichBis: '1.5', intervallMonate: '1,5', aufloesung: 'x' }, 0)
    expect(Object.keys(fehler).sort()).toEqual(['aufloesung', 'intervallMonate', 'messbereichBis'])
    expect(fehler.messbereichBis).toContain('1,5')
  })
  it('schickt den Partner nur bei Kundeneigentum mit', () => {
    const f = { ...leererStamm(), kunde: 'K', partner: '100001' }
    expect(stammZuEingabe(f, 0).eingabe).toMatchObject({ partner: null })
    expect(stammZuEingabe({ ...f, eigentum: 'Kunde' }, 0).eingabe).toMatchObject({ partner: '100001', kunde: 'K' })
  })
  it('belegt die Kalibrierung mit Weg, Tag und dem letzten Prüfer vor', () => {
    expect(neueKalibrierung({ artVorschlag: 'Regel', weg: 'Intern', pruefer: 'Prüfer A', labor: 'Labor B' }, '2027-01-15')).toMatchObject({ art: 'Regel', weg: 'Intern', datum: '2027-01-15', pruefer: 'Prüfer A', vorgefunden: '' })
    expect(neueKalibrierung({ artVorschlag: 'Regel', weg: 'Extern', pruefer: null, labor: 'Labor B' }, '2027-01-15').pruefer).toBe('Labor B')
  })
  it('lässt weg, was nur bei „nicht bestanden“ oder im Labor gefragt wird', () => {
    const f = { ...neueKalibrierung({ artVorschlag: 'Regel', weg: 'Intern', pruefer: 'A', labor: null }, '2027-01-15'), zeugnisnummer: 'Z', hinterlassen: 'Bestanden', rueckwirkung: 'x', vorgefunden: 'Bestanden', groessteAbweichung: '0,02' }
    expect(kalibrierungZuEingabe(f, 3, true).eingabe).toMatchObject({ version: 3, zeugnisnummer: null, hinterlassen: null, rueckwirkung: null, groessteAbweichung: 0.02, abschliessen: true })
    expect(kalibrierungZuEingabe({ ...f, vorgefunden: 'NichtBestanden', weg: 'Extern' }, 3, false).eingabe).toMatchObject({ zeugnisnummer: 'Z', hinterlassen: 'Bestanden', rueckwirkung: 'x' })
  })
})

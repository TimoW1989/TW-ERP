import { describe, expect, it } from 'vitest'
import { grenztext, kalibrierungZuEingabe, leererStamm, messbereich, mitPunkten, mitTyp, neueKalibrierung, neuerPunkt, planAus, planZuEingabe, stammZuEingabe, type Plan, type Stammform, type Typ } from './pruefmittel'

const glatt = (t: string) => t.replace(/\u00A0/g, ' ')
const PLAN: Plan = { regel: 'Einfach', unsicherheit: null, temperaturVon: 18, temperaturBis: 22, feuchteBis: null, normale: ['ENDMASS'], punkte: [{ soll: 0, grenze: null, text: null }, { soll: 41.3, grenze: null, text: null }, { soll: 131.4, grenze: null, text: null }] }
const typ = (teil: Partial<Typ>): Typ => ({ schluessel: 'MESSSCHIEBER', version: 0, abWerk: true, bezeichnung: 'Messschieber', messgroesse: 'Länge', klasse: 'Ueberwacht', weg: 'Intern', intervallMonate: 12, einheit: 'mm', messbereichVon: 0, messbereichBis: 150, aufloesung: 0.01, fehlergrenzeFest: 0.03, fehlergrenzeJeLaenge: null, vorEinsatz: null, richtlinie: null, gesperrt: false, plan: PLAN, ...teil })
const schraube = typ({ schluessel: 'BUEGELMESSSCHRAUBE', bezeichnung: 'Bügelmessschraube', weg: 'Extern', messbereichBis: 25, aufloesung: 0.001, fehlergrenzeFest: 0.004, plan: { ...PLAN, punkte: [0, 5.1, 10.3, 25].map((soll) => ({ soll, grenze: null, text: null })) } })
const massband = typ({ schluessel: 'MASSBAND', bezeichnung: 'Maßband, Stahlmaßstab', klasse: 'Hilfsmittel', weg: 'Keiner', intervallMonate: null, messbereichVon: null, messbereichBis: null, aufloesung: null, fehlergrenzeFest: null, plan: { ...PLAN, temperaturVon: null, temperaturBis: null, normale: [], punkte: [] } })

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
  // „25.001“ hieß hier fünfundzwanzigtausendeins, im Messprotokoll ist es ein Fehler.
  it('deutet einen Punkt in Maßen nie', () => {
    const { fehler } = stammZuEingabe({ ...leererStamm(), messbereichVon: '1.000', messbereichBis: '25.001', aufloesung: '0.01', fehlergrenzeFest: '1.250', anschaffungswertEuro: '1.250' }, 0)
    expect(fehler).toEqual({ messbereichVon: 'Bitte Komma verwenden: 1,000.', messbereichBis: 'Bitte Komma verwenden: 25,001.', aufloesung: 'Bitte Komma verwenden: 0,01.', fehlergrenzeFest: 'Bitte Komma verwenden: 1,250.' })
    const plan: Record<string, string> = {}
    planZuEingabe({ ...planAus(PLAN), messunsicherheit: '1.000', temperaturBis: '20.500', punkte: [neuerPunkt('25.001'), neuerPunkt('25', '0.001')] }, plan)
    expect(plan).toEqual({ messunsicherheit: 'Bitte Komma verwenden: 1,000.', temperaturBis: 'Bitte Komma verwenden: 20,500.', punkt1: 'Bitte Komma verwenden: 25,001.', punkt2: 'Bitte Komma verwenden: 0,001.' })
    const k = { ...neueKalibrierung({ artVorschlag: 'Regel', weg: 'Intern', pruefer: 'A', labor: null }, '2027-01-15'), groessteAbweichung: '1.250' }
    expect(kalibrierungZuEingabe(k, 1, false).fehler).toEqual({ groessteAbweichung: 'Bitte Komma verwenden: 1,250.' })
  })
  it('Gesichertes geht unverändert wieder zu: über tausend ohne Punkt, sehr Kleines ohne Exponent', () => {
    const gross = typ({ messbereichBis: 1250, fehlergrenzeJeLaenge: 0.0000005, plan: { ...PLAN, punkte: [{ soll: 1250, grenze: 0.02, text: null }] } })
    const form = mitTyp(leererStamm(), gross, undefined)
    expect([form.messbereichBis, form.fehlergrenzeJeLaenge, form.plan.punkte[0]?.soll]).toEqual(['1250', '0,0000005', '1250'])
    const { eingabe, fehler } = stammZuEingabe(form, 0)
    expect(fehler).toEqual({})
    expect(eingabe).toMatchObject({ messbereichBis: 1250, fehlergrenzeJeLaenge: 0.0000005, plan: { punkte: [{ soll: 1250, grenze: 0.02 }] } })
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

describe('Kalibrierplan', () => {
  const soll = (f: Stammform) => f.plan.punkte.map((p) => p.soll)
  it('kommt mit dem Typ und wandert mit dem Messbereich: 0–25 wird 25–50', () => {
    const form = mitTyp(leererStamm(), schraube, undefined)
    expect(soll(form)).toEqual(['0', '5,1', '10,3', '25'])
    // 25 + 5,1 und 25 + 10,3, ohne Rest aus der Gleitkommarechnung
    expect(soll(mitPunkten(form, { ...form, messbereichVon: '25', messbereichBis: '50' }, schraube))).toEqual(['25', '30,1', '35,3', '50'])
    expect(soll(mitPunkten(form, { ...form, messbereichBis: '10,3' }, schraube))).toEqual(['0', '5,1', '10,3'])
  })
  it('lässt Messpunkte stehen, die jemand für dieses Gerät eingetragen hat', () => {
    const form = mitTyp(leererStamm(), typ({}), undefined)
    const eigen = { ...form, plan: { ...form.plan, messunsicherheit: '0,01', punkte: [...form.plan.punkte, neuerPunkt('150')] } }
    expect(soll(mitPunkten(eigen, { ...eigen, messbereichBis: '100' }, typ({})))).toEqual(['0', '41,3', '131,4', '150'])
    const anders = mitTyp(eigen, schraube, typ({}))
    expect(soll(anders)).toEqual(['0', '41,3', '131,4', '150'])
    expect(anders.plan.messunsicherheit).toBe('0,01')
  })
  it('nennt die Zeile mit dem Fehler, leere Zeilen zählen nicht', () => {
    const fehler = {}
    const plan = planZuEingabe({ ...planAus(PLAN), punkte: [neuerPunkt('25,1', '', ' Innen '), neuerPunkt(), neuerPunkt('', '0,02'), neuerPunkt('30.5')] }, fehler)
    expect(plan.punkte[0]).toEqual({ soll: 25.1, grenze: null, text: 'Innen' })
    expect(fehler).toEqual({ punkt2: 'Bitte das Soll eintragen.', punkt3: 'Bitte Komma verwenden: 30,5.' })
  })
})

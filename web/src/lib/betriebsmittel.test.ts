import { describe, expect, it } from 'vitest'
import {
  betriebsmittelUrl,
  betriebsmittelformularAus,
  betriebsmittelformularAusVorlage,
  betriebsmittelformularZuEingabe,
  energiezeilenAus,
  energiezeilenZuEingabe,
  euroText,
  filterBetriebsmittel,
  leereEnergiezeile,
  leeresBetriebsmittelformular,
  preisText,
  type Betriebsmittel,
} from './betriebsmittel'

const form: Betriebsmittel = {
  id: '1', nummer: 'BM-00006', bezeichnung: 'Spritzgießform Deckel 2-fach', art: 'Form', artText: 'Form', status: 'Verfuegbar', statusText: 'Verfügbar',
  eigentum: 'Kunde', kunde: 'Demokunde 10001', partner: null, kundenkennzeichnung: 'WZ-4711', arbeitsplatz: null, arbeitsplatzBezeichnung: null,
  standort: 'Formenlager Regal 3', faelligAm: '2027-01-10', frist: 'BaldFaellig', einsetzbar: true, standmengeWert: 250000, standmengeEinheit: 'STK',
  standmengeAnzeige: 'Stk', anschaffungswertEuro: null, bemerkung: 'Beistellung', version: 3, geaendertAm: '2026-12-21T10:00:00Z',
}
const matrize: Betriebsmittel = { ...form, id: '2', nummer: 'BM-00002', bezeichnung: 'Matrize V12', art: 'Werkzeug', artText: 'Werkzeug', eigentum: 'Eigen', kunde: null, kundenkennzeichnung: null, arbeitsplatz: '3201', arbeitsplatzBezeichnung: 'Kantpresse', anschaffungswertEuro: 980 }

describe('Betriebsmittelformular', () => {
  it('Rundreise Betriebsmittel → Formular → Eingabe', () => {
    const f = betriebsmittelformularAus(form)
    expect(f.standmengeWert).toBe('250000')
    const { eingabe, fehler } = betriebsmittelformularZuEingabe(f, form.version)
    expect(fehler).toEqual({})
    expect(eingabe).toMatchObject({ nummer: 'BM-00006', eigentum: 'Kunde', kunde: 'Demokunde 10001', standmengeWert: 250000, standmengeEinheit: 'STK', anschaffungswertEuro: null, version: 3 })
  })

  it('leere Nummer zieht aus dem Kreis; Eigen löscht den Kunden; deutsche Zahlen', () => {
    const f = { ...leeresBetriebsmittelformular(), bezeichnung: ' Matrize ', kunde: 'weg', anschaffungswertEuro: '1.450,50' }
    const { eingabe, fehler } = betriebsmittelformularZuEingabe(f, 0)
    expect(fehler).toEqual({})
    expect(eingabe).toMatchObject({ nummer: null, bezeichnung: 'Matrize', kunde: null, anschaffungswertEuro: 1450.5, standmengeEinheit: null })
  })

  it('meldet Formfehler am Feld', () => {
    const f = { ...leeresBetriebsmittelformular(), eigentum: 'Kunde', standmengeWert: '12', anschaffungswertEuro: 'viel' }
    expect(Object.keys(betriebsmittelformularZuEingabe(f, 0).fehler).sort()).toEqual(['anschaffungswertEuro', 'bezeichnung', 'kunde', 'standmengeEinheit'])
    expect(betriebsmittelformularZuEingabe({ ...f, standmengeWert: 'x' }, 0).fehler.standmengeWert).toContain('keine Zahl')
  })

  it('Vorlage ohne Nummer, Kennzeichnung, Frist und Bemerkung', () => {
    expect(betriebsmittelformularAusVorlage(form)).toMatchObject({ nummer: '', kundenkennzeichnung: '', faelligAm: '', bemerkung: '', kunde: 'Demokunde 10001', art: 'Form' })
  })
})

describe('Betriebsmittelliste', () => {
  it('Suche über Kunde, Kennzeichnung und Arbeitsplatz; Filter Art und Eigentum', () => {
    expect(filterBetriebsmittel([form, matrize], 'wz-47', '', '')).toEqual([form])
    expect(filterBetriebsmittel([form, matrize], '3201', '', '')).toEqual([matrize])
    expect(filterBetriebsmittel([form, matrize], '', 'Form', '')).toEqual([form])
    expect(filterBetriebsmittel([form, matrize], '', '', 'Eigen')).toEqual([matrize])
  })

  it('URL nur mit gesetzten Filtern', () => {
    expect(betriebsmittelUrl({})).toBe('/api/ressourcen/betriebsmittel')
    expect(betriebsmittelUrl({ nummer: 'BM-00001', art: '' })).toBe('/api/ressourcen/betriebsmittel?nummer=BM-00001')
  })
})

describe('Energie', () => {
  it('Preis- und Eurotext', () => {
    expect(preisText({ energiepreisEuro: 0.24, preismenge: 1, preiseinheitAnzeige: 'kWh' })).toBe('0,24\u00A0€ je 1 kWh')
    expect(preisText({ preismenge: 1, preiseinheitAnzeige: 'kWh' })).toBe('–')
    expect(euroText(5.76)).toBe('5,76\u00A0€')
  })

  it('Energiezeilen: Rundreise, nächste freie Energieart, Pflichtfeld Anschluss', () => {
    const zeilen = energiezeilenAus([{ energieart: 'Strom', einheit: 'KW', anschlussleistung: 40, leistungBetrieb: 24, leistungBereitschaft: null }])
    expect(zeilen).toEqual([{ energieart: 'Strom', einheit: 'KW', anschlussleistung: '40', leistungBetrieb: '24', leistungBereitschaft: '' }])
    expect(leereEnergiezeile(zeilen).energieart).toBe('Gas')
    expect(energiezeilenZuEingabe(zeilen).bedarf).toEqual([{ energieart: 'Strom', einheit: 'KW', anschlussleistung: 40, leistungBetrieb: 24, leistungBereitschaft: null }])
    const { fehler } = energiezeilenZuEingabe([{ ...zeilen[0]!, anschlussleistung: '', leistungBetrieb: 'x' }])
    expect(Object.keys(fehler).sort()).toEqual(['energiebedarf[0].anschlussleistung', 'energiebedarf[0].leistungBetrieb'])
  })
})

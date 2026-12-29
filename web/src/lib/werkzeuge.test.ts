import { describe, expect, it } from 'vitest'
import { bestelltabelle, gesendeteStelle, komponenteAusVorlage, komponenteZuEingabe, komponentenUrl, leereKomponente, leererTyp, leereListe, listenzeileZaehlt, listeZuEingabe, mass, massText, mitKlasse, naechsterPlatz, shopliste, typZuEingabe, wegtext, type Klasse, type Komponente, type Vorschlagszeile } from './werkzeuge'

const klasse = (schluessel: string, bezeichnung: string): Klasse => ({
  schluessel, version: 0, abWerk: true, bezeichnung, art: 'Schaftfraeser', standgroessenart: 'Zeit', standgroesse: 60, standgroesseAbWerk: true, gesperrt: false,
  merkmale: [{ kuerzel: 'DC', bezeichnung: 'Durchmesser', einheit: 'mm', istText: false }, { kuerzel: 'KH', bezeichnung: 'Aufnahme', einheit: null, istText: true }],
})
const FRAESER = klasse('SCHAFTFRAESER', 'Schaftfräser')
const zeile = (z: Partial<Vorschlagszeile>) => ({ nummer: 'WK-000001', bezeichnung: 'Schaftfräser', kurztext: 'Ø 12', hersteller: 'Muster', bestellnummer: 'A-1', ...z }) as Vorschlagszeile

describe('Komponente eingeben', () => {
  it('die Klasse schlägt die Bezeichnung vor, ein eigener Text bleibt', () => {
    const bohrer = klasse('BOHRER', 'Bohrer')
    const f = mitKlasse(leereKomponente(), FRAESER, undefined)
    expect(f.bezeichnung).toBe('Schaftfräser')
    expect(mitKlasse(f, bohrer, FRAESER).bezeichnung).toBe('Bohrer')
    expect(mitKlasse({ ...f, bezeichnung: 'Schruppfräser' }, bohrer, FRAESER).bezeichnung).toBe('Schruppfräser')
  })
  it('sendet nur Merkmale der Klasse, Zahlen als Zahl und Text als Text', () => {
    const { eingabe, fehler } = komponenteZuEingabe({ ...leereKomponente(), klasse: 'SCHAFTFRAESER', bezeichnung: ' F ', preisEuro: '48,50', bestand: '3', lagerortId: 'o1', merkmale: { DC: '12,5', KH: ' SK40 ', LF: '99' } }, FRAESER, 0, true)
    expect(fehler).toEqual({})
    expect(eingabe).toMatchObject({ bezeichnung: 'F', preisEuro: 48.5, packung: 1, bestand: 3, lagerortId: 'o1', partner: null, merkmale: [{ kuerzel: 'DC', zahl: 12.5, text: null }, { kuerzel: 'KH', zahl: null, text: 'SK40' }] })
  })
  it('beim Ändern geht kein Bestand mit; Unsinn meldet das Feld', () => {
    const { eingabe, fehler } = komponenteZuEingabe({ ...leereKomponente(), bestand: '3', meldebestand: '2,5', merkmale: { DC: 'x' } }, FRAESER, 7, false)
    expect(eingabe).not.toHaveProperty('bestand')
    expect(eingabe).toMatchObject({ version: 7 })
    expect(Object.keys(fehler).sort()).toEqual(['meldebestand', 'merkmale.DC'])
  })
  it('ein ähnliches übernimmt weder Bestellnummer noch Bestand noch Sperre', () => {
    const k = { bezeichnung: 'F', klasse: 'SCHAFTFRAESER', bestellnummer: 'A-1', bemerkung: 'alt', gesperrt: true, bestandNeu: 5, merkmale: [{ kuerzel: 'DC', zahl: 12, text: null }], packung: 10 } as unknown as Komponente
    expect(komponenteAusVorlage(k)).toMatchObject({ bezeichnung: 'F', bestellnummer: '', bemerkung: '', gesperrt: false, bestand: '', packung: '10', merkmale: { DC: '12' } })
  })
})

describe('Zeilen', () => {
  it('der Platz zählt weiter', () => {
    expect([naechsterPlatz([{ platz: '7' }]), naechsterPlatz([{ platz: 'T07' }]), naechsterPlatz([{ platz: 'T09' }]), naechsterPlatz([{ platz: 'links' }]), naechsterPlatz([])]).toEqual(['8', 'T08', 'T10', '', ''])
  })
  it('leere Zeilen gehen nicht mit, Fehler zählen wie der Server', () => {
    const l = { key: 'a', platz: '1', werkzeug: '', betriebsmittel: '', eingriffJeTeil: '', bemerkung: '' }
    const zeilen = [l, { ...l, key: 'b', platz: '2', werkzeug: 'T-10001', eingriffJeTeil: '2,4' }, { ...l, key: 'c', platz: '3', werkzeug: 'T-20001', eingriffJeTeil: 'viel' }]
    const { eingabe, fehler } = listeZuEingabe({ ...leereListe(), arbeitsplatz: '2201', programm: 'O1', zeilen }, 3)
    expect(eingabe).toMatchObject({ version: 3, zeilen: [{ platz: '2', komplettwerkzeug: 'T-10001', eingriffJeTeil: 2.4 }, { platz: '3', komplettwerkzeug: 'T-20001', eingriffJeTeil: null }] })
    expect(Object.keys(fehler)).toEqual(['zeilen[1].eingriffJeTeil'])
    expect(gesendeteStelle(zeilen, 'c', listenzeileZaehlt)).toBe(1)
    expect(gesendeteStelle(zeilen, 'a', listenzeileZaehlt)).toBe(-1)
  })
  it('Stückliste: leere Zeilen fehlen, die Menge ist ganz', () => {
    const { eingabe, fehler } = typZuEingabe({ ...leererTyp(), stueckliste: [{ key: '1', komponente: ' ', menge: '1' }, { key: '2', komponente: 'WK-000001', menge: '1,5' }] }, 0)
    expect((eingabe as { stueckliste: unknown[] }).stueckliste).toHaveLength(1)
    expect(Object.keys(fehler)).toEqual(['stueckliste[0].menge'])
  })
})

describe('Anzeige und Ausgabe', () => {
  it('Maße und Wege', () => {
    expect(mass(2.4, 'min')).toBe('2,4\u00A0min')
    expect(mass(null, 'min')).toBe('–')
    expect(massText({ durchmesserMm: null, laengeMm: null })).toBe('–')
    expect(massText({ durchmesserMm: 12, laengeMm: 125 })).toMatch(/^Ø 12, Länge 125/)
    expect(wegtext({ von: 'Fach 1', vonZustand: 'Neu', nach: 'Wagen 1', nachZustand: 'Gebraucht' })).toBe('Fach 1 (neu) → Wagen 1 (gebraucht)')
    expect(wegtext({ von: null, vonZustand: null, nach: null, nachZustand: null })).toBe('ohne Bestand')
  })
  it('für den Shop: Bestellnummer und Menge; ohne Nummer die Bezeichnung', () => {
    expect(shopliste([zeile({}), zeile({ bestellnummer: null, bezeichnung: 'Spannzange' })], [20, 2])).toBe('A-1\t20\nSpannzange\t2')
  })
  it('als Tabelle: Sonderzeichen in Anführung, keine Formeln, Tausender ohne Punkt', () => {
    const t = bestelltabelle([zeile({ bestellnummer: '=1+1', hersteller: 'A;B', bezeichnung: 'Platte "scharf"', kurztext: null })], [1250]).split('\r\n')
    expect(t[0]).toBe('Bestellnummer;Hersteller;Bezeichnung;Menge;Unsere Nummer')
    expect(t[1]).toBe('\'=1+1;"A;B";"Platte ""scharf""";1250;WK-000001')
  })
  it('der Durchmesser geht als Zahl in die Adresse, halb Getipptes gar nicht', () => {
    expect(komponentenUrl({ durchmesser: '8,5' })).toBe('/api/werkzeuge/komponenten?durchmesser=8.5')
    expect(komponentenUrl({ durchmesser: 'acht' })).toBe('/api/werkzeuge/komponenten')
  })
})

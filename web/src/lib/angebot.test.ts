import { describe, expect, it } from 'vitest'
import { abweichungen, abweichungText, fehlerImFormular, fehlerzusammenfassung, formularAus, formularZuEingabe, gerechneteZeile, neueMenge, neuePosition, type Angebot, type Mengenzeile } from './angebot'
import { seitencode } from './pfad'
import { berechtigungFuer, hrefFor, parseHash, routeForTcode, type Route } from './router'

const NBSP = '\u00A0'
const zeile = (teil: Partial<Mengenzeile>): Mengenzeile => ({ id: 'z1', menge: 50, einheit: 'STK', einheitText: 'Stk', preiseinheit: 1, ausgangspreis: 18.32, nachlass: null, preis: 18.32, stueckpreis: 18.32, wert: 916, abweichung: null, hinweis: null, ...teil })
export const angebot = (mengen: Mengenzeile[]): Angebot => ({
  id: 'a1', nummer: '2000001', versionsnummer: 1, status: 'Entwurf', partner: '100001', kunde: 'Demokunde', anfrage: 1000001, kundenreferenz: null, betreuer: null, angebotsdatum: '2027-01-12', gueltigBis: '2027-02-11', sprache: 'de', anfragedatum: '2027-01-08', betreuerTelefon: null, betreuerEMail: null, waehrung: 'EUR',
  anschrift: 'Demokunde\nOrt', kopftext: 'Vorgabe', kopftextEigen: false, fusstext: 'Eigen', fusstextEigen: true,
  positionen: [{ id: 'p1', nummer: 10, art: 'Kalkulation', anfrageposition: 1, artikel: 'Z-1', index: 'B', zeichnungsnummer: 'Z-1', kundenSachnummer: null, bezeichnung: 'Buchse', text: null, lieferzeitAt: 15, kalkulation: 7, kalkulationsversion: 1, preisgrund: null, mengen, neuer: null, hinweise: [], werkstoff: 'C45 (1.0503)', oberflaeche: null, gewichtKg: 0.15, bezeichnungEn: null, beistellung: false, eigentum: null, bezug: null, belegzeilen: [], abweichungen: [] }],
  summe: { netto: 916, staffel: false, angebotswert: 916, steuer: null, endbetrag: null }, steuersatz: null, abweichung: { nachlaesse: 0, groesste: null, aufschlaege: 0, ohneKalkulation: 0 }, freigabe: { gruende: [], sperrt: false }, hinweise: [], beleg: null,
  belegfaehig: true, ausgegebenVon: null, ausgegebenAm: null, versandweg: null, versendetVon: null, versendetAm: null, aenderungsgrund: null, verwerfungsgrund: null, versionen: [], erstelltVon: 'x', geaendertAm: '2027-01-12T08:00:00Z', version: 3,
})

describe('Formular', () => {
  it('schickt Sprache, Anfragedatum, Beistellung und Eigentum zurück, wie sie kamen', () => {
    const f = formularAus(angebot([zeile({})]))
    const p = f.positionen[0]
    if (!p) throw new Error('Position fehlt')
    const { eingabe } = formularZuEingabe({ ...f, sprache: 'en', positionen: [{ ...p, bezeichnungEn: ' Bushing ', beistellung: true }] }, 3)
    expect(eingabe).toMatchObject({ sprache: 'en', anfragedatum: '2027-01-08', positionen: [{ bezeichnungEn: 'Bushing', beistellung: true, eigentum: null }] })
  })
  it('schickt einen kalkulierten Preis nicht als Eingabe zurück, einen von Hand schon', () => {
    const { eingabe, fehler } = formularZuEingabe(formularAus(angebot([zeile({}), zeile({ id: 'z2', menge: 200, preis: 15 }), zeile({ id: 'z3', menge: 500, nachlass: 3, preis: 17.77 })])), 3)
    expect(fehler).toEqual({})
    expect(eingabe.positionen[0]?.mengen.map((m) => [m.id, m.menge, m.preis, m.nachlass])).toEqual([['z1', 50, null, null], ['z2', 200, 15, null], ['z3', 500, null, 3]])
  })
  it('hält eigene Texte fest und lässt Vorgabetexte offen', () => {
    const { eingabe } = formularZuEingabe(formularAus(angebot([])), 3)
    expect([eingabe.kopftext, eingabe.fusstext, eingabe.version]).toEqual([null, 'Eigen', 3])
  })
  it('lässt unberührte neue Positionen weg und ordnet Fehler den richtigen zu', () => {
    const f = formularAus(angebot([zeile({})]))
    const leer = neuePosition('Frei')
    const frei = { ...neuePosition('Frei'), bezeichnung: 'Prüfung', mengen: [{ ...neueMenge('STK', 'viele'), preis: '10' }] }
    const { eingabe, fehler, plaetze } = formularZuEingabe({ ...f, positionen: [leer, ...f.positionen, frei] }, 3)
    expect(eingabe.positionen.map((p) => p.bezeichnung)).toEqual(['Buchse', 'Prüfung'])
    expect(plaetze).toEqual([1, 2])
    expect(fehler).toEqual({ 'positionen[2].mengen[0].menge': '„viele“ ist keine Zahl.' })
    const server = fehlerImFormular({ 'positionen[1].preisgrund': 'Woher?', gueltigBis: 'fehlt' }, plaetze)
    expect(server).toEqual({ 'positionen[2].preisgrund': 'Woher?', gueltigBis: 'fehlt' })
    expect(fehlerzusammenfassung(server, [leer, ...f.positionen, frei])).toBe('Position Prüfung: Woher? fehlt')
  })
  it('zeigt nie den Preis einer anderen Zeile', () => {
    const a = angebot([zeile({}), zeile({ id: 'z2', menge: 200, preis: 15 })])
    const f = formularAus(a).positionen[0]
    if (!f) throw new Error('Position fehlt')
    expect(gerechneteZeile(a, [], f, '200')?.preis).toBe(15)
    expect(gerechneteZeile(a, [], f, '75')).toBeNull()
    expect(gerechneteZeile(a, [], neuePosition('Frei'), '50')).toBeNull()
    const neu = neuePosition('Frei')
    expect(gerechneteZeile(a, [neu.key], neu, '50')?.id).toBe('z1')
  })
})

describe('Anzeige', () => {
  it('nennt Nachlass und Aufschlag', () => {
    expect(abweichungText(3)).toBe(`3${NBSP}% Nachlass`)
    expect(abweichungText(-3.71)).toBe(`3,71${NBSP}% Aufschlag`)
    expect(abweichungText(null)).toBe('')
    expect(abweichungen({ abweichung: { nachlaesse: 2, groesste: 7.21, aufschlaege: 1, ohneKalkulation: 0 } })).toBe(`2 Zeilen mit Nachlass, größter 7,21${NBSP}%; 1 Zeile mit Aufschlag`)
  })
})

describe('Adressen und Transaktionscodes', () => {
  it('führen hin und zurück', () => {
    expect(routeForTcode('/nVA22 2000001/2')).toEqual({ page: 'angebot', nummer: '2000001', version: 2 })
    expect(routeForTcode('VA23 2000001')).toEqual({ page: 'angebot', nummer: '2000001', nurAnzeigen: true })
    expect(routeForTcode('VA21')).toEqual({ page: 'angebot-anlegen' })
    const routen: Route[] = [{ page: 'angebote' }, { page: 'angebote', nurAnzeigen: true }, { page: 'angebot-anlegen' }, { page: 'angebot', nummer: '2000001', version: 2 }, { page: 'angebot', nummer: '2000001', nurAnzeigen: true }]
    for (const r of routen) expect(parseHash(hrefFor(r))).toEqual(r)
  })
  it('verlangen das Recht; ohne Änderungsrecht steht der Anzeige-Code da', () => {
    expect(berechtigungFuer({ page: 'angebot-anlegen' })).toBe('angebot.angebot.anlegen')
    expect(berechtigungFuer({ page: 'angebot', nummer: '1' })).toBe('angebot.angebot.sehen')
    expect(seitencode({ page: 'angebote' }, () => false)).toBe('VA23')
    expect(seitencode({ page: 'angebote' }, () => true)).toBe('VA22')
  })
})

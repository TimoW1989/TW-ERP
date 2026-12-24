import { describe, expect, it } from 'vitest'
import { abweichungen, abweichungText, alternativeZu, bestellbar, fehlerImFormular, fehlerzusammenfassung, formularAus, formularZuEingabe, gemeinsamerNachlass, gerechneteZeile, hauptpositionen, mitNachlass, mitOberflaeche, mitZaehlweise, neueMenge, neuePosition, neuerZuschnitt, unfertig, vereinbar, weitereMenge, type Angebot, type Mengenzeile, type PositionFormular } from './angebot'
import { positionAus } from './angebotAnlegen'
import { seitencode } from './pfad'
import { berechtigungFuer, hrefFor, parseHash, routeForTcode, type Route } from './router'

const NBSP = '\u00A0'
const zeile = (teil: Partial<Mengenzeile>): Mengenzeile => ({ id: 'z1', menge: 50, einheit: 'STK', einheitText: 'Stk', preiseinheit: 1, ausgangspreis: 18.32, nachlass: null, preis: 18.32, stueckpreis: 18.32, wert: 916, abweichung: null, hinweis: null, ...teil })
export const angebot = (mengen: Mengenzeile[]): Angebot => ({
  id: 'a1', nummer: '2000001', versionsnummer: 1, status: 'Entwurf', partner: '100001', kunde: 'Demokunde', anfrage: 1000001, kundenreferenz: null, betreuer: null, angebotsdatum: '2027-01-12', gueltigBis: '2027-02-11', sprache: 'de', anfragedatum: '2027-01-08', betreuerTelefon: null, betreuerEMail: null, waehrung: 'EUR',
  anschrift: 'Demokunde\nOrt', kopftext: 'Vorgabe', kopftextEigen: false, fusstext: 'Eigen', fusstextEigen: true,
  positionen: [{ id: 'p1', nummer: 10, art: 'Kalkulation', anfrageposition: 1, artikel: 'Z-1', index: 'B', zeichnungsnummer: 'Z-1', kundenSachnummer: null, bezeichnung: 'Buchse', text: null, lieferzeitAt: 15, kalkulation: 7, kalkulationsversion: 1, preisgrund: null, mengen, neuer: null, hinweise: [], werkstoff: 'C45 (1.0503)', oberflaeche: null, gewichtKg: 0.15, bezeichnungEn: null, beistellung: false, eigentum: null, bezug: null, zaehlweise: 'Normal', zaehlt: true, nachkalkulation: null, sorte: null, farbe: null, rezyklat: null, laengeMm: null, breiteMm: null, staerkeMm: null, ausgangsdickeMm: null, dickentoleranzMm: null, masstoleranzMm: null, kante: null, belegzeilen: [], abweichungen: [] }],
  positionssumme: 916, zuschlaege: [], zuschlagVerdeckt: false, summe: { netto: 916, staffel: false, angebotswert: 916, steuer: null, endbetrag: null }, steuersatz: null, abweichung: { nachlaesse: 0, groesste: null, aufschlaege: 0, ohneKalkulation: 0 }, freigabe: { gruende: [], sperrt: false, status: 'Keine', geaendert: [], angefordertVon: null, angefordertAm: null, bitte: null, entschiedenVon: null, entschiedenAm: null, text: null, darfEntscheiden: false, hindernis: null, erstBeimSichern: false }, abgelaufen: false, nachfassenAm: null, nachfassungen: [], abschluss: null, offenerWert: null, hinweise: [], beleg: null,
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

describe('Zuschnitt, Alternativen und Nachlass', () => {
  const rein: PositionFormular = { ...neuePosition('Zuschnitt'), werkstoff: 'PE1000', sorte: 'REIN', laengeMm: '1.000', breiteMm: '625', staerkeMm: '20', masstoleranzMm: '0,5', oberflaeche: 'Gehobelt' }
  const stamm = () => formularAus(angebot([zeile({})]))
  it('schickt Material und Maße als Zahlen und die Hauptposition als Stelle in der Eingabe', () => {
    const f = stamm()
    const { eingabe } = formularZuEingabe({ ...f, positionen: [neuePosition('Frei'), ...f.positionen, rein, { ...alternativeZu(rein), oberflaeche: 'Pressblank' }] }, 3)
    expect(eingabe.positionen).toHaveLength(3)
    expect(eingabe.positionen[1]).toMatchObject({ art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', laengeMm: 1000, breiteMm: 625, staerkeMm: 20, masstoleranzMm: 0.5, dickentoleranzMm: null, kante: null, zaehlweise: 'Normal', zu: null })
    // Die unberührte Position davor fehlt: Die Stelle zählt in der Eingabe, nicht im Formular.
    expect(eingabe.positionen[2]).toMatchObject({ zaehlweise: 'Alternative', zu: 1, oberflaeche: 'Pressblank' })
  })
  it('liest die Hauptposition aus der Antwort zurück', () => {
    const a = angebot([zeile({})])
    const erste = a.positionen[0]
    if (!erste) throw new Error('Position fehlt')
    a.positionen.push({ ...erste, id: 'p2', nummer: 20, art: 'Zuschnitt', zaehlweise: 'Alternative', bezug: 'p1', laengeMm: 1000.5 })
    const f = formularAus(a)
    expect(f.positionen[1]).toMatchObject({ haupt: f.positionen[0]?.key, laengeMm: '1.000,5' })
    expect(formularZuEingabe(f, 3).eingabe.positionen[1]).toMatchObject({ zu: 0, laengeMm: 1000.5 })
  })
  it('rechnet einen unfertigen Zuschnitt nicht mit, meldet ihn aber beim Sichern', () => {
    const halb = { ...rein, breiteMm: '' }
    expect([unfertig(halb), unfertig(rein), unfertig({ ...rein, staerkeMm: '', ausgangsdickeMm: '25' })]).toEqual([true, false, false])
    const f = { ...stamm(), positionen: [halb] }
    expect([formularZuEingabe(f, 3, true).eingabe.positionen.length, formularZuEingabe(f, 3).eingabe.positionen.length]).toEqual([0, 1])
  })
  it('ein weiterer Zuschnitt übernimmt das Material, nicht die Maße; ohne Maße ist er noch leer', () => {
    const neu = neuerZuschnitt(rein)
    expect(neu).toMatchObject({ werkstoff: 'PE1000', sorte: 'REIN', staerkeMm: '20', laengeMm: '', zaehlweise: 'Normal', haupt: null })
    expect(formularZuEingabe({ ...stamm(), positionen: [neu] }, 3).eingabe.positionen).toEqual([])
  })
  // Alle Felder des Formulars, auch künftige: Die Liste kommt aus der neuen Position selbst.
  const felder = Object.keys(neuePosition('Zuschnitt')).filter((k) => !['key', 'id', 'art', 'nummer', 'ausgang', 'haupt', 'mengen'].includes(k)) as (keyof PositionFormular)[]
  it.each((['Zuschnitt', 'Artikel', 'Frei', 'Text'] as const).flatMap((art) => felder.map((feld) => [art, feld] as const)))('%s, nur „%s“ eingetragen: fällt beim Sichern nicht still weg', (art, feld) => {
    for (const neu of [neuePosition(art), ...(art === 'Zuschnitt' ? [neuerZuschnitt(rein)] : [])]) {
      const wert = feld === 'beistellung' ? true : feld === 'zaehlweise' ? 'Optional' : '7'
      const f = { ...stamm(), positionen: [{ ...neu, [feld]: wert }] }
      expect(formularZuEingabe(f, 3).eingabe.positionen).toHaveLength(1)
      expect(formularZuEingabe({ ...f, positionen: [neu] }, 3).eingabe.positionen).toEqual([])
    }
  })
  it.each([['menge', '12'], ['einheit', 'KGM'], ['preiseinheit', '100'], ['nachlass', '3'], ['preis', '5']])('nur „%s“ in der Mengenzeile: ebenso; eine weitere Menge auch', (feld, wert) => {
    const neu = neuerZuschnitt(rein)
    const mit = (mengen: PositionFormular['mengen']) => formularZuEingabe({ ...stamm(), positionen: [{ ...neu, mengen }] }, 3).eingabe.positionen.length
    expect(mit(neu.mengen.map((z) => ({ ...z, [feld]: wert })))).toBe(1)
    expect(mit([...neu.mengen, neueMenge()])).toBe(1)
    // Getippt und wieder zurückgenommen: unberührt.
    expect(mit(neu.mengen.map((z) => ({ ...z, menge: ' 1 ' })))).toBe(0)
  })
  it('ein weiterer Zuschnitt beginnt mit den üblichen Toleranzen, Kanten und Vorgaben; Sonderangaben der vorigen Position bleiben dort', () => {
    const neu = neuerZuschnitt({ ...rein, farbe: 'natur', oberflaeche: 'Gehobelt', dickentoleranzMm: '± 0,1', masstoleranzMm: '0,2', kante: 'Gefast', rezyklat: 'Neuware', ausgangsdickeMm: '25', kundenSachnummer: '88-1', lieferzeitAt: '3' })
    expect(neu).toMatchObject({ werkstoff: 'PE1000', sorte: 'REIN', farbe: 'natur', staerkeMm: '20', oberflaeche: 'Gehobelt', dickentoleranzMm: '', masstoleranzMm: '', kante: '', rezyklat: '', ausgangsdickeMm: '', kundenSachnummer: '', lieferzeitAt: '' })
  })
  it('eine Sondertoleranz gilt nur für die Oberfläche, für die sie vereinbart ist; ohne Angabe heißt gehobelt', () => {
    const p = { ...rein, oberflaeche: '', dickentoleranzMm: '± 0,1' }
    expect(mitOberflaeche(p, 'Pressblank')).toEqual({ teil: { oberflaeche: 'Pressblank', dickentoleranzMm: '' }, verworfen: '± 0,1' })
    expect(mitOberflaeche(p, 'Gehobelt')).toEqual({ teil: { oberflaeche: 'Gehobelt' }, verworfen: null })
    expect(mitOberflaeche({ ...p, dickentoleranzMm: '' }, 'Pressblank')).toEqual({ teil: { oberflaeche: 'Pressblank' }, verworfen: null })
  })
  it('zu vereinbaren gibt es nur bestellte Teile mit Artikel und Kunden im Stamm, keine Zuschnitte', () => {
    const a = angebot([zeile({})])
    const p = a.positionen[0]
    if (!p) throw new Error('Position fehlt')
    const antwort = { antwort: 'Bestellt' as const, menge: 50, preis: 18.32, preiseinheit: 1, wert: 916, grund: null, text: null }
    const mit = (teil: Partial<typeof p>, partner: string | null = '100001') => vereinbar({ ...a, partner, positionen: [{ ...p, antwort, ...teil }] })
    expect([mit({}), mit({ art: 'Zuschnitt', artikel: null }), mit({ art: 'Frei', artikel: null }), mit({ antwort: { ...antwort, antwort: 'Abgesagt' } }), mit({}, null)]).toEqual([true, false, false, false, false])
  })
  it('eine Meldung, die ihre Position schon nennt, bekommt sie nicht noch einmal', () => {
    const p = { ...rein, nummer: 20 }
    expect(fehlerzusammenfassung({ 'positionen[0].bezeichnung': 'Position 20 braucht eine Bezeichnung.', 'positionen[0].menge': 'Die Menge fehlt.' }, [p])).toBe('Position 20 braucht eine Bezeichnung. Position 20: Die Menge fehlt.')
  })
  it('eine Alternative gehört zur Position davor, nie zu einer anderen Alternative oder zu Text', () => {
    const [a, text] = [{ ...rein, bezeichnung: 'A' }, neuePosition('Text')]
    const b = alternativeZu(a)
    const c = { ...neuePosition('Frei'), bezeichnung: 'C' }
    const alle = [a, b, text, c]
    expect(hauptpositionen(c, alle).map((x) => x.key)).toEqual([a.key])
    expect(mitZaehlweise(c, 'Alternative', alle)).toMatchObject({ zaehlweise: 'Alternative', haupt: a.key })
    expect(mitZaehlweise(c, 'Optional', alle).haupt).toBeNull()
    expect(mitZaehlweise(b, 'Normal', alle).haupt).toBeNull()
  })
  it('ein Nachlass gilt für alle Mengen, eine Zeile bleibt änderbar, eine neue Menge erbt ihn', () => {
    const p = formularAus(angebot([zeile({}), zeile({ id: 'z2', menge: 200, preis: 15 }), zeile({ id: 'z3', menge: 300, ausgangspreis: null, preis: 9 })])).positionen[0]
    if (!p) throw new Error('Position fehlt')
    expect(gemeinsamerNachlass(p)).toBeNull()
    const neu = mitNachlass(p, '3', (z) => z.id !== 'z3')
    expect(neu.mengen.map((z) => [z.nachlass, z.preis])).toEqual([['3', null], ['3', null], ['', '9,00']])
    const zwei = { ...neu, mengen: neu.mengen.slice(0, 2) }
    expect([gemeinsamerNachlass(zwei), weitereMenge(zwei).nachlass]).toEqual(['3', '3'])
    const anders = { ...zwei, mengen: zwei.mengen.map((z, i) => (i === 0 ? { ...z, nachlass: '5' } : z)) }
    expect([gemeinsamerNachlass(anders), weitereMenge(anders).nachlass]).toEqual([null, ''])
  })
  it('übernimmt aus der Preisauskunft alles; bei mehreren Teilen zählt der Zuschnitt', () => {
    const frage = { artikel: null, index: null, kunde: '100001', menge: 10, einheit: 'STK', stichtag: '2027-01-12', preismenge: null, zuschnitt: { laengeMm: 1000, breiteMm: 625, staerkeMm: 20, ausgangsdickeMm: null, teileJeZuschnitt: 1, werkstoff: 'PE1000', sorte: 'REIN', farbe: 'natur', oberflaeche: 'Gehobelt', dickentoleranzMm: 0.2, dickentoleranzMinusMm: null, kante: 'Gefast', rezyklat: 'Neuware' } }
    expect(positionAus(frage, 10)).toMatchObject({ art: 'Zuschnitt', farbe: 'natur', rezyklat: 'Neuware', dickentoleranzMm: 0.2, dickentoleranzMinusMm: null, kante: 'Gefast', text: null, mengen: [{ menge: 10, preiseinheit: null }] })
    expect(positionAus({ ...frage, zuschnitt: { ...frage.zuschnitt, teileJeZuschnitt: 4 } }, 3)).toMatchObject({ text: 'Je Zuschnitt 4 Teile', mengen: [{ menge: 3 }] })
    expect(positionAus({ ...frage, artikel: '70000001', zuschnitt: undefined, preismenge: 100 }, null)).toEqual({ art: 'Artikel', artikel: '70000001', mengen: [{ id: null, menge: 10, einheit: 'STK', preiseinheit: 100, preis: null, nachlass: null }] })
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

describe('Abschluss', () => {
  it('bietet nur an, was sich einzeln bestellen lässt: mit Preis, Einmalkosten kommen mit ihrem Teil', () => {
    const a = angebot([zeile({})])
    const p = a.positionen[0]
    if (!p) throw new Error('Position fehlt')
    const positionen = [p, { ...p, id: 'p2', nummer: 20, art: 'Einmalkosten' as const, bezug: 'p1' }, { ...p, id: 'p3', nummer: 30, art: 'Einmalkosten' as const, bezug: null }, { ...p, id: 'p4', nummer: 40, art: 'Text' as const, mengen: [] }, { ...p, id: 'p5', nummer: 50, mengen: [zeile({ preis: null })] }]
    expect(bestellbar({ positionen }).map((x) => x.nummer)).toEqual([10, 30])
  })
  it('kennt VA25 und OVA2', () => {
    for (const [code, route] of [['VA25', { page: 'angebote-nachfassen' }], ['OVA2', { page: 'angebote-einstellen' }]] as [string, Route][]) {
      expect(routeForTcode(code)).toEqual(route)
      expect(parseHash(hrefFor(route))).toEqual(route)
      expect(seitencode(route, () => true)).toBe(code)
      expect(berechtigungFuer(route)).toBe('angebot.angebot.sehen')
    }
  })
})

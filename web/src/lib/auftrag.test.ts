import { describe, expect, it } from 'vitest'
import { auftrag, auftragsposition, einteilung } from '../testdaten/auftrag'
import { auftraegeUrl, bestellungText, brauchtGrund, fehlertextGesamt, formularAus, formularZuEingabe, gerechnet, LEERES_FORMULAR, neuePosition, preisabweichung, staffelhinweis, zusagenAus } from './auftrag'

const HEUTE = '2027-03-01'

describe('Auftrag: Formular und Eingabe', () => {
  it('ein unveränderter Auftrag geht so zurück, wie er kam; der Preis kommt nicht von Hand', () => {
    const { eingabe, fehler } = formularZuEingabe(formularAus(auftrag()), 3, '100001')
    expect(fehler).toEqual({})
    expect(eingabe).toMatchObject({ version: 3, partner: '100001', bestellnummer: 'B-1' })
    expect(eingabe.positionen[0]).toMatchObject({ id: 'p10', artikel: '50000001', menge: 60, vonHand: false, preis: null })
  })

  it('eine unberührte Zeile zählt nicht, eine halbe stört das Rechnen nicht', () => {
    const f = { ...LEERES_FORMULAR, positionen: [neuePosition('Artikel'), { ...neuePosition('Artikel'), artikel: '50000001' }, { ...neuePosition('Artikel'), artikel: '50000001', menge: '60' }] }
    expect(formularZuEingabe(f, 0, '100001').plaetze).toEqual([1, 2])
    expect(formularZuEingabe(f, 0, '100001', true).plaetze).toEqual([2])
  })

  it('keine Zahl: Der Fehler nennt die Position', () => {
    const f = { ...LEERES_FORMULAR, positionen: [{ ...neuePosition('Frei'), bezeichnung: 'Gestell', menge: 'zwei' }] }
    const { fehler } = formularZuEingabe(f, 0, '100001')
    expect(fehlertextGesamt(fehler, f.positionen)).toContain('Gestell')
    expect(fehler['positionen[0].menge']).toContain('zwei')
  })

  it('eine neue Position übernimmt den Wunschtermin, ein neuer Zuschnitt das Material', () => {
    const platte = { ...neuePosition('Zuschnitt'), werkstoff: 'PE1000', farbe: 'natur', staerkeMm: '20', wunschtermin: '2027-02-01' }
    expect(neuePosition('Zuschnitt', [platte])).toMatchObject({ werkstoff: 'PE1000', farbe: 'natur', staerkeMm: '20', wunschtermin: '2027-02-01', laengeMm: '' })
    expect(neuePosition('Text', [platte]).wunschtermin).toBe('')
  })

  it('das Ergebnis des Servers findet zur neuen Zeile, auch wenn eine dazwischen noch fehlt', () => {
    const alt = formularAus(auftrag()).positionen
    const [halb, ganz] = [neuePosition('Artikel'), { ...neuePosition('Artikel'), artikel: 'x', menge: '1' }]
    const alle = [...alt, halb, ganz]
    const antwort = auftrag({ positionen: [auftragsposition(), auftragsposition({ id: 'neu', nummer: 20 })] })
    const gesendet = [alt[0]?.key ?? 0, ganz.key]
    expect(gerechnet(antwort, gesendet, alle, ganz)?.nummer).toBe(20)
    expect(gerechnet(antwort, gesendet, alle, halb)).toBeUndefined()
  })
})

describe('Auftrag: Termine zusagen', () => {
  it('ohne Eingabe gilt der Vorschlag, mit der Version der Einteilung', () => {
    expect(zusagenAus([auftragsposition()], {}, HEUTE)).toEqual({ zusagen: [{ position: 10, version: 3, termin: '2099-03-26', materialeingang: null, grund: null }], ohne: [] })
  })
  it('was der Vertrieb selbst zusagt oder schon zugesagt ist, bleibt weg; ein überholter Termin nicht', () => {
    const p = (nummer: number, teil: object) => auftragsposition({ nummer, einteilung: einteilung(teil) })
    const { zusagen } = zusagenAus([p(10, { selbst: true }), p(20, { bestaetigterTermin: '2099-04-01' }), p(30, { bestaetigterTermin: '2027-02-01', vorschlag: '2027-03-08' })], {}, HEUTE)
    expect(zusagen.map((z) => [z.position, z.termin])).toEqual([[30, '2027-03-08']])
  })
  it('ohne Vorschlag nennt es die Position statt zu raten', () => {
    expect(zusagenAus([auftragsposition({ einteilung: einteilung({ fruehester: null, vorschlag: null }) })], {}, HEUTE)).toEqual({ zusagen: [], ohne: [10] })
  })
  it('früher als möglich braucht einen Grund, genau der früheste Tag nicht', () => {
    expect(brauchtGrund(auftragsposition(), { termin: '2099-03-25' })).toBe(true)
    expect(brauchtGrund(auftragsposition(), { termin: '2099-03-26' })).toBe(false)
  })
})

describe('Auftrag: Texte und Adressen', () => {
  it('Abweichung vom gefundenen Preis in beide Richtungen', () => {
    expect(preisabweichung(auftragsposition({ abweichungProzent: 5.5, fundpreis: 20 }))).toBe('5,5\u00A0% unter dem gefundenen Preis 20,00')
    expect(preisabweichung(auftragsposition({ abweichungProzent: -5, fundpreis: 20 }))).toContain('über')
    expect(preisabweichung(auftragsposition())).toBe('')
  })
  it('Bestellung am Telefon nennt den Namen, wenn er mitkommt', () => {
    expect(bestellungText(auftrag())).toBe('B-1 vom 04.01.2027')
    expect(bestellungText(auftrag({ bestellart: 'Telefonisch', bestellnummer: null, besteller: 'M. Muster' }))).toBe('am Telefon, M. Muster, 04.01.2027')
  })
  it('die erste Seite steht nicht in der Adresse', () => {
    expect(auftraegeUrl({ wartetAuf: 'Vertrieb', seite: 1 })).toBe('/api/auftrag/auftraege?wartetAuf=Vertrieb')
  })
})

describe('Staffel nach geänderter Menge', () => {
  const vorher = auftragsposition({ menge: 100, fundpreis: 35.22, preiseinheit: 10 })
  it('nennt den neuen und den bisherigen Preis; ein Preis von Hand bleibt', () => {
    const neu = { ...vorher, menge: 500, fundpreis: 31.2 }
    expect(staffelhinweis(vorher, neu)).toBe('Mit der neuen Menge gilt ein anderer Preis: 31,20 je 10 statt 35,22 je 10.')
    expect(staffelhinweis(vorher, { ...neu, vonHand: true })).toContain('Der Preis von Hand bleibt')
  })
  it('schweigt ohne andere Menge oder bei gleichem Preis', () => {
    expect([staffelhinweis(undefined, vorher), staffelhinweis(vorher, { ...vorher, fundpreis: 31.2 }), staffelhinweis(vorher, { ...vorher, menge: 120 }), staffelhinweis(vorher, { ...vorher, menge: 120, fundpreis: null })]).toEqual(['', '', '', ''])
  })
})

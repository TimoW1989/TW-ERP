import { describe, expect, it } from 'vitest'
import { seitencode } from './pfad'
import {
  dickeText, einheitenZu, fehlerImFormular, fehlerzusammenfassung, formularAus, formularZuEingabe, geldText, gruppentext, istLeer, jeText, leereListe, neueStufe, neueZeile, regelstand, regelwert, staffelAusJson,
  type Preisliste, type PreislisteFormular,
} from './preise'
import { berechtigungFuer, hrefFor, parseHash, routeForTcode, type Route } from './router'

const NBSP = '\u00A0'
const mit = (zeilen: PreislisteFormular['zeilen']): PreislisteFormular => ({ ...leereListe(new Date(2027, 2, 15)), zeilen })

describe('Anzeige', () => {
  it('schreibt Preise mit mindestens zwei Nachkommastellen und nie gerundet', () => {
    expect(geldText(6.8, 'EUR')).toBe(`6,80${NBSP}€`)
    expect(geldText(0.0125, 'CHF')).toBe(`0,0125${NBSP}CHF`)
    expect(jeText(1, 'KG')).toBe('kg')
    expect(jeText(100, 'STK')).toBe(`100${NBSP}Stk`)
  })
  it('nennt offene und einzelne Dicken', () => {
    expect(dickeText(null, null)).toBe('alle Dicken')
    expect(dickeText(20, 30)).toBe(`20–30${NBSP}mm`)
    expect(dickeText(20, 20)).toBe(`20${NBSP}mm`)
    expect(dickeText(null, 19.9)).toBe(`bis 19,9${NBSP}mm`)
    expect(dickeText(80, null)).toBe(`ab 80${NBSP}mm`)
  })
  it('liest die Staffel aus dem Protokoll', () => {
    expect(staffelAusJson('[{"abMenge":0,"preis":6.8},{"abMenge":100,"preis":6.2}]')).toBe('6,80; ab 100: 6,20')
    expect(staffelAusJson('[{"ab":1}]')).toBeNull()
    expect(staffelAusJson('Text')).toBeNull()
  })
  it('nennt Wert, Material und Stand eines Zuschlags', () => {
    expect(regelwert({ wert: 0.35, bezug: 'JeKg' })).toBe(`0,35${NBSP}€ je kg`)
    expect(regelwert({ wert: 2.5, bezug: 'Prozent' })).toBe(`2,5${NBSP}%`)
    expect(regelwert({ wert: 0, bezug: 'JeKg' })).toBe('kein Zuschlag')
    const alle = { werkstoff: null, sorte: null, form: null, farbe: null, oberflaeche: null, dickeVon: null, dickeBis: null }
    expect(gruppentext(alle)).toBe('jedes Material')
    expect(gruppentext({ ...alle, werkstoff: 'PE1000', sorte: 'REIN', dickeVon: 20 })).toBe(`PE1000 · REIN · ab 20${NBSP}mm`)
    expect(['2027-01-01', '2027-06-30', '2027-07-01', '2026-12-31'].map((tag) => regelstand({ gueltigAb: '2027-01-01', gueltigBis: '2027-06-30' }, tag))).toEqual(['gilt', 'gilt', 'abgelaufen', 'später'])
  })
  it('stellt die Verkaufseinheit voran', () => {
    expect(einheitenZu({ verkaufseinheit: 'M2', lagereinheit: 'STK', basiseinheit: 'KG', einheiten: [{ einheit: 'STK' }, { einheit: 'M' }] as never })).toEqual(['M2', 'STK', 'KG', 'M'])
    // Platten bestellt der Kunde in Stück, auch wenn der Preis je m² gilt.
    expect(einheitenZu({ form: 'Platte', verkaufseinheit: 'M2', lagereinheit: 'STK', basiseinheit: 'KG', einheiten: [] })[0]).toBe('STK')
    expect(einheitenZu({ form: 'Platte', verkaufseinheit: 'M2', lagereinheit: 'M2', basiseinheit: 'KG', einheiten: [] })[0]).toBe('M2')
    expect(einheitenZu({ verkaufseinheit: null, lagereinheit: 'STK', basiseinheit: 'STK', einheiten: [] })).toEqual(['STK'])
  })
})

describe('Adressen und Transaktionscodes', () => {
  it('führen hin und zurück, mit Version und Anzeige', () => {
    expect(routeForTcode('/nVK12 500001/2')).toEqual({ page: 'preisliste', nummer: '500001', version: 2 })
    expect(routeForTcode('VK13 500001')).toEqual({ page: 'preisliste', nummer: '500001', nurAnzeigen: true })
    for (const r of [{ page: 'preisliste', nummer: '500001', version: 2, nurAnzeigen: true }, { page: 'preisliste', nummer: '500001' }, { page: 'preislisten' }, { page: 'preislisten', nurAnzeigen: true }, { page: 'preisliste-anlegen' }, { page: 'preisauskunft' }, { page: 'preisregeln' }, { page: 'preisliste-einlesen' }, { page: 'preisliste-einlesen', nummer: '500001' }, { page: 'preisliste-druck', nummer: '500001', version: 2 },
      { page: 'preise-aendern' }, { page: 'vereinbarungen' }, { page: 'vereinbarung', nummer: 'V-000001' }] as Route[]) expect(parseHash(hrefFor(r))).toEqual(r)
    expect(routeForTcode('vk19 v-000001')).toEqual({ page: 'vereinbarung', nummer: 'V-000001' })
    expect(berechtigungFuer({ page: 'preise-aendern' })).toBe('preise.liste.freigeben')
    expect(berechtigungFuer({ page: 'preisliste-einlesen' })).toBe('preise.liste.aendern')
    expect(berechtigungFuer({ page: 'vereinbarung', nummer: 'V-000001' })).toBe('preise.liste.sehen')
    expect(berechtigungFuer({ page: 'preisauskunft' })).toBe('preise.liste.sehen')
    expect(routeForTcode('OVK1')).toEqual({ page: 'preisregeln' })
    expect(berechtigungFuer({ page: 'preisregeln' })).toBe('preise.liste.sehen')
    expect(berechtigungFuer({ page: 'preisliste-anlegen' })).toBe('preise.liste.aendern')
    expect(seitencode({ page: 'preisliste', nummer: '500001' }, () => false)).toBe('VK13')
  })
})

describe('Formular', () => {
  it('belegt eine neue Preisgruppe mit Werkstoff, Sorte, Form und Staffelmengen der vorigen vor, nicht mit deren Preisen', () => {
    const vorige = { ...neueZeile('gruppe', 'M2'), werkstoff: 'PE1000', sorte: 'REIN', dickeVon: '10', staffel: [neueStufe('0', '6,80'), neueStufe('100', '6,20')] }
    const neu = neueZeile('gruppe', 'KG', vorige)
    expect(neu).toMatchObject({ werkstoff: 'PE1000', sorte: 'REIN', form: 'Platte', basis: 'M2', dickeVon: '' })
    expect(neu.staffel.map((s) => [s.ab, s.preis])).toEqual([['0', ''], ['100', '']])
    expect(istLeer(neu)).toBe(true)
    expect(neueZeile('artikel', 'KG', vorige)).toMatchObject({ basis: 'STK', werkstoff: '' })
  })
  it('sendet deutsche Zahlen und lässt unberührte Zeilen weg', () => {
    const zeile = { ...neueZeile('gruppe', 'KG'), werkstoff: 'PE1000', sorte: 'REIN', dickeVon: '20', dickeBis: '30', staffel: [neueStufe('0', '6,80'), neueStufe('1.000', '6,2'), neueStufe()] }
    const { eingabe, fehler, zeilennummern } = formularZuEingabe(mit([neueZeile('gruppe', 'KG'), zeile]), 3)
    expect(fehler).toEqual({})
    expect(zeilennummern).toEqual([1])
    expect(eingabe).toMatchObject({ gueltigAb: '2027-03-15', gueltigBis: null, kunde: null, waehrung: null, version: 3 })
    expect(eingabe.zeilen).toEqual([expect.objectContaining({ artikel: null, werkstoff: 'PE1000', farbe: null, dickeVon: 20, dickeBis: 30, preismenge: 1, staffel: [{ abMenge: 0, preis: 6.8 }, { abMenge: 1000, preis: 6.2 }] })])
  })
  it('meldet fehlende und falsche Zahlen an der Zeile des Formulars', () => {
    const { fehler } = formularZuEingabe(mit([
      { ...neueZeile('artikel', 'KG'), artikel: '40000001' },
      { ...neueZeile('gruppe', 'KG'), dickeVon: 'zwanzig', staffel: [neueStufe('0', '5'), neueStufe('100')] },
    ]), 0)
    expect(fehler).toEqual({ 'zeilen[0].staffel': 'Der Preis fehlt.', 'zeilen[1].dickeVon': '„zwanzig“ ist keine Zahl.', 'zeilen[1].staffel': 'Zu jeder Stufe gehören Menge und Preis.' })
    expect(fehlerzusammenfassung(fehler)).toContain('Zeile 2: „zwanzig“ ist keine Zahl.')
  })
  it('ordnet Fehler des Servers trotz ausgelassener Zeilen richtig zu', () => {
    expect(fehlerImFormular({ 'zeilen[0].artikel': 'fehlt', bezeichnung: 'x' }, [2])).toEqual({ 'zeilen[2].artikel': 'fehlt', bezeichnung: 'x' })
  })
  it('ergibt nach dem Laden dieselbe Eingabe', () => {
    const l = {
      id: '1', nummer: '500000', versionsnummer: 1, bezeichnung: 'A', kunde: null, waehrung: 'EUR', gueltigAb: '2027-01-01', gueltigBis: null, bemerkung: null, version: 4,
      zeilen: [{ id: 'z', nr: 1, artikel: '1', index: 'A', artikelBezeichnung: 'x', werkstoff: null, sorte: null, form: null, farbe: null, oberflaeche: null, dickeVon: null, dickeBis: null, basis: 'STK', preismenge: 100, staffel: [{ abMenge: 0, preis: 1234.5678 }], bemerkung: null, mindestpreis: 45.5 }],
    } as unknown as Preisliste
    const { eingabe, fehler } = formularZuEingabe(formularAus(l), 4)
    expect(fehler).toEqual({})
    expect(eingabe.zeilen[0]).toMatchObject({ id: 'z', artikel: '1', index: 'A', preismenge: 100, staffel: [{ abMenge: 0, preis: 1234.5678 }], mindestpreis: 45.5 })
  })
})

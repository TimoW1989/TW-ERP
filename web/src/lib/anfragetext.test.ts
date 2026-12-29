import { describe, expect, it } from 'vitest'
import { istMail, istNachricht, kopfAusText, teileAusText, type Textantwort, type Textwert } from './anfragetext'
import { leererKopf, type Zeilenfeld } from './anfragen'
import { teilzeilen, type Teilzeile } from './teile'
import { angebote, belege, naechstesAngebot, zeileZuDatei, zuPruefen, type Feldwert, type Zeichnungsdatei } from './zeichnungen'

const w = (wert: string, stufe: Textwert['stufe'] = 'Sicher', zeile = 5): Textwert => ({ wert, stufe, quelle: `Mail, Zeile ${zeile}`, zitat: `… ${wert} …`, hinweis: null })
const antwort = (teil: Partial<Textantwort>): Textantwort => ({ stand: 'Gelesen', meldung: null, kunden: [], kopf: {}, positionen: [], anhaenge: [], hinweise: [], ...teil })
const teil = (felder: Partial<Record<Zeilenfeld, Textwert[]>>) => ({ felder })
const wert = (v: string): Feldwert => ({ wert: v, verlaesslichkeit: 'Sicher', herkunft: 'Text', fundstelle: null, hinweis: null })
const zeichnung = (id: string, nummer: string, index: string, werkstoff: string, benennung = 'Buchse'): Zeichnungsdatei => ({
  id, datei: new File(['x'], `${id}.pdf`), stand: 'fertig', verweis: null, meldung: null,
  ergebnis: { stand: 'Gelesen', meldung: null, seiten: 1, gewichtKg: null, hinweise: [], felder: ([['Zeichnungsnummer', nummer], ['Index', index], ['Werkstoff', werkstoff], ['Benennung', benennung]] as const).map(([feld, v]) => ({ feld, stand: v ? 'Gelesen' as const : 'NichtGefunden' as const, vorschlag: v ? wert(v) : null, weitere: [] })) },
})
const erste = (z: readonly Teilzeile[]): Teilzeile => { const [a] = z; if (!a) throw new Error('keine Zeile'); return a }

describe('Nachricht oder Liste', () => {
  it.each([
    ['Sehr geehrte Damen und Herren,\nbitte anbieten: Z-1', true], ['Dear Sir,\nplease quote', true], ['Betreff: Anfrage\nZ-1', true], ['wir brauchen bitte einen Preis für zehn Buchsen aus Messing', true],
    ['Z-1\tA\tBuchse\t10', false], ['Zeichnung;Index;Bezeichnung\nZ-1;A;Buchse für das neue lange Getriebe von Halle 7', false], ['Z-1 A Buchse', false],
  ])('%j → %s', (text, soll) => { expect(istNachricht(text)).toBe(soll) })
  it('Mails nach der Endung', () => { expect(['a.eml', 'B.MSG', 'c.pdf'].map(istMail)).toEqual([true, true, false]) })
})

describe('Kopf aus der Nachricht', () => {
  const a = antwort({ kunden: [{ name: 'Muster GmbH', partner: '10007', stufe: 'Sicher', quelle: 'Die Mailadresse steht im Kundenstamm.' }], kopf: { kundenreferenz: [w('AF-1')], angebotsfrist: [w('22.01.2027', 'Wahrscheinlich')], mengen: [w('10/50/100')], eingang: [w('11.01.2027')] } })
  it('füllt leere Felder samt Partnernummer und sagt je Feld, woher', () => {
    const { teil: t, lagen } = kopfAusText(a, leererKopf(), ['eingang'])
    expect(t).toEqual({ kunde: 'Muster GmbH', partner: '10007', kundenreferenz: 'AF-1', angebotsfrist: '2027-01-22', staffel: '10 50 100', eingang: '2027-01-11' })
    expect([zuPruefen(lagen.kundenreferenz, 'AF-1'), zuPruefen(lagen.angebotsfrist, '2027-01-22')]).toEqual([false, true])
    expect(lagen.kundenreferenz?.quelle).toBe('Mail, Zeile 5: „… AF-1 …“')
  })
  it('Getipptes bleibt; der gelesene Wert steht nur zur Wahl', () => {
    const { teil: t, lagen } = kopfAusText(a, { ...leererKopf(), kunde: 'Andere AG', kundenreferenz: 'X-9' })
    expect(t).not.toHaveProperty('kunde')
    expect(t).not.toHaveProperty('partner')
    expect(t).not.toHaveProperty('kundenreferenz')
    expect(t).not.toHaveProperty('eingang')
    expect(angebote(lagen.kundenreferenz, 'X-9').map((x) => x.wert)).toEqual(['AF-1'])
  })
  it('Unsicheres belegt nichts vor, auch nicht den Kunden', () => {
    const { teil: t, lagen } = kopfAusText(antwort({ kunden: [{ name: 'Fremd GmbH', partner: null, stufe: 'Unsicher', quelle: 'Steht in der Nachricht.' }], kopf: { angebotsfrist: [w('03.02.2027', 'Unsicher'), w('02.03.2027', 'Unsicher')] } }), leererKopf())
    expect(t).toEqual({})
    expect([zuPruefen(lagen.kunde, ''), naechstesAngebot(lagen.angebotsfrist, ''), naechstesAngebot(lagen.angebotsfrist, '2027-02-03')]).toEqual([true, '2027-02-03', '2027-03-02'])
  })
})

describe('Teile aus der Nachricht', () => {
  const teile = [teil({ zeichnungsnummer: [w('ZB-1')], index: [w('B')], bezeichnung: [w('Buchse')], werkstoff: [w('C45')], menge: [w('10/50')] })]
  it('werden Zeilen; dieselbe Nachricht noch einmal verdoppelt nichts', () => {
    const einmal = teileAusText([], teile, [], [])
    expect(erste(einmal).werte).toEqual({ zeichnungsnummer: 'ZB-1', index: 'B', bezeichnung: 'Buchse', werkstoff: 'C45', menge: '10/50', gewicht: '', oberflaeche: '' })
    expect(teileAusText(einmal, teile, [], [])).toHaveLength(1)
  })
  it('zwei Teile gleicher Nummer mit verschiedenem Index bleiben zwei', () => {
    expect(teileAusText([], [...teile, teil({ zeichnungsnummer: [w('ZB-1')], index: [w('C')] })], [], []).map((z) => z.werte.index)).toEqual(['B', 'C'])
  })
  it('Getipptes bleibt, Lücken füllt die Nachricht', () => {
    const [z] = teileAusText(teilzeilen([{ zeichnungsnummer: 'zb 1', werkstoff: 'S235' }]), teile, [], [])
    expect(z?.werte).toMatchObject({ zeichnungsnummer: 'zb 1', werkstoff: 'S235', index: 'B', bezeichnung: 'Buchse' })
    expect(angebote(z?.lage?.werkstoff, 'S235').map((a) => a.wert)).toEqual(['C45'])
  })
  it.each([['erst Mail, dann Zeichnung', true], ['erst Zeichnung, dann Mail', false]])('Widerspruch steht nebeneinander: %s', (_, mailZuerst) => {
    const d = zeichnung('ZB-1', 'ZB-1', 'C', 'C45E')
    const mitDatei = (z: Teilzeile) => belege({ ...z, dateien: [d.id], eigene: z.eigene ?? [] }, [d], [])
    let z: Teilzeile
    if (mailZuerst) {
      const zeilen = teileAusText([], teile, [], [])
      expect(zeileZuDatei(d, zeilen, [d])).toBe(zeilen[0])
      z = mitDatei(erste(zeilen))
    } else z = erste(teileAusText(teilzeilen([{}]).map(mitDatei), teile, [d], []))
    // Kein Index still entschieden; der Werkstoff der Zeichnung steht da, markiert.
    expect(z.werte).toMatchObject({ index: '', werkstoff: 'C45E', bezeichnung: 'Buchse', menge: '10/50' })
    expect(angebote(z.lage?.index, '').map((a) => a.wert)).toEqual(['C', 'B'])
    expect(z.lage?.werkstoff?.pruefen).toContain('Nachricht: C45 (Mail, Zeile 5')
    expect(z.lage?.bezeichnung?.pruefen).toBeNull()
  })
  it('ohne Nummer führt die eindeutige Benennung zur Zeichnung', () => {
    const zeilen = teileAusText([], [teil({ bezeichnung: [w('Handgriff')], menge: [w('5')] })], [], [])
    expect(zeileZuDatei(zeichnung('H', 'HG-7', 'A', 'C45', 'Handgriff'), zeilen, [])).toBe(zeilen[0])
    expect(zeileZuDatei(zeichnung('B', 'HG-8', 'A', 'C45', 'Buchse'), zeilen, [])).toBeNull()
  })
  it('zwei Indizes in derselben Nachricht: keiner vorbelegt, „offen“ als letzter Ausweg', () => {
    const [z] = teileAusText([], [teil({ zeichnungsnummer: [w('ZB-1')], index: [w('B', 'Unsicher'), w('C', 'Unsicher')] })], [], [])
    expect([z?.werte.index, angebote(z?.lage?.index, '').map((a) => a.wert)]).toEqual(['', ['B', 'C', 'offen']])
  })
})

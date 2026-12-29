import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import { bekanntText, dateischluessel, dekodiere, fristText, istOffen, kopfEingabe, leererKopf, mengenAus, nachkalkulationstext, naechsteOffene, neuNachzukalkulieren, positionZuDatei, schemaAus, schemaWert, standText, zeileAusDatei, artikelfolge, type Anfragemappe, type BekannteKalkulation, type Nachkalkulation, type Position, type Zeilenpruefung, type Positionsstatus } from './anfragen'

const position = (nr: number, status: Positionsstatus = 'Offen', mehr: Partial<Position> = {}): Position => ({
  id: `p${nr}`, position: nr, version: 1, artikel: `5000000${nr}`, artikelstatus: 'Vorartikel', zeichnungsnummer: `Z-${nr}`, index: 'A', indexOffen: false, bezeichnung: 'Buchse', werkstoff: null, oberflaeche: null, gewichtKg: null, verfahren: 'drehteil',
  kundenSachnummer: null, bemerkung: null, vorgabe: { staffelmengen: [10], hauptmenge: 10, preiseinheit: 1, kalkulationsschema: null }, eigen: null, wunschtermin: null, lieferzeitAt: null, status, rueckfrage: null, ablehnung: null,
  bearbeiterId: null, bearbeiter: null, kalkulation: null, kalkulationsversion: null, preis: null, bekannt: null, hinweise: [], ...mehr,
})
const PREIS = { menge: 10, preiseinheit: 1, preisJePreiseinheit: 1, positionswert: 10, vorlaeufig: true }

describe('nächste offene Position', () => {
  it('geht weiter und beginnt hinten wieder vorn; fertige, abgelehnte und fremde zählen nicht', () => {
    const l = [position(1), position(2, 'Freigegeben'), position(3, 'NichtMachbar'), position(4, 'InArbeit', { bearbeiterId: 'andere' }), position(5, 'InArbeit', { bearbeiterId: 'ich' }), position(6, 'Kalkuliert')]
    expect(naechsteOffene(l, 'ich')?.position).toBe(1)
    expect(naechsteOffene(l, 'ich', 1)?.position).toBe(5)
    expect(naechsteOffene(l, 'ich', 5)?.position).toBe(1)
    expect(naechsteOffene([position(1)], 'ich', 1)).toBeNull()
  })
  it('Rückfragen kommen zuletzt, fertig kalkulierte mit offener Frage gar nicht', () => {
    const l = [position(1, 'Rueckfrage'), position(2), position(3, 'Rueckfrage', { preis: PREIS })]
    expect(naechsteOffene(l, 'ich')?.position).toBe(2)
    expect(naechsteOffene(l, 'ich', 2)?.position).toBe(1)
    expect(l.map(istOffen)).toEqual([true, true, false])
  })
})

describe('Datei zur Position', () => {
  const l = [position(1, 'Offen', { zeichnungsnummer: '4711-1' }), position(2, 'Offen', { zeichnungsnummer: '4711-10' }), position(3, 'Offen', { zeichnungsnummer: 'SM/88-120', index: 'C' }), position(4, 'Offen', { zeichnungsnummer: 'SM/88-120', index: 'D' })]
  it.each([
    ['4711-1.pdf', 1], ['4711-10_A.pdf', 2], ['4711 1 Rev B.PDF', 1], ['Zeichnung_4711.10.step', 2], ['SM_88-120_D.pdf', 4], ['sm88120c.pdf', 3], ['14711-1.pdf', null], ['4711-12.pdf', null], ['SM_88-120.pdf', null], ['01-distanzbuchse.pdf', null],
  ])('%s → %s', (name, nr) => expect(positionZuDatei(name, l)?.position ?? null).toBe(nr))
  it('kurze Nummern ordnet niemand still zu', () => expect(positionZuDatei('Plan 12.pdf', [position(1, 'Offen', { zeichnungsnummer: '12' })])).toBeNull())
  it('jede Datei, die genau wie die Zeichnung heißt, findet sie', () => fc.assert(fc.property(fc.stringMatching(/^[A-Z]{1,3}-\d{3,6}$/), (nr) => positionZuDatei(`${nr}.pdf`, [position(1, 'Offen', { zeichnungsnummer: nr })])?.position === 1)))
  it.each([['4711-1013_A.pdf', '4711-1013', 'A'], ['4711-1013 Rev B.pdf', '4711-1013', 'B'], ['10023456_03.pdf', '10023456', '03'], ['10023456.pdf', '10023456', '']])('schlägt aus %s Nummer und Index vor', (name, zeichnungsnummer, index) => expect(zeileAusDatei(name)).toEqual({ zeichnungsnummer, index }))
  it('Vergleichsform wie am Server', () => expect(dateischluessel('sm/88–120 .a')).toBe('SM88120A'))
})

describe('Kopf', () => {
  it('leere Felder werden null, die Hauptmenge darf fehlen', () => {
    const { kopf, fehler } = kopfEingabe({ ...leererKopf(new Date(2026, 11, 23)), kunde: ' Muster ', staffel: '200/10, 50', schema: 'STANDARD/2' })
    expect(fehler).toEqual({})
    expect(kopf).toMatchObject({ kunde: 'Muster', kundenreferenz: null, eingang: '2026-12-23', angebotsfrist: null, staffelmengen: [10, 50, 200], hauptmenge: null, kalkulationsschema: { kennung: 'STANDARD', version: 2 } })
  })
  it('nennt jedes falsche Feld', () => expect(Object.keys(kopfEingabe({ ...leererKopf(), staffel: '10 viele', hauptmenge: '0' }).fehler)).toEqual(['kunde', 'staffelmengen', 'hauptmenge']))
  it('Mengen und Schema lesen sich zurück', () => {
    expect(mengenAus('1.000 50')).toEqual([50, 1000])
    expect(mengenAus('')).toEqual([])
    expect(schemaAus(schemaWert({ kennung: 'A/B', version: 3 }))).toEqual({ kennung: 'A/B', version: 3 })
    expect(schemaAus('')).toBeNull()
  })
})

describe('Texte', () => {
  const heute = new Date(2026, 11, 23, 15)
  it.each([['2026-12-23', '23.12.2026 (heute)', true], ['2026-12-20', '20.12.2026 (überschritten)', true], ['2026-12-30', '30.12.2026 (in 7 Tagen)', false], ['2027-03-01', '01.03.2027', false]])('Frist %s', (frist, text, dringend) => expect(fristText(frist, heute)).toEqual({ text, dringend }))
  it('schon kalkuliert nennt Index, Alter und Preis', () => {
    const b: BekannteKalkulation = { artikel: '1', id: 'k', nummer: 12, versionsnummer: 2, status: 'Freigegeben', index: 'B', stand: '', alterTage: 40, losgroesse: 50, preiseinheit: 100, preisJePreiseinheit: 1234.5 }
    expect(bekanntText(b, 'b')).toBe('Schon kalkuliert: 12/2 Index B, freigegeben, 40 Tage alt, 1.234,50 € je 100 Stk bei 50 Stk')
    expect(bekanntText(b, 'C')).toBe('Index B ist schon kalkuliert: 12/2, freigegeben, 40 Tage alt, 1.234,50 € je 100 Stk bei 50 Stk')
  })
  it('CSV aus Windows und mit Kennung', () => {
    expect(dekodiere(new Uint8Array([0x47, 0x72, 0xf6, 0xdf, 0x65]).buffer)).toBe('Größe')
    expect(dekodiere(new TextEncoder().encode('Größe').buffer as ArrayBuffer)).toBe('Größe')
    expect(dekodiere(new Uint8Array([0xff, 0xfe, 0x47, 0x00, 0xf6, 0x00]).buffer)).toBe('Gö')
  })
})

describe('Nachkalkulation', () => {
  const mengen = (neu: string) => [{ was: 'Mengen' as const, alt: '10 / 50 Stk', neu }]
  const nach = (mehr: Partial<Nachkalkulation>): Nachkalkulation => ({ stand: null, aenderungen: mengen('80 Stk'), anfragbar: true, ruecknehmbar: false, vorschlag: null, von: null, am: null, bis: null, version: null, bisher: null, ...mehr })
  const mappe = (...positionen: Position[]) => ({ positionen }) as Anfragemappe

  it('fragt nur, wenn beim Sichern etwas Kalkulationsrelevantes dazukam', () => {
    const [ohne, neu] = [position(1, 'Freigegeben'), position(1, 'Freigegeben', { nachkalkulation: nach({}) })]
    expect(neuNachzukalkulieren(mappe(ohne), mappe(neu))).toEqual([neu])
    // Schon einmal „Später“ gewählt, danach nur ein Text geändert.
    expect(neuNachzukalkulieren(mappe(neu), mappe({ ...neu, bemerkung: 'x' }))).toEqual([])
    const nochmal = position(1, 'Freigegeben', { nachkalkulation: nach({ aenderungen: mengen('90 Stk') }) })
    expect(neuNachzukalkulieren(mappe(neu), mappe(nochmal))).toEqual([nochmal])
    expect(neuNachzukalkulieren(mappe(ohne), mappe(position(1, 'Offen', { nachkalkulation: nach({ stand: 'Angefragt', anfragbar: false }) })))).toEqual([])
  })
  it('sagt an der Position, was läuft', () => {
    const text = (n: Nachkalkulation | null) => nachkalkulationstext(position(1, 'Freigegeben', { kalkulation: 12, nachkalkulation: n }))
    expect(text(null)).toBeNull()
    expect(text(nach({}))).toEqual({ text: 'Seit der Kalkulation geändert, noch nicht nachkalkuliert: Mengen 10 / 50 Stk → 80 Stk', ton: 'warnung' })
    expect(text(nach({ stand: 'Angefragt', bis: '2026-12-28' }))?.text).toBe('Nachkalkulation angefragt bis 28.12.2026: Mengen 10 / 50 Stk → 80 Stk')
    expect(text(nach({ stand: 'Freigegeben', aenderungen: [], version: 2 }))).toEqual({ text: 'Neue Fassung 12/2 ist frei.', ton: 'gut' })
  })
})

describe('Was mit dem Sichern entsteht', () => {
  const p = (befund: string, artikel: string | null = null, bisherigerIndex: string | null = null) => ({ befund, artikel, index: 'C', bisherigerIndex }) as Zeilenpruefung
  const ohne = { ...p('Neu'), index: 'ohne' } as Zeilenpruefung
  const zeilen = (...nummern: string[]) => nummern.map((zeichnungsnummer) => ({ werte: { zeichnungsnummer } })) as Parameters<typeof standText>[1]
  it.each<[string, Zeilenpruefung[], string[], string]>([
    ['eine neue Zeichnung', [p('Neu')], ['Z-1'], '1 Teil: 1 neu.'],
    ['dieselbe neue Zeichnung in zwei Schreibweisen ist ein Artikel', [p('Neu'), p('Neu')], ['Z-1', 'z 1'], '2 Teile: 1 neu, 1 mit neuem Index.'],
    ['neu, vorhanden und neuer Index', [p('Neu'), p('Neu', '50000001'), p('Neu', '50000002', 'B')], ['Z-1', 'Z-2', 'Z-3'], '3 Teile: 1 neu, 1 vorhanden, 1 mit neuem Index.'],
    ['zwei Teile ohne Zeichnung sind zwei Teile', [ohne, ohne, p('Neu')], ['', '', 'Z-1'], '3 Teile: 1 neu, 2 neu ohne Zeichnung.'],
    ['was nichts anlegt, steht dabei', [p('Fehler'), p('Doppelt'), p('SchonInAnfrage', '50000001')], ['', 'Z-2', 'Z-3'], '3 Teile: 2 schon da, 1 unvollständig.'],
  ])('%s', (_name, pruefung, nummern, text) => expect(standText(pruefung, zeilen(...nummern))).toBe(text))

  it.each<[Zeilenpruefung, string, string | null]>([
    [p('Neu'), 'wird neu angelegt', null],
    [ohne, 'wird neu angelegt, ohne Zeichnung', null],
    [p('Fehler'), '', null],
    [p('Neu', '50000001'), 'vorhanden', '50000001'],
    [p('Neu', '50000001', 'B'), 'neuer Index C (bisher B) an', '50000001'],
    [p('IndexNachgereicht', '50000001', 'offen'), 'Index C (bisher offen) an', '50000001'],
  ])('Artikelspalte %#', (pruefung, text, artikel) => expect(artikelfolge(pruefung)).toEqual({ text, artikel }))
})

import { describe, expect, it } from 'vitest'
import { auftrag, auftragsposition, einteilung } from '../testdaten/auftrag'
import { neuePosition, restmenge, teileAuf, teileEingabe, zusagenAus } from './auftrag'
import { aenderungsfehler, aenderungsformular, aenderungZuEingabe, naechsteLieferung, vergleichswert } from './auftragAenderung'

const fest = (teil = {}) => auftragsposition({ status: 'Bestaetigt', menge: 500, einteilung: einteilung({ menge: 500, wunschtermin: '2099-03-01', bestaetigterTermin: '2099-03-01' }), ...teil })
const a = auftrag({ status: 'Bestaetigt', version: 7, positionen: [fest(), fest({ id: 'p20', nummer: 20, menge: 10 })] })

describe('Änderung: Formular und Eingabe', () => {
  it('ohne Änderung geht nichts hinaus', () => expect(aenderungZuEingabe(aenderungsformular(a), a).eingabe.positionen).toEqual([]))

  it('geschickt wird nur, was anders ist, mit der Id der Position', () => {
    const f = aenderungsformular(a)
    f.zeilen[0] = { ...f.zeilen[0]!, menge: '200' }
    f.zeilen[1] = { ...f.zeilen[1]!, storno: 'BedarfEntfallen' }
    const { eingabe, plaetze } = aenderungZuEingabe({ ...f, neue: [{ ...neuePosition('Artikel'), artikel: '50000002', menge: '5' }] }, a)
    expect(eingabe.positionen.slice(0, 2)).toEqual([{ id: 'p10', menge: 200 }, { id: 'p20', storno: 'BedarfEntfallen' }])
    expect(eingabe.positionen[2]?.neu).toMatchObject({ artikel: '50000002', menge: 5 })
    expect(aenderungsfehler({ 'positionen[0].menge': 'x', 'positionen[2].neu.artikel': 'y', grund: 'z' }, plaetze)).toEqual({ 'p10.menge': 'x', 'positionen[0].artikel': 'y', grund: 'z' })
  })

  it('Storno des Rests behält die Antwort auf die Preisfrage, auch beim Weiterbearbeiten', () => {
    const teil = fest({ status: 'Teilgeliefert', einteilungen: [einteilung({ menge: 500, geliefert: 40 })] })
    const b = auftrag({ status: 'Teilgeliefert', positionen: [teil], aenderung: { ausloeser: 'Kunde', grund: null, positionen: [{ position: teil, neu: false, preisBleibt: true, preisfrage: false, vonHand: false, storno: 'Termin' }] } as never })
    expect(aenderungZuEingabe(aenderungsformular(b), b).eingabe.positionen).toEqual([{ id: 'p10', storno: 'Termin', preisBleibt: true }])
  })

  it('leere Menge ist kein Storno', () => {
    const f = aenderungsformular(a)
    f.zeilen[0] = { ...f.zeilen[0]!, menge: '' }
    expect(aenderungZuEingabe(f, a).fehler['p10.menge']).toContain('stornieren')
  })

  it('500 = 200 + Rest 300: Die Summe stimmt immer, auch nach einer neuen Menge', () => {
    const teile = teileAuf(null, '2099-03-01', 1).map((t, i) => (i === 0 ? { ...t, menge: '200' } : { ...t, wunschtermin: '2099-03-15' }))
    expect(restmenge('500', teile)).toBe(300)
    expect(teileEingabe('500', teile)).toEqual({ einteilungen: [{ nummer: 1, menge: 200, wunschtermin: '2099-03-01' }, { nummer: null, menge: 300, wunschtermin: '2099-03-15' }], fehler: null })
    expect(teileEingabe('450', teile).einteilungen[1]?.menge).toBe(250)
    expect(teileEingabe('200', teile).fehler).toContain('nichts übrig')
    const f = aenderungsformular(a)
    f.zeilen[0] = { ...f.zeilen[0]!, teile }
    expect(aenderungZuEingabe(f, a).eingabe.positionen[0]).toMatchObject({ id: 'p10', menge: 500, einteilungen: [{ menge: 200 }, { menge: 300 }] })
  })

  it('nächste Lieferung ist der offene Rest der nächsten Teillieferung: 300 − 250 = 50', () => {
    const teile = [einteilung({ menge: 200, geliefert: 200, erledigt: true, bestaetigterTermin: '2099-03-01' }), einteilung({ nummer: 2, menge: 300, geliefert: 250, bestaetigterTermin: '2099-03-15' })]
    expect(naechsteLieferung(fest({ einteilungen: teile }))).toBe(50)
  })

  it('jede Teillieferung wird für sich zugesagt', () => {
    const teile = [einteilung({ menge: 200 }), einteilung({ nummer: 2, menge: 300, vorschlag: '2099-04-01', version: 9 })]
    expect(zusagenAus([auftragsposition({ einteilungen: teile, einteilung: teile[0]! })], {}).zusagen.map((z) => [z.einteilung, z.version, z.termin])).toEqual([[undefined, 3, '2099-03-26'], [2, 9, '2099-04-01']])
  })

  it('Vergleichswerte im Klartext', () => {
    const stk = () => 'Stk'
    expect(vergleichswert({ betrag: 15.5, je: 10 }, 'EUR', stk)).toBe('15,50\u00A0EUR je 10')
    expect(vergleichswert({ menge: 500, einheit: 'STK', betrag: null, je: 1 }, 'EUR', stk)).toBe('500\u00A0Stk')
    expect(vergleichswert({ teile: [{ menge: 200, tag: '2027-03-01' }, { menge: 300, tag: null }] }, 'EUR', stk)).toBe('200 am 01.03.2027, 300 am noch offen')
    expect(vergleichswert(null, 'EUR', stk)).toBe('–')
  })
})

import { describe, expect, it } from 'vitest'
import type { Detailauftrag } from './api'
import { formularAusAuftrag, formularZuAuftrag, leereAgZeile, leeresKalkulationsFormular, staffelfehler, teilfehler, uebernimmTeil, verschiebeAg } from './kalkulationFormular'
import type { Teilauswahl, Werkstoffauswahl, Zuschnittform } from './kalkulationsteil'
import { ausArtikel, ausWerkstoff, detailvorgabe, leereMatZeile, massText, matZeile, matZuAuftrag, rohteilAusDetail, rohteilWeichtAb, setzePreis, uebernimmRohteil, type MatZeile } from './materialFormular'

const FORMEN: Zuschnittform[] = [
  { form: 'Platte', bezeichnung: 'Platte', masse: [{ feld: 'mass1', bezeichnung: 'Dicke d' }, { feld: 'laenge', bezeichnung: 'Zuschnitt L' }, { feld: 'breite', bezeichnung: 'Zuschnitt B' }] },
  { form: 'StangeRund', bezeichnung: 'Rundstange', masse: [{ feld: 'mass1', bezeichnung: 'Durchmesser Ø' }, { feld: 'laenge', bezeichnung: 'Abschnitt L' }] },
]
const PE: Werkstoffauswahl = { nummer: 'PE1000', bezeichnung: 'PE-UHMW', dichteGcm3: 0.93, zerspanungsgruppe: 'KW', richtpreisEuro: 5.2, richtpreisstand: '2026-12-01' }
const artikel = (mehr: Partial<Teilauswahl> = {}): Teilauswahl => ({
  nummer: '30000001', bezeichnung: 'Platte PE 1000 25 mm', status: 'Freigegeben', zeichnungsteil: false, zeichnungsnummer: null, kunde: null, indizes: [], indexVorschlag: null,
  werkstoff: 'PE1000', werkstoffbezeichnung: 'PE-UHMW', zerspanungsgruppe: 'KW', dichteGcm3: 0.93, stueckgewichtKg: null, form: 'Platte', masse: { mass1: 25, mass2: null, mass3: null, laenge: 3050, breite: 1250 },
  oberflaeche: 'Gehobelt', lagereinheit: 'STK', kalkulationen: 0, ...mehr,
})
const auftrag = (z: MatZeile) => { const fehler: Record<string, string> = {}; return { p: matZuAuftrag(z, 1, FORMEN, fehler), fehler } }
const detail = (werte: Record<string, number>): Detailauftrag => ({ technologie: 'fraesen', regelwerk: 1, kopf: { werte, auswahl: {}, verteilzeitProzent: null, grundruestzeitMin: null, ruestzeitJeWerkzeugMin: null, nebenzeitJeSchnittS: null }, aufspannungen: [] }) as unknown as Detailauftrag

describe('Materialposition', () => {
  it('Artikel bringt Form, Dicke, Dichte und Richtpreis mit, nicht das Plattenformat als Zuschnitt', () => {
    const z = ausArtikel(leereMatZeile(), artikel(), [PE], FORMEN)
    expect(z).toMatchObject({ material: '30000001', quelle: 'artikel', form: 'Platte', werkstoff: 'PE1000', dichte: '0,93', preis: '5,20', herkunft: 'Richtpreis', stand: '2026-12-01', einheit: 'KG' })
    expect(z.masse).toEqual({ mass1: '25', mass2: '', mass3: '', laenge: '', breite: '' })
  })

  it('Kaufteil geht als feste Menge je Teil ein', () => {
    expect(ausArtikel(leereMatZeile(), artikel({ nummer: '70000001', form: 'Teil', werkstoff: null, masse: null }), [PE], FORMEN)).toMatchObject({ art: 'Menge', form: '', einheit: 'STK', preis: '' })
  })

  it('ein Preis von Hand bleibt beim Wechsel des Materials, ein Richtpreis wechselt mit', () => {
    const vonHand = setzePreis(ausWerkstoff(leereMatZeile(), PE), '4,80')
    expect(vonHand).toMatchObject({ herkunft: 'Manuell', stand: '' })
    expect(ausArtikel(vonHand, artikel(), [PE], FORMEN).preis).toBe('4,80')
    expect(ausWerkstoff(ausWerkstoff(leereMatZeile(), PE), { ...PE, nummer: 'POM-C', richtpreisEuro: null }).preis).toBe('')
  })

  it('Auftrag und zurück ist gleich; fremde Maße der Form fallen weg', () => {
    const z = { ...ausArtikel(leereMatZeile(), artikel(), [PE], FORMEN), endstaerke: '23', teile: '4', verschnitt: '5' }
    const mit = { ...z, masse: { ...z.masse, laenge: '500', breite: '300', mass3: '9' } }
    const { p, fehler } = auftrag(mit)
    expect(fehler).toEqual({})
    expect(p).toMatchObject({ artikel: '30000001', mass1: 25, mass3: null, laenge: 500, breite: 300, endstaerke: 23, teileJeZuschnitt: 4, verschnittProzent: 5, preisEuro: 5.2, preisherkunft: 'Richtpreis', kgJeZuschnitt: null })
    expect(auftrag({ ...matZeile(p) }).p).toEqual(p)
    expect(massText(mit)).toBe('500 × 300 × 25 mm')
  })

  it('meldet fehlende Angaben am Feld', () => {
    const z = { ...leereMatZeile(), key: 7, teile: '1,5' }
    expect(Object.keys(auftrag(z).fehler).sort()).toEqual(['mat-7-breite', 'mat-7-laenge', 'mat-7-mass1', 'mat-7-material', 'mat-7-preis', 'mat-7-teile'])
    expect(auftrag({ ...z, beigestellt: true }).fehler['mat-7-preis']).toBeUndefined()
  })

  it('ohne geladene Formen geht kein Maß verloren', () => {
    const z = { ...leereMatZeile(), masse: { mass1: '20', mass2: '', mass3: '', laenge: '500', breite: '300' } }
    expect(matZuAuftrag(z, 1, [], {})).toMatchObject({ mass1: 20, laenge: 500, breite: 300 })
  })
})

describe('Detail und Material', () => {
  const zuschnitt = { ...ausArtikel(leereMatZeile(), artikel(), [PE], FORMEN), masse: { mass1: '25', mass2: '', mass3: '', laenge: '520', breite: '180' }, endstaerke: '20', teile: '4' }

  it('neues Detail bekommt Rohteil (gehobelt: Endstärke), Teile je Zuschnitt und Werkstoffgruppe', () => {
    expect(detailvorgabe([zuschnitt], 'KW')).toEqual({ werte: { rohteilLMm: '520', rohteilBMm: '180', rohteilHMm: '20', teileJeZuschnitt: '4' }, auswahl: { werkstoffgruppe: 'KW' } })
    expect(detailvorgabe([{ ...zuschnitt, form: 'StangeRund', masse: { ...zuschnitt.masse, mass1: '40' } }], null)).toEqual({ werte: { ausgangsdurchmesserMm: '40' }, auswahl: {} })
    expect(detailvorgabe([], null)).toEqual({ werte: {}, auswahl: {} })
  })

  it('Rohteil aus dem Detail wird vorgeschlagen, solange es vom Material abweicht, und behält die dickere Platte als Ausgangsdicke', () => {
    const r = rohteilAusDetail([{ nummer: '0010', detail: null }, { nummer: '0020', detail: detail({ rohteilLMm: 520, rohteilBMm: 180, rohteilHMm: 20, teileJeZuschnitt: 4 }) }])
    expect(r).toMatchObject({ ag: '0020', text: '520 × 180 × 20 mm, 4 Teile je Zuschnitt' })
    if (!r) return
    expect(rohteilWeichtAb(r, [zuschnitt])).toBe(false)
    expect(rohteilWeichtAb(r, [])).toBe(true)
    expect(rohteilWeichtAb(r, [{ ...zuschnitt, teile: '2' }])).toBe(true)
    const [neu] = uebernimmRohteil([{ ...zuschnitt, masse: { ...zuschnitt.masse, laenge: '', breite: '' }, endstaerke: '' }], r)
    expect(neu).toMatchObject({ endstaerke: '20', teile: '4', masse: { mass1: '25', laenge: '520', breite: '180' } })
    expect(uebernimmRohteil([], r)[0]).toMatchObject({ form: 'Platte', endstaerke: '', masse: { mass1: '20' } })
  })

  it('Drehteil: Ausgangs-Ø wird Rundstange', () => {
    const r = rohteilAusDetail([{ nummer: '0010', detail: detail({ ausgangsdurchmesserMm: 40 }) }])
    expect(r?.text).toBe('Rundstange Ø 40 mm')
    if (r) expect(uebernimmRohteil([], r)[0]).toMatchObject({ form: 'StangeRund', masse: { mass1: '40' } })
  })
})

describe('Teil, Staffel, Reihenfolge', () => {
  const leiste = artikel({ nummer: '50000007', bezeichnung: 'Gleitleiste', zeichnungsteil: true, zeichnungsnummer: 'GL-7', kunde: 'Demokunde', indizes: [{ index: 'B', status: 'InArbeit' }, { index: 'A', status: 'Freigegeben' }], indexVorschlag: 'A', stueckgewichtKg: 0.372 })

  it('Artikel füllt Index, Kunde, Bezeichnung und Gewicht; Eigenes bleibt', () => {
    const f = uebernimmTeil(leeresKalkulationsFormular(), leiste, null)
    expect(f).toMatchObject({ bezeichnung: 'Gleitleiste', fertiggewicht: '0,372', teil: { artikel: '50000007', index: 'A', kunde: 'Demokunde', zeichnungsnummer: 'GL-7', ohneArtikel: false } })
    const eigen = uebernimmTeil({ ...f, bezeichnung: 'Meine Leiste', teil: { ...f.teil, index: 'B' } }, leiste, leiste)
    expect(eigen).toMatchObject({ bezeichnung: 'Meine Leiste', teil: { index: 'B' } })
    // Anderer Artikel: Vorschläge des vorigen werden ersetzt.
    expect(uebernimmTeil(f, { ...leiste, nummer: '50000008', bezeichnung: 'Buchse', kunde: null, stueckgewichtKg: null }, leiste)).toMatchObject({ bezeichnung: 'Buchse', teil: { artikel: '50000008', kunde: '' } })
  })

  it('ohne Artikel nur ausdrücklich; gerechnet wird trotzdem', () => {
    const teil = leeresKalkulationsFormular().teil
    expect(Object.keys(teilfehler(teil))).toEqual(['artikel'])
    expect(Object.keys(teilfehler({ ...teil, artikel: '5' }))).toEqual(['index'])
    expect(teilfehler({ ...teil, ohneArtikel: true })).toEqual({})
    const f = { ...leeresKalkulationsFormular(), bezeichnung: 'x', losgroesse: '50', staffel: '200 10 50', arbeitsgaenge: [] }
    expect(formularZuAuftrag(f).auftrag).toMatchObject({ staffelmengen: [10, 200], teil: { artikel: null, ohneArtikel: false } })
  })

  it('Staffel: höchstens zehn ganze Mengen', () => {
    expect(staffelfehler('50 200; 1.000')).toBeNull()
    expect(staffelfehler('50 viel')).toContain('nur ganze Zahlen')
    expect(staffelfehler('0')).toContain('nur ganze Zahlen')
    expect(staffelfehler('1 2 3 4 5 6 7 8 9 10 11')).toContain('Höchstens 10')
  })

  it('verschobene Arbeitsgänge tauschen den Platz, die Nummern bleiben aufsteigend', () => {
    const zeilen = [{ ...leereAgZeile('0010'), bezeichnung: 'Sägen' }, { ...leereAgZeile('0020'), bezeichnung: 'Fräsen' }, { ...leereAgZeile('0030'), bezeichnung: 'Prüfen' }]
    const [a, b] = zeilen
    const neu = verschiebeAg(zeilen, b?.key ?? 0, -1)
    expect(neu.map((z) => `${z.nummer} ${z.bezeichnung}`)).toEqual(['0010 Fräsen', '0020 Sägen', '0030 Prüfen'])
    expect(neu[0]?.key).toBe(b?.key)
    expect(verschiebeAg(neu, b?.key ?? 0, 1)).toEqual(zeilen)
    expect(verschiebeAg(zeilen, a?.key ?? 0, -1)).toEqual(zeilen)
  })

  it('Zeitbezug übersteht Auftrag und zurück', () => {
    const f = { ...leeresKalkulationsFormular(), bezeichnung: 'x', losgroesse: '5', arbeitsgaenge: [{ ...leereAgZeile(), bezeichnung: 'Fräsen', te: '6', ms: '60', zeitbezug: 'JeAufspannung' as const, jeAufspannung: '8' }] }
    const a = formularZuAuftrag(f).auftrag
    expect(a?.arbeitsgaenge[0]).toMatchObject({ zeitbezug: 'JeAufspannung', teileJeAufspannung: 8 })
    if (a) expect(formularAusAuftrag(a).arbeitsgaenge[0]).toMatchObject({ zeitbezug: 'JeAufspannung', jeAufspannung: '8' })
  })
})

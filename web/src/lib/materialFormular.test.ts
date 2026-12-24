import { describe, expect, it } from 'vitest'
import type { Detailauftrag, Materialpreis } from './api'
import { formularAusAuftrag, formularZuAuftrag, leereAgZeile, leeresKalkulationsFormular, staffelfehler, teilfehler, uebernimmTeil, verschiebeAg } from './kalkulationFormular'
import type { Teilauswahl, Werkstoffauswahl, Zuschnittform } from './kalkulationsteil'
import { ausArtikel, ausWerkstoff, brauchtPreis, detailvorgabe, fertigmasse, folgePreis, leereMatZeile, massText, matZeile, matZuAuftrag, ohneAltenPlan, planformular, plattenartikel, preisWeichtAb, rohteilAusDetail, rohteilWeichtAb, setzeEinheit, setzePreis, uebernimmPlan, uebernimmPreis, uebernimmRohteil, type MatZeile } from './materialFormular'
import { preisfrage } from './materialpreise'
import type { Planuebernahme } from './verschnitt'

const FORMEN: Zuschnittform[] = [
  { form: 'Platte', bezeichnung: 'Platte', masse: [{ feld: 'mass1', bezeichnung: 'Dicke d' }, { feld: 'laenge', bezeichnung: 'Zuschnitt L' }, { feld: 'breite', bezeichnung: 'Zuschnitt B' }] },
  { form: 'StangeRund', bezeichnung: 'Rundstange', masse: [{ feld: 'mass1', bezeichnung: 'Durchmesser Ø' }, { feld: 'laenge', bezeichnung: 'Abschnitt L' }] },
]
const PE: Werkstoffauswahl = { nummer: 'PE1000', bezeichnung: 'PE-UHMW', dichteGcm3: 0.93, zerspanungsgruppe: 'KW' }
const artikel = (mehr: Partial<Teilauswahl> = {}): Teilauswahl => ({
  nummer: '30000001', bezeichnung: 'Platte PE 1000 25 mm', status: 'Freigegeben', zeichnungsteil: false, zeichnungsnummer: null, kunde: null, indizes: [], indexVorschlag: null,
  werkstoff: 'PE1000', werkstoffbezeichnung: 'PE-UHMW', zerspanungsgruppe: 'KW', dichteGcm3: 0.93, stueckgewichtKg: null, form: 'Platte', masse: { mass1: 25, mass2: null, mass3: null, laenge: 3050, breite: 1250 },
  oberflaeche: 'Gehobelt', lagereinheit: 'STK', kalkulationen: 0, ...mehr,
})
const preis = (mehr: Partial<Materialpreis> = {}): Materialpreis => ({ preisEuro: 5.2, einheit: 'KG', preisstand: '2026-12-01', gueltigBis: null, preisherkunft: 'Materialpreis', preisstichtag: '2026-12-23', preisnachweis: 'Materialpreis PE1000 ab 01.12.2026', meldung: null, hinweis: null, ...mehr })
const auftrag = (z: MatZeile) => { const fehler: Record<string, string> = {}; return { p: matZuAuftrag(z, 1, FORMEN, fehler), fehler } }
const detail = (werte: Record<string, number>): Detailauftrag => ({ technologie: 'fraesen', regelwerk: 1, kopf: { werte, auswahl: {}, verteilzeitProzent: null, grundruestzeitMin: null, ruestzeitJeWerkzeugMin: null, nebenzeitJeSchnittS: null }, aufspannungen: [] }) as unknown as Detailauftrag

describe('Materialposition', () => {
  it('Artikel bringt Form, Dicke, Dichte mit und fragt nach dem Materialpreis, nicht das Plattenformat als Zuschnitt', () => {
    const z = ausArtikel(leereMatZeile(), artikel(), FORMEN)
    expect(z).toMatchObject({ material: '30000001', quelle: 'artikel', form: 'Platte', werkstoff: 'PE1000', dichte: '0,93', preis: '', herkunft: 'Materialpreis', folgt: 'einheit', einheit: 'KG' })
    expect(z.masse).toEqual({ mass1: '25', mass2: '', mass3: '', laenge: '', breite: '' })
  })

  it('Kaufteil geht als feste Menge je Teil ein', () => {
    expect(ausArtikel(leereMatZeile(), artikel({ nummer: '70000001', form: 'Teil', werkstoff: null, masse: null }), FORMEN)).toMatchObject({ art: 'Menge', form: '', einheit: 'STK', preis: '' })
  })

  it('ein Preis von Hand bleibt beim Wechsel des Materials, einer aus dem Stamm wird neu geholt', () => {
    const vonHand = setzePreis(ausWerkstoff(leereMatZeile(), PE), '4,80')
    expect(vonHand).toMatchObject({ herkunft: 'Manuell', stand: '', folgt: null })
    expect(ausArtikel(vonHand, artikel(), FORMEN)).toMatchObject({ preis: '4,80', herkunft: 'Manuell', folgt: null })
    expect(ausWerkstoff(folgePreis(ausWerkstoff(leereMatZeile(), PE), preis()), { ...PE, nummer: 'POM-C' })).toMatchObject({ preis: '', folgt: 'einheit' })
  })

  it('der Preis folgt dem Stamm mit Einheit, Herkunft und Stichtag, bis einer von Hand kommt', () => {
    const z = folgePreis(ausWerkstoff(leereMatZeile(), PE), preis({ preisEuro: 186, einheit: 'M2' }))
    expect(z).toMatchObject({ preis: '186,00', einheit: 'M2', herkunft: 'Materialpreis', stand: '2026-12-01', nachweis: 'Materialpreis PE1000 ab 01.12.2026', stichtag: '2026-12-23', folgt: 'preis' })
    expect(setzeEinheit(z, 'KG')).toMatchObject({ preis: '', einheit: 'KG', folgt: 'preis' })
    expect(folgePreis(setzePreis(z, '7'), preis())).toMatchObject({ preis: '7', herkunft: 'Manuell' })
    expect(setzeEinheit(setzePreis(z, '7'), 'STK')).toMatchObject({ preis: '7', einheit: 'STK', herkunft: 'Manuell' })
  })

  it('ohne gültigen Preis bleibt das Feld leer, ohne Modul Preise ist er von Hand einzutragen', () => {
    const z = ausWerkstoff(leereMatZeile(), PE)
    const leer = folgePreis(folgePreis(z, preis()), preis({ preisEuro: null, meldung: 'Der Materialpreis ist abgelaufen.' }))
    expect(leer).toMatchObject({ preis: '', folgt: 'preis' })
    expect(auftrag(leer).fehler).not.toHaveProperty(`mat-${leer.key}-preis`)
    expect(auftrag(leer).p.preisEuro).toBeNull()
    const ohneModul = folgePreis(z, null)
    expect(ohneModul).toMatchObject({ preis: '', herkunft: 'Manuell', folgt: null })
    expect(auftrag(ohneModul).fehler).toHaveProperty(`mat-${z.key}-preis`)
  })

  it('eine gesicherte Position folgt nie von selbst, sie weicht ab', () => {
    const z = { ...matZeile(auftrag({ ...folgePreis(ausWerkstoff(leereMatZeile(), PE), preis()), masse: { mass1: '20', mass2: '', mass3: '', laenge: '500', breite: '300' } }).p) }
    expect(folgePreis(z, preis({ preisEuro: 6 }))).toEqual(z)
    expect([preis(), preis({ preisEuro: 6 }), preis({ preisEuro: null }), null, undefined].map((p) => preisWeichtAb(z, p))).toEqual([false, true, false, false, false])
    expect(preisWeichtAb(setzePreis(z, '1'), preis())).toBe(false)
    expect(uebernimmPreis(z, preis({ preisEuro: 6 })).preis).toBe('6,00')
  })

  it('fragt nur nach dem, was den Preis bestimmt', () => {
    const z = ausWerkstoff(leereMatZeile(), PE)
    expect([z, { ...z, beigestellt: true }, leereMatZeile(), setzePreis(z, '3'), setzePreis(z, '')].map(brauchtPreis)).toEqual([true, false, false, false, true])
    expect(preisfrage({ ...z, bezeichnung: 'anders', verschnitt: '9' }, FORMEN)).toBe(preisfrage(z, FORMEN))
    expect(preisfrage({ ...z, masse: { ...z.masse, mass1: '30' } }, FORMEN)).not.toBe(preisfrage(z, FORMEN))
    expect(preisfrage(z, FORMEN)[0]).toBe('+')
  })

  it('Auftrag und zurück ist gleich; fremde Maße der Form fallen weg', () => {
    const z = { ...folgePreis(ausArtikel(leereMatZeile(), artikel(), FORMEN), preis()), endstaerke: '23', teile: '4', verschnitt: '5' }
    const mit = { ...z, masse: { ...z.masse, laenge: '500', breite: '300', mass3: '9' } }
    const { p, fehler } = auftrag(mit)
    expect(fehler).toEqual({})
    expect(p).toMatchObject({ artikel: '30000001', mass1: 25, mass3: null, laenge: 500, breite: 300, endstaerke: 23, teileJeZuschnitt: 4, verschnittProzent: 5, preisEuro: 5.2, preisherkunft: 'Materialpreis', preisstichtag: '2026-12-23', kgJeZuschnitt: null })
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
  const zuschnitt = { ...ausArtikel(leereMatZeile(), artikel(), FORMEN), masse: { mass1: '25', mass2: '', mass3: '', laenge: '520', breite: '180' }, endstaerke: '20', teile: '4' }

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

describe('Rohmaß aus dem Verschnittplan (KA31)', () => {
  const platte = (nummer: string, oberflaeche = 'Gehobelt') => ({ artikel: nummer, bezeichnung: 'Platte', sorte: 'REIN', farbe: 'natur', oberflaeche, dickeMm: 25, laengeMm: 3050, breiteMm: 1250 })
  const u: Planuebernahme = { werkstoff: 'PE1000', laengeMm: 505, breiteMm: 305, plattendickeMm: 25, endstaerkeMm: 23, teileJeZuschnitt: 2, verschnittProzent: 2.65, menge: 24, artikel: [platte('30000001')], nachweis: 'Verschnittplan 24.12.2026: 12 Zuschnitte' }
  const stamm = { artikel: null, werkstoff: PE, formen: FORMEN }

  it('ersetzt den Verschnitt von Hand, statt ihn zu ergänzen, und merkt sich Herkunft und Menge', () => {
    const alt = { ...folgePreis(ausWerkstoff(leereMatZeile(), PE), preis()), verschnitt: '10', teile: '1', masse: { mass1: '30', mass2: '', mass3: '', laenge: '520', breite: '320' } }
    const andere = leereMatZeile()
    const [neu, rest] = uebernimmPlan([alt, andere], alt.key, u, stamm)
    expect(neu).toMatchObject({ key: alt.key, masse: { mass1: '25', laenge: '505', breite: '305' }, endstaerke: '23', teile: '2', verschnitt: '2,65', plan: u.nachweis, planmenge: 24, preis: '5,20' })
    expect(rest).toBe(andere)
    expect(neu && auftrag(neu).p).toMatchObject({ verschnittProzent: 2.65, verschnittnachweis: u.nachweis, verschnittmenge: 24 })
    expect(neu && matZeile(auftrag(neu).p)).toMatchObject({ plan: u.nachweis, planmenge: 24 })
  })
  it('legt ohne Zeile eine an, mit der Platte des Formats; ihr Preis kommt aus dem Stamm', () => {
    expect(uebernimmPlan([], null, u, { ...stamm, artikel: artikel() })).toMatchObject([{ material: '30000001', quelle: 'artikel', folgt: 'einheit', masse: { mass1: '25' }, verschnitt: '2,65' }])
    expect(uebernimmPlan([], null, u, stamm)).toMatchObject([{ material: 'PE1000', quelle: 'werkstoff', form: 'Platte' }])
  })
  it('Preis je Zuschnitt enthält den Verschnitt: 0 %; der Preis von Hand und seine Einheit bleiben', () => {
    const alt = setzeEinheit(setzePreis(ausArtikel(leereMatZeile(), artikel({ nummer: '30000009' }), FORMEN), '12,50'), 'STK')
    expect(uebernimmPlan([alt], alt.key, u, { ...stamm, artikel: artikel() })[0]).toMatchObject({ material: '30000001', preis: '12,50', einheit: 'STK', herkunft: 'Manuell', verschnitt: '0' })
  })
  it('nimmt nur eine eindeutige Platte und zum Hobeln keine pressblanke', () => {
    const beide = { ...u, artikel: [platte('30000001'), platte('30000005', 'Pressblank')] }
    expect(plattenartikel(null, beide)).toBe('30000001')
    expect(plattenartikel(null, { ...beide, endstaerkeMm: null })).toBeNull()
    expect(plattenartikel(ausArtikel(leereMatZeile(), artikel({ nummer: '30000005' }), FORMEN), { ...beide, endstaerkeMm: null })).toBe('30000005')
  })
  it('jede Änderung von Hand am Zuschnitt beendet die Herkunft, der Preis nicht', () => {
    const [z] = uebernimmPlan([], null, u, stamm) as [MatZeile]
    expect(ohneAltenPlan([z], [setzePreis(z, '6')])[0]?.plan).toBe(u.nachweis)
    expect(ohneAltenPlan([z], [setzeEinheit(z, 'M2')])[0]).toMatchObject({ plan: u.nachweis, verschnitt: '2,65' })
    const [jeStueck] = ohneAltenPlan([z], [setzeEinheit(z, 'STK')]) as [MatZeile]
    expect(jeStueck).toMatchObject({ plan: u.nachweis, verschnitt: '0' })
    expect(ohneAltenPlan([jeStueck], [setzeEinheit(jeStueck, 'KG')])[0]).toMatchObject({ plan: '', verschnitt: '0' })
    for (const teil of [{ verschnitt: '5' }, { teile: '1' }, { endstaerke: '' }, { material: 'POM-C' }, { masse: { ...z.masse, laenge: '600' } }]) expect(ohneAltenPlan([z], [{ ...z, ...teil }])[0]).toMatchObject({ plan: '', planmenge: null, ...teil })
  })
  it('Fertigmaße aus Artikel oder Bezeichnung, das kleinste von dreien ist die Dicke; mit Ø keine', () => {
    const d = { mass2: null, mass3: null }
    expect(fertigmasse({ masse: { mass1: 20, laenge: 505, breite: 305, ...d } }, 'egal 1 × 2')).toEqual({ laenge: '505', breite: '305', dicke: '20' })
    expect(fertigmasse(null, 'Leiste 20 × 1.505 x 305,5')).toEqual({ laenge: '1.505', breite: '305,5', dicke: '20' })
    expect(fertigmasse(null, 'Platte 505×305')).toEqual({ laenge: '505', breite: '305', dicke: '' })
    expect([fertigmasse(null, 'Halter 3'), fertigmasse(null, 'Buchse Ø40 × 25'), fertigmasse({ masse: null }, '')]).toEqual([null, null, null])
  })
  it('Plan öffnet mit dem, was die Kalkulation weiß; ein Rohmaß wird nie als Fertigmaß vorgeschlagen', () => {
    const z = { ...ausWerkstoff(leereMatZeile(), PE), masse: { mass1: '25', mass2: '', mass3: '', laenge: '520', breite: '320' }, teile: '4' }
    expect(planformular({ ...z, endstaerke: '23' }, 'PE1000', null, 52, { sorte: 'REIN', farbe: null })).toMatchObject({ nutzung: 'Fertigteil', werkstoff: 'PE1000', sorte: 'REIN', farbe: '', dicke: '23', plattendicke: '25', hobeln: true, zeilen: [{ laenge: '', breite: '', menge: '52', teile: '4' }] })
    expect(planformular(z, 'PE1000', null, null, null)).toMatchObject({ dicke: '25', plattendicke: '', hobeln: false, zeilen: [{ menge: '' }] })
    expect(planformular(null, 'PE1000', { laenge: '505', breite: '305', dicke: '20' }, 12, null)).toMatchObject({ dicke: '20', hobeln: true, zeilen: [{ laenge: '505', breite: '305', menge: '12', teile: '' }] })
  })
})

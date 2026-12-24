import { describe, expect, it, vi } from 'vitest'
import {
  anforderungAus, ergibtText, flaechenzeilen, formatAusPresse, gemerktesAufmass, gueteText, hobeltext, jePlatteText, leeresFormat, leeresFormular, leereZeile, klemmstufen, lagergruppen, meldungenZuordnen, merkeAufmass, naechsterSchluessel, nutzbarText, restgruppen, spannerText, teilegruppen, vorherText, type Planschnitt, type Plattenplan, type Verschnittergebnis, type Zuschnittplan,
} from './verschnitt'

const F = { ...leeresFormular(), werkstoff: 'PE', dicke: '20', zeilen: [{ ...leereZeile(1), laenge: '505', breite: '305,5', menge: '1.200' }] }
const E: Verschnittergebnis = { hindernis: null, plaene: [], platten: 3, mindestplatten: 3, bestmoeglich: true, fehlmenge: 0, schnitte: 1, flaechen: { einsatz: 1, teile: 1, lager: 0, reste: 0, abfall: 0, fugen: 0, rand: 0 }, jePlatte: null }

describe('Verschnittplan (KA31)', () => {
  it('fragt erst, wenn alles Nötige dasteht', () => {
    expect(anforderungAus(leeresFormular()).anfrage).toBeNull()
    expect(anforderungAus({ ...F, dicke: '' }).anfrage).toBeNull()
    expect(anforderungAus({ ...F, werkstoff: '' }).anfrage).toBeNull()
    expect(anforderungAus(F).anfrage).toMatchObject({ werkstoff: 'PE', dickeMm: 20, zeilen: [{ laengeMm: 505, breiteMm: 305.5, menge: 1200, drehen: true, teileJeZuschnitt: null }], fugeMm: null, saege: null })
  })
  it('kommt mit eigenem Format ohne Werkstoff aus', () => {
    const a = anforderungAus({ ...F, werkstoff: '', formate: [{ ...leeresFormat(1), laenge: '1000', breite: '700', anzahl: '1' }] }).anfrage
    expect(a).toMatchObject({ werkstoff: null, formate: [{ laengeMm: 1000, breiteMm: 700, besaeumrandMm: null, anzahl: 1 }] })
  })
  it('meldet am Feld, was keine Zahl ist, und schickt dann nichts', () => {
    const { anfrage, fehler } = anforderungAus({ ...F, fuge: '4.5', zeilen: [leereZeile(1), { ...leereZeile(2), laenge: 'x', breite: '3', menge: '1,5' }] })
    expect(anfrage).toBeNull()
    expect(fehler).toEqual({ fugeMm: 'Bitte Komma verwenden: 4,5.', 'zeilen[1].laengeMm': 'Eine Zahl, zum Beispiel 505 oder 12,5.', 'zeilen[1].menge': 'Eine ganze Zahl.' })
  })
  it('Aufmaß und Teile je Zuschnitt gehen nur bei Fertigteilen hinaus', () => {
    const f = { ...F, aufmass: '5', abstand: '10', zeilen: [{ ...leereZeile(1), laenge: '10', breite: '10', menge: '1', teile: '4' }] }
    expect(anforderungAus(f).anfrage).toMatchObject({ aufmassMm: null, teileabstandMm: null, zeilen: [{ teileJeZuschnitt: null }] })
    expect(anforderungAus({ ...f, nutzung: 'Fertigteil' }).anfrage).toMatchObject({ aufmassMm: 5, teileabstandMm: 10, zeilen: [{ teileJeZuschnitt: 4 }] })
  })
  it('merkt sich das zuletzt übernommene Aufmaß, ein leeres löscht es nicht', () => {
    const speicher = new Map<string, string>()
    vi.stubGlobal('window', { localStorage: { getItem: (k: string) => speicher.get(k) ?? null, setItem: (k: string, v: string) => speicher.set(k, v) } })
    expect(gemerktesAufmass()).toBe('')
    merkeAufmass(' 2,5 ')
    merkeAufmass('')
    expect(gemerktesAufmass()).toBe('2,5')
    vi.unstubAllGlobals()
  })
  it('fragt nach Aufmaß und Abstand, wenn es keine Vorgabe gibt und sonst alles dasteht', () => {
    const f = { ...F, nutzung: 'Fertigteil' as const, zeilen: [{ ...leereZeile(1), laenge: '10', breite: '10', menge: '1', teile: '4' }] }
    const ohne = { aufmassMm: null, teileabstandMm: null }
    expect(Object.keys(anforderungAus(f, ohne).fehler)).toEqual(['aufmassMm', 'teileabstandMm'])
    expect(anforderungAus({ ...f, dicke: '' }, ohne).fehler).toEqual({})
    expect(anforderungAus(f, { aufmassMm: 5, teileabstandMm: 0 }).anfrage).not.toBeNull()
  })
  it('ordnet Meldungen des Servers trotz leerer Zeilen richtig zu', () => {
    const { stellen } = anforderungAus({ ...F, zeilen: [leereZeile(1), ...F.zeilen.map((z) => ({ ...z, key: 2 }))] })
    expect(meldungenZuordnen({ 'zeilen[0].menge': 'zu viel', dickeMm: 'fehlt' }, stellen)).toEqual({ 'zeilen[1].menge': 'zu viel', dickeMm: 'fehlt' })
  })
  it('vergibt Schlüssel, die nach dem Entfernen nicht doppelt sind', () => {
    expect(naechsterSchluessel([])).toBe(1)
    expect(naechsterSchluessel([{ key: 3 }, { key: 1 }])).toBe(4)
  })
  it('sagt ehrlich, was bewiesen ist', () => {
    expect(gueteText(E)).toBe('Bestmöglich: Mit weniger als 3 Platten geht es nicht.')
    expect(gueteText({ ...E, platten: 1 })).toBe('Bestmöglich: Eine Platte genügt.')
    expect(gueteText({ ...E, bestmoeglich: false, platten: 4 })).toBe('Gut, aber nicht bewiesen: Rechnerisch nötig sind mindestens 3 Platten.')
    expect(gueteText({ ...E, bestmoeglich: false, mindestplatten: 1 })).toBe('Gut, aber nicht bewiesen: Rechnerisch nötig ist mindestens eine Platte.')
    expect(gueteText({ ...E, fehlmenge: 4 })).toContain('Es fehlen 4 Zuschnitte')
    expect(jePlatteText(E)).toBeNull()
    expect(jePlatteText({ ...E, jePlatte: { hoechstens: 22, gerade: 20, gedreht: 18, bewiesen: true, ohneSpanner: null } })).toBe('Höchstens 22 Stück je Platte; alle längs 20, alle gedreht 18.')
    expect(jePlatteText({ ...E, jePlatte: { hoechstens: 22, gerade: 20, gedreht: 0, bewiesen: false, ohneSpanner: null } })).toBe('Mindestens 22 Stück je Platte; alle längs 20.')
  })
  it('nennt das Hobeln je Seite', () => {
    const p = { hobeln: { zugabeMm: 5, jeSeiteMm: 2.5, durchgaengeJeSeite: 3, spanMm: 1, spanRichtwert: true } } as Zuschnittplan
    expect(hobeltext(p)).toBe('Beide Seiten hobeln: je 2,5 mm, 3 Durchgänge je Seite bei höchstens 1 mm Span (Schätzwert).')
    expect(hobeltext({ ...p, hobeln: null })).toBeNull()
  })
  it('fasst gleiche Teile und Reste zusammen, unabhängig von der Lage', () => {
    const p = {
      teile: ['2', '1', '1'].map((kennung, nr) => ({ nr, kennung, x: 0, y: 0, laenge: 1, breite: 1, gedreht: false })),
      reste: [{ nr: 1, x: 0, y: 0, laenge: 20, breite: 900, verwertbar: false }, { nr: 2, x: 0, y: 0, laenge: 200, breite: 600, verwertbar: true }, { nr: 3, x: 0, y: 0, laenge: 600, breite: 200, verwertbar: true }],
    } as unknown as Plattenplan
    expect(teilegruppen(p)).toEqual([{ zeile: '1', anzahl: 2 }, { zeile: '2', anzahl: 1 }])
    expect(restgruppen(p)).toEqual([{ mass: '600 × 200', anzahl: 2, verwertbar: true }, { mass: '900 × 20', anzahl: 1, verwertbar: false }])
  })
  const PRESSE = { form: 'BM-1', bezeichnung: 'Form', laengeMm: 6140, breiteMm: 2080, presse: 'Presse', dickeVonMm: 10, dickeBisMm: 100, besaeumrandMm: 15 }
  it('füllt nur Pressplatten mit Lagerplatten auf, abgewählte mit 0', () => {
    const f = { ...F, formate: [formatAusPresse(1, PRESSE)], lagerwahl: { A: { an: false, hoechstens: '7' }, B: { an: true, hoechstens: '3' }, C: { an: true, hoechstens: '' } } }
    expect(anforderungAus(f).anfrage).toMatchObject({ auffuellen: true, formate: [{ laengeMm: 6140, besaeumrandMm: 15, pressplatte: true }], lagergrenzen: [{ artikel: 'A', hoechstens: 0 }, { artikel: 'B', hoechstens: 3 }] })
    expect(anforderungAus({ ...f, auffuellen: false }).anfrage).toMatchObject({ auffuellen: false, lagergrenzen: [] })
    expect(anforderungAus({ ...f, formate: [] }).anfrage).toMatchObject({ auffuellen: false, lagergrenzen: [] })
    expect(anforderungAus({ ...f, lagerwahl: { B: { an: true, hoechstens: 'x' } } }).fehler).toEqual({ 'lagergrenzen.B': 'Eine ganze Zahl.' })
  })
  it('nennt das nutzbare Maß nach dem Besäumen', () => {
    expect(nutzbarText({ laengeMm: 6140, breiteMm: 2080, besaeumrandMm: 15 })).toBe('nutzbar 6.110 × 2.050 mm (Besäumrand 15 mm je Seite)')
    expect(nutzbarText({ laengeMm: 2050, breiteMm: 1020, besaeumrandMm: 0 })).toBeNull()
  })
  it('sagt, wo geklemmt und wann gedreht oder gewendet wird', () => {
    const s = (klemmseite: Planschnitt['klemmseite'], hinten: string | null = null) => ({ ergebnis: 'Zuschnitt 5', haltMm: 505, klemmseite, hinten }) as Planschnitt
    expect(spannerText(s('Rechts'))).toBe('505 rechts')
    expect([vorherText(s('Rechts'), undefined), vorherText(s('Rechts'), s('Rechts')), vorherText(s('Links'), s('Rechts')), vorherText(s('Unten'), s('Links'))]).toEqual(['', '', 'wenden', 'um 90° drehen'])
    expect([ergibtText(s('Rechts')), ergibtText(s('Rechts', 'Streifen 2'))]).toEqual(['Zuschnitt 5', 'Zuschnitt 5 und Streifen 2'])
    expect(klemmstufen({ klemmungen: [{ stufe: 2, art: 'Laengs' }, { stufe: 1, art: 'Quer' }, { stufe: 2, art: 'Laengs' }] } as Plattenplan)).toEqual(['Stufe 1: rechts', 'Stufe 2: unten'])
  })
  it('trennt Lagerplatten von Zuschnitten und den Rand vom Abfall', () => {
    const teil = (kennung: string, lager: boolean) => ({ kennung, lager, laenge: 1020, breite: 2050 })
    const p = { teile: [teil('1', false), teil('30', true), teil('30', true)] } as Plattenplan
    expect(teilegruppen(p)).toEqual([{ zeile: '1', anzahl: 1 }])
    expect(lagergruppen(p)).toEqual([{ artikel: '30', anzahl: 2, mass: '2.050 × 1.020' }])
    expect(flaechenzeilen({ einsatz: 100, teile: 40, lager: 30, reste: 10, abfall: 20, fugen: 5, rand: 12 }).map((z) => z.mm2)).toEqual([40, 30, 10, 8, 12])
  })
})

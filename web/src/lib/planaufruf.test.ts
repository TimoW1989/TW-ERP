import { describe, expect, it } from 'vitest'
import { neueMenge, neuePosition, type PositionFormular } from './angebot'
import { blaetterAusAngebot, blaetterAusPreisfrage, oberflaechenvorschlag, ohneLagerplatte, positionenAusPlan } from './planaufruf'
import { anforderungAus, leeresFormular, leereZeile, uebernahmeAus, type Zuschnittanforderung, type Zuschnittplan, type Zuschnittweg } from './verschnitt'

const zuschnitt = (teil: Partial<PositionFormular> = {}, ...mengen: string[]): PositionFormular => ({
  ...neuePosition('Zuschnitt'), werkstoff: 'PE1000', sorte: 'REIN', farbe: 'natur', laengeMm: '505', breiteMm: '305', staerkeMm: '20', mengen: (mengen.length ? mengen : ['12']).map((m) => neueMenge('STK', m)), ...teil,
})

describe('Verschnittplan aus dem Angebot', () => {
  it('trennt nach Platte und nennt die Position zu jeder Zeile', () => {
    const b = blaetterAusAngebot([zuschnitt({ nummer: 10 }), zuschnitt({ nummer: 20, laengeMm: '1.000' }, '1.200'), zuschnitt({ nummer: 30, farbe: 'schwarz' }), zuschnitt({ nummer: 40, staerkeMm: '30' }), zuschnitt({ nummer: 50, oberflaeche: 'Pressblank' }), zuschnitt({ nummer: 60, rezyklat: 'Rezyklat' })])
    expect(b.map((x) => x.name)).toEqual(['PE1000 REIN natur 20 mm', 'PE1000 REIN schwarz 20 mm', 'PE1000 REIN natur 30 mm', 'PE1000 REIN natur pressblank (ungehobelt) 20 mm', 'PE1000 REIN natur Regenerat 20 mm'])
    expect(b[3]?.formular).toMatchObject({ dicke: '20', plattendicke: '20', hobeln: false })
    expect(b[0]?.hinweise).toEqual(['Zeile 1 = Position 10, Zeile 2 = Position 20.'])
    expect(b[0] && anforderungAus(b[0].formular).anfrage).toMatchObject({ nutzung: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', farbe: 'natur', dickeMm: 20, hobeln: false, plattendickeMm: null, zeilen: [{ laengeMm: 505, menge: 12 }, { laengeMm: 1000, menge: 1200 }] })
  })
  it('Staffel zählt mit der größten Menge, Alternativen und Unfertiges nicht', () => {
    const b = blaetterAusAngebot([zuschnitt({ nummer: 10 }, '10', '100', '50'), zuschnitt({ zaehlweise: 'Alternative' }), zuschnitt({ breiteMm: '' }), zuschnitt({ laengeMm: '4.5' }), neuePosition('Frei'), neuePosition('Text')])
    expect(b).toHaveLength(1)
    expect(b[0]?.formular.zeilen.map((z) => z.menge)).toEqual(['100'])
    expect(b[0]?.hinweise.slice(1)).toEqual(['Alternativen und Zusätze sind nicht dabei.', 'Bei Staffelmengen gilt die größte (Position 10).'])
    expect(blaetterAusAngebot([zuschnitt({ zaehlweise: 'Alternative' })])).toHaveLength(1)
    expect(blaetterAusAngebot([neuePosition('Zuschnitt')])).toEqual([])
  })
  it('dickere Platte heißt hobeln; gefaste Kanten bekommen einen Hinweis', () => {
    const [b] = blaetterAusAngebot([zuschnitt({ staerkeMm: '23', ausgangsdickeMm: '25', kante: 'Gefast' })])
    expect(b?.formular).toMatchObject({ dicke: '23', plattendicke: '25', hobeln: true })
    expect(b?.hinweise[1]).toContain('Kanten gefast')
    expect(blaetterAusAngebot([zuschnitt({ staerkeMm: '', ausgangsdickeMm: '25' })])[0]?.formular).toMatchObject({ dicke: '25', plattendicke: '', hobeln: false })
  })
  it('mehr als 30 Maße werden auf Blätter verteilt', () => {
    const b = blaetterAusAngebot(Array.from({ length: 31 }, (_, i) => zuschnitt({ laengeMm: String(500 + i) })))
    expect(b.map((x) => [x.name, x.formular.zeilen.length])).toEqual([['PE1000 REIN natur 20 mm Teil 1', 30], ['PE1000 REIN natur 20 mm Teil 2', 1]])
  })
})

describe('Verschnittplan aus der Preisauskunft und zurück ins Angebot', () => {
  const frage = { laengeMm: 505, breiteMm: 305.5, staerkeMm: 20, ausgangsdickeMm: null, teileJeZuschnitt: 4, werkstoff: 'PE1000', sorte: null, farbe: null, oberflaeche: null, dickentoleranzMm: null, dickentoleranzMinusMm: null, kante: null, rezyklat: null }
  it('rechnet Teile in ganze Zuschnitte um: 50 ÷ 4 = 12,5, also 13', () => {
    const [b] = blaetterAusPreisfrage(frage, 50)
    expect(b).toMatchObject({ formular: { dicke: '20', zeilen: [{ laenge: '505', breite: '305,5', menge: '13' }] }, hinweise: ['50 Teile, je Zuschnitt 4: 13 Zuschnitte.'] })
    expect(blaetterAusPreisfrage({ ...frage, teileJeZuschnitt: 1 }, 50)[0]).toMatchObject({ hinweise: [], formular: { zeilen: [{ menge: '50' }] } })
  })
  it('sagt vorher, was auf keine Lagerplatte passt und damit eine freie Position braucht', () => {
    const plan = { wege: [{ vonHand: true, laengeMm: 6140, breiteMm: 2080 }, { vonHand: false, laengeMm: 3050, breiteMm: 1250 }] } as Zuschnittplan
    const zeilen = (...masse: [number, number][]) => ({ zeilen: masse.map(([laengeMm, breiteMm]) => ({ laengeMm, breiteMm })) }) as Zuschnittanforderung
    expect(ohneLagerplatte(zeilen([1250, 3050], [505, 305]), plan)).toBeNull()
    expect(ohneLagerplatte(zeilen([505, 305], [1300, 1300]), plan)).toBe('Zeile 2: größer als jede Lagerplatte dieses Plans. Im Angebot dafür eine freie Position mit eigenem Preis anlegen.')
    expect(ohneLagerplatte(zeilen([4000, 500], [1300, 1300]), plan)).toContain('Zeilen 1, 2: größer')
    // Ohne Lagerplatte im Plan ist nichts zu vergleichen.
    expect(ohneLagerplatte(zeilen([4000, 500]), { ...plan, wege: plan.wege.slice(0, 1) })).toBeNull()
    expect(ohneLagerplatte(zeilen([4000, 500]), null)).toBeNull()
  })
  it('Positionen aus dem Plan nennen keinen Preis', () => {
    const a = anforderungAus({ ...leeresFormular(), werkstoff: 'PE1000', sorte: 'REIN', dicke: '20', zeilen: [{ ...leereZeile(1), laenge: '505', breite: '305', menge: '12' }] }).anfrage
    const weg = (...o: string[]) => ({ artikel: o.map((x) => ({ oberflaeche: x })) }) as unknown as Zuschnittweg
    const ohne = { hobeln: null } as unknown as Zuschnittplan
    expect([[ohne, null], [ohne, weg()], [ohne, weg('Pressblank')], [ohne, weg('Pressblank', 'Gehobelt')], [{ hobeln: {} } as Zuschnittplan, weg('Pressblank')]].map(([p, w]) => oberflaechenvorschlag(p as Zuschnittplan, w as Zuschnittweg).wert)).toEqual(['', '', '', 'Gehobelt', 'Gehobelt'])
    expect(a && positionenAusPlan(a, 'Gehobelt')).toEqual([{ oberflaeche: 'Gehobelt', art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', farbe: null, rezyklat: null, laengeMm: 505, breiteMm: 305, staerkeMm: 20, ausgangsdickeMm: null, mengen: [{ id: null, menge: 12, einheit: 'STK', preiseinheit: null, preis: null, nachlass: null }] }])
  })
})

describe('Übernahme in die Kalkulation', () => {
  const a = { nutzung: 'Fertigteil', werkstoff: 'PE1000', dickeMm: 18, zeilen: [{ laengeMm: 495, breiteMm: 295, menge: 12, drehen: true, teileJeZuschnitt: null }] } as unknown as Zuschnittanforderung
  const plan = { plattendickeMm: 20, zuschnitte: [{ zeile: 1, laengeMm: 505, breiteMm: 305, stueck: 12 }] } as unknown as Zuschnittplan
  const weg = { name: '2.050 × 1.020', artikel: [], verschnittProzent: 2.65, lager: [], ergebnis: { hindernis: null, fehlmenge: 0, platten: 1 } } as unknown as Zuschnittweg
  it('nennt Rohmaß, Endstärke, Verschnitt und Herkunft', () => {
    expect(uebernahmeAus(a, plan, weg, '24.12.2026')).toEqual({ werkstoff: 'PE1000', laengeMm: 505, breiteMm: 305, plattendickeMm: 20, endstaerkeMm: 18, teileJeZuschnitt: 1, verschnittProzent: 2.65, menge: 12, artikel: [], nachweis: 'Verschnittplan 24.12.2026: 12 Zuschnitte aus einer Platte 2.050 × 1.020 mm' })
    expect(uebernahmeAus(a, plan, { ...weg, lager: [{ anzahl: 2 }, { anzahl: 1 }] } as Zuschnittweg, 'x')).toMatchObject({ nachweis: 'Verschnittplan x: 12 Zuschnitte aus einer Platte 2.050 × 1.020 mm, dazu 3 Lagerplatten fürs Lager; Abfall nach Fläche geteilt' })
    expect(uebernahmeAus({ ...a, dickeMm: 20 }, plan, weg, '')).toMatchObject({ endstaerkeMm: null })
  })
  it('sagt, warum es nicht geht', () => {
    const mit = (ergebnis: object) => ({ ...weg, ergebnis: { ...weg.ergebnis, ...ergebnis } })
    expect(uebernahmeAus({ ...a, zeilen: [...a.zeilen, ...a.zeilen] }, plan, weg, '')).toHaveProperty('grund', expect.stringContaining('genau einem'))
    expect(uebernahmeAus({ ...a, nutzung: 'Zuschnitt' }, plan, weg, '')).toHaveProperty('grund')
    expect(uebernahmeAus(a, plan, mit({ fehlmenge: 3 }), '')).toHaveProperty('grund', expect.stringContaining('reichen nicht'))
    expect(uebernahmeAus(a, plan, mit({ hindernis: 'Zu groß.' }), '')).toEqual({ grund: 'Zu groß.' })
  })
})

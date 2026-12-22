import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import type { Kostenart, SchemaAuswahl, Schemazeilenvorgabe } from './api'
import { nachfolger, saetzeFuerSchema, schemaAusAuswahl, setzeSchemasatz } from './kalkulationFormular'
import { fasseKostenartenZusammen, fehlerJeFeld, istGeteilt, kostenartenZurWahl, neueZeile, setzeTyp, teileKostenarten, verschiebe, zeileAusVorgabe, zeilenfehler, zeilenmerkmale, zeilenZuVorgaben } from './schema'

const zeile = (z: Partial<Schemazeilenvorgabe> & Pick<Schemazeilenvorgabe, 'nummer' | 'typ'>): Schemazeilenvorgabe => ({
  bezeichnung: `Zeile ${z.nummer}`, kostenarten: [], basis: [], satzProzent: 0, rolle: 'Keine', zwischensumme: false, uebersteuerbar: false, betragEuro: 0, bezug: 'JeStaffelmenge', imAngebotAusweisen: false, ...z,
})
const ZEILEN: Schemazeilenvorgabe[] = [
  zeile({ nummer: '10', typ: 'Kostenart', kostenarten: ['Material'] }),
  zeile({ nummer: '20', typ: 'ZuschlagVomHundert', basis: ['10'], satzProzent: 8, uebersteuerbar: true }),
  zeile({ nummer: '75', typ: 'Festbetrag', betragEuro: 1.5, bezug: 'JeStueck', uebersteuerbar: true }),
  zeile({ nummer: '80', typ: 'Summe', basis: ['10', '20', '75'], rolle: 'Herstellkosten', zwischensumme: true }),
  zeile({ nummer: '90', typ: 'ZuschlagVomHundert', basis: ['80'], satzProzent: 9 }),
]
const auswahl = (kennung: string, v: number, status: SchemaAuswahl['status'], vorgabe = false): SchemaAuswahl => ({ kennung, schemaVersion: v, bezeichnung: kennung, status, vorgabe, zeilen: ZEILEN })

describe('Schemazeilen im Formular', () => {
  it('Vorgabe → Formular → Vorgabe ist verlustfrei', () => {
    expect(zeilenZuVorgaben(ZEILEN.map(zeileAusVorgabe))).toEqual({ zeilen: ZEILEN, fehler: {} })
  })
  it('Basis mit Komma, Semikolon oder Leerzeichen', () => {
    const z = { ...zeileAusVorgabe(ZEILEN[3]!), basis: '10;20  75,' }
    expect(zeilenZuVorgaben([z]).zeilen[0]?.basis).toEqual(['10', '20', '75'])
  })
  it('Satz ohne Zahl: Meldung am Feld wie beim Server', () => {
    const z = { ...zeileAusVorgabe(ZEILEN[1]!), satz: 'acht' }
    expect(zeilenZuVorgaben([z]).fehler).toEqual({ 'zeilen[0].satzProzent': 'Zeile 20: Satz ist keine Zahl.' })
  })
  it('Artwechsel leert Felder, die die neue Art nicht hat', () => {
    const z = setzeTyp(zeileAusVorgabe(ZEILEN[0]!), 'Summe')
    expect(z).toMatchObject({ typ: 'Summe', kostenarten: [], satz: '', uebersteuerbar: false })
    expect(setzeTyp(zeileAusVorgabe(ZEILEN[3]!), 'Festbetrag')).toMatchObject({ basis: '', satz: '0', zwischensumme: false })
  })
  it('neue Zeile hinter der höchsten Nummer im Zehnerschritt', () => {
    expect(neueZeile(ZEILEN.map(zeileAusVorgabe)).nummer).toBe('100')
    expect(neueZeile([]).nummer).toBe('10')
  })
  it('Verschieben behält alle Zeilen (Permutation)', () => {
    fc.assert(fc.property(fc.array(fc.integer(), { maxLength: 12 }), fc.nat(), fc.constantFrom(-1 as const, 1 as const), (xs, i, r) => {
      const neu = verschiebe(xs, xs.length ? i % xs.length : 0, r)
      expect([...neu].sort()).toEqual([...xs].sort())
    }))
  })
  it('Meldungen je Feld und je Zeile', () => {
    const je = fehlerJeFeld([{ feld: 'zeilen[1].basis', meldung: 'A.' }, { feld: 'zeilen[1].basis', meldung: 'B.' }, { feld: 'zeilen[1]', meldung: 'C.' }, { feld: 'zeilen[10].basis', meldung: 'D.' }])
    expect(je['zeilen[1].basis']).toBe('A. B.')
    expect(zeilenfehler(je, 1)).toEqual(['A. B.', 'C.'])
  })
})

describe('Schema und Sätze in der Kalkulation', () => {
  const liste = [auswahl('STANDARD', 1, 'Abgeloest'), auswahl('STANDARD', 2, 'Aktiv', true), auswahl('KUNDE-A', 1, 'Aktiv')]
  it('ohne Wahl das Vorgabeschema, sonst die gewünschte Version', () => {
    expect(schemaAusAuswahl(null, liste, true)).toMatchObject({ kennung: 'STANDARD', schemaVersion: 2 })
    expect(schemaAusAuswahl({ kennung: 'KUNDE-A', version: 1 }, liste, true)).toMatchObject({ kennung: 'KUNDE-A' })
  })
  it('gesicherte Kalkulation behält die abgelöste Version, neue nimmt die aktive', () => {
    expect(schemaAusAuswahl({ kennung: 'STANDARD', version: 1 }, liste, false)?.schemaVersion).toBe(1)
    expect(schemaAusAuswahl({ kennung: 'STANDARD', version: 1 }, liste, true)?.schemaVersion).toBe(2)
    expect(schemaAusAuswahl({ kennung: 'WEG', version: 3 }, liste, true)?.kennung).toBe('STANDARD')
  })
  it('Nachfolger nur für abgelöste Versionen', () => {
    expect(nachfolger(liste[0], liste)?.schemaVersion).toBe(2)
    expect(nachfolger(liste[1], liste)).toBeUndefined()
  })
  it('Satz gleich dem Schemasatz oder leer entfernt die Übersteuerung', () => {
    const z = ZEILEN[1]!
    expect(setzeSchemasatz({}, z, '9')).toEqual({ '20': '9' })
    expect(setzeSchemasatz({ '20': '9' }, z, '8')).toEqual({})
    expect(setzeSchemasatz({ '20': '9' }, z, '')).toEqual({})
    expect(setzeSchemasatz({}, ZEILEN[2]!, '2,5')).toEqual({ '75': '2,5' })
  })
  it('Schemawechsel behält nur übersteuerbare Satzzeilen des neuen Schemas', () => {
    expect(saetzeFuerSchema({ '20': '9', '90': '10', '42': '60' }, liste[1]!)).toEqual({ '20': '9' })
  })
})

describe('Rüsten/Laufen teilen', () => {
  const kosten = (...listen: Kostenart[][]) => listen.map((k, i) => zeileAusVorgabe(zeile({ nummer: String(i), typ: 'Kostenart', kostenarten: k })))
  const arten = (z: ReturnType<typeof kosten> | null) => z?.map((x) => x.kostenarten)

  it('Wahl: gesamt oder geteilt, nie beides', () => {
    expect(kostenartenZurWahl(false)).toEqual(['Material', 'Ruesten', 'Laufen', 'Verbrauch', 'EinmalkostenUmgelegt', 'Fremdleistung'])
    expect(kostenartenZurWahl(true)).toHaveLength(10)
    expect(kostenartenZurWahl(true)).not.toContain('Ruesten')
  })
  it('hin und zurück ergibt dieselben Kostenarten (Eigenschaft)', () => {
    fc.assert(fc.property(fc.array(fc.subarray<Kostenart>(['Material', 'Ruesten', 'Laufen', 'Verbrauch']), { maxLength: 5 }), (listen) => {
      const zurueck = fasseKostenartenZusammen(teileKostenarten(kosten(...listen)))
      expect(arten(zurueck)?.map((k) => [...k].sort())).toEqual(listen.map((k) => [...k].sort()))
    }))
  })
  it('auf Zeilen verteilte Teile lassen sich nicht zusammenfassen', () => {
    const fgk = kosten(['RuestenMaschine', 'RuestenEnergie'], ['RuestenLohn'])
    expect(istGeteilt(fgk)).toBe(true)
    expect(fasseKostenartenZusammen(fgk)).toBeNull()
    expect(istGeteilt(kosten(['Ruesten'], ['Laufen']))).toBe(false)
  })
  it('Merkmale der zugeklappten Zeile', () => {
    expect(zeilenmerkmale(zeileAusVorgabe(ZEILEN[3]!))).toEqual(['Herstellkosten'])
    expect(zeilenmerkmale(zeileAusVorgabe(ZEILEN[1]!))).toEqual(['übersteuerbar'])
    expect(zeilenmerkmale(zeileAusVorgabe(ZEILEN[4]!))).toEqual([])
  })
})

import { describe, expect, it } from 'vitest'
import { leererKopf, type Listenpruefung, type Position } from './anfragen'
import { aendereZeilen, fremdeAenderung, geaenderteTeile, gefuellt, istLeer, kopfmengen, merkeTeil, mischeKopf, mitLeerer, nurZahlen, positionsangaben, teilfehler, teilwert, teilzeilen, type Teilzeile } from './teile'
import { mitDateien } from './teilpruefung'

const position = (teil: Partial<Position> = {}): Position => ({
  id: 'p1', position: 1, version: 3, zeichnungsnummer: 'Z-1', index: 'A', indexOffen: false, bezeichnung: 'Buchse', werkstoff: 'C45', oberflaeche: 'verzinkt', gewichtKg: 1.5, kundenSachnummer: null, bemerkung: null,
  vorgabe: { staffelmengen: [10, 50], hauptmenge: 10, preiseinheit: 1, kalkulationsschema: null }, eigen: null, wunschtermin: null, lieferzeitAt: null, ...teil,
} as Position)

describe('Teile der Anfrage', () => {
  it('am Ende steht immer genau eine leere Zeile, und sie behält ihren Platz', () => {
    const leer = mitLeerer([])
    expect(leer).toHaveLength(1)
    const getippt = mitLeerer(leer.map((z) => ({ ...z, werte: { zeichnungsnummer: 'Z' } })))
    expect(getippt).toHaveLength(2)
    expect(getippt[0]?.key).toBe(leer[0]?.key)
    const geloescht = mitLeerer(getippt.map((z) => ({ ...z, werte: { zeichnungsnummer: ' ' } })))
    expect(geloescht.map((z) => z.key)).toEqual([leer[0]?.key])
    expect(mitLeerer(leer)).toBe(leer)
    // Eine leere Zeile mittendrin bleibt, zählt aber nicht.
    const mitLuecke = mitLeerer([...teilzeilen([{ bezeichnung: 'a' }, {}, { bezeichnung: 'b' }])])
    expect([mitLuecke.length, gefuellt(mitLuecke).length]).toEqual([4, 2])
  })

  it('dazugelegte Zeilen kommen vor die leere', () => {
    const start = mitLeerer([])
    const mehr = aendereZeilen(start, (v) => [...v, ...teilzeilen([{ zeichnungsnummer: 'Z-1' }], 7)])
    expect(mehr.map((z) => [istLeer(z), z.schub])).toEqual([[false, 7], [true, null]])
    expect(mehr.at(-1)?.key).toBe(start[0]?.key)
  })

  it('geerbte Mengen wie am Server: Staffel samt Menge für die Liste, sonst 1', () => {
    expect(kopfmengen({ staffel: '50 10', hauptmenge: '20' })).toBe('10 / 20 / 50')
    expect(kopfmengen({ staffel: '', hauptmenge: '' })).toBe('1')
    expect(kopfmengen({ staffel: '10 x', hauptmenge: '5' })).toBe('5')
  })

  it('nur Zahlen in Zeichnung und Bezeichnung fallen auf', () => {
    expect(nurZahlen({ zeichnungsnummer: '1', index: '2', bezeichnung: '3' })).toBe(true)
    expect(nurZahlen({ zeichnungsnummer: '4711', bezeichnung: 'Buchse' })).toBe(false)
    expect(nurZahlen({ zeichnungsnummer: '4711' })).toBe(false)
  })
})

describe('Geänderte Zellen gesicherter Positionen', () => {
  it('zurück auf den gesicherten Wert ist keine Änderung', () => {
    const p = position()
    const eins = merkeTeil({}, p, 'werkstoff', 'C60')
    expect(eins.p1).toEqual({ werkstoff: { alt: 'C45', neu: 'C60' } })
    expect(geaenderteTeile(eins, [position({ id: 'x' }), p])).toEqual([p])
    expect(merkeTeil(eins, p, 'werkstoff', 'C45')).toEqual({})
  })

  it('zeigt, was jemand anders inzwischen in dieselbe Zelle geschrieben hat', () => {
    const a = merkeTeil({}, position(), 'werkstoff', 'C60').p1
    expect(fremdeAenderung(position(), 'werkstoff', a)).toBeNull()
    expect(fremdeAenderung(position({ werkstoff: '1.4301' }), 'werkstoff', a)).toBe('1.4301')
    expect(fremdeAenderung(position({ werkstoff: 'C60' }), 'werkstoff', a)).toBeNull()
    expect(fremdeAenderung(position({ bezeichnung: 'x' }), 'werkstoff', a)).toBeNull()
  })

  it('Teil ohne Zeichnung: Zellen sind leer; ein Index allein genügt nicht, mit der Nummer geht beides mit', () => {
    const p = position({ zeichnungsnummer: 'OZ-1000012-1', index: 'ohne', indexOffen: false })
    expect([teilwert(p, 'zeichnungsnummer'), teilwert(p, 'index')]).toEqual(['', ''])
    const [nummer, index] = [{ alt: '', neu: 'Z-9' }, { alt: '', neu: 'B' }]
    expect(teilfehler(p, { index })).toEqual({ zeichnungsnummer: 'Die Zeichnungsnummer fehlt.' })
    expect(teilfehler(p, { zeichnungsnummer: nummer })).toEqual({})
    expect(positionsangaben(p, { zeichnungsnummer: nummer, index })).toMatchObject({ zeichnungsnummer: 'Z-9', index: 'B' })
  })

  it('mit einer Datei fehlt die Zeichnungsnummer, ohne Datei ist es ein Teil ohne Zeichnung', () => {
    const z = { befund: 'Neu', index: 'ohne', fehler: {} } as unknown as Listenpruefung['zeilen'][number]
    const pruefung = { neu: 2, nachgereicht: 0, uebersprungen: 0, fehler: 0, zeilen: [z, z] }
    const danach = mitDateien([{ key: 1, werte: { bezeichnung: 'Griff' }, schub: null }, { key: 2, werte: { bezeichnung: 'Griff' }, schub: null, dateien: ['d1'] }] as unknown as Teilzeile[], pruefung)
    expect([danach.neu, danach.fehler, ...danach.zeilen.map((x) => x.befund)]).toEqual([1, 1, 'Neu', 'Fehler'])
  })

  it('schickt den gesicherten Stand mit den geänderten Zellen', () => {
    const p = position({ eigen: { staffelmengen: [10, 50], hauptmenge: 50, preiseinheit: 100, kalkulationsschema: null } })
    expect(teilwert(p, 'menge')).toBe('10 / 50')
    const a = positionsangaben(p, { menge: { alt: '10 / 50', neu: '20/100' }, bezeichnung: { alt: 'Buchse', neu: ' Bolzen ' } })
    expect(a).toMatchObject({ bezeichnung: 'Bolzen', werkstoff: 'C45', oberflaeche: 'verzinkt', gewichtKg: 1.5, eigen: { staffelmengen: [20, 100], hauptmenge: null, preiseinheit: 100 } })
    expect(a).not.toHaveProperty('index')
    // Eine Zahl heißt „nur diese Menge“, die Zeichnungsnummer geht nur mit, wenn sie berichtigt ist.
    expect(positionsangaben(p, { menge: { alt: '10 / 50', neu: '25' } }).eigen).toMatchObject({ staffelmengen: [25], hauptmenge: null })
    expect(positionsangaben(p, { zeichnungsnummer: { alt: 'Z-1', neu: ' Z-2 ' } }).zeichnungsnummer).toBe('Z-2')
    expect(positionsangaben(p, {})).not.toHaveProperty('zeichnungsnummer')
    expect(teilfehler(p, { zeichnungsnummer: { alt: 'Z-1', neu: ' ' } })).toEqual({ zeichnungsnummer: 'Die Zeichnungsnummer fehlt.' })
    // Mengen geleert: wieder wie alle, die eigene Preiseinheit bleibt.
    expect(positionsangaben(p, { menge: { alt: '10 / 50', neu: '' } }).eigen).toEqual({ staffelmengen: null, hauptmenge: null, preiseinheit: 100, kalkulationsschema: null })
    expect(positionsangaben(position(), { index: { alt: 'A', neu: 'B' } }).index).toBe('B')
    expect(positionsangaben(position({ indexOffen: true, index: 'offen' }), { index: { alt: '', neu: 'B' } })).not.toHaveProperty('index')
  })

  it('meldet fehlende und unlesbare Angaben vor dem Senden', () => {
    expect(Object.keys(teilfehler(position(), { bezeichnung: { alt: 'x', neu: ' ' }, index: { alt: 'A', neu: '' }, menge: { alt: '', neu: 'viele' } }))).toEqual(['bezeichnung', 'index', 'menge'])
    expect(teilfehler(position(), { menge: { alt: '10', neu: '' }, werkstoff: { alt: 'C45', neu: '' } })).toEqual({})
  })

  it('„Neu laden“ behält eigene Eingaben im Kopf und nennt doppelt geänderte Felder', () => {
    const stand = { ...leererKopf(), kunde: 'K', bemerkung: 'alt', kundenreferenz: 'r' }
    const r = mischeKopf({ ...stand, bemerkung: 'meine', staffel: '5' }, stand, { ...stand, bemerkung: 'andere', kundenreferenz: 'neu' })
    expect(r.form).toMatchObject({ bemerkung: 'meine', staffel: '5', kundenreferenz: 'neu' })
    expect(r.ueberholt).toEqual(['bemerkung'])
  })
})

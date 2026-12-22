import { describe, expect, it } from 'vitest'
import { hinweis, JETZT } from '../testdaten/update'
import { abstand, naechste, restzeit, sperrt, type Anzeige } from './update'

const V = '2026.12.14'
const T = Date.parse(JETZT)
const MIN = 60_000

describe('Restzeit', () => {
  it.each([
    [5 * MIN, 'in 5 Minuten'],
    [4 * MIN + 1, 'in 5 Minuten'],
    [MIN, 'in einer Minute'],
    [MIN - 1, 'in weniger als einer Minute'],
    [1, 'in weniger als einer Minute'],
    [0, 'gleich'],
    [-MIN, 'gleich'],
  ])('%d ms → %s', (rest, text) => {
    expect(restzeit(new Date(T + rest).toISOString(), T)).toBe(text)
  })
})

describe('Anzeige des Updates', () => {
  const folge = (antworten: (ReturnType<typeof hinweis> | null)[], start: Anzeige = { art: 'keine' }, jetzt = T) =>
    antworten.reduce<Anzeige[]>((liste, a) => [...liste, naechste(liste.at(-1) ?? start, a, V, jetzt)], []).map((a) => a.art)

  it('Vorlauf, Laden, Sperre, Neustart, neue Version', () => {
    expect(folge([
      hinweis(null), hinweis({}), hinweis({ status: 'beauftragt' }), hinweis({ status: 'beauftragt', schritt: 'holen' }), hinweis({ status: 'beauftragt', schritt: 'sichern' }),
      null, null, hinweis(null, '2026.12.15'),
    ])).toEqual(['keine', 'geplant', 'beginnt', 'beginnt', 'gesperrt', 'gesperrt', 'gesperrt', 'neu'])
  })

  it('nach dem Rückfall gleiche Version: Hinweis bleibt, bis man ihn schließt', () => {
    expect(folge([hinweis({ status: 'beauftragt', schritt: 'migrieren' }), null, hinweis({ status: 'beauftragt', schritt: 'rueckfall' }), hinweis(null), hinweis(null)]))
      .toEqual(['gesperrt', 'gesperrt', 'gesperrt', 'zurueck', 'zurueck'])
  })

  it('Verbindungsabbruch ohne Update sperrt nichts', () => {
    expect(folge([null, hinweis(null), null])).toEqual(['keine', 'keine', 'keine'])
    // Vorlauf läuft noch: auch dann ist es kein Neustart.
    expect(naechste({ art: 'geplant', lauf: { ...hinweis({}).lauf! } }, null, V, T).art).toBe('geplant')
    expect(naechste({ art: 'geplant', lauf: { ...hinweis({}).lauf! } }, null, V, T + 6 * MIN)).toMatchObject({ art: 'gesperrt', getrennt: true })
  })

  it('merkt sich den Beginn der Sperre und ob die Verbindung fehlt', () => {
    const a = naechste({ art: 'keine' }, hinweis({ status: 'beauftragt', schritt: 'sichern' }), V, T)
    const b = naechste(a, null, V, T + MIN)
    const c = naechste(b, hinweis({ status: 'beauftragt', schritt: 'pruefen' }), V, T + 2 * MIN)
    expect([a, b, c]).toMatchObject([{ getrennt: false, seit: T }, { getrennt: true, seit: T }, { getrennt: false, seit: T }])
  })

  it('abgebrochener Vorlauf verschwindet ohne Meldung', () => {
    expect(folge([hinweis({}), hinweis(null)])).toEqual(['geplant', 'keine'])
  })

  it('sperrt erst ab der Sicherung', () => {
    expect((['holen', 'sichern', 'stoppen', 'rueckfall'] as const).map((schritt) => sperrt(hinweis({ status: 'beauftragt', schritt }).lauf))).toEqual([false, true, true, true])
    expect(sperrt(hinweis({}).lauf)).toBe(false)
  })

  it('fragt selten, solange nichts ansteht, und zum Termin genau', () => {
    expect(abstand({ art: 'keine' }, T)).toBe(20_000)
    const geplant: Anzeige = { art: 'geplant', lauf: hinweis({}).lauf! }
    expect(abstand(geplant, T)).toBe(10_000)
    expect(abstand(geplant, T + 5 * MIN - 4_000)).toBe(4_000)
    expect(abstand(geplant, T + 6 * MIN)).toBe(1_500)
  })
})

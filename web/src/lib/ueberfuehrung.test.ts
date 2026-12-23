import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import { anzulegen, base64, fundstellenText, importhindernis, LEERE_WAHL, mitEindeutigen, zuordnungenAus, type Importvorschau, type Importzeile, type Zuordnungsliste } from './ueberfuehrung'

const text = (t: string) => ({ text: t, bezug: 'Kunde' as const, anzahl: 1, fundstellen: [] })
const vorschlag = (nummer: string, eindeutig: boolean) => ({ nummer, name: 'Muster', plz: null, ort: null, grund: 'gleicher Name', eindeutig })
const LISTE: Zuordnungsliste = {
  schreibweisen: 3, objekte: 3, gruppen: [
    { schluessel: 'muster', bezug: 'Kunde', anzahl: 2, texte: [text('Muster'), text('MUSTER GmbH')], vorschlaege: [vorschlag('100001', true), vorschlag('100002', false)] },
    { schluessel: 'beispiel', bezug: 'Kunde', anzahl: 1, texte: [text('Beispiel')], vorschlaege: [vorschlag('100003', false)] },
  ],
}

describe('Zuordnungsliste', () => {
  it('übernimmt nur eindeutige Vorschläge und überschreibt keine eigene Wahl', () => {
    const wahl = mitEindeutigen(LISTE, { 'Kunde\nMuster': '100009', 'Kunde\nBeispiel': '' })
    expect(wahl).toEqual({ 'Kunde\nMuster': '100009', 'Kunde\nMUSTER GmbH': '100001' })
    expect(zuordnungenAus(LISTE, wahl)).toEqual([{ text: 'Muster', bezug: 'Kunde', partner: '100009' }, { text: 'MUSTER GmbH', bezug: 'Kunde', partner: '100001' }])
  })

  it('schickt nichts, was nicht mehr in der Liste steht', () => expect(zuordnungenAus(LISTE, { 'Kunde\nWeg': '100001' })).toEqual([]))

  it('nennt Fundstellen in Ein- und Mehrzahl', () => expect(fundstellenText([
    { objektart: 'Artikel', anzahl: 14, beispiele: [] }, { objektart: 'Kalkulation', anzahl: 1, beispiele: [] }, { objektart: 'Anfrage', anzahl: 2, beispiele: [] }, { objektart: 'Fremdarbeitsgang', anzahl: 2, beispiele: [] },
  ])).toBe('14 Artikel, 1 Kalkulation, 2 Anfragen, 2 Fremdarbeitsgänge'))
})

const zeile = (nr: number, befund: Importzeile['befund']): Importzeile => ({ zeile: nr, befund, name: 'x', ort: null, rollen: ['Kunde'], aktiv: false, grund: null, partner: null, meldungen: [], hinweise: [] })
const vorschau = (v: Partial<Importvorschau>): Importvorschau => ({ problem: null, zeichensatz: 'Utf8', trennzeichen: ';', mitKopf: true, gemerkt: false, spalten: [], hinweise: [], gesamt: 0, neu: 0, vorhanden: 0, pruefen: 0, fehler: 0, zeilen: [], ...v })

describe('Einlesen', () => {
  const v = vorschau({ gesamt: 7, neu: 2, pruefen: 3, vorhanden: 1, fehler: 1, zeilen: [zeile(3, 'Pruefen'), zeile(4, 'Pruefen'), zeile(5, 'Pruefen'), zeile(6, 'Vorhanden'), zeile(7, 'Fehler')] })

  it('zählt neue und entschiedene Zeilen, nichts anderes', () => {
    expect(anzulegen(v, LEERE_WAHL)).toBe(2)
    expect(anzulegen(v, { ...LEERE_WAHL, anlegen: [4, 6, 7, 99] })).toBe(3)
    expect(anzulegen(v, { ...LEERE_WAHL, alleAnlegen: true, anlegen: [4] })).toBe(5)
  })

  it('sagt, was noch fehlt', () => {
    expect(importhindernis(v, LEERE_WAHL)).toContain('Eine Zeile ist fehlerhaft')
    expect(importhindernis(v, { ...LEERE_WAHL, fehlerAuslassen: true })).toBeNull()
    expect(importhindernis(vorschau({ gesamt: 1, vorhanden: 1 }), LEERE_WAHL)).toContain('nichts anzulegen')
    expect(importhindernis(vorschau({ problem: 'Der Name fehlt.' }), LEERE_WAHL)).toBe('Der Name fehlt.')
  })

  it('kodiert beliebige Bytes verlustfrei, auch über mehrere Stücke', () => {
    fc.assert(fc.property(fc.uint8Array({ maxLength: 200 }), (b) => { expect([...Uint8Array.from(atob(base64(b)), (z) => z.charCodeAt(0))]).toEqual([...b]) }))
    const gross = Uint8Array.from({ length: 100_001 }, (_, i) => i % 256)
    expect(atob(base64(gross))).toHaveLength(100_001)
  })
})

import { describe, expect, it } from 'vitest'
import { dublettenUrl, haeltAn, merkmaleText, mitGrund, vergleicheMitgebracht, verwendungszeilen, zuVerwenden, type Gruppenartikel } from './dubletten'
import { eindeutigVorhanden, mitVorhandenem, type Zeilenpruefung } from './anfragen'
import { leeresArtikelformular, type Dublette } from './material'

const d = (x: Partial<Dublette>): Dublette => ({ nummer: '30000001', bezeichnung: 'Platte', status: 'Freigegeben', gesperrt: false, grund: 'gleiche Maße', sicher: true, neuerIndex: false, nachfolger: null, kunde: null, ...x })
const aehnlich = (artikel: string, zeichnungsnummer: string | null, index: string | null = null) => ({ artikel, bezeichnung: 'Buchse', grund: 'andere Schreibweise', zeichnungsnummer, index })

describe('Dubletten', () => {
  it('nur ein sicherer Treffer ohne Grund hält an; Leerzeichen sind kein Grund', () => {
    expect([haeltAn([], ''), haeltAn([d({ sicher: false })], ''), haeltAn([d({})], '  '), haeltAn([d({})], 'andere Charge')]).toEqual([false, false, true, false])
  })
  it('der Grund nennt die gesehenen sicheren Treffer; ohne Grund bleibt die Eingabe unverändert', () => {
    const e = { bezeichnung: 'X' }
    expect(mitGrund(e, [d({})], ' ')).toBe(e)
    expect(mitGrund(e, [d({}), d({ nummer: '2', sicher: false })], ' eigene Norm ')).toEqual({ bezeichnung: 'X', dublettengrund: 'eigene Norm', dublettenGesehen: ['30000001'] })
  })
  it('zu verwenden ist der Nachfolger, sonst der Treffer selbst', () => {
    expect([zuVerwenden(d({})), zuVerwenden(d({ nachfolger: { nummer: '30000009', bezeichnung: 'Neu' } }))]).toEqual(['30000001', '30000009'])
  })
  it('Verwendung in Worten; nirgends = leer', () => {
    const v = { nummer: '1', belege: [], weitereBelege: 0, chargen: 0, zuschnitte: [] }
    expect(verwendungszeilen(v)).toEqual([])
    expect(verwendungszeilen({ ...v, belege: ['Kalkulation 1000001'], weitereBelege: 3, chargen: 1, zuschnitte: ['40000001'] })).toEqual(['Kalkulation 1000001', 'und 3 weitere Belege', 'eine Charge', 'Zuschnitt 40000001'])
    expect(verwendungszeilen({ ...v, chargen: 2 })).toEqual(['2 Chargen'])
  })
  it('Adresse und Merkmale lassen Leeres weg', () => {
    expect(dublettenUrl('', 'Offen', '')).toBe('/api/material/dubletten?ansicht=Offen')
    expect(dublettenUrl('m6', 'KeinDuplikat', 'wahrscheinlich', '', 2)).toBe('/api/material/dubletten?ansicht=KeinDuplikat&sicher=false&suche=m6&seite=2')
    expect(merkmaleText({ artBezeichnung: 'Handelsware', werkstoff: null, sorte: null, farbe: '', masskurz: '', hersteller: 'Demoteile', herstellerTeilenummer: 'A-1' } as Gruppenartikel)).toBe('Handelsware · Demoteile · A-1')
  })
  it('mitgebrachte Eingaben: Leeres ergänzen, Abweichendes nur nennen, fehlender Index', () => {
    const neu = { ...leeresArtikelformular(), farbe: 'schwarz', hersteller: 'Demoteile', stueckgewichtKg: '1,5', zeichnungsnummer: 'z-1', zeichnungsindex: 'C' }
    const da = { ...leeresArtikelformular(), farbe: 'natur', stueckgewichtKg: '1,4', zeichnungsnummer: 'Z-1' }
    expect(vergleicheMitgebracht(neu, da, ['A', 'B'])).toEqual({
      leer: [{ feld: 'hersteller', name: 'Hersteller', wert: 'Demoteile' }],
      anders: [{ name: 'Farbe', neu: 'schwarz', vorhanden: 'natur' }, { name: 'Stückgewicht', neu: '1,5', vorhanden: '1,4' }], index: 'C',
    })
    expect(vergleicheMitgebracht({ ...neu, zeichnungsindex: 'b' }, da, ['A', 'B']).index).toBeNull()
  })
  it('merkmalbestimmende leere Felder (Farbe) werden nicht ergänzt, aber genannt', () => {
    expect(vergleicheMitgebracht({ ...leeresArtikelformular(), farbe: 'natur' }, leeresArtikelformular(), [])).toEqual({ leer: [], anders: [{ name: 'Farbe', neu: 'natur', vorhanden: '' }], index: null })
  })
})

describe('Teileliste: vorhandenen Artikel verwenden', () => {
  it('übernimmt seine Schreibweise und den Index aus der Nummer nur in ein leeres Feld', () => {
    expect(mitVorhandenem({ zeichnungsnummer: 'z1b', bezeichnung: 'X' }, aehnlich('1', 'Z-1', 'B'))).toEqual({ zeichnungsnummer: 'Z-1', bezeichnung: 'X', index: 'B' })
    expect(mitVorhandenem({ zeichnungsnummer: 'z1b', index: 'C' }, aehnlich('1', 'Z-1', 'B')).index).toBe('C')
    const z = { zeichnungsnummer: 'z1b' }
    expect(mitVorhandenem(z, aehnlich('1', null))).toBe(z)
  })
  it('von selbst nur, wenn genau einer in Frage kommt', () => {
    const p = (...aehnliche: ReturnType<typeof aehnlich>[]) => ({ aehnliche }) as unknown as Zeilenpruefung
    expect(eindeutigVorhanden(undefined)).toBeNull()
    expect(eindeutigVorhanden(p(aehnlich('1', null)))).toBeNull()
    expect(eindeutigVorhanden(p(aehnlich('1', 'Z-1'), aehnlich('2', null)))?.artikel).toBe('1')
    expect(eindeutigVorhanden(p(aehnlich('1', 'Z-1'), aehnlich('2', 'Z-2')))).toBeNull()
  })
})

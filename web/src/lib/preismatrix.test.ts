import { describe, expect, it } from 'vitest'
import { neueStufe, neueZeile, type ZeileFormular } from './preise'
import { mehrdeutige, aendereReihe, aendereSpalte, ausZwischenablage, matrixrahmen, setzeBlock, setzeZelle, spaltenschluessel, zelle, type Matrixreihe } from './preismatrix'

const zeile = (sorte: string, von: string, bis: string, preis: string, mehr: Partial<ZeileFormular> = {}): ZeileFormular => ({ ...neueZeile('gruppe', 'KG'), id: `${sorte}${von}`, werkstoff: 'PE1000', sorte, dickeVon: von, dickeBis: bis, staffel: [neueStufe('0', preis)], ...mehr })
const LISTE = [zeile('REIN', '20', '30', '6,80'), { ...neueZeile('artikel', 'KG'), artikel: '40000001' }, zeile('REIN', '1', '19,9', '7,40'), zeile('Schwarz', '20,0', '30', '4,90')]
const reihe = (i: number): Matrixreihe => { const r = matrixrahmen(LISTE).reihen[i]; if (!r) throw new Error('fehlt'); return r }

describe('Matrix eines Preisblatts', () => {
  it('ordnet Material in Reihen und Dicken aufsteigend in Spalten; Artikel gehören nicht dazu', () => {
    const { reihen, spalten } = matrixrahmen(LISTE)
    expect(reihen.map((r) => r.sorte)).toEqual(['REIN', 'Schwarz'])
    // „20“ und „20,0“ sind dieselbe Dicke.
    expect(spalten.map(spaltenschluessel)).toEqual(['1|19.9', '20|30'])
    expect(zelle(LISTE, reihe(1), { von: '20', bis: '30' })?.staffel[0]?.preis).toBe('4,90')
    expect(zelle(LISTE, reihe(1), { von: '1', bis: '19,9' })).toBeUndefined()
  })
  it('trennt Reihen nach Farbe, Oberfläche und Einheit und behält leere', () => {
    const bunt = [...LISTE, zeile('REIN', '20', '30', '7', { farbe: 'blau' }), zeile('REIN', '20', '30', '130', { basis: 'M2' })]
    expect(matrixrahmen(bunt).reihen).toHaveLength(4)
    expect(matrixrahmen([], { reihen: [reihe(0)], spalten: [{ von: '', bis: '5' }, { von: '80', bis: '' }, { von: '5,1', bis: '80' }] }).spalten.map((s) => s.bis)).toEqual(['5', '80', ''])
  })
  it('macht aus einer leeren Zelle eine Zeile bei ihrem Material', () => {
    const neu = setzeZelle(LISTE, reihe(0), { von: '40', bis: '50' }, '9')
    expect(neu).toHaveLength(5)
    expect(neu[3]).toMatchObject({ id: null, werkstoff: 'PE1000', sorte: 'REIN', dickeVon: '40', dickeBis: '50', basis: 'KG' })
    expect(neu[3]?.staffel[0]?.preis).toBe('9')
  })
  it('ändert nur die erste Stufe und entfernt eine geleerte Zeile, außer sie trägt mehr als den Preis', () => {
    const s = { von: '20', bis: '30' }
    expect(zelle(setzeZelle(LISTE, reihe(0), s, '6,90'), reihe(0), s)).toMatchObject({ id: 'REIN20', staffel: [{ preis: '6,90' }] })
    const leer = setzeZelle(LISTE, reihe(0), s, '')
    expect(leer).toHaveLength(3)
    // Beim Weitertippen bleibt es dieselbe Zeile, damit das Protokoll eine Änderung zeigt.
    expect(zelle(setzeZelle(leer, reihe(0), s, '7', LISTE[0]), reihe(0), s)?.id).toBe('REIN20')
    const mitStaffel = LISTE.map((z, i) => (i === 0 ? { ...z, staffel: [...z.staffel, neueStufe('100', '6,20')] } : z))
    expect(setzeZelle(mitStaffel, reihe(0), s, '')).toHaveLength(4)
    expect(setzeZelle(LISTE, reihe(1), { von: '1', bis: '19,9' }, ' ')).toEqual(LISTE)
  })
  it('ändert Köpfe mit allen Zeilen darunter', () => {
    expect(aendereSpalte(LISTE, { von: '20', bis: '30' }, { von: '20', bis: '35' }).map((z) => z.dickeBis)).toEqual(['35', '', '19,9', '35'])
    expect(aendereReihe(LISTE, reihe(0), { ...reihe(0), basis: 'M2' }).map((z) => z.basis)).toEqual(['M2', LISTE[1]?.basis, 'M2', 'KG'])
  })
  it('übernimmt einen Block aus einem Tabellenprogramm', () => {
    expect(ausZwischenablage('6,80')).toBeNull()
    expect(ausZwischenablage('7,40 €\t6,80 €\r\n5,00\t\r\n')).toEqual([['7,40', '6,80'], ['5,00', '']])
    const rahmen = matrixrahmen(LISTE)
    const { zeilen, ausserhalb } = setzeBlock(LISTE, rahmen, 0, 0, [['7,50', '6,90', '1'], ['5,00', '']])
    const [duenn, dick] = rahmen.spalten
    if (!duenn || !dick) throw new Error('fehlt')
    expect([zelle(zeilen, reihe(0), duenn), zelle(zeilen, reihe(0), dick), zelle(zeilen, reihe(1), duenn), zelle(zeilen, reihe(1), dick)].map((z) => z?.staffel[0]?.preis)).toEqual(['7,50', '6,90', '5,00', '4,90'])
    expect(ausserhalb).toBe(1)
  })
})

it('eingefügte Werte, die 1.250 oder 1,25 heißen können, werden genannt; echte Schreibweisen nicht', () => {
  expect(mehrdeutige([['1.250', '6,80'], ['1.250,00', '0.125']])).toEqual(['1.250'])
  expect(mehrdeutige([['1250', '1.250.000'], ['', 'x']])).toEqual([])
})

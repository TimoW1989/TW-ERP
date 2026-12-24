import { describe, expect, it } from 'vitest'
import { einsatzpreisEingabe, einsatzpreiseUrl, einsatzpreisFormular, materialtext, type Einsatzpreis } from './einsatzpreise'

const FORMEN = [{ form: 'Platte', bezeichnung: 'Platte' }, { form: 'StangeRund', bezeichnung: 'Rundstange' }]
const z: Einsatzpreis = {
  id: 'a', material: 'PE1000, Platte, 15 bis 25 mm', bezeichnung: 'PE-UHMW', artikel: null, werkstoff: 'PE1000', sorte: null, form: 'Platte', dickeVon: 15, dickeBis: 25, einheit: 'M2', preismenge: 1, preis: 186.5,
  gueltigAb: '2026-12-01', gueltigBis: '2027-03-31', giltBis: '2027-03-31', stand: 'Gueltig', bemerkung: 'Rahmen', ausUebernahme: false, geaendertVon: 'x', geaendertAm: '2026-12-01T08:00:00Z', version: 3,
}
const heute = new Date(2026, 11, 23)

describe('Materialpreise', () => {
  it('neuer Preis übernimmt das Material, nicht Preis, Ende und Bemerkung', () => {
    expect(einsatzpreisFormular(z, false, heute)).toMatchObject({ werkstoff: 'PE1000', form: 'Platte', dickeVon: '15', dickeBis: '25', einheit: 'M2', preis: '', gueltigAb: '2026-12-23', gueltigBis: '', bemerkung: '' })
    expect(einsatzpreisFormular(z, true, heute)).toMatchObject({ preis: '186,50', gueltigAb: '2026-12-01', gueltigBis: '2027-03-31', bemerkung: 'Rahmen' })
  })

  it('Eingabe trägt nur, was zum Material passt', () => {
    const f = einsatzpreisFormular(z, true, heute)
    expect(einsatzpreisEingabe(f, 3)).toEqual({ fehler: {}, eingabe: { artikel: null, werkstoff: 'PE1000', sorte: null, form: 'Platte', dickeVon: 15, dickeBis: 25, einheit: 'M2', preismenge: 1, preis: 186.5, gueltigAb: '2026-12-01', gueltigBis: '2027-03-31', bemerkung: 'Rahmen', version: 3 } })
    expect(einsatzpreisEingabe({ ...f, fuer: 'artikel', artikel: ' 30000001 ' }, 0).eingabe).toMatchObject({ artikel: '30000001', werkstoff: null, form: null, dickeVon: null })
    expect(einsatzpreisEingabe({ ...f, form: 'StangeRund' }, 0).eingabe.dickeVon).toBeNull()
  })

  it('meldet, was fehlt oder keine Zahl ist', () => {
    expect(Object.keys(einsatzpreisEingabe({ ...einsatzpreisFormular(null, false, heute), gueltigAb: '' }, 0).fehler).sort()).toEqual(['gueltigAb', 'preis', 'werkstoff'])
    expect(Object.keys(einsatzpreisEingabe({ ...einsatzpreisFormular(z, true, heute), preis: 'x', dickeBis: 'y' }, 0).fehler).sort()).toEqual(['dickeBis', 'preis'])
  })

  it('nennt das Material in Worten', () => {
    expect(materialtext(z, FORMEN)).toBe('PE1000, Platte, 15–25\u00a0mm')
    expect(materialtext({ ...z, form: 'StangeRund', dickeVon: null, dickeBis: null }, FORMEN)).toBe('PE1000, Rundstange')
    expect(materialtext({ ...z, artikel: '30000001', werkstoff: null }, FORMEN)).toBe('30000001')
    expect(einsatzpreiseUrl({ suche: 'PE', stand: '', sortierung: 'material', seite: 1 })).toBe('/api/preise/einsatz?suche=PE&sortierung=material')
  })
})

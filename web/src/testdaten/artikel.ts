// Artikelvorlagen und Formen wie sie der Server liefert (JSON-Dateien; MaterialHostTests vergleicht sie mit den Endpunkten), dazu
// zwei Werkstoffe mit Sorten für Tests der geführten Anlage.
import type { ArtikelStamm, Artikelvorlage, Artikelvorlagen, Werkstoff } from '../lib/material'
import formen from './halbzeugformen.json'
import vorlagen from './artikelvorlagen.json'

export const VORLAGEN = vorlagen as unknown as Artikelvorlagen
export const vorlage = (kennung: string): Artikelvorlage => {
  const v = VORLAGEN.vorlagen.find((x) => x.kennung === kennung)
  if (!v) throw new Error(`Vorlage ${kennung} fehlt in den Testdaten`)
  return v
}
const einheit = (kennung: string, anzeige: string, dimension: string) => ({ kennung, anzeige, dimension, faktor: 1, kleinste: anzeige, nachkommastellen: 0 })
export const STAMM: ArtikelStamm = {
  arten: VORLAGEN.arten.map((a) => a.art), rezyklat: ['Neuware', 'Rezyklat', 'Mahlgut'], formen: formen.formen as ArtikelStamm['formen'],
  einheiten: {
    feste: [einheit('STK', 'Stk', 'Anzahl'), einheit('KG', 'kg', 'Masse'), einheit('M', 'm', 'Laenge'), einheit('M2', 'm²', 'Flaeche'), einheit('L', 'l', 'Volumen')],
    eigene: [{ kennung: 'SACK', bezeichnung: 'Sack', gesperrt: false }, { kennung: 'KARTON', bezeichnung: 'Karton', gesperrt: false }],
  },
}
const sorte = (bezeichnung: string, neuware: boolean, ...farben: string[]) => ({ id: bezeichnung, bezeichnung, neuware, farben, gesperrt: false, anzahlArtikel: 0 })
const werkstoff = (w: Partial<Werkstoff>): Werkstoff => ({
  id: w.nummer ?? '', nummer: '', bezeichnung: '', kurzname: null, art: '', dichteGcm3: 1, zerspanungsgruppe: null, zerspanungsgruppeBezeichnung: null, norm: null, werkstoffnummer: null, gesperrt: false, anzahlArtikel: 0, version: 1, geaendertAm: '2026-12-22T00:00:00Z', sorten: [], ...w,
})
export const WERKSTOFFE: Werkstoff[] = [
  werkstoff({ nummer: '1.0503', bezeichnung: 'C45', kurzname: 'Vergütungsstahl', art: 'Stahl', dichteGcm3: 7.85, zerspanungsgruppe: 'P2', zerspanungsgruppeBezeichnung: 'Vergütungsstahl' }),
  werkstoff({ nummer: 'PE1000', bezeichnung: 'PE-UHMW (PE 1000)', kurzname: 'PE 1000', art: 'Kunststoff', dichteGcm3: 0.93, sorten: [sorte('REIN', true, 'natur'), sorte('Schwarz', false, 'schwarz'), sorte('Weiß', true, 'weiß', 'creme')] }),
]

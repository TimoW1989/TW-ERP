import * as fc from 'fast-check'
import { describe, expect, it } from 'vitest'
import { angaben, angabenKurz, einstieg, ersterOffener, fehlerIn, gebinde, gewicht, hatWerkstoffschritt, leeresMitVorlage, metergewicht, mitGebinde, mitMetergewicht, naechster, schrittZu, vorheriger, wechsleVorlage, werkstoffKurz, type Schritt } from './artikelanlage'
import { leeresArtikelformular, mitVorlage, type ArtikelFormular, type ArtikelVorschau, type Werkstoff } from './material'
import { STAMM, vorlage, VORLAGEN, WERKSTOFFE } from '../testdaten/artikel'

const f = (x: Partial<ArtikelFormular>, kennung = ''): ArtikelFormular => ({ ...(kennung ? leeresMitVorlage(vorlage(kennung)) : leeresArtikelformular()), ...x })
const PLATTE = f({ werkstoff: 'PE1000', sorte: 'Schwarz', farbe: 'schwarz', mass1: '20', laenge: '2000', breite: '1000' }, 'pressplatte')

describe('Schritte', () => {
  it('Werkstoff entfällt bei Dienstleistung und Standardzuschnitt, vor wie zurück', () => {
    expect(['pressplatte', 'verpackung', 'zuschnitt', 'fremdleistung'].map((k) => hatWerkstoffschritt(vorlage(k)))).toEqual([true, true, false, false])
    expect([naechster(0, vorlage('pressplatte')), naechster(0, vorlage('zuschnitt')), naechster(3, vorlage('zuschnitt'))]).toEqual([1, 2, 3])
    expect([vorheriger(2, vorlage('pressplatte')), vorheriger(2, vorlage('fremdleistung')), vorheriger(0, undefined)]).toEqual([1, 0, 0])
  })
  it('Vor und zurück führt immer zum selben Schritt (Eigenschaft)', () => {
    fc.assert(fc.property(fc.constantFrom(...VORLAGEN.vorlagen), fc.constantFrom<Schritt>(0, 1, 2), (v, s) => {
      if (s === 1 && !hatWerkstoffschritt(v)) return true
      return vorheriger(naechster(s, v), v) === s
    }))
  })
  it('Fehler gehören zum Schritt ihres Feldes, gesprungen wird zum ersten', () => {
    const v = vorlage('pressplatte')
    expect(['vorlage', 'sorte', 'rezyklat', 'mass1', 'einheiten[0]', 'index'].map((x) => schrittZu(x, v))).toEqual([0, 1, 1, 2, 2, 2])
    // Ohne Werkstoffschritt landet auch eine Meldung zum Werkstoff bei den Angaben (Platte des Zuschnitts).
    expect(schrittZu('werkstoff', vorlage('zuschnitt'))).toBe(2)
    expect(ersterOffener({ mass1: 'fehlt', farbe: 'fehlt' }, v)).toBe(1)
    expect([ersterOffener({}, v), ersterOffener({ farbe: undefined }, v)]).toEqual([null, null])
    expect(fehlerIn({ mass1: 'a', farbe: 'b', sorte: undefined }, 1, v)).toEqual({ farbe: 'b' })
  })
  it('Einstieg über Vorlage, Art oder Ziffer; alles andere ist ein Artikel zum Kopieren', () => {
    const wie = (s: string) => { const e = einstieg(VORLAGEN, s); return e && [e.art.art, e.vorlage?.kennung] }
    expect([wie('pressplatte'), wie(' Halbzeug '), wie('8'), wie('0'), wie('30000001'), wie('')]).toEqual([['Eigenhalbzeug', 'pressplatte'], ['Halbzeug', undefined], ['Hilfsstoff', undefined], null, null, null])
  })
})

describe('Wechsel der Vorlage', () => {
  const wechsle = (alt: ArtikelFormular, neu: string) => wechsleVorlage(alt, vorlage(neu), vorlage(alt.vorlage), STAMM, WERKSTOFFE)
  it('Pressplatte → zugekaufte Platte: alles passt weiter', () => {
    const { form, verworfen } = wechsle(PLATTE, 'platte-zukauf')
    expect(verworfen).toEqual([])
    expect(form).toMatchObject({ art: 'Halbzeug', werkstoff: 'PE1000', sorte: 'Schwarz', mass1: '20', laenge: '2000', breite: '1000', oberflaeche: 'Gehobelt', einkaufseinheit: 'KG' })
  })
  it('Pressplatte → Drehteil: Maße fallen weg und werden genannt, Werkstoff, Sorte und eigene Bezeichnung bleiben', () => {
    const { form, verworfen } = wechsle({ ...PLATTE, bezeichnung: 'Meine', chargenpflicht: 'nein' }, 'drehteil')
    expect(verworfen).toEqual(['Dicke d', 'Formatlänge L', 'Formatbreite B'])
    expect(form).toMatchObject({ vorlage: 'drehteil', werkstoff: 'PE1000', sorte: 'Schwarz', mass1: '', laenge: '', bezeichnung: 'Meine', chargenpflicht: 'nein', basiseinheit: 'STK', zeichnungsteil: true })
  })
  it('Dasselbe Feld mit anderer Bedeutung zählt nicht: Ø der Stange wird keine Plattendicke, die Länge eines Rohrs bleibt', () => {
    const stange = f({ werkstoff: '1.0503', mass1: '40', laenge: '6000' }, 'stange')
    expect(wechsle(stange, 'platte-zukauf')).toMatchObject({ form: { mass1: '', laenge: '', werkstoff: '1.0503' }, verworfen: ['Durchmesser Ø', 'Stangenlänge'] })
    expect(wechsle(stange, 'rohr')).toMatchObject({ form: { mass1: '', laenge: '6000' }, verworfen: ['Durchmesser Ø'] })
    // Eine Pressplatte gibt es nicht aus Stahl.
    expect(wechsle(stange, 'pressplatte').verworfen).toEqual(['Durchmesser Ø', 'Stangenlänge', 'Werkstoff'])
  })
  it('Zeichnung, Kunde, Umrechnungen und eigene Einheiten: genannt, wenn sie wegfallen', () => {
    const teil = f({ werkstoff: 'C45', zeichnungsnummer: 'Z-1', zeichnungsindex: 'A', kunde: 'K', stueckgewichtKg: '1', lagereinheit: 'KG' }, 'drehteil')
    expect(wechsle(teil, 'fraesteil')).toMatchObject({ verworfen: ['eigene Einheiten'], form: { zeichnungsnummer: 'Z-1', stueckgewichtKg: '1' } })
    expect(wechsle(teil, 'fremdleistung').verworfen).toEqual(['Werkstoff', 'Zeichnungsnummer', 'Kunde', 'Stückgewicht', 'Index', 'eigene Einheiten'])
    const sack = f({ werkstoff: 'PE1000', einheiten: [{ einheit: 'SACK', zaehler: '1', nenner: '25' }] }, 'granulat')
    expect(wechsle(sack, 'mahlgut').form.einheiten).toHaveLength(1)
    expect(wechsle(sack, 'handelsware')).toMatchObject({ verworfen: ['Umrechnung von Hand'], form: { einheiten: [] } })
  })
  it('dieselbe Vorlage ändert nichts; hin und her verliert nie mehr als gemeldet (Eigenschaft)', () => {
    expect(wechsle(PLATTE, 'pressplatte')).toEqual({ form: PLATTE, verworfen: [] })
    // Andere Art angeklickt und zurück, bevor eine Vorlage gewählt war.
    expect(wechsleVorlage({ ...PLATTE, art: 'Fertigteil', vorlage: '' }, vorlage('pressplatte'), vorlage('pressplatte'), STAMM, WERKSTOFFE).form).toEqual(PLATTE)
    fc.assert(fc.property(fc.constantFrom(...VORLAGEN.vorlagen), fc.constantFrom(...VORLAGEN.vorlagen), (a, b) => {
      const voll = mitVorlage({ ...leeresArtikelformular(), werkstoff: 'PE1000', sorte: 'REIN', farbe: 'natur', mass1: '5', mass2: '2', laenge: '100', breite: '50', kunde: 'K', herstellerTeilenummer: 'H', bezeichnung: 'B' }, a)
      const { form, verworfen } = wechsleVorlage(voll, b, a, STAMM, WERKSTOFFE)
      const felder = ['werkstoff', 'sorte', 'farbe', 'laenge', 'breite', 'kunde', 'herstellerTeilenummer'] as const
      const verloren = felder.filter((x) => voll[x] !== '' && form[x] === '').length
      return form.bezeichnung === 'B' && verloren <= verworfen.length && (verworfen.length > 0 || felder.every((x) => form[x] === voll[x]))
    }))
  })
})

describe('Gebinde und Metergewicht', () => {
  it('Gebinde wird Umrechnung und Einkaufseinheit; ohne Gebinde ist beides wieder weg', () => {
    const mit = mitGebinde(f({}, 'granulat'), STAMM, 'SACK', '25')
    expect(mit).toMatchObject({ einheiten: [{ einheit: 'SACK', zaehler: '1', nenner: '25' }], einkaufseinheit: 'SACK' })
    expect(gebinde(mit, STAMM)).toEqual({ einheit: 'SACK', inhalt: '25', index: 0 })
    expect(mitGebinde(mit, STAMM, 'KARTON', '25').einkaufseinheit).toBe('KARTON')
    expect(mitGebinde(mit, STAMM, '', '')).toMatchObject({ einheiten: [], einkaufseinheit: '' })
    // Eine von Hand gewählte Einkaufseinheit bleibt.
    expect(mitGebinde({ ...mit, einkaufseinheit: 'KG' }, STAMM, 'KARTON', '20').einkaufseinheit).toBe('KG')
  })
  it('Metergewicht steht neben dem Gebinde', () => {
    const x = mitMetergewicht(mitGebinde(f({}, 'extrusionsprofil'), STAMM, 'KARTON', '5'), '0,42')
    expect([metergewicht(x), gebinde(x, STAMM).inhalt, metergewicht(mitMetergewicht(x, ' '))]).toEqual(['0,42', '5', ''])
  })
})

describe('Lesen', () => {
  const z = (einheit: string, einsInBasis: number) => ({ einheit, anzeige: einheit, zaehler: 1, nenner: einsInBasis, herkunft: 'Berechnet' as const, einsInBasis, basisInEinheit: 1 / einsInBasis, rechenweg: null })
  const v = (basiseinheit: string, einheiten: ReturnType<typeof z>[]) => ({ basiseinheit, einheiten }) as unknown as ArtikelVorschau
  it('Gewicht je Lagereinheit, gleich ob in kg oder in Stück gerechnet wird', () => {
    expect(gewicht(v('KG', [z('STK', 37.2)]), 'STK', STAMM)).toEqual({ label: '1 Stk (Lager)', kg: 37.2 })
    expect(gewicht(v('STK', [{ ...z('KG', 4), basisInEinheit: 0.25 }]), 'STK', STAMM)?.kg).toBe(0.25)
    expect([gewicht(null, 'STK', STAMM), gewicht(v('KG', []), 'KG', STAMM), gewicht(v('KG', []), 'STK', STAMM), gewicht(v('STK', []), 'STK', STAMM)]).toEqual([null, null, null, null])
  })
  it('Angaben in Worten, nur ausgefüllte', () => {
    expect(angaben(PLATTE, vorlage('pressplatte'), STAMM).map((a) => `${a.name}: ${a.wert}`)).toEqual(['Dicke d: 20 mm', 'Formatlänge L: 2000 mm', 'Formatbreite B: 1000 mm', 'Oberfläche: gehobelt'])
    expect(angaben(mitGebinde(f({}, 'granulat'), STAMM, 'SACK', '25'), vorlage('granulat'), STAMM).at(-1)).toEqual({ name: 'Gebinde', wert: '1 SACK = 25 kg' })
    expect(angaben(f({ dickentoleranzMm: '0,3' }, 'zuschnitt'), vorlage('zuschnitt'), STAMM).map((a) => a.wert)).toEqual(['± 0,3 mm', 'sägerau'])
  })
  it('Unlesbares bleibt, wie es eingetragen ist', () => {
    expect(angaben(f({ mass1: '50', laenge: '3 m' }, 'stange'), vorlage('stange'), STAMM).map((a) => a.wert)).toEqual(['Rundstange', '50 mm', '3 m'])
  })
  it('Kurztexte der Schrittleiste', () => {
    const pe = WERKSTOFFE.find((w) => w.nummer === 'PE1000') as Werkstoff
    expect([werkstoffKurz(PLATTE, vorlage('pressplatte'), pe), werkstoffKurz(f({}, 'zuschnitt'), vorlage('zuschnitt'), undefined), werkstoffKurz(f({}, 'fremdleistung'), vorlage('fremdleistung'), undefined)]).toEqual(['PE 1000 · Schwarz', 'von der Platte', 'entfällt'])
    expect([angabenKurz(PLATTE, STAMM), angabenKurz(f({ zeichnungsnummer: 'Z-1', zeichnungsindex: 'B' }, 'drehteil'), STAMM)]).toEqual(['20 × 2000 × 1000 mm', 'Z-1 · B'])
  })
})

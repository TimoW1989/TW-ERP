import { describe, expect, it } from 'vitest'
import type { Fremdabgleich, Fremdbezug } from './api'
import { fremdbedarf } from './fremdhilfe'
import { preiseingabe, preisformular, type Fremdpreiszeile } from './fremdleistungen'
import {
  abweichendeNebenwerte, fremdFormular, formularAusAuftrag, formularZuAuftrag, leereAgZeile, leererFremdarbeitsgang, leeresKalkulationsFormular, preiswert, setzeFremdfeld, staffelText, uebernimmFremdpreis, uebernimmFremdpreise, zaehleZeiten, zeitherkunft,
} from './kalkulationFormular'

const ZINK: Fremdbezug = {
  basis: 'JeKg', preisEuro: 0.8, mindestpreisEuro: 85, transportEuro: 25, lieferzeitAt: 5, lieferant: 'Demo Verzinkerei', lieferantennummer: '100005', art: 'VERZINKEN', preisquelle: 'p1', preisstand: '2026-12-01', staffel: [{ abMenge: 0, preisEuro: 0.95 }, { abMenge: 100, preisEuro: 0.8 }],
}
const zeile = () => uebernimmFremdpreis(leererFremdarbeitsgang('0020'), ZINK, 'Verzinken')
const auftrag = (z: ReturnType<typeof zeile>) => formularZuAuftrag({ ...leeresKalkulationsFormular(), bezeichnung: 'Buchse', losgroesse: '500', arbeitsgaenge: [z] }).auftrag

describe('Preis aus KA12 im Fremdarbeitsgang', () => {
  it('übernimmt alle Werte samt Herkunft und gibt sie unverändert weiter', () => {
    const z = zeile()
    expect(z).toMatchObject({ bezeichnung: 'Verzinken', fremd: { preis: '0,80', mindest: '85', lieferant: 'Demo Verzinkerei', art: 'VERZINKEN' } })
    const a = auftrag(z)
    expect(a?.arbeitsgaenge[0]?.fremd).toEqual(ZINK)
    expect(a && formularAusAuftrag(a).arbeitsgaenge[0]?.fremd).toEqual(z.fremd)
    expect(abweichendeNebenwerte(z, { art: 'keiner' })).toContain('Preis aus KA12, Stand 01.12.2026')
  })
  it.each(['preis', 'basis', 'mindest', 'transport'] as const)('%s von Hand löst den Preis von KA12', (feld) => {
    const z = setzeFremdfeld(zeile(), feld, feld === 'basis' ? 'JeStueck' : '99')
    expect(z.fremd?.quelle).toBeNull()
    const f = auftrag(z)?.arbeitsgaenge[0]?.fremd
    expect(f).toMatchObject({ art: 'VERZINKEN', lieferantennummer: '100005' })
    expect(f).not.toHaveProperty('staffel')
    expect(abweichendeNebenwerte(z, { art: 'keiner' })).toContain('Preis von Hand')
  })
  it('Lieferzeit bleibt frei, ein getippter Lieferant verliert seine Partnernummer', () => {
    expect(setzeFremdfeld(zeile(), 'lieferzeit', '9').fremd).toMatchObject({ lieferzeit: '9', quelle: { id: 'p1' } })
    expect(setzeFremdfeld(zeile(), 'lieferant', 'Andere').fremd).toMatchObject({ lieferantennummer: null, quelle: { id: 'p1' } })
  })
  it('eine eigene Bezeichnung bleibt stehen, die der vorigen Art nicht', () => {
    const eigen = { ...leererFremdarbeitsgang('0020'), bezeichnung: 'Zn 8 µm' }
    expect(uebernimmFremdpreis(eigen, ZINK, 'Verzinken', 'Eloxieren').bezeichnung).toBe('Zn 8 µm')
    expect(uebernimmFremdpreis({ ...eigen, bezeichnung: 'Eloxieren' }, ZINK, 'Verzinken', 'Eloxieren').bezeichnung).toBe('Verzinken')
  })
  it('heutige Preise nur in die Zeilen, die von diesem Preis stammen', () => {
    const [a, b] = [zeile(), setzeFremdfeld(zeile(), 'preis', '3')]
    const abgleich: Fremdabgleich[] = [{ index: 0, arbeitsgang: '0020', artbezeichnung: 'Verzinken', abweichung: 'Geaendert', heute: { ...ZINK, preisEuro: 1.2, staffel: [{ abMenge: 0, preisEuro: 1.2 }] } }]
    const neu = uebernimmFremdpreise([a, b, leereAgZeile()], abgleich)
    expect(neu[0]?.fremd?.preis).toBe('1,20')
    expect(neu[1]).toBe(b)
    expect(neu[0]?.key).toBe(a.key)
  })
  it('ohne Feldrecht fehlen die Beträge, der Rest steht da', () => {
    const { preisEuro: _p, mindestpreisEuro: _m, transportEuro: _t, staffel: _s, ...ohne } = ZINK
    expect(fremdFormular({ ...ohne, staffel: [{ abMenge: 0 }] })).toMatchObject({ preis: '', mindest: '', lieferzeit: '5', lieferant: 'Demo Verzinkerei' })
    expect(staffelText([{ abMenge: 0 }, { abMenge: 100 }], 'JeKg')).toBe('ab 0: – · ab 100 kg: –')
  })
  it('Preise zeigen mindestens zwei Nachkommastellen', () => {
    expect([1.1, 4, 0.125, null].map(preiswert)).toEqual(['1,10', '4,00', '0,125', ''])
    expect(staffelText(ZINK.staffel ?? [], 'JeKg')).toBe('ab 0: 0,95 € · ab 100 kg: 0,80 €')
  })
})

describe('Bedarf und Zeiten', () => {
  it('Bedarf aus dem Formular; ohne Losgröße keiner', () => {
    const f = { losgroesse: '1.000', einstellteile: '2', ausschuss: '1,5', fertiggewicht: '0,5', oberflaeche: '', staffel: '50 200' }
    expect(fremdbedarf(f)).toEqual({ losgroesse: 1000, einstellteile: 2, ausschussProzent: 1.5, fertiggewichtKg: 0.5, oberflaecheM2: null, staffelmengen: [50, 200] })
    expect(fremdbedarf({ ...f, losgroesse: '' })).toBeNull()
    expect(fremdbedarf({ ...f, losgroesse: '2,5' })).toBeNull()
  })
  it('gerechnet ist nur, was unverändert aus dem Detail kommt', () => {
    const detail = { technologie: 'drehen' } as never
    const [g, h, s, f] = [{ ...leereAgZeile(), detail }, { ...leereAgZeile(), detail, zeitenUebersteuert: true }, leereAgZeile(), leererFremdarbeitsgang('0040')]
    expect([g, h, s, f].map(zeitherkunft)).toEqual(['gerechnet', 'geschaetzt', 'geschaetzt', null])
    expect(zaehleZeiten([g, h, s, f])).toEqual({ eigene: 3, geschaetzt: 2 })
  })
})

describe('Preisformular KA12', () => {
  const p: Fremdpreiszeile = { id: 'x', version: 3, lieferant: 'A', lieferantennummer: null, basis: 'JeKg', staffel: ZINK.staffel ?? [], mindestpreisEuro: 85, transportEuro: 0, lieferzeitAt: 5, stand: '2026-12-01', gueltigAb: null, gueltigBis: null, bemerkung: null, gueltig: true, alt: false }
  it('Rundreise', () => {
    expect(preiseingabe(preisformular(p)).eingabe).toEqual({ lieferant: 'A', lieferantennummer: null, basis: 'JeKg', staffel: p.staffel, mindestpreisEuro: 85, transportEuro: 0, lieferzeitAt: 5, stand: '2026-12-01', gueltigAb: null, gueltigBis: null, bemerkung: null })
  })
  it('leere Stufen zählen nicht, halbe werden gemeldet, pauschal gilt nur die erste', () => {
    const f = preisformular(p)
    expect(preiseingabe({ ...f, staffel: [...f.staffel, { key: 9, ab: ' ', preis: '' }] }).eingabe?.staffel).toHaveLength(2)
    expect(preiseingabe({ ...f, staffel: [...f.staffel, { key: 9, ab: '500', preis: '' }] }).fehler.staffel).toBe('Jede Stufe braucht Menge und Preis.')
    expect(preiseingabe({ ...f, basis: 'Pauschal' }).eingabe?.staffel).toEqual([{ abMenge: 0, preisEuro: 0.95 }])
    expect(preiseingabe(preisformular(null)).fehler).toEqual({ staffel: 'Jede Stufe braucht Menge und Preis.' })
    expect(preiseingabe({ ...f, mindest: 'x', lieferzeit: '1,5' }).fehler).toEqual({ mindestpreisEuro: 'Mindestpreis: keine gültige Zahl.', lieferzeitAt: 'Ganze Arbeitstage.' })
  })
})

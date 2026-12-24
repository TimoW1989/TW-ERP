import { describe, expect, it } from 'vitest'
import * as fc from 'fast-check'
import type { Arbeitsplatz } from './api'
import { formularAus, formularAusVorlage, formularZuEingabe, gesamtsatz, leeresFormular } from './arbeitsplatzFormular'

const laser: Arbeitsplatz = {
  id: 'a1', nummer: '3101', bezeichnung: 'Laser TruLaser 3030', gruppeId: 'g1', gruppeNummer: 'BLE', gruppeBezeichnung: 'Blech',
  kostenstelle: '3100', maschinenstundensatzEuro: 110, lohnstundensatzEuro: 35, stundensatzEuro: 145, plaetze: 1, nutzungsgradProzent: 85,
  schichtmodellId: 's1', schichtmodellName: '2-Schicht Mo–Fr', kapazitaetStundenJeWoche: 63.75, gesperrt: false, version: 3, geaendertAm: '2026-12-21T06:00:00Z',
  technologien: ['lasern'], technologienAusGruppe: false,
}

describe('Arbeitsplatzformular', () => {
  it('Schalter „Energie getrennt“: aus beim Neuanlegen, wird gelesen und gesendet', () => {
    expect(leeresFormular().energieGetrennt).toBe(false)
    expect(formularZuEingabe(formularAus({ ...laser, energieGetrennt: true }), false, 3).eingabe.energieGetrennt).toBe(true)
  })
  it('Technologien: eigene kommen ins Formular, die Vorgabe der Gruppe bleibt leer und wird nicht als eigene gesichert', () => {
    expect(formularAus(laser).technologien).toEqual(['lasern'])
    const ausGruppe = formularAus({ ...laser, technologienAusGruppe: true })
    expect(ausGruppe.technologien).toEqual([])
    expect(formularZuEingabe(ausGruppe, false, 3).eingabe.technologien).toEqual([])
    expect(formularZuEingabe({ ...ausGruppe, technologien: ['drehen', 'fraesen'] }, false, 3).eingabe.technologien).toEqual(['drehen', 'fraesen'])
  })
  it('zeigt Werte im deutschen Format und gibt sie unverändert zurück', () => {
    const f = formularAus({ ...laser, lohnstundensatzEuro: 1234.5, nutzungsgradProzent: 82.5 })
    expect(f).toMatchObject({ maschinenstundensatzEuro: '110,00', lohnstundensatzEuro: '1.234,50', nutzungsgradProzent: '82,5', plaetze: '1' })
    const { eingabe, fehler } = formularZuEingabe(f, true, 3)
    expect(fehler).toEqual({})
    expect(eingabe).toEqual({ nummer: '3101', bezeichnung: 'Laser TruLaser 3030', gruppeId: 'g1', kostenstelle: '3100', maschinenstundensatzEuro: 110, lohnstundensatzEuro: 1234.5, plaetze: 1, nutzungsgradProzent: 82.5, schichtmodellId: 's1', drehzahlMax: null, antriebsleistungKw: null, werkzeugwechselS: null, vorschubMaxMmMin: null, verfahrwegXMm: null, verfahrwegYMm: null, verfahrwegZMm: null, vakuumLaengeMm: null, vakuumBreiteMm: null, saegeSchnittlaengeMm: null, saegeSchnitthoeheMm: null, saegeAnschlagMm: null, saegeTeilMinMm: null, saegeSchnittstufen: null, saegePlattenmasseKg: null, saegeKlemmrandMm: null, hobelSpanMm: null, pressEtagen: null, pressDickeVonMm: null, pressDickeBisMm: null, verteilzeitProzent: null, grundruestzeitMin: null, ruestzeitJeWerkzeugMin: null, werkstueckwechselS: null, nebenzeitJeSchnittS: null, kalibrierfaktor: null, energieGetrennt: false, technologien: ['lasern'], gesperrt: true, version: 3 })
  })
  it('Vorgaben Detailkalkulation: leer bleibt null, Werte ohne unnötige Nullen', () => {
    const f = formularAus({ ...laser, verteilzeitProzent: 12, grundruestzeitMin: 40, ruestzeitJeWerkzeugMin: 5.5, werkstueckwechselS: 25, nebenzeitJeSchnittS: 1.5, kalibrierfaktor: 1.05 })
    expect(f).toMatchObject({ verteilzeitProzent: '12', grundruestzeitMin: '40', ruestzeitJeWerkzeugMin: '5,5', werkstueckwechselS: '25', nebenzeitJeSchnittS: '1,5', kalibrierfaktor: '1,05' })
    expect(formularZuEingabe(f, false, 1).eingabe).toMatchObject({ verteilzeitProzent: 12, ruestzeitJeWerkzeugMin: 5.5, kalibrierfaktor: 1.05 })
    expect(formularZuEingabe({ ...f, kalibrierfaktor: 'x' }, false, 1).fehler.kalibrierfaktor).toBe('Der Kalibrierfaktor muss eine Zahl sein, z. B. 1.234,56.')
    expect(formularAus(laser).werkstueckwechselS).toBe('')
  })
  it('Maschinendaten: leer bleibt null, Werte im deutschen Format, n max ganzzahlig', () => {
    const f = formularAus({ ...laser, drehzahlMax: 4000, antriebsleistungKw: 15, werkzeugwechselS: 2.5 })
    expect(f).toMatchObject({ drehzahlMax: '4.000', antriebsleistungKw: '15', werkzeugwechselS: '2,5' })
    expect(formularZuEingabe(f, false, 1).eingabe).toMatchObject({ drehzahlMax: 4000, antriebsleistungKw: 15, werkzeugwechselS: 2.5 })
    expect(formularZuEingabe({ ...f, drehzahlMax: '4000,5' }, false, 1).fehler.drehzahlMax).toBe('Die Höchstdrehzahl muss eine ganze Zahl sein.')
  })
  it('Arbeitsraum: ganze Zahlen im deutschen Format, leer bleibt null', () => {
    const f = formularAus({ ...laser, vorschubMaxMmMin: 20000, verfahrwegXMm: 800, vakuumBreiteMm: 400 })
    expect(f).toMatchObject({ vorschubMaxMmMin: '20.000', verfahrwegXMm: '800', verfahrwegYMm: '', vakuumBreiteMm: '400' })
    expect(formularZuEingabe(f, false, 1).eingabe).toMatchObject({ vorschubMaxMmMin: 20000, verfahrwegXMm: 800, verfahrwegYMm: null, vakuumBreiteMm: 400 })
    expect(formularZuEingabe({ ...f, verfahrwegZMm: '0,5', vakuumLaengeMm: 'x' }, false, 1).fehler).toEqual({
      verfahrwegZMm: 'Der Verfahrweg Z muss eine ganze Zahl sein.',
      vakuumLaengeMm: 'Die Länge der Vakuumplatte muss eine Zahl sein, z. B. 1.234,56.',
    })
  })
  it('Rundreise für beliebige Sätze mit zwei Nachkommastellen', () => {
    fc.assert(fc.property(fc.integer({ min: 0, max: 999_999 }), fc.integer({ min: 1, max: 99 }), (cent, plaetze) => {
      const f = formularAus({ ...laser, maschinenstundensatzEuro: cent / 100, plaetze })
      const { eingabe } = formularZuEingabe(f, false, 1)
      expect(eingabe.maschinenstundensatzEuro).toBeCloseTo(cent / 100, 10)
      expect(eingabe.plaetze).toBe(plaetze)
    }))
  })
  it('meldet Texte, die keine Zahl sind, am Feld; leere Felder prüft der Server', () => {
    const { eingabe, fehler } = formularZuEingabe({ ...leeresFormular(), maschinenstundensatzEuro: 'abc', plaetze: '1,5', nutzungsgradProzent: '' }, false, 0)
    expect(fehler).toEqual({
      maschinenstundensatzEuro: 'Der Maschinenstundensatz muss eine Zahl sein, z. B. 1.234,56.',
      plaetze: 'Die Anzahl der Plätze muss eine ganze Zahl sein.',
    })
    expect(eingabe.nutzungsgradProzent).toBeNull()
    expect(eingabe.gruppeId).toBeNull()
  })
  it('Vorlage übernimmt alles außer der Nummer', () => {
    const v = formularAusVorlage(laser)
    expect(v.nummer).toBe('')
    expect(v.bezeichnung).toBe(laser.bezeichnung)
    expect(v.schichtmodellId).toBe('s1')
  })
  it('leeres Formular: 1 Platz, 85 %, Schichtmodell vorbelegt', () => {
    expect(leeresFormular('s9')).toMatchObject({ plaetze: '1', nutzungsgradProzent: '85', schichtmodellId: 's9' })
  })
  it('Gesamtsatz = Maschine + Lohn', () => {
    expect(gesamtsatz({ maschinenstundensatzEuro: '110,00', lohnstundensatzEuro: '35' })).toBe(145)
    expect(gesamtsatz({ maschinenstundensatzEuro: '0,1', lohnstundensatzEuro: '0,2' })).toBe(0.3)
    expect(gesamtsatz({ maschinenstundensatzEuro: 'x', lohnstundensatzEuro: '1' })).toBeNull()
  })
})

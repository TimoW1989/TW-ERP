import { describe, expect, it } from 'vitest'
import { testIch } from '../testdaten/ich'
import { aufgabenUrl, aufgabenziel, fristText, hatAufgaben, zustaendigText } from './aufgaben'
import { einstellungsformularAus, einstellungZuEingabe, type Aufgabeneinstellung } from './automatiken'
import { protokollwert, wer } from './protokoll'

const jetzt = new Date(2026, 11, 22, 10, 30)
const ort = (j: number, m: number, t: number, h: number, min = 0) => new Date(j, m - 1, t, h, min).toISOString()

describe('Frist', () => {
  it.each([
    [ort(2026, 12, 22, 15), 'heute, 15:00'],
    [ort(2026, 12, 22, 7, 5), 'heute, 07:05'],
    [ort(2026, 12, 23, 0, 30), 'morgen, 00:30'],
    [ort(2026, 12, 21, 23, 59), 'gestern, 23:59'],
    [ort(2026, 12, 28, 14), 'Mo 28.12., 14:00'],
    [ort(2026, 12, 29, 14), '29.12.2026'],
    [ort(2026, 12, 12, 15), '12.12.2026'],
    [ort(2027, 1, 11, 15), '11.01.2027'],
  ])('%s → %s', (iso, text) => { expect(fristText(iso, jetzt)).toBe(text) })
  it('zählt Kalendertage auch über die Zeitumstellung', () => {
    expect(fristText(ort(2027, 3, 28, 0, 10), new Date(2027, 2, 27, 23, 50))).toBe('morgen, 00:10')
    expect(fristText(ort(2027, 3, 29, 8), new Date(2027, 2, 28, 1, 0))).toBe('morgen, 08:00')
  })
})

describe('Aufgabe', () => {
  it('führt über die Transaktion zum Objekt; ohne oder mit unbekannter Transaktion kein Link', () => {
    expect(aufgabenziel({ transaktion: 'MM05 50000005' })).toEqual({ page: 'vorartikel-freigeben', nummer: '50000005' })
    expect(aufgabenziel({ transaktion: 'CF02 BM-00007' })).toEqual({ page: 'betriebsmittel', nummer: 'BM-00007', nurAnzeigen: undefined })
    expect(aufgabenziel({ transaktion: null })).toBeNull()
    expect(aufgabenziel({ transaktion: 'ZZ99 1' })).toBeNull()
  })
  it('Zuständig: Person vor Rolle, nach einer Eskalation beide', () => {
    expect(zustaendigText({ rolle: 'Arbeitsvorbereitung', zustaendig: null, eskalationsRolle: null })).toBe('Arbeitsvorbereitung')
    expect(zustaendigText({ rolle: 'Arbeitsvorbereitung', zustaendig: 'Demo AV', eskalationsRolle: 'Administrator' })).toBe('Demo AV, auch Administrator')
  })
  it('Adresse ohne leere Angaben', () => {
    expect(aufgabenUrl({ suche: '', sicht: 'Meine', stand: 'Offen', sortierung: '', seite: 1 })).toBe('/api/vorgang/aufgaben?sicht=Meine&stand=Offen&seite=1')
  })
  it('ohne Recht und im Gastbetrieb ohne Datenbank gibt es keinen Arbeitsvorrat', () => {
    expect(hatAufgaben(testIch(['vorgang.aufgabe.sehen']))).toBe(true)
    expect(hatAufgaben(testIch([]))).toBe(false)
    expect(hatAufgaben({ ...testIch(['vorgang.aufgabe.sehen']), art: 'gast' })).toBe(false)
    expect(hatAufgaben(null)).toBe(false)
  })
})

describe('Herkunft am Protokoll', () => {
  it('nennt die Automatik im Klartext, sonst den Benutzer', () => {
    expect(wer({ benutzer: 'demo.av' })).toBe('demo.av')
    expect(wer({ benutzer: 'system (Automatik m.a.b)', vomSystem: true, automatik: 'm.a.b', automatikBezeichnung: 'Offene Freigaben melden' })).toBe('System: Offene Freigaben melden')
    expect(wer({ benutzer: 'system (Automatik m.a.b)', vomSystem: true, automatik: 'm.a.b', automatikBezeichnung: null })).toBe('System: m.a.b')
    expect(wer({ benutzer: 'system (Fristenwächter)', vomSystem: true, automatik: null })).toBe('System')
  })
  it('Zeitpunkte und Status stehen deutsch da', () => {
    expect(protokollwert({ feld: 'Frist', alt: null, neu: '2026-12-28T13:00:00.0000000+00:00' }, 'neu')).toBe('28.12.26, 14:00')
    expect(protokollwert({ feld: 'Status', alt: 'Offen', neu: 'Zurueckgestellt' }, 'neu')).toBe('zurückgestellt')
  })
})

describe('Vorgaben für Aufgaben', () => {
  const einstellung: Aufgabeneinstellung = {
    arbeitsbeginn: '07:00:00', arbeitsende: '15:30:00', letzterLauf: null, lauffehler: null, version: 3,
    typen: [{ typ: 'm.a.b', bezeichnung: 'Freigeben', modul: 'Material', rolle: 'AV', fristStunden: 16, eskalationStunden: 0, uebersteuert: false, fristAmObjekt: false, rollen: ['AV'] }],
    eskalation: [{ rolle: 'AV', naechste: 'Administrator' }, { rolle: 'Administrator', naechste: null }],
  }
  it('Formular und zurück ist dasselbe', () => {
    const { eingabe, fehler } = einstellungZuEingabe(einstellungsformularAus(einstellung), 3)
    expect(fehler).toEqual({})
    expect(eingabe).toEqual({ arbeitsbeginn: '07:00:00', arbeitsende: '15:30:00', version: 3, typen: [{ typ: 'm.a.b', rolle: 'AV', fristStunden: 16, eskalationStunden: 0 }], eskalation: einstellung.eskalation })
  })
  it('meldet leere und falsche Eingaben am Feld', () => {
    const f = einstellungsformularAus(einstellung)
    const { fehler } = einstellungZuEingabe({ ...f, arbeitsende: '', typen: f.typen.map((t) => ({ ...t, fristStunden: '1,5', eskalationStunden: '' })) }, 3)
    expect(Object.keys(fehler).sort()).toEqual(['arbeitsende', 'm.a.b.eskalationStunden', 'm.a.b.fristStunden'])
    expect(einstellungZuEingabe({ ...f, arbeitsbeginn: '6:30' }, 3).eingabe.arbeitsbeginn).toBe('06:30:00')
    expect(einstellungZuEingabe({ ...f, arbeitsbeginn: '25:00' }, 3).fehler).toHaveProperty('arbeitsbeginn')
  })
})

import { describe, expect, it } from 'vitest'
import type { TransaktionInfo } from './api'
import { pfad, seitencode } from './pfad'
import type { Route } from './router'

const T: TransaktionInfo[] = [
  { code: 'MM01', bezeichnung: 'Artikel anlegen', bereich: 'Material' },
  { code: 'MM02', bezeichnung: 'Artikel ändern', bereich: 'Material' },
  { code: 'MM03', bezeichnung: 'Artikel anzeigen', bereich: 'Material' },
  { code: 'CR01', bezeichnung: 'Arbeitsplätze', bereich: 'Ressourcen' },
  { code: 'CR02', bezeichnung: 'Arbeitsplatz ändern', bereich: 'Ressourcen' },
  { code: 'KA02', bezeichnung: 'Kalkulation ändern', bereich: 'Kalkulation' },
  { code: 'KA03', bezeichnung: 'Kalkulation anzeigen', bereich: 'Kalkulation' },
  { code: 'SU01', bezeichnung: 'Benutzer', bereich: 'System' },
]
const alles = () => true
const text = (r: Route, darf = alles, name: string | null = null) => pfad(r, T, darf, name).map((t) => [t.text, t.tcode].filter(Boolean).join(' ')).join(' › ')

describe('Pfadanzeige', () => {
  it('Bereich und Titel aus der Transaktionsliste, Objekt mit Nummer', () => {
    expect(text({ page: 'artikelliste' })).toBe('Startseite › Material › Artikel ändern MM02')
    expect(text({ page: 'artikel', nummer: '30000001' })).toBe('Startseite › Material › Artikel ändern MM02 › 30000001')
    expect(text({ page: 'artikel', nummer: '30000001', nurAnzeigen: true })).toBe('Startseite › Material › Artikel anzeigen MM03 › 30000001')
    expect(text({ page: 'artikel-anlegen' })).toBe('Startseite › Material › Artikel anlegen MM01')
    expect(text({ page: 'arbeitsplatz-anlegen' })).toBe('Startseite › Ressourcen › Arbeitsplätze CR01 › Anlegen')
    expect(text({ page: 'kalkulationen' })).toBe('Startseite › Kalkulation › Kalkulation anzeigen KA03')
    expect(text({ page: 'kalkulation-bearbeiten', nummer: 12 })).toBe('Startseite › Kalkulation › Kalkulation ändern KA02 › Nr. 12')
  })

  it('technische Id: gemeldeter Name statt GUID', () => {
    expect(text({ page: 'benutzer-detail', id: 'e1f' }, alles, 'demo.av')).toBe('Startseite › System › Benutzer SU01 › demo.av')
    expect(text({ page: 'benutzer-detail', id: 'neu' })).toBe('Startseite › System › Benutzer SU01 › Anlegen')
  })

  it('ohne Änderungsrecht steht der Anzeige-Code', () => {
    expect(seitencode({ page: 'artikelliste' }, () => false)).toBe('MM03')
    expect(seitencode({ page: 'kalkulation-bearbeiten', nummer: 1 }, () => false)).toBe('KA03')
    expect(seitencode({ page: 'arbeitsplatz', nummer: '1' }, () => false)).toBe('CR02')
    // CR02 hat keinen eigenen Anzeige-Code: Derselbe Code heißt dann „anzeigen“.
    expect(text({ page: 'arbeitsplatz', nummer: '2101' }, () => false)).toBe('Startseite › Ressourcen › Arbeitsplatz anzeigen CR02 › 2101')
    expect(text({ page: 'arbeitsplatz', nummer: '2101' })).toBe('Startseite › Ressourcen › Arbeitsplatz ändern CR02 › 2101')
  })

  it('Ziele: Startseite und Liste, nicht Bereich und aktuelle Seite; Startseite selbst ohne Pfad', () => {
    expect(pfad({ page: 'artikel', nummer: '1' }, T, alles).map((t) => t.ziel?.page)).toEqual(['launchpad', undefined, 'artikelliste', undefined])
    expect(pfad({ page: 'artikelliste' }, T, alles).at(-1)?.ziel).toBeUndefined()
    expect(pfad({ page: 'launchpad' }, T, alles)).toEqual([])
  })

  it('unbekannte Transaktion: Startseite und Objekt bleiben', () => {
    expect(pfad({ page: 'artikel', nummer: '1' }, [], alles).map((t) => t.text)).toEqual(['Startseite', '1'])
  })
})

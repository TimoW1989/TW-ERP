import { describe, expect, it } from 'vitest'
import { listensuche, pflegewege, suchwege } from './nummern'

describe('Kopffeld ohne Treffer', () => {
  it('führt mit dem Eingetippten in die Suchen, die der Benutzer öffnen darf', () => {
    expect(suchwege('Müller & Co', () => true)).toEqual([{ text: 'Aufträge', href: '#/auftraege?suche=M%C3%BCller+%26+Co' }, { text: 'Fertigungsaufträge', href: '#/fertigungsauftraege?suche=M%C3%BCller+%26+Co' }, { text: 'Angebote', href: '#/angebote?suche=M%C3%BCller+%26+Co' }, { text: 'Partner', href: '#/partner?suche=M%C3%BCller+%26+Co' }, { text: 'Artikel', href: '#/artikel?suche=M%C3%BCller+%26+Co' }, { text: 'Prüfmittel', href: '#/pruefmittel?suche=M%C3%BCller+%26+Co' }, { text: 'Werkzeuge', href: '#/werkzeugbestand?suche=M%C3%BCller+%26+Co' }])
    expect(suchwege('Müller', (r) => r.startsWith('material.')).map((w) => w.text)).toEqual(['Artikel'])
  })
  it('bietet bei einem falsch getippten Kürzel und ohne Eingabe keine Suche an', () => {
    expect([suchwege('/nXY99', () => true), suchwege('', () => true)]).toEqual([[], []])
  })
})

describe('Transaktion mit Suchwort', () => {
  it('startet die Suche der Liste; eine Belegnummer öffnet weiter den Beleg', () => {
    expect(listensuche('VA05 Halteplatte')?.href).toBe('#/auftraege?suche=Halteplatte')
    expect(listensuche('/nva22 4711-33 links')?.href).toBe('#/angebote?suche=4711-33+links')
    expect(listensuche('VA03 Halteplatte')).toEqual({ route: { page: 'auftraege', nurAnzeigen: true }, href: '#/auftraege-anzeigen?suche=Halteplatte' })
    expect(listensuche('CO05 Lagerbock')?.href).toBe('#/fertigungsauftraege?suche=Lagerbock')
    expect(listensuche('PM05 Messschieber 150')?.href).toBe('#/pruefmittel?suche=Messschieber+150')
    expect(['PM02 PM-00001', 'pm03 bm-00007'].map(listensuche)).toEqual([null, null])
    expect(['VA05', 'CO02 4000001', 'VA05 3000001', 'VA22 2000003/2', 'MM02 Halteplatte', 'Halteplatte'].map(listensuche)).toEqual([null, null, null, null, null, null])
  })
})

describe('Begriffe im Kopffeld', () => {
  const wege = (s: string) => pflegewege(s, () => true).map((w) => w.href)
  it('führen zur Pflege', () => {
    expect(wege('Pressform')).toEqual(['#/betriebsmittel?suche=Pressform'])
    expect(wege('Säge')).toEqual(['#/arbeitsplaetze?suche=s%C3%A4ge'])
    expect(wege('klemmrand ')).toEqual(['#/arbeitsplaetze?suche=s%C3%A4ge', '#/zuschnittvorgaben'])
    expect(wege('Presse')).toEqual(['#/arbeitsplaetze?suche=presse', '#/presszeiten'])
    expect(wege('Müller')).toEqual([])
  })
  it('zeigen nur, was der Benutzer öffnen darf', () => {
    expect(pflegewege('Klemmrand', (r) => r.startsWith('ressourcen.')).map((w) => w.text)).toEqual(['an der Säge (CR01)'])
  })
})

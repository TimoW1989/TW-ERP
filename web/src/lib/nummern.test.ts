import { describe, expect, it } from 'vitest'
import { pflegewege, suchwege } from './nummern'

describe('Kopffeld ohne Treffer', () => {
  it('führt mit dem Eingetippten in die Suchen, die der Benutzer öffnen darf', () => {
    expect(suchwege('Müller & Co', () => true)).toEqual([{ text: 'Partner', href: '#/partner?suche=M%C3%BCller+%26+Co' }, { text: 'Artikel', href: '#/artikel?suche=M%C3%BCller+%26+Co' }])
    expect(suchwege('Müller', (r) => r.startsWith('material.')).map((w) => w.text)).toEqual(['Artikel'])
  })
  it('bietet bei einem falsch getippten Kürzel und ohne Eingabe keine Suche an', () => {
    expect([suchwege('/nXY99', () => true), suchwege('', () => true)]).toEqual([[], []])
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

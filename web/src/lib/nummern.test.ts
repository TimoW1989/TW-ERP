import { describe, expect, it } from 'vitest'
import { suchwege } from './nummern'

describe('Kopffeld ohne Treffer', () => {
  it('führt mit dem Eingetippten in die Suchen, die der Benutzer öffnen darf', () => {
    expect(suchwege('Müller & Co', () => true)).toEqual([{ text: 'Partner', href: '#/partner?suche=M%C3%BCller+%26+Co' }, { text: 'Artikel', href: '#/artikel?suche=M%C3%BCller+%26+Co' }])
    expect(suchwege('Müller', (r) => r.startsWith('material.')).map((w) => w.text)).toEqual(['Artikel'])
  })
  it('bietet bei einem falsch getippten Kürzel und ohne Eingabe keine Suche an', () => {
    expect([suchwege('/nXY99', () => true), suchwege('', () => true)]).toEqual([[], []])
  })
})

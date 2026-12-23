import { describe, expect, it } from 'vitest'
import { freigabetext, vorschauHindernisse, type Freigabezeile } from './kalkulationsteil'

const teil = (mehr: Partial<Freigabezeile> = {}): Freigabezeile => ({ nummer: 12, versionsnummer: 2, version: 3, bezeichnung: 'Rippe', artikel: '20000012', index: 'A', loest: null, hindernisse: {}, ...mehr })

describe('Teile mit freigeben', () => {
  it('nennt Artikel, Index und die abgelöste Version', () => {
    expect(freigabetext(teil())).toBe('12/2 Rippe, Artikel 20000012 Index A')
    expect(freigabetext(teil({ loest: 1 }))).toBe('12/2 Rippe, Artikel 20000012 Index A, löst Version 1 ab')
  })
  it('sammelt Hindernisse der Teile vor denen der Baugruppe; ohne Hindernis leer', () => {
    expect(vorschauHindernisse({ teile: [teil()], hindernisse: {} })).toEqual([])
    expect(vorschauHindernisse({ teile: [teil({ hindernisse: { artikel: 'Der Artikel fehlt.' } }), teil({ nummer: 13 })], hindernisse: { index: 'Der Zeichnungsindex fehlt.' } }))
      .toEqual(['12/2 Rippe: Der Artikel fehlt.', 'Der Zeichnungsindex fehlt.'])
  })
})

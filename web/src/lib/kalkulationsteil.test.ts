import { describe, expect, it } from 'vitest'
import { freigabehinweise, freigabetext, freigabewarnungen, vorschauHindernisse, type Freigabezeile } from './kalkulationsteil'

const teil = (mehr: Partial<Freigabezeile> = {}): Freigabezeile => ({ nummer: 12, versionsnummer: 2, version: 3, bezeichnung: 'Rippe', artikel: '20000012', index: 'A', loest: null, hindernisse: {}, warnungen: [], ...mehr })

describe('Teile mit freigeben', () => {
  it('nennt Artikel, Index und die abgelöste Version', () => {
    expect(freigabetext(teil())).toBe('12/2 Rippe, Artikel 20000012 Index A')
    expect(freigabetext(teil({ loest: 1 }))).toBe('12/2 Rippe, Artikel 20000012 Index A, löst Version 1 ab')
  })
  it('sammelt Hindernisse der Teile vor denen der Baugruppe; ohne Hindernis leer', () => {
    expect(vorschauHindernisse({ teile: [teil()], hindernisse: {}, warnungen: [] })).toEqual([])
    expect(vorschauHindernisse({ teile: [teil({ hindernisse: { artikel: 'Der Artikel fehlt.' } }), teil({ nummer: 13 })], hindernisse: { index: 'Der Zeichnungsindex fehlt.' }, warnungen: [] }))
      .toEqual(['12/2 Rippe: Der Artikel fehlt.', 'Der Zeichnungsindex fehlt.'])
  })
  it('nennt bei Warnungen eines Teils, um welches es geht', () => {
    expect(freigabewarnungen([], [teil()])).toEqual([])
    expect(freigabewarnungen(['Kalkuliert ist C45.'], [teil({ warnungen: ['Kalkuliert ist S235.'] })])).toEqual(['Kalkuliert ist C45.', '12/2 Rippe: Kalkuliert ist S235.'])
  })
  it('nennt auch beim ungeprüften Werkstoff das Teil; ohne Hinweise leer', () => {
    const h = { text: 'Werkstoff konnte nicht geprüft werden.', angabe: 'XQ 17', artikel: '50000001' }
    expect(freigabehinweise(undefined, [teil()])).toEqual([])
    expect(freigabehinweise([h], [teil({ hinweise: [h] })]).map((x) => x.text)).toEqual([h.text, `12/2 Rippe: ${h.text}`])
  })
})

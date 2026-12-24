import { describe, expect, it } from 'vitest'
import { einmalkostenvergleich, freigabehinweise, freigabetext, freigabewarnungen, vorschauHindernisse, type Freigabezeile } from './kalkulationsteil'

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

describe('Versionsvergleich: Einmalkosten umgelegt oder separat', () => {
  const umgelegt = { versionsnummer: 1, separat: [], imPreis: ['Vorrichtung'] }
  const separat = { versionsnummer: 2, separat: [{ bezeichnung: 'Vorrichtung', angebotswert: 275 }], imPreis: [] }

  it('nennt den Wechsel als Grund und rechnet den Betrag auf der richtigen Seite dazu', () => {
    const hin = einmalkostenvergleich(100, umgelegt, separat)!
    expect(hin.text.replace(/\u00A0/g, ' ')).toBe('„Vorrichtung“ steht in 100/2 separat (275,00 €), in 100/1 im Stückpreis. Die Änderung vergleicht die Preise einschließlich der separaten Einmalkosten.')
    expect([hin.davor, hin.gezeigt]).toEqual([0, 275])
    const her = einmalkostenvergleich(100, separat, { ...umgelegt, versionsnummer: 3 })!
    expect(her.text).toContain('in 100/3 im Stückpreis')
    expect([her.davor, her.gezeigt]).toEqual([275, 0])
  })

  it('schweigt ohne Verschiebung und nennt sonst beide Beträge', () => {
    expect(einmalkostenvergleich(100, umgelegt, { ...umgelegt, versionsnummer: 2 })).toBeNull()
    expect(einmalkostenvergleich(100, separat, { ...separat, versionsnummer: 3 })).toBeNull()
    expect(einmalkostenvergleich(100, { versionsnummer: 1 }, separat)!.text.replace(/\u00A0/g, ' ')).toContain('Separate Einmalkosten: 100/1 0,00 €, 100/2 275,00 €.')
  })
})

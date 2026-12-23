import { describe, expect, it } from 'vitest'
import { alsFormular, DRUCKFELDER, logoVorpruefung, musterUrl } from './druck'
import { DOKUMENTART, istBeleg } from './dokumente'
import { feldname } from './protokoll'
import { berechtigungFuer, hrefFor, parseHash, routeForTcode, tcodeFuer } from './router'

describe('Belegvorlagen', () => {
  it('Transaktionscode, Adresse und Recht gehören zusammen', () => {
    const r = routeForTcode('/nOVT1')
    if (!r) throw new Error('OVT1 fehlt')
    expect([hrefFor(r), parseHash('#/belegvorlagen'), tcodeFuer(r), berechtigungFuer(r)]).toEqual(['#/belegvorlagen', r, 'OVT1', 'druck.vorlage.aendern'])
  })

  it('leerer Briefkopf ist leer, nichts wird vorgeschlagen; immer vier Spalten', () => {
    const leer = { firma: '', absenderzeile: '', kopfzeilen: '', fuss: ['', '', '', ''], fussEn: ['', '', '', ''] }
    expect(alsFormular(null)).toEqual(leer)
    expect(alsFormular({ firma: 'A', absenderzeile: null, kopfzeilen: null, fuss: ['x', null], fussEn: [], logo: null, version: 1 })).toEqual({ ...leer, firma: 'A', fuss: ['x', '', '', ''] })
  })

  it('weist ein unpassendes Logo vor dem Übertragen ab', () => {
    const stamm = { belegarten: [], platzhalter: [], logo: { maxBytes: 1024 * 1024, maxKante: 2000 } }
    expect(logoVorpruefung({ name: 'logo.svg', size: 10 }, stamm)).toContain('PNG- oder JPEG')
    expect(logoVorpruefung({ name: 'logo.png', size: 0 }, stamm)).toContain('leer')
    expect(logoVorpruefung({ name: 'logo.JPG', size: 1024 * 1024 + 1 }, stamm)).toContain('1 MB')
    expect(logoVorpruefung({ name: 'logo.jpeg', size: 1024 * 1024 }, stamm)).toBeNull()
  })

  it('Adresse des Musters und Feldnamen im Protokoll', () => {
    expect(musterUrl('En', 'Lang')).toBe('/api/druck/muster?sprache=En&umfang=Lang')
    expect(feldname('FussEn2', DRUCKFELDER)).toBe('Seitenfuß englisch, Spalte 2')
    expect(feldname('Vorgabe', DRUCKFELDER)).toBe('Vorgabe')
  })

  it('ein ausgegebener Beleg ist die einzige unveränderliche Dokumentart', () => {
    expect((Object.keys(DOKUMENTART) as (keyof typeof DOKUMENTART)[]).filter(istBeleg)).toEqual(['Angebot'])
  })
})

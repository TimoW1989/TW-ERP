import { expect, it } from 'vitest'
import { vorgabenAus, vorgabenformular, type Zuschnittvorgaben } from './zuschnittvorgaben'

const V: Zuschnittvorgaben = { fugeMm: 5, fugeGrenzdickeMm: 100, fugeDickMm: 7, festeFugeMm: null, restKurzMm: 150, restLangMm: 500, besaeumrandMm: 0, pressrandMm: 15, klemmrandMm: 150, hobelzugabeMm: 2, aufmassMm: null, teileabstandMm: null, drehen: true }

it('OMB2: Formular hin und zurück, null bleibt leer und 0 bleibt 0', () => {
  const f = vorgabenformular(V)
  expect([f.besaeumrandMm, f.aufmassMm, f.fest]).toEqual(['0', '', false])
  expect(vorgabenAus(f)).toEqual({ eingabe: V, fehler: {} })
})
it('OMB2: Ohne Haken entfällt die feste Fuge, mit Haken muss sie dastehen', () => {
  const f = vorgabenformular({ ...V, festeFugeMm: 7 })
  expect(vorgabenAus(f).eingabe.festeFugeMm).toBe(7)
  expect(vorgabenAus({ ...f, fest: false }).eingabe.festeFugeMm).toBeNull()
  expect(vorgabenAus({ ...f, festeFugeMm: '' }).fehler.festeFugeMm).toContain('eintragen')
})
it('OMB2: Dezimalpunkt wird gemeldet, nicht umgedeutet', () => {
  expect(vorgabenAus({ ...vorgabenformular(V), fugeMm: '4.5' }).fehler).toEqual({ fugeMm: 'Bitte Komma verwenden: 4,5.' })
})

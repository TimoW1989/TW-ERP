import { describe, expect, it } from 'vitest'
import { befehl, enterText } from './befehl'

describe('Befehl im Kopffeld', () => {
  it.each([
    ['?', 'öffnet die Hilfe'], ['Hilfe', 'öffnet die Hilfe'], ['/n', 'öffnet die Startseite'], ['ex', 'meldet ab'], ['/nEX', 'meldet ab'],
    ['va05', 'öffnet VA05'], ['/nVA05', 'öffnet VA05'], ['/n ka22', 'öffnet KA22'], ['MM02', 'öffnet MM02'], ['MM03 50000005', 'öffnet MM03 50000005'], ['VA05 1000123', 'öffnet VA05 1000123'],
    ['VA05 Halteplatte', 'sucht „Halteplatte“ in VA05'], ['/npm05 Messschieber', 'sucht „Messschieber“ in PM05'],
    ['schn', 'sucht „schn“ als Nummer'], [' schn ', 'sucht „schn“ als Nummer'], ['VA0', 'sucht „VA0“ als Nummer'], ['VA055', 'sucht „VA055“ als Nummer'], ['50000005', 'sucht „50000005“ als Nummer'], ['FA4000123ß02', 'sucht „FA4000123ß02“ als Nummer'],
  ])('%s: Enter %s', (eingabe, text) => { expect(enterText(eingabe)).toBe(text) })

  it('ein Etikett oder eine Nummer ist nie ein Kürzel, auch wenn sie so anfängt', () => {
    for (const e of ['PMPM-00001', 'WKWK-00001', 'FA4000123-02', 'CHC-2026-0001', 'LFA1-03', 'T-10001', 'PM05-17', '26-000010']) expect(befehl(e), e).toEqual({ art: 'nummer', nummer: e })
  })

  it('Kürzel, Liste und Hilfe', () => {
    expect(befehl('ka22')).toEqual({ art: 'seite', route: { page: 'anfragen' } })
    expect(befehl('VA05 Halteplatte')).toEqual({ art: 'liste', route: { page: 'auftraege' }, href: '#/auftraege?suche=Halteplatte' })
    expect(befehl('HILFE')).toEqual({ art: 'hilfe' })
    expect(befehl('  ')).toEqual({ art: 'nummer', nummer: '' })
  })
})

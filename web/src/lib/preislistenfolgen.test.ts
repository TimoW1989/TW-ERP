import { expect, it } from 'vitest'
import { abloesetext, freigabefolgen } from './preislistenfolgen'
import type { Listenversion, Preisliste } from './preise'

const version = (versionsnummer: number, stand: Listenversion['stand'], gueltigAb: string, gueltigBis: string | null = null): Listenversion => ({ versionsnummer, stand, gueltigAb, gueltigBis, freigegebenVon: null, freigegebenAm: null, rueckzugsgrund: null })
const entwurf = (gueltigAb: string, gueltigBis: string | null, alte: Listenversion[], kunde: string | null = '100001') =>
  ({ versionsnummer: 9, gueltigAb, gueltigBis, kunde, versionen: [version(9, 'Entwurf', gueltigAb, gueltigBis), ...alte] }) as unknown as Preisliste
const HEUTE = '2027-01-10'

it('nennt alle abgelösten Versionen, nicht nur eine', () => {
  const l = entwurf('2027-02-01', null, [version(4, 'Kuenftig', '2027-03-01'), version(3, 'Gueltig', '2026-12-01'), version(2, 'Abgeloest', '2026-01-01'), version(1, 'Zurueckgezogen', '2026-01-01')])
  expect(abloesetext(l)).toBe('löst dann die Versionen 3 und 4 ab')
  expect(freigabefolgen(l, 'Standardpreis', HEUTE)).toEqual(['Version 3 (ab 01.12.2026) gilt nur noch bis 31.01.2027.', 'Version 4 (ab 01.03.2027) kommt nicht mehr zur Geltung.'])
  expect(freigabefolgen(entwurf(HEUTE, null, [version(3, 'Gueltig', '2026-12-01')]), 'Standardpreis', HEUTE)).toEqual(['Version 3 (ab 01.12.2026) gilt ab sofort nicht mehr.'])
})

it('sagt, was in der Lücke davor und nach dem Ende gilt', () => {
  const alte = [version(3, 'Gueltig', '2026-12-01', '2027-01-20')]
  const l = entwurf('2027-02-01', '2027-06-30', alte)
  expect(freigabefolgen(l, 'Standardpreis', HEUTE)).toEqual([
    'Version 3 (01.12.2026–20.01.2027) endet vorher am 20.01.2027.',
    'Lücke 21.01.–31.01.2027: Dann gilt der Standardpreis.',
    'Nach dem 30.06.2027 gilt keine ältere Version wieder: Dann gilt der Standardpreis.',
  ])
  expect(freigabefolgen(l, 'KeinPreis', HEUTE)[2]).toContain('gibt es für den Kunden keinen Preis')
  expect(freigabefolgen(entwurf('2027-02-01', '2027-06-30', alte, null), null, HEUTE)[1]).toBe('Lücke 21.01.–31.01.2027: Dann hat diese Liste keinen Preis.')
  // Ist die alte schon vorbei, beginnt die Lücke heute, nicht rückwirkend.
  expect(freigabefolgen(entwurf('2027-02-01', null, [version(3, 'Abgelaufen', '2026-12-01', '2026-12-31')]), null, HEUTE)[1]).toMatch(/^Lücke 10\.01\.–31\.01\.2027: Dann gilt, was in OVK1/)
  // Schließt nahtlos an: keine Lücke.
  expect(freigabefolgen(entwurf('2027-01-21', null, alte), 'Standardpreis', HEUTE)).toHaveLength(1)
  expect(freigabefolgen(entwurf('2027-02-01', null, []), 'Standardpreis', HEUTE)).toEqual([])
})

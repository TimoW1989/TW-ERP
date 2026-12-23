import { describe, expect, it } from 'vitest'
import { mitStufe, verschiebe, type Belegregel } from './belegangaben'
import { berechtigungFuer, hrefFor, parseHash, routeForTcode, tcodeFuer } from './router'

const r = (angabe: string, zeile: number, fest = false): Belegregel => ({ angabe, beschriftung: angabe, zeile, bedingung: 'wenn gepflegt', stufen: ['Pflicht', 'Sinnvoll'], vorgabe: ['Pflicht', 'Sinnvoll'], fest: [fest, false] })

describe('Belegangaben (OMB1)', () => {
  it('Transaktionscode, Adresse und Recht gehören zusammen', () => {
    const route = routeForTcode('OMB1')
    if (!route) throw new Error('OMB1 fehlt')
    expect([hrefFor(route), parseHash('#/belegangaben'), tcodeFuer(route), berechtigungFuer(route)]).toEqual(['#/belegangaben', route, 'OMB1', 'material.artikel.sehen'])
  })
  it('ändert nur die gewählte Stufe und nie eine feste', () => {
    const regeln = [r('masse', 1, true), r('farbe', 1)]
    expect(mitStufe(regeln, 'farbe', 0, 'Entfaellt').map((x) => x.stufen)).toEqual([['Pflicht', 'Sinnvoll'], ['Entfaellt', 'Sinnvoll']])
    expect(mitStufe(regeln, 'masse', 0, 'Entfaellt')).toEqual(regeln)
  })
  it('verschiebt innerhalb der Zeile im Beleg, auch über Angaben anderer Zeilen hinweg', () => {
    const regeln = [r('a', 1), r('b', 2), r('c', 1)]
    expect(verschiebe(regeln, 'a', 1).map((x) => x.angabe)).toEqual(['c', 'b', 'a'])
    expect(verschiebe(regeln, 'b', 1)).toEqual(regeln)
    expect(verschiebe(regeln, 'a', -1)).toEqual(regeln)
  })
  it('Sprungziel „?artikel=“ öffnet den Artikel', () => {
    expect(parseHash('#/t/MM02?artikel=60000001&feld=werkstoff')).toEqual({ page: 'artikel', nummer: '60000001' })
  })
})

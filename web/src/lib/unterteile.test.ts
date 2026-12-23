import { afterEach, describe, expect, it, vi } from 'vitest'
import type { GespeicherteKalkulation, Kalkulationsauftrag, Unterteil, Unterteilabgleich } from './api'
import type { UtZeile } from './kalkulationFormular'
import { abgleichZu, findeUnterteil, holeUngesicherte, mitHeutigenTeilen, teilegewicht } from './unterteile'

const auftrag = (kg: number | null) => ({ bezeichnung: 'Rippe', fertiggewichtKg: kg }) as Kalkulationsauftrag
const teil = (nummer: number, version = 1, am = 'T1', kg: number | null = 1.5): Unterteil => ({ nummer, versionsnummer: version, menge: 1, status: 'Freigegeben', uebernommenAm: am, auftrag: auftrag(kg) })
const zeile = (t: Unterteil | null, menge = '2'): UtZeile => ({ key: t?.nummer ?? 0, nummer: t ? `${t.nummer}/${t.versionsnummer}` : '', menge, teil: t })
const abgleich = (nummer: number, mehr: Partial<Unterteilabgleich> = {}): Unterteilabgleich => ({ position: 0, nummer, versionsnummer: 1, status: 'Freigegeben', geaendert: false, neueVersion: null, hinweise: [], uebernehmbar: false, ...mehr })

const aufrufe: string[] = []
/** Antwort je Adresse; die Auswahl liefert die Kalkulationen, der Stand die eine. */
function server(auswahl: { nummer: number; versionsnummer: number; status: string }[]) {
  vi.stubGlobal('fetch', (url: string) => {
    aufrufe.push(url)
    const m = /unterteile\/(\d+)\/(\d+)$/.exec(url)
    return Promise.resolve(new Response(JSON.stringify(m ? teil(Number(m[1]), Number(m[2]), 'T2') : auswahl), { status: 200 }))
  })
}
afterEach(() => { vi.unstubAllGlobals(); aufrufe.length = 0 })

describe('Unterteile', () => {
  it('Nummer ohne Version nimmt die freigegebene, mit Version genau diese; Wörter suchen nur', async () => {
    server([{ nummer: 12, versionsnummer: 3, status: 'InArbeit' }, { nummer: 12, versionsnummer: 2, status: 'Freigegeben' }, { nummer: 123, versionsnummer: 1, status: 'Freigegeben' }])
    expect((await findeUnterteil('12', 7))?.versionsnummer).toBe(2)
    expect(aufrufe[0]).toBe('/api/kalkulation/unterteile?suche=12&baugruppe=7')
    expect((await findeUnterteil('12/3', null))?.versionsnummer).toBe(3)
    expect(await findeUnterteil('1', null)).toBeNull()
    aufrufe.length = 0
    expect(await findeUnterteil('Rippe', null)).toBeNull()
    expect(aufrufe).toEqual([])
  })

  it('Der Abgleich gilt nur für den gesicherten Stand, nicht mehr nach einer neuen Übernahme', () => {
    const a = abgleich(12, { geaendert: true, uebernehmbar: true })
    expect(abgleichZu(zeile(teil(12)), [teil(12)], [a])).toBe(a)
    expect(abgleichZu(zeile(teil(12, 1, 'T2')), [teil(12)], [a])).toBeNull()
    expect(abgleichZu(zeile(null), [teil(12)], [a])).toBeNull()
  })

  it('Gewicht der Teile: Summe aus Menge × Fertiggewicht; ohne vollständige Angaben keines', () => {
    expect(teilegewicht([zeile(teil(1)), zeile(teil(2, 1, 'T', 0.1), '3')])).toBe(3.3)
    expect(teilegewicht([zeile(teil(1)), zeile(teil(2, 1, 'T', null))])).toBeNull()
    expect(teilegewicht([zeile(teil(1), 'x')])).toBeNull()
    expect(teilegewicht([])).toBeNull()
  })

  it('Vorlage: abweichende Teile kommen mit heutigem Stand, die Menge bleibt; alle anderen unverändert', async () => {
    server([])
    const k = { auftrag: { ...auftrag(1), unterteile: [{ ...teil(12), menge: 4 }, teil(13)] }, unterteilabgleich: [abgleich(12, { neueVersion: 2, uebernehmbar: true }), abgleich(13, { position: 1 })] } as unknown as GespeicherteKalkulation
    const { auftrag: neu, neueTeile } = await mitHeutigenTeilen(k)
    expect(neu.unterteile).toEqual([{ ...teil(12, 2, 'T2'), menge: 4 }, teil(13)])
    expect(neueTeile).toEqual(['12/2 Rippe'])
  })

  it('Nach einer Abweisung werden nur ungesicherte Übernahmen neu geholt', async () => {
    server([])
    const neu = await holeUngesicherte([zeile(teil(12)), zeile(teil(13)), zeile(null)], [teil(12)])
    expect(neu.map((z) => [z.nummer, z.menge, z.teil?.uebernommenAm])).toEqual([['13/1', '2', 'T2']])
  })
})

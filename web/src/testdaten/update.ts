import type { Hinweis, HinweisLauf, Updatelauf, Updateseite } from '../lib/update'

export const JETZT = '2026-12-22T18:00:00.000Z'

export const updatelauf = (l: Partial<Updatelauf> = {}): Updatelauf => ({
  id: 'l1', von: '2026.12.14', auf: '2026.12.15', benutzer: 'chef', angelegtAm: JETZT, faelligAm: '2026-12-22T18:05:00.000Z', status: 'geplant', schritt: null, beendetAm: null, grund: null, ...l,
})

export const updateseite = (s: Partial<Updateseite> = {}): Updateseite => ({
  jetzt: JETZT, umgebung: 'dev', installiert: '2026.12.14', dienst: 'bereit', dienstversion: '2026.12.14', stoerung: null, einrichtungsbefehl: null, startsperre: null,
  umgebungen: [{ kennung: 'dev', aktiv: '2026.12.14', vorher: '2026.12.13' }, { kennung: 'prod', aktiv: '2026.12.13', vorher: '2026.12.6' }],
  geprueft: '2026-12-22T17:30:00Z', pruefversuch: '2026-12-22T17:30:00Z', prueffehler: null,
  versionen: [{ version: '2026.12.15', datum: '2026-12-22T17:00:00Z', kandidat: true, aenderungen: ['Update über die Oberfläche', 'Listen seitenweise'], sperrgrund: null }],
  lauf: null, protokoll: [], taeglichPruefen: true, vorlaufMinuten: 5, sicherung: null, zertifikat: null, ...s,
})

export const hinweis = (lauf: Partial<HinweisLauf> | null, version = '2026.12.14', jetzt = JETZT, sicherung: Hinweis['sicherung'] = null, zertifikat: Hinweis['zertifikat'] = null): Hinweis => ({
  jetzt, version, sicherung, zertifikat, lauf: lauf ? { status: 'geplant', auf: '2026.12.15', faelligAm: '2026-12-22T18:05:00.000Z', schritt: null, ...lauf } : null,
})

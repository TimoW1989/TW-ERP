import { describe, expect, it } from 'vitest'
import type { Werkstoffgruppe } from '../lib/api'
import { gruppenAuswahl, richtwertmeldung } from './SchnittwertePage'

const stamm: Werkstoffgruppe[] = [
  { kennung: 'P1', bezeichnung: 'Automaten- und Baustahl', kcNmm2: 1800, beispiele: 'S235JR' },
  { kennung: 'P3', bezeichnung: 'Legierter Stahl, vergütet', kcNmm2: 2400, beispiele: '42CrMo4' },
  { kennung: 'KW', bezeichnung: 'Kunststoff weich', kcNmm2: 150, beispiele: 'PE' },
]

describe('KA11 Fehlende Richtwerte ergänzen', () => {
  it('zählt die gezeigte Tabelle und die weiteren getrennt', () => {
    expect(richtwertmeldung({ angelegt: 0, vorhanden: 388, schnittwerte: 364 })).toBe('Alle Richtwerte sind schon vorhanden (364 Zeilen, dazu 24 in den weiteren Tabellen).')
    expect(richtwertmeldung({ angelegt: 0, vorhanden: 364, schnittwerte: 364 })).toBe('Alle Richtwerte sind schon vorhanden (364 Zeilen).')
    expect(richtwertmeldung({ angelegt: 3, vorhanden: 385, schnittwerte: 364 })).toBe('3 Richtwerte ergänzt; eigene Werte bleiben.')
  })
})

describe('KA11 Werkstoffgruppen-Filter', () => {
  it('zeigt die Gruppen der Tabelle mit Klartext in Stammreihenfolge, unbekannte Kennungen am Ende', () => {
    expect(gruppenAuswahl(['KW', 'P3', 'P3', 'X9'], stamm)).toEqual([
      { kennung: 'P3', text: 'P3 – Legierter Stahl, vergütet (42CrMo4)' },
      { kennung: 'KW', text: 'KW – Kunststoff weich (PE)' },
      { kennung: 'X9', text: 'X9' },
    ])
  })
  it('ohne Stamm nur Kennungen', () => {
    expect(gruppenAuswahl(['P2'], [])).toEqual([{ kennung: 'P2', text: 'P2' }])
  })
})

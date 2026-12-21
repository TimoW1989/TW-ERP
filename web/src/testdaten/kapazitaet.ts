// Testdaten für Vitest: Kapazitätsübersicht mit zwei Gruppen und zwei Wochen (KW 52/53 2026).
import type { Kapazitaetsuebersicht } from '../lib/api'

const zeile = (nummer: string, stunden: number[]) => ({ nummer, bezeichnung: `Platz ${nummer}`, stunden, summe: stunden.reduce((a, b) => a + b, 0), belastungStunden: null })
export const UEBERSICHT: Kapazitaetsuebersicht = {
  von: '2026-12-21',
  bis: '2027-01-03',
  wochen: [
    { jahr: 2026, kalenderwoche: 52, von: '2026-12-21', bis: '2026-12-27', freieTage: [{ datum: '2026-12-25', bezeichnung: '1. Weihnachtstag' }, { datum: '2026-12-26', bezeichnung: '2. Weihnachtstag' }] },
    { jahr: 2026, kalenderwoche: 53, von: '2026-12-28', bis: '2027-01-03', freieTage: [] },
  ],
  gruppen: [
    { ...zeile('BLE', [99, 123.75]), bezeichnung: 'Blech', arbeitsplaetze: [zeile('3101', [51, 63.75]), zeile('3201', [48, 60])] },
    { ...zeile('NAC', [28.8, 36]), bezeichnung: 'Nacharbeit', arbeitsplaetze: [zeile('3301', [28.8, 36])] },
  ],
  stunden: [127.8, 159.75],
  summe: 287.55,
  gesperrteNichtEnthalten: 1,
}

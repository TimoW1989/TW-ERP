// Betriebskalender: aufeinanderfolgende Tage gleicher Bezeichnung und Art zu Zeiträumen zusammenfassen.
import type { Kalendertag } from './api'
import { addDays } from './datum'

export interface Kalenderzeitraum { von: string; bis: string; bezeichnung: string; art: Kalendertag['art']; tage: Kalendertag[] }

/** Erwartet beliebig sortierte Tage; liefert Zeiträume nach Datum sortiert. */
export function gruppiereKalender(tage: readonly Kalendertag[]): Kalenderzeitraum[] {
  const sortiert = [...tage].sort((a, b) => a.datum.localeCompare(b.datum))
  const out: Kalenderzeitraum[] = []
  for (const t of sortiert) {
    const letzter = out[out.length - 1]
    if (letzter && letzter.bezeichnung === t.bezeichnung && letzter.art === t.art && addDays(letzter.bis, 1) === t.datum) {
      letzter.bis = t.datum
      letzter.tage.push(t)
    } else {
      out.push({ von: t.datum, bis: t.datum, bezeichnung: t.bezeichnung, art: t.art, tage: [t] })
    }
  }
  return out
}

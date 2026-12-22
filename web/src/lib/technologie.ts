// Technologien der Arbeitsplätze: Anzeige aus Kennungen und Auswahl von Haupttechnologie und weiteren.
import type { Technologie } from './api'

/** Nur Zeitvorgabe, keine Detailkalkulation; steht am Arbeitsplatz immer allein. */
export const SONSTIGE = 'sonstige'

export const technologieName = (kennung: string, katalog: readonly Technologie[]) => katalog.find((t) => t.kennung === kennung)?.bezeichnung ?? kennung

/** „Drehen, Fräsen“; leer, wenn die Technologie fehlt. */
export const technologieText = (kennungen: readonly string[], katalog: readonly Technologie[]) => kennungen.map((k) => technologieName(k, katalog)).join(', ')

/** Haupttechnologie setzen: sie steht vorn, bisherige weitere bleiben; leer = Vorgabe der Gruppe, „Sonstige“ steht allein. */
export function mitHaupttechnologie(liste: readonly string[], haupt: string): string[] {
  if (!haupt) return []
  if (haupt === SONSTIGE) return [haupt]
  return [haupt, ...liste.slice(1).filter((t) => t !== haupt)]
}

/** Weitere Technologie an- oder abwählen; Reihenfolge wie im Katalog, die Haupttechnologie bleibt vorn. */
export function mitWeiterer(liste: readonly string[], kennung: string, an: boolean, katalog: readonly Technologie[]): string[] {
  const [haupt, ...weitere] = liste
  if (!haupt) return []
  const neu = new Set(weitere.filter((t) => t !== kennung))
  if (an) neu.add(kennung)
  return [haupt, ...katalog.map((t) => t.kennung).filter((t) => neu.has(t) && t !== haupt)]
}

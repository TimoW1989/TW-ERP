// Betriebskalender: zuletzt gewähltes Bundesland und „24./31.12. betriebsfrei“ merken (localStorage, je Browser).
import type { Feiertagsauswahl } from './api'

export const FEIERTAGE_KEY = 'tw-erp.feiertagsvorschlag'
export const STANDARD_AUSWAHL: Feiertagsauswahl = { bundesland: '', heiligabendSilvester: false }

/** Gespeicherte Auswahl lesen; fehlt sie oder ist sie ungültig → nur bundesweite Feiertage. */
export function ladeFeiertagsauswahl(storage: Pick<Storage, 'getItem'> | undefined): Feiertagsauswahl {
  try {
    const roh: unknown = JSON.parse(storage?.getItem(FEIERTAGE_KEY) ?? 'null')
    if (!roh || typeof roh !== 'object') return STANDARD_AUSWAHL
    const { bundesland, heiligabendSilvester } = roh as Record<string, unknown>
    return {
      bundesland: typeof bundesland === 'string' && /^[A-Z]{2}$/.test(bundesland) ? bundesland : '',
      heiligabendSilvester: heiligabendSilvester === true,
    }
  } catch {
    return STANDARD_AUSWAHL
  }
}

export function speichereFeiertagsauswahl(storage: Pick<Storage, 'setItem'> | undefined, a: Feiertagsauswahl): void {
  try {
    storage?.setItem(FEIERTAGE_KEY, JSON.stringify(a))
  } catch {
    // Speicher gesperrt – Auswahl gilt nur für diese Sitzung
  }
}

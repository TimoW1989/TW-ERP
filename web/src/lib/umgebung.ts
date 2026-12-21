import type { SystemInfo } from './api'

/** Anzeige der Betriebsumgebung (docs/konzepte/installation-betrieb.md 2): Prod dezenter Chip, Dev kleiner Hinweis, Entwicklung ohne. */
export interface Umgebungsanzeige {
  /** Seitentitel, in Dev mit Präfix „[DEV]“. */
  titel: string
  /** Chip in der ShellBar (Prod). */
  chip: string | null
  /** Hinweis in der ShellBar (Dev), z. B. „Entwicklung · Version 2026.12.1“. */
  hinweis: string | null
  /** Eigenes Favicon für Dev, damit Browser-Tabs unterscheidbar sind. */
  favicon: string | null
}

/** Favicon für Dev: gelbes Quadrat mit „D“ (SVG als Data-URL). */
export const DEV_FAVICON =
  'data:image/svg+xml,' +
  encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 16 16"><rect width="16" height="16" rx="3" fill="#e9730c"/><text x="8" y="12.5" font-family="sans-serif" font-size="12" font-weight="700" text-anchor="middle" fill="#fff">D</text></svg>')

export function umgebungsanzeige(system: Pick<SystemInfo, 'umgebung' | 'umgebungName' | 'version'> | null): Umgebungsanzeige {
  const name = system?.umgebungName ?? system?.umgebung?.toUpperCase() ?? null
  if (system?.umgebung === 'dev') {
    const bezeichnung = umgebungsbezeichnung(system)?.text ?? 'Entwicklung'
    return { titel: `[${name}] TW-ERP`, chip: null, hinweis: `${bezeichnung} · Version ${system.version}`, favicon: DEV_FAVICON }
  }
  if (system?.umgebung === 'prod') return { titel: 'TW-ERP', chip: name, hinweis: null, favicon: null }
  return { titel: 'TW-ERP', chip: null, hinweis: null, favicon: null }
}

/** Umgebung im Klartext für Badge und Fehlertext der Anmeldung. */
export interface Umgebungsbezeichnung {
  kennung: 'prod' | 'dev'
  /** „Produktiv“, „Entwicklung“ oder ein eigener Dev-Umgebungsname (z. B. SCHULUNG). */
  text: string
}

/** Klartext der Umgebung; null ohne Umgebung (Entwicklung am Arbeitsplatz, Testversion) und vor dem Laden. */
export function umgebungsbezeichnung(system: Pick<SystemInfo, 'umgebung' | 'umgebungName'> | null): Umgebungsbezeichnung | null {
  if (system?.umgebung === 'prod') return { kennung: 'prod', text: 'Produktiv' }
  if (system?.umgebung !== 'dev') return null
  // Eigener Umgebungsname (z. B. SCHULUNG) statt „Entwicklung“; Standard DEV.
  const name = system.umgebungName?.trim()
  return { kennung: 'dev', text: name && name.toUpperCase() !== 'DEV' ? name : 'Entwicklung' }
}

/** Eine Wahl der Umgebungswahl: die aktuelle ohne Adresse, die andere mit Adresse ihrer Anmeldeseite. */
export interface Umgebungsoption {
  kennung: 'prod' | 'dev'
  text: 'Produktiv' | 'Entwicklung'
  aktuell: boolean
  /** Anmeldeseite der Partnerumgebung; null für die aktuelle. */
  adresse: string | null
}

const TEXT = { prod: 'Produktiv', dev: 'Entwicklung' } as const

/**
 * Umgebungswahl der Anmeldeseite (Produktiv | Entwicklung), nur mit eingetragener Partnerumgebung. Die Wahl wechselt
 * nur die Seite: Startadresse der anderen Umgebung ohne Abfrage, Anker oder Anmeldedaten, keine Sitzung über die Grenze.
 */
export function umgebungswahl(system: Pick<SystemInfo, 'umgebung' | 'partner'> | null): Umgebungsoption[] | null {
  const eigene = system?.umgebung
  const partner = system?.partner
  if (!eigene || !partner || partner.kennung === eigene) return null
  const adresse = anmeldeadresse(partner.adresse)
  if (!adresse) return null
  return (['prod', 'dev'] as const).map((kennung) => ({
    kennung,
    text: TEXT[kennung],
    aktuell: kennung === eigene,
    adresse: kennung === eigene ? null : adresse,
  }))
}

/** Nur http/https; Anmeldedaten, Abfrage und Anker werden nie übernommen. */
function anmeldeadresse(text: string): string | null {
  let url: URL
  try {
    url = new URL(text)
  } catch {
    return null
  }
  if (url.protocol !== 'http:' && url.protocol !== 'https:') return null
  return `${url.origin}${url.pathname}`
}

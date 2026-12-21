import type { SystemInfo } from './api'

/** Anzeige der Betriebsumgebung (docs/konzepte/installation-betrieb.md 2): Prod dezent, Dev auffällig, Entwicklung ohne. */
export interface Umgebungsanzeige {
  /** Seitentitel, in Dev mit Präfix „[DEV]“. */
  titel: string
  /** Chip in der ShellBar (Prod). */
  chip: string | null
  /** Warnband unter der ShellBar (Dev), z. B. „DEV · Version 2026.12.1“. */
  band: string | null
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
    return {
      titel: `[${name}] TW-ERP`,
      chip: null,
      band: `${name} · Version ${system.version} · Prüfumgebung, keine echten Daten`,
      favicon: DEV_FAVICON,
    }
  }
  if (system?.umgebung === 'prod') return { titel: 'TW-ERP', chip: name, band: null, favicon: null }
  return { titel: 'TW-ERP', chip: null, band: null, favicon: null }
}

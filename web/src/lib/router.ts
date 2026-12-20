// Einfacher Hash-Router: #/ → Launchpad, #/kalkulation → Kalkulation anlegen (KA01).

export type Route = { page: 'launchpad' } | { page: 'kalkulation' }

const PATHS: Record<Route['page'], string> = {
  launchpad: '#/',
  kalkulation: '#/kalkulation',
}

/** Transaktionscodes → Route (Groß-/Kleinschreibung egal). */
export const TCODES: Readonly<Record<string, Route>> = {
  KA01: { page: 'kalkulation' },
}

export function parseHash(hash: string): Route {
  const path = hash.replace(/^#/, '').replace(/\/+$/, '').toLowerCase()
  if (path === '/kalkulation') return { page: 'kalkulation' }
  return { page: 'launchpad' }
}

export function hrefFor(route: Route): string {
  return PATHS[route.page]
}

/**
 * Eingabe im Transaktionscode-Feld auswerten: "/nKA01" oder "KA01" öffnet die Anwendung,
 * "/n" allein führt zum Launchpad. Unbekannte Codes liefern null.
 */
export function routeForTcode(input: string): Route | null {
  const s = input.trim().toUpperCase()
  if (s === '/N') return { page: 'launchpad' }
  const code = s.startsWith('/N') ? s.slice(2) : s
  return TCODES[code] ?? null
}

// Einfacher Hash-Router:
//   #/ → Launchpad, #/kalkulation → Kalkulation anlegen (KA01),
//   #/arbeitsplaetze → Arbeitsplätze (CR01), #/arbeitsplaetze/3101 → Arbeitsplatz 3101 ändern (CR02),
//   #/arbeitsplatz-anlegen[/3201] → neuer Arbeitsplatz [mit 3201 als Vorlage], #/arbeitsplatz-aendern → Einstieg CR02 (Nummer eingeben),
//   #/betriebskalender → Feiertage und Betriebsurlaub (SCAL), #/schichtmodelle → Gruppen und Schichtmodelle (OP4A).

export type Route =
  | { page: 'launchpad' }
  | { page: 'kalkulation' }
  | { page: 'arbeitsplaetze' }
  | { page: 'arbeitsplatz'; nummer: string }
  | { page: 'arbeitsplatz-anlegen'; vorlage?: string }
  | { page: 'arbeitsplatz-einstieg' }
  | { page: 'betriebskalender' }
  | { page: 'schichtmodelle' }

const FEST: Record<string, Route> = {
  '': { page: 'launchpad' },
  '/kalkulation': { page: 'kalkulation' },
  '/arbeitsplaetze': { page: 'arbeitsplaetze' },
  '/arbeitsplatz-anlegen': { page: 'arbeitsplatz-anlegen' },
  '/arbeitsplatz-aendern': { page: 'arbeitsplatz-einstieg' },
  '/betriebskalender': { page: 'betriebskalender' },
  '/schichtmodelle': { page: 'schichtmodelle' },
}

/** Transaktionscodes → Route (Groß-/Kleinschreibung egal). CR02 mit Nummer: „/nCR02 3101“. */
export const TCODES: Readonly<Record<string, Route>> = {
  KA01: { page: 'kalkulation' },
  CR01: { page: 'arbeitsplaetze' },
  CR02: { page: 'arbeitsplatz-einstieg' },
  SCAL: { page: 'betriebskalender' },
  OP4A: { page: 'schichtmodelle' },
}

export function parseHash(hash: string): Route {
  const path = hash.replace(/^#/, '').replace(/\/+$/, '')
  const fest = FEST[path.toLowerCase()]
  if (fest) return fest
  const m = /^\/arbeitsplaetze\/([^/]+)$/i.exec(path)
  if (m?.[1]) return { page: 'arbeitsplatz', nummer: decodeURIComponent(m[1]) }
  const v = /^\/arbeitsplatz-anlegen\/([^/]+)$/i.exec(path)
  if (v?.[1]) return { page: 'arbeitsplatz-anlegen', vorlage: decodeURIComponent(v[1]) }
  return { page: 'launchpad' }
}

export function hrefFor(route: Route): string {
  switch (route.page) {
    case 'launchpad': return '#/'
    case 'kalkulation': return '#/kalkulation'
    case 'arbeitsplaetze': return '#/arbeitsplaetze'
    case 'arbeitsplatz': return `#/arbeitsplaetze/${encodeURIComponent(route.nummer)}`
    case 'arbeitsplatz-anlegen': return route.vorlage ? `#/arbeitsplatz-anlegen/${encodeURIComponent(route.vorlage)}` : '#/arbeitsplatz-anlegen'
    case 'arbeitsplatz-einstieg': return '#/arbeitsplatz-aendern'
    case 'betriebskalender': return '#/betriebskalender'
    case 'schichtmodelle': return '#/schichtmodelle'
  }
}

/**
 * Eingabe im Transaktionscode-Feld auswerten: "/nKA01" oder "KA01" öffnet die Anwendung,
 * "/n" allein führt zum Launchpad, "/nCR02 3101" öffnet Arbeitsplatz 3101. Unbekannte Codes liefern null.
 */
export function routeForTcode(input: string): Route | null {
  const s = input.trim()
  const oben = s.toUpperCase()
  if (oben === '/N') return { page: 'launchpad' }
  const ohnePraefix = oben.startsWith('/N') ? s.slice(2) : s
  const mitNummer = /^CR02\s+(\S+)$/i.exec(ohnePraefix)
  if (mitNummer?.[1]) return { page: 'arbeitsplatz', nummer: mitNummer[1] }
  return TCODES[ohnePraefix.toUpperCase()] ?? null
}

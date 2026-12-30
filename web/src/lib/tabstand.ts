// Wem die offene Seite gehört, je Tab (sessionStorage): Nach dem Abmelden bleibt die Adresse stehen. Meldet sich derselbe wieder an, ist er
// dort, wo er war. Der nächste Benutzer landete sonst auf dem Beleg seines Vorgängers und hätte ihn unter „Zuletzt bearbeitet“.
import type { Ich } from './api'
import { hrefFor, type Route } from './router'

type Speicher = Pick<Storage, 'getItem' | 'setItem'>
const SCHLUESSEL = 'tw-erp.tab'

export function merkeTabstand(speicher: Speicher, ich: Ich, route: Route): void {
  try {
    speicher.setItem(SCHLUESSEL, JSON.stringify([ich.benutzer.id, ich.mandant.nummer, hrefFor(route)]))
  } catch {
    // Speicher gesperrt oder voll: dann bleibt die Adresse stehen wie bei einem Link.
  }
}

/** Seite mit einem bestimmten Satz (Nummer, Vorlage …): In einer anderen Firma ist es ein anderer oder keiner. */
const mitSatz = (route: Route) => Object.entries(route).some(([name, wert]) => name !== 'page' && name !== 'nurAnzeigen' && wert !== undefined)

/** Steht hier noch die Seite eines anderen Benutzers oder ein Satz einer anderen Firma? Ein Link, der danach kam, zählt nicht. */
export function gehoertAnderem(speicher: Speicher, ich: Ich, route: Route): boolean {
  if (route.page === 'launchpad') return false
  try {
    const alt = JSON.parse(speicher.getItem(SCHLUESSEL) ?? 'null') as unknown
    if (!Array.isArray(alt) || alt[2] !== hrefFor(route)) return false
    return alt[0] !== ich.benutzer.id || (alt[1] !== ich.mandant.nummer && mitSatz(route))
  } catch {
    return false
  }
}

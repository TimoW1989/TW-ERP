// Pfadanzeige „Startseite › Material › Artikel ändern MM02 › 30000001“: Bereich und Titel kommen aus der Transaktionsliste
// der Manifeste (GET /api/system/ich, `transaktionen`), nicht aus den Seiten. Neue Seiten brauchen hier nichts.
import type { TransaktionInfo } from './api'
import { TCODES, tcodeFuer, type Route } from './router'

export interface Pfadteil { text: string; tcode?: string; ziel?: Route }

/** Ohne Änderungsrecht zeigt die Seite nur an: dann steht der Anzeige-Code im Pfad (MM03 statt MM02). */
const ANZEIGE: Readonly<Record<string, { code: string; recht: string; /** Auch wer nur das darf, ändert dort etwas. */ oder?: string }>> = {
  KA02: { code: 'KA03', recht: 'kalkulation.kalkulation.aendern' },
  KA22: { code: 'KA23', recht: 'kalkulation.anfrage.aendern' },
  KS02: { code: 'KS03', recht: 'kalkulation.schema.aendern' },
  MM02: { code: 'MM03', recht: 'material.artikel.aendern' },
  MSC2: { code: 'MSC3', recht: 'material.charge.aendern' },
  VK12: { code: 'VK13', recht: 'preise.liste.aendern' },
  VA22: { code: 'VA23', recht: 'angebot.angebot.aendern' },
  VA02: { code: 'VA03', recht: 'auftrag.auftrag.aendern', oder: 'auftrag.termin.zusagen' },
  VA42: { code: 'VA43', recht: 'auftrag.auftrag.aendern' },
  CO02: { code: 'CO03', recht: 'fertigung.auftrag.aendern' },
  PM02: { code: 'PM03', recht: 'pruefmittel.pruefmittel.aendern', oder: 'pruefmittel.pruefmittel.sperren' },
  QM02: { code: 'QM03', recht: 'qualitaet.befund.entscheiden', oder: 'qualitaet.reklamation.bearbeiten' },
  WZ02: { code: 'WZ03', recht: 'werkzeuge.stamm.aendern' },
  WZ12: { code: 'WZ13', recht: 'werkzeuge.stamm.aendern' },
  WZ22: { code: 'WZ23', recht: 'werkzeuge.liste.aendern', oder: 'werkzeuge.liste.freigeben' },
  BP02: { code: 'BP03', recht: 'partner.stamm.aendern' },
  CF02: { code: 'CF03', recht: 'ressourcen.betriebsmittel.aendern' },
}

/** „… ändern“ ohne eigenen Anzeige-Code: ohne das Recht heißt derselbe Code im Pfad „… anzeigen“. */
const NUR_AENDERN: Readonly<Record<string, string>> = { CR02: 'ressourcen.arbeitsplatz.aendern', MW02: 'material.werkstoff.aendern' }

/** Transaktionscode einer Seite für den angemeldeten Benutzer. */
export function seitencode(route: Route, darf: (recht: string) => boolean): string | null {
  const code = tcodeFuer(route)
  const anzeige = code ? ANZEIGE[code] : undefined
  return anzeige && !darf(anzeige.recht) && !(anzeige.oder && darf(anzeige.oder)) ? anzeige.code : code
}

/** Letzter Teil für ein Objekt: seine Nummer, bei Seiten mit technischer Id der gemeldete Name. */
function objekttext(route: Route, name: string | null): string | null {
  switch (route.page) {
    case 'kalkulation-bearbeiten': return `Nr. ${route.nummer}${route.version ? `/${route.version}` : ''}`
    case 'anfrage': return String(route.nummer)
    case 'anfrage-position': return `${route.nummer}, Position ${route.position}`
    case 'anfrage-staffel': return `${route.nummer}, Staffelübersicht`
    case 'angebot':
    case 'werkzeugliste':
    case 'preisliste-druck':
    case 'preisliste': return `${route.nummer}${route.version ? `/${route.version}` : ''}`
    case 'arbeitsplatz':
    case 'auftrag':
    case 'fertigungsauftrag':
    case 'pruefmittel':
    case 'sendung':
    case 'befund':
    case 'reklamation':
    case 'werkzeugkomponente':
    case 'komplettwerkzeug':
    case 'artikel':
    case 'vorartikel-freigeben':
    case 'werkstoff':
    case 'charge':
    case 'partner':
    case 'vereinbarung':
    case 'betriebsmittel': return route.nummer
    case 'messprotokoll':
    case 'kalibrierung':
    case 'verwendung': return route.nummer ?? null
    case 'ruesten':
    case 'werkzeugausgabe':
    case 'rueckmelden': return route.code ?? null
    case 'befund-anlegen': return route.auftrag ?? null
    case 'werkzeugmagazin': return route.arbeitsplatz ?? null
    case 'arbeitsplatz-anlegen': return 'Anlegen'
    case 'benutzer-detail':
    case 'rolle': return route.id === 'neu' ? 'Anlegen' : (name ?? '…')
    case 'schema': return name ?? '…'
    default: return null
  }
}

/** Teile der Pfadanzeige; leer auf der Startseite. Der letzte Teil ist die aktuelle Seite (ohne Ziel). */
export function pfad(route: Route, transaktionen: readonly TransaktionInfo[], darf: (recht: string) => boolean, name: string | null = null): Pfadteil[] {
  if (route.page === 'launchpad' || route.page === 'unbekannt' || route.page === 'abmelden') return []
  const teile: Pfadteil[] = [{ text: 'Startseite', ziel: { page: 'launchpad' } }]
  const code = seitencode(route, darf)
  const t = transaktionen.find((x) => x.code === code)
  const objekt = objekttext(route, name)
  if (t) {
    teile.push({ text: t.bereich })
    const liste = TCODES[t.code]
    const recht = NUR_AENDERN[t.code]
    teile.push({ text: recht && !darf(recht) ? t.bezeichnung.replace('ändern', 'anzeigen') : t.bezeichnung, tcode: t.code, ziel: objekt ? liste : undefined })
  }
  if (objekt) teile.push({ text: objekt })
  return teile
}

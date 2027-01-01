// „Zuletzt bearbeitet“ auf der Startseite. Im Browser liegen je Benutzer und Mandant nur Art und Nummer der geöffneten
// Objekte, keine Bezeichnungen: die holt die Startseite bei jedem Anzeigen vom Server. Damit bleiben nach dem Abmelden keine
// Inhalte zurück, und gelöschte oder nicht mehr erlaubte Objekte verschwinden von selbst (der Server kennt oder zeigt sie nicht).
import { getArbeitsplaetze, getKalkulationen, type Ich } from './api'
import { getAnfragen } from './anfragen'
import { getBetriebsmittelliste } from './betriebsmittel'
import { darf } from './benutzer'
import { getChargen } from './chargen'
import { getArtikelliste, getWerkstoffe } from './material'
import { getPartnerliste } from './partner'
import { getAngebote } from './angebot'
import { getFertigungsauftraege } from './fertigung'
import { getPreislisten } from './preise'
import { getPruefmittelliste } from './pruefmittel'
import { getBefunde, getReklamationen } from './qualitaet'
import { getKomplettwerkzeuge, getKomponenten, getWerkzeuglisten } from './werkzeuge'
import { seitencode } from './pfad'
import { berechtigungFuer, type Route } from './router'

type Art = 'anfrage' | 'kalkulation-bearbeiten' | 'arbeitsplatz' | 'artikel' | 'werkstoff' | 'charge' | 'betriebsmittel' | 'partner' | 'preisliste' | 'angebot' | 'fertigungsauftrag' | 'pruefmittel' | 'werkzeugkomponente' | 'komplettwerkzeug' | 'werkzeugliste' | 'befund' | 'reklamation'
export interface Verweis { art: Art; nummer: string }
export interface ZuletztEintrag { verweis: Verweis; route: Route; tcode: string; text: string }

/** Zwei Spalten zu drei Zeilen; ist die Karte schmal, blendet app.css die zweite aus. */
export const HOECHSTENS = 6
/** Mehr merken als anzeigen: gelöschte Objekte sollen keine Lücke lassen. */
const GEMERKT = 12
const ARTEN: readonly Art[] = ['anfrage', 'kalkulation-bearbeiten', 'arbeitsplatz', 'artikel', 'werkstoff', 'charge', 'betriebsmittel', 'partner', 'preisliste', 'angebot', 'fertigungsauftrag', 'pruefmittel', 'werkzeugkomponente', 'komplettwerkzeug', 'werkzeugliste', 'befund', 'reklamation']
const schluessel = (ich: Ich) => `tw-erp.zuletzt.${ich.benutzer.id}.${ich.mandant.nummer}`

type Speicher = Pick<Storage, 'getItem' | 'setItem'>

export function gemerkte(speicher: Speicher, ich: Ich): Verweis[] {
  try {
    const roh = JSON.parse(speicher.getItem(schluessel(ich)) ?? '[]') as unknown
    if (!Array.isArray(roh)) return []
    return roh.filter((v): v is Verweis => typeof v === 'object' && v !== null && ARTEN.includes((v as Verweis).art) && typeof (v as Verweis).nummer === 'string').slice(0, GEMERKT)
  } catch {
    return []
  }
}

/** Geöffnetes Objekt nach vorn stellen; andere Seiten (Listen, Anlegen) ändern nichts. */
export function merke(speicher: Speicher, ich: Ich, route: Route): void {
  if (!ARTEN.includes(route.page as Art) || !('nummer' in route) || route.nummer === undefined) return
  const neu: Verweis = { art: route.page as Art, nummer: String(route.nummer) }
  const rest = gemerkte(speicher, ich).filter((v) => v.art !== neu.art || v.nummer !== neu.nummer)
  try {
    speicher.setItem(schluessel(ich), JSON.stringify([neu, ...rest].slice(0, GEMERKT)))
  } catch {
    // Speicher gesperrt oder voll – dann eben ohne „Zuletzt bearbeitet“
  }
}

const routeZu = (v: Verweis): Route => (v.art === 'kalkulation-bearbeiten' || v.art === 'anfrage' ? { page: v.art, nummer: Number(v.nummer) } : { page: v.art, nummer: v.nummer })

/** Nur die gemerkten Nummern, nie ganze Listen: Bezeichnungen zu höchstens zwölf Objekten je Art. */
const namen: Readonly<Record<Art, (nummern: string[], s: AbortSignal) => Promise<{ nummer: string | number; text: string }[]>>> = {
  anfrage: async (nummern, s) => (await getAnfragen({ nummern }, s)).zeilen.map((a) => ({ nummer: a.nummer, text: a.kunde })),
  'kalkulation-bearbeiten': async (nummern, s) => (await getKalkulationen({ nummern }, s)).zeilen.map((k) => ({ nummer: k.nummer, text: k.bezeichnung })),
  arbeitsplatz: async (nummern, s) => (await getArbeitsplaetze(s, nummern)).map((a) => ({ nummer: a.nummer, text: a.bezeichnung })),
  artikel: async (nummern, s) => (await getArtikelliste({ nummern }, s)).zeilen.map((a) => ({ nummer: a.nummer, text: a.bezeichnung })),
  werkstoff: async (nummern, s) => (await getWerkstoffe('', s, nummern)).map((w) => ({ nummer: w.nummer, text: w.bezeichnung })),
  charge: async (nummern, s) => (await getChargen({ nummern }, s)).zeilen.map((c) => ({ nummer: c.nummer, text: c.artikelBezeichnung })),
  betriebsmittel: async (nummern, s) => (await getBetriebsmittelliste({ nummern }, s)).map((b) => ({ nummer: b.nummer, text: b.bezeichnung })),
  partner: async (nummern, s) => (await getPartnerliste({ nummern }, s)).zeilen.map((p) => ({ nummer: p.nummer, text: p.kurzname })),
  preisliste: async (nummern, s) => (await getPreislisten({ nummern }, s)).zeilen.map((l) => ({ nummer: l.nummer, text: l.bezeichnung })),
  fertigungsauftrag: async (nummern, s) => (await getFertigungsauftraege({ nummern }, s)).zeilen.map((a) => ({ nummer: a.nummer, text: a.bezeichnung })),
  pruefmittel: async (nummern, s) => (await getPruefmittelliste({ nummern }, s)).zeilen.map((p) => ({ nummer: p.nummer, text: p.bezeichnung })),
  werkzeugkomponente: async (nummern, s) => (await getKomponenten({ nummern }, s)).zeilen.map((k) => ({ nummer: k.nummer, text: k.bezeichnung })),
  komplettwerkzeug: async (nummern, s) => (await getKomplettwerkzeuge({ nummern }, s)).zeilen.map((t) => ({ nummer: t.nummer, text: t.bezeichnung })),
  werkzeugliste: async (nummern, s) => (await getWerkzeuglisten({ nummern }, s)).zeilen.map((l) => ({ nummer: l.nummer, text: l.programm })),
  befund: async (nummern, s) => (await getBefunde({ nummern, zustand: 'Alle' }, s)).zeilen.map((b) => ({ nummer: b.nummer, text: b.fehler })),
  reklamation: async (nummern, s) => (await getReklamationen({ nummern, zustand: 'Alle' }, s)).zeilen.map((r) => ({ nummer: r.nummer, text: r.partnername ?? r.fehler ?? 'Reklamation' })),
  // Je Version eine Zeile; der Kunde ist in allen derselbe.
  angebot: async (nummern, s) => (await getAngebote({ nummern, groesse: 100 }, s)).zeilen.map((a) => ({ nummer: a.nummer, text: a.kunde })),
}

/**
 * Einträge für die Startseite: nur Objekte, die es noch gibt und die der Benutzer sehen darf, höchstens sechs. Antwortet keine einzige Liste, ist das ein Fehler
 * und nicht „nichts bearbeitet“.
 */
export async function ladeZuletzt(speicher: Speicher, ich: Ich, signal: AbortSignal): Promise<ZuletztEintrag[]> {
  const verweise = gemerkte(speicher, ich).filter((v) => {
    const noetig = berechtigungFuer(routeZu(v))
    return noetig === null || darf(ich, noetig)
  })
  const arten = [...new Set(verweise.map((v) => v.art))]
  const antworten = await Promise.allSettled(arten.map(async (a) => [a, await namen[a](verweise.filter((v) => v.art === a).map((v) => v.nummer), signal)] as const))
  const gescheitert = antworten.find((a) => a.status === 'rejected')
  if (gescheitert && antworten.every((a) => a.status === 'rejected')) throw gescheitert.reason
  const listen = new Map(antworten.flatMap((a) => (a.status === 'fulfilled' ? [a.value] : [])))
  return verweise.flatMap((v): ZuletztEintrag[] => {
    const treffer = listen.get(v.art)?.find((x) => String(x.nummer) === v.nummer)
    if (!treffer) return []
    const route = routeZu(v)
    return [{ verweis: v, route, tcode: seitencode(route, (r) => darf(ich, r)) ?? '', text: treffer.text }]
  }).slice(0, HOECHSTENS)
}

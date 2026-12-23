// Leitungsübersicht der Startseite: was überfällig ist, was heute und diese Woche fällig wird und bei wem es liegt.
// Aufgaben und Anfragen zählt der Server je Modul; Angebote zählt der Browser aus der Angebotsliste (nach Gültigkeit sortiert).
import { getAngebote, type AngebotZeile } from './angebot'
import { anfrage, type Ich } from './api'
import { darf } from './benutzer'
import { hrefFor, routeForTcode } from './router'

export const LEITUNG_SEHEN = 'vorgang.leitung.sehen'
/** Filterwert „niemandem zugeordnet“, wie am Server. */
export const NIEMAND = '-'

export const FAELLIG = { Ueberfaellig: 'überfällig', Heute: 'heute', Woche: 'diese Woche' } as const
export type Faellig = keyof typeof FAELLIG
/** Filterwert aus der Adresse; Unbekanntes zählt nicht. */
export const faelligwert = (wert: string): Faellig | '' => (Object.hasOwn(FAELLIG, wert) ? (wert as Faellig) : '')

/** `woche` enthält `heute`, beide ohne Überfälliges; `bei` null = niemandem zugeordnet. */
export interface Fristzahl { bei: string | null; ueberfaellig: number; heute: number; woche: number }
interface Fristenzeile { bezeichnung: string; transaktion: string; bei: Fristzahl[] }
interface Leitungsstand { heute: string; wochenende: string; zeilen: Fristenzeile[] }

/** Zahl mit dem Weg zu genau ihren Zeilen. */
export interface Fristlink { text: string; name: string; href: string; dringend: boolean }
export interface Uebersichtszeile { bezeichnung: string; zahlen: Fristlink[]; bei: Fristlink[]; weitere: number }

const HOECHSTENS = 3
const zahl = (z: Fristzahl, f: Faellig) => (f === 'Ueberfaellig' ? z.ueberfaellig : f === 'Heute' ? z.heute : z.woche)

/** Liste mit Filter; Aufgaben stehen dort auf „Alle Rollen“, sonst fehlten die der anderen. */
function listenlink(transaktion: string, faellig: Faellig, bei?: string | null): string {
  const p = new URLSearchParams()
  if (transaktion === 'SBWP') p.set('sicht', 'Alle')
  p.set('faellig', faellig)
  if (bei !== undefined) p.set('bei', bei ?? NIEMAND)
  return `${hrefFor(routeForTcode(transaktion) ?? { page: 'launchpad' })}?${p.toString()}`
}

/** Summen und die Zuständigen mit dem meisten Überfälligen; null, wenn nichts ansteht. */
export function uebersichtszeile({ bezeichnung, transaktion, bei }: Fristenzeile): Uebersichtszeile | null {
  const zahlen = (Object.keys(FAELLIG) as Faellig[]).flatMap((f): Fristlink[] => {
    const n = bei.reduce((s, z) => s + zahl(z, f), 0)
    return n === 0 ? [] : [{ text: `${n} ${FAELLIG[f]}`, name: `${bezeichnung}: ${n} ${FAELLIG[f]}`, href: listenlink(transaktion, f), dringend: f === 'Ueberfaellig' }]
  })
  if (zahlen.length === 0) return null
  const personen = bei.filter((z) => z.ueberfaellig + z.woche > 0).sort((a, b) => b.ueberfaellig - a.ueberfaellig || b.woche - a.woche || (a.bei ?? '').localeCompare(b.bei ?? '', 'de'))
  return {
    bezeichnung,
    zahlen,
    bei: personen.slice(0, HOECHSTENS).map((z) => {
      const f: Faellig = z.ueberfaellig > 0 ? 'Ueberfaellig' : 'Woche'
      const wer = z.bei ?? 'niemandem zugeordnet'
      return { text: `${wer} ${zahl(z, f)}`, name: `${bezeichnung}, ${wer}: ${zahl(z, f)} ${FAELLIG[f]}`, href: listenlink(transaktion, f, z.bei), dringend: f === 'Ueberfaellig' }
    }),
    weitere: Math.max(0, personen.length - HOECHSTENS),
  }
}

const ANGEBOTE = 200

/**
 * Versendete Angebote nach Gültigkeit. Die Angebotsliste filtert nicht nach Fälligkeit: Der Link zeigt die versendeten Angebote, die am
 * längsten abgelaufenen zuerst. Mehr als eine Seite wird als „200+“ genannt, nie geraten.
 */
export function angebotszeile(zeilen: readonly Pick<AngebotZeile, 'gueltigBis'>[], alle: boolean, heute: string, wochenende: string): Uebersichtszeile | null {
  const href = '#/angebote?status=Versendet&sortierung=gueltigBis'
  const link = (n: number, text: string, dringend: boolean, voll: boolean): Fristlink[] =>
    n === 0 ? [] : [{ text: `${n}${voll ? '+' : ''} ${text}`, name: `Angebote: ${n}${voll ? ' oder mehr' : ''} ${text}`, href, dringend }]
  const abgelaufen = zeilen.filter((z) => z.gueltigBis < heute).length
  const heuteNoch = zeilen.filter((z) => z.gueltigBis === heute).length
  const woche = zeilen.filter((z) => z.gueltigBis >= heute && z.gueltigBis <= wochenende).length
  // Nur die letzte gezählte Gruppe kann hinter der geladenen Seite weitergehen.
  const letzte = zeilen.at(-1)?.gueltigBis ?? ''
  const zahlen = [
    ...link(abgelaufen, 'abgelaufen', true, !alle && letzte < heute),
    ...link(heuteNoch, 'gültig bis heute', false, !alle && letzte === heute),
    ...link(woche, 'laufen diese Woche ab', false, !alle && letzte >= heute && letzte <= wochenende),
  ]
  return zahlen.length === 0 ? null : { bezeichnung: 'Angebote', zahlen, bei: [], weitere: 0 }
}

/** Ohne Datenbank (Gast) gibt es keine Fristen. */
export const hatLeitung = (ich: Ich): boolean => ich.art !== 'gast' && darf(ich, LEITUNG_SEHEN)

export async function ladeUebersicht(ich: Ich, signal: AbortSignal): Promise<Uebersichtszeile[]> {
  // Beides zugleich; ohne Angebote (Recht fehlt, Fehler) bleibt der Rest stehen.
  const [stand, angebote] = await Promise.all([
    anfrage<Leitungsstand>('GET', '/api/vorgang/leitung', undefined, signal),
    darf(ich, 'angebot.angebot.sehen') ? getAngebote({ status: 'Versendet', sortierung: 'gueltigBis', groesse: ANGEBOTE }, signal).catch(() => null) : null,
  ])
  return [
    ...stand.zeilen.map(uebersichtszeile),
    angebote ? angebotszeile(angebote.zeilen, angebote.treffer <= angebote.zeilen.length, stand.heute, stand.wochenende) : null,
  ].filter((z) => z !== null)
}

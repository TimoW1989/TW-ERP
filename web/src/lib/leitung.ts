// Leitungsübersicht der Startseite: was überfällig ist, was heute und diese Woche fällig wird und bei wem es liegt.
// Gezählt wird am Server, je Modul mit derselben Abfrage wie in seiner Liste; jede Zahl führt zu genau ihren Zeilen.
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

/** Ohne Datenbank (Gast) gibt es keine Fristen. */
export const hatLeitung = (ich: Ich): boolean => ich.art !== 'gast' && darf(ich, LEITUNG_SEHEN)

export const ladeUebersicht = async (signal: AbortSignal): Promise<Uebersichtszeile[]> =>
  (await anfrage<Leitungsstand>('GET', '/api/vorgang/leitung', undefined, signal)).zeilen.map(uebersichtszeile).filter((z) => z !== null)

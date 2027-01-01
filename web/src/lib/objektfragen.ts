// Rückfragen zwischen Abteilungen: stehen am Objekt, haben einen Zuständigen und eine Frist, und die Antwort kommt zum Fragenden zurück.
// Was jemand sieht und tun darf, entscheidet der Server (`darf`). Nicht zu verwechseln mit `rueckfrage.ts`, den Ja/Nein-Dialogen der Oberfläche.
import { useEffect, useMemo, useState } from 'react'
import { anfrage } from './api'
import { aufgabenGeaendert, fristText, type Empfaenger } from './aufgaben'
import { useDarf } from './berechtigungen'
import { formatDate } from './datum'
import type { Objektbezug } from './dokumente'
import { neuerSchluessel } from './fertigung'
import { listenUrl } from './listenseite'
import type { BadgeTone } from '../components/StatusBadge'

const BASIS = '/api/vorgang/rueckfragen'
export const RUECKFRAGE_SEHEN = 'vorgang.rueckfrage.sehen'
export const TEXT_MAX = 2000

export type Fragestatus = 'Offen' | 'Nachgefragt' | 'Beantwortet' | 'Zurueckgezogen' | 'Hinfaellig'
export type Frageaktion = 'uebernehmen' | 'nachfragen' | 'antworten' | 'zurueckziehen'
export interface Fragebeleg { dokument: string; version: number; bezeichnung: string }
export interface Fragetyp { typ: string; bezeichnung: string; rolle: string; frist: string; datumsfeld: string | null; amTerminal: boolean; stichworte: string[] }
export interface Frageoption { kennung: string; bezeichnung: string; mitDatum: boolean; brauchtText: boolean; folge: string | null }
export interface Fragebeitrag { id: string; zeit: string; art: string; wer: string; text: string | null; entscheidung: string | null; datum: string | null }
export interface Objektfrage {
  id: string
  nummer: string
  typ: string
  typBezeichnung: string
  schluessel: string
  objekt: string
  transaktion: string | null
  text: string
  datumsfeld: string | null
  datum: string | null
  absender: string
  /** Der Benutzer hat selbst gefragt. */
  meine: boolean
  erstelltAm: string
  status: Fragestatus
  rolle: string
  zustaendig: string | null
  uebernommen: boolean
  frist: string | null
  ueberfaellig: boolean
  entscheidung: string | null
  entscheidungsdatum: string | null
  antwort: string | null
  beantwortetVon: string | null
  beantwortetAm: string | null
  /** Der Benutzer hat gefragt und die Antwort noch nicht gelesen. */
  neu: boolean
  /** Er soll nur davon wissen; mit dem Lesen ist das erledigt. */
  kenntnis: boolean
  /** Was nach der Entscheidung noch zu tun ist. */
  folge: string | null
  optionen: Frageoption[]
  darf: { uebernehmen: boolean; antworten: boolean; nachfragen: boolean; ergaenzen: boolean; zurueckziehen: boolean }
  belege: Fragebeleg[]
  verlauf: Fragebeitrag[]
  version: number
}
export interface Frageblatt { typen: Fragetyp[]; geschlossen: string | null; belege: Fragebeleg[]; rueckfragen: Objektfrage[] }
export interface Frageeingabe { typ: string; schluessel: string; text: string; datum?: string; rolle?: string; person?: string; frist?: string; belege?: { dokument: string; version: number }[] }
export interface Antwort { text?: string; option?: string; datum?: string }

export const positionsfragen = (anfrage: number, position: number): Objektbezug => ({ modul: 'kalkulation', objektart: 'Anfrage', schluessel: `${anfrage}/${position}` })
export const angebotsfragen = (nummer: string): Objektbezug => ({ modul: 'angebot', objektart: 'Angebot', schluessel: nummer })
export const fertigungsfragen = (nummer: string): Objektbezug => ({ modul: 'fertigung', objektart: 'Fertigungsauftrag', schluessel: nummer })

const adresse = (o: Objektbezug) => ({ modul: o.modul, objektart: o.objektart, schluessel: o.schluessel })
export const getFrageblatt = (o: Objektbezug, signal?: AbortSignal) => anfrage<Frageblatt>('GET', listenUrl(BASIS, adresse(o)), undefined, signal)
export const getObjektfrage = (id: string, signal?: AbortSignal) => anfrage<Objektfrage>('GET', `${BASIS}/${id}`, undefined, signal)
export const getFrageempfaenger = (typ: string, signal?: AbortSignal) => anfrage<Empfaenger>('GET', listenUrl(`${BASIS}/empfaenger`, { typ }), undefined, signal)

const geschrieben = async <T>(p: Promise<T>): Promise<T> => { const r = await p; aufgabenGeaendert(); return r }
export const stelleFrage = (eingabe: string, e: Frageeingabe) => geschrieben(anfrage<Objektfrage>('POST', BASIS, { eingabe, ...e }))
export const fragenaktion = (r: Pick<Objektfrage, 'id' | 'version'>, aktion: Frageaktion, eingabe: string, e: Antwort = {}) =>
  geschrieben(anfrage<Objektfrage>('POST', `${BASIS}/${r.id}/${aktion}`, { version: r.version, eingabe, ...e }))
export const meldeGelesen = (id: string) => geschrieben(anfrage<Objektfrage>('POST', `${BASIS}/${id}/gelesen`, {}))

/** Dieselbe Eingabe noch einmal gesendet zählt einmal; eine geänderte ist eine neue. */
export function eingabeschluessel(): (inhalt: unknown) => string {
  let zuletzt = { inhalt: '', schluessel: '' }
  return (inhalt) => {
    const text = JSON.stringify(inhalt)
    if (text !== zuletzt.inhalt) zuletzt = { inhalt: text, schluessel: neuerSchluessel() }
    return zuletzt.schluessel
  }
}

// ---------- Anzeige ----------

export const istOffen = (r: Pick<Objektfrage, 'status'>): boolean => r.status === 'Offen' || r.status === 'Nachgefragt'

export function fragestand(r: Objektfrage): { text: string; ton: BadgeTone } {
  if (r.status === 'Nachgefragt') return { text: 'Nachfrage offen', ton: 'warning' }
  if (r.status === 'Zurueckgezogen') return { text: 'zurückgezogen', ton: 'neutral' }
  if (r.status === 'Hinfaellig') return { text: 'hat sich erledigt', ton: 'neutral' }
  if (r.status === 'Beantwortet') return { text: entscheidungstext(r.entscheidung, r.entscheidungsdatum) || 'beantwortet', ton: 'positive' }
  return r.ueberfaellig ? { text: 'überfällig', ton: 'negative' } : r.uebernommen ? { text: 'in Arbeit', ton: 'warning' } : { text: 'offen', ton: 'information' }
}

/** „Zugesagt: 12.03.2027“; ohne Entscheidung leer. */
export const entscheidungstext = (entscheidung: string | null, datum: string | null): string => (entscheidung ? `${entscheidung}${datum ? `: ${formatDate(datum)}` : ''}` : '')

/** Bei wem die Rückfrage liegt und bis wann; leer, wenn niemand mehr dran ist. */
export function werIstDran(r: Objektfrage): string {
  if (r.status === 'Nachgefragt') return `Wartet auf ${r.meine ? 'Ihre Antwort' : r.absender}`
  return r.status === 'Offen' ? `Bei ${r.zustaendig ?? r.rolle}${r.frist ? `, Antwort bis ${fristText(r.frist)}` : ''}` : ''
}

const VERLAUF: Readonly<Record<string, string>> = {
  Gestellt: 'Gefragt', Uebernommen: 'Kümmert sich darum', Weitergegeben: 'Weitergegeben', Zurueckgestellt: 'Zurückgestellt', Nachgefragt: 'Nachgefragt', Ergaenzt: 'Ergänzt', Beantwortet: 'Beantwortet',
  Gelesen: 'Gelesen', Folge: 'Danach erledigt', Zurueckgezogen: 'Zurückgezogen', Hinfaellig: 'Hat sich erledigt', Eskaliert: 'Überfällig, weitergemeldet',
}
export const verlaufstext = (b: Fragebeitrag): string => entscheidungstext(b.entscheidung, b.datum) || (VERLAUF[b.art] ?? b.art)

// ---------- Zeichen in Listen ----------

export interface Fragezeichen { schluessel: string; offen: number; neu: number }
const HOECHSTENS = 200

/** Offene Rückfragen zu den gezeigten Zeilen, eine Abfrage je Listenseite. Ohne Recht oder bei einem Fehler fehlen nur die Zeichen. */
export function useFragezeichen(art: Pick<Objektbezug, 'modul' | 'objektart'>, schluessel: readonly (string | number)[] | undefined, stand = 0): ReadonlyMap<string, Fragezeichen> {
  const darf = useDarf()(RUECKFRAGE_SEHEN)
  const [zeichen, setZeichen] = useState<readonly Fragezeichen[]>([])
  const alle = darf && schluessel ? [...new Set(schluessel)] : []
  const urls = Array.from({ length: Math.ceil(alle.length / HOECHSTENS) }, (_, i) => listenUrl(`${BASIS}/offen`, { modul: art.modul, objektart: art.objektart, schluessel: alle.slice(i * HOECHSTENS, (i + 1) * HOECHSTENS) })).join('\n')
  useEffect(() => {
    if (!urls) return
    const ctrl = new AbortController()
    Promise.all(urls.split('\n').map((url) => anfrage<Fragezeichen[]>('GET', url, undefined, ctrl.signal))).then((z) => { if (!ctrl.signal.aborted) setZeichen(z.flat()) }, () => { if (!ctrl.signal.aborted) setZeichen([]) })
    return () => ctrl.abort()
  }, [urls, stand])
  return useMemo(() => new Map(zeichen.map((z) => [z.schluessel, z])), [zeichen])
}

export const zeichentext = (z: Fragezeichen): string => (z.neu > 0 ? 'Antwort da' : z.offen === 1 ? 'Rückfrage offen' : `${z.offen} Rückfragen offen`)

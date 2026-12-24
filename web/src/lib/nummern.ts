// Befehlsfeld: erst Transaktionscode, sonst Nummer eines Belegs oder Stammsatzes. Welche Nummern es gibt und wer sie sehen darf,
// beantworten die Module am Server; Unbekanntes und Verbotenes kommen beide als leere Liste zurück.
import { anfrage } from './api'
import { listenUrl } from './listenseite'
import { berechtigungFuer, hrefFor, type Route } from './router'

export interface Nummerntreffer { art: string; bezeichnung: string; transaktion: string }

const MAX_LAENGE = 60
export const sucheNummer = (nummer: string, signal?: AbortSignal): Promise<Nummerntreffer[]> =>
  nummer.length > MAX_LAENGE || nummer.startsWith('/') ? Promise.resolve([]) : anfrage<Nummerntreffer[]>('GET', listenUrl('/api/system/nummern', { nummer }), undefined, signal)

const SUCHEN: readonly { text: string; route: Route }[] = [{ text: 'Partner', route: { page: 'partnerliste' } }, { text: 'Artikel', route: { page: 'artikelliste' } }]
/** Wer einen Namen ins Kopffeld tippt, sucht Partner oder Artikel: die Listen dazu, soweit der Benutzer sie öffnen darf. Ein falsches Kürzel („/nXY99“) ist kein Suchwort. */
export const suchwege = (eingabe: string, darf: (recht: string) => boolean): { text: string; href: string }[] =>
  !eingabe || eingabe.startsWith('/') ? [] : SUCHEN.flatMap(({ text, route }) => { const recht = berechtigungFuer(route); return recht === null || darf(recht) ? [{ text, href: listenUrl(hrefFor(route), { suche: eingabe }) }] : [] })

export const nichtGefunden = (eingabe: string): string =>
  eingabe ? `„${eingabe}“ gibt es nicht, weder als Transaktion noch als Nummer.` : 'Bitte ein Kürzel wie KA21 oder eine Nummer eingeben.'

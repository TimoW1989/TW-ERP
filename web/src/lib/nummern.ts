// Befehlsfeld: erst Transaktionscode, sonst Nummer eines Belegs oder Stammsatzes. Welche Nummern es gibt und wer sie sehen darf,
// beantworten die Module am Server; Unbekanntes und Verbotenes kommen beide als leere Liste zurück.
import { anfrage } from './api'
import { listenUrl } from './listenseite'

export interface Nummerntreffer { art: string; bezeichnung: string; transaktion: string }

const MAX_LAENGE = 60
export const sucheNummer = (nummer: string, signal?: AbortSignal): Promise<Nummerntreffer[]> =>
  nummer.length > MAX_LAENGE || nummer.startsWith('/') ? Promise.resolve([]) : anfrage<Nummerntreffer[]>('GET', listenUrl('/api/system/nummern', { nummer }), undefined, signal)

export const nichtGefunden = (eingabe: string): string =>
  eingabe ? `„${eingabe}“ gibt es nicht, weder als Transaktion noch als Nummer.` : 'Bitte ein Kürzel wie KA21 oder eine Nummer eingeben.'

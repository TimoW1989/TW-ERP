// Dubletten: Bestandsliste (MM07) und die Eingaben, die man aus der Anlage zu einem vorhandenen Artikel mitnimmt (MM01 → MM02).
import type { Schritt } from './artikelanlage'
import { anfrage } from './api'
import { listenUrl, type Listenseite } from './listenseite'
import { WERTFELDER, type ArtikelFormular, type Dublette } from './material'

const D = '/api/material/dubletten'

export type Dublettenansicht = 'Offen' | 'KeinDuplikat'
export interface Gruppenartikel {
  id: string
  nummer: string
  bezeichnung: string
  status: string
  gesperrt: boolean
  artBezeichnung: string
  werkstoff: string | null
  sorte: string | null
  farbe: string | null
  masskurz: string
  hersteller: string | null
  herstellerTeilenummer: string | null
  zeichnungsnummer: string | null
  zeichnungsindex: string | null
  /** null auch, wenn der Benutzer Kunden nicht sehen darf. */
  kunde: string | null
  dublettengrund: string | null
  erstelltAm: string
  version: number
}
export interface Gruppenpaar { a: string; b: string; sicher: boolean; grund: string; entscheid: string | null; entscheidgrund: string | null; entschiedenVon: string | null; entschiedenAm: string | null }
export interface Dublettengruppe { nummer: string; sicher: boolean; artikel: Gruppenartikel[]; paare: Gruppenpaar[] }
export interface Dublettenliste extends Listenseite<Dublettengruppe> { offenePaare: number; keinDuplikat: number; inArbeit: number }
export interface Verwendung { nummer: string; belege: string[]; weitereBelege: number; chargen: number; zuschnitte: string[] }

export const dublettenUrl = (suche: string, ansicht: Dublettenansicht, stufe: string, sortierung = '', seite = 1): string =>
  listenUrl(D, { ansicht, sicher: stufe === '' ? undefined : stufe === 'sicher' ? 'true' : 'false', suche, sortierung, seite: seite > 1 ? seite : undefined })
export const getVerwendung = (artikel: string) => anfrage<Verwendung>('GET', `${D}/verwendung?artikel=${encodeURIComponent(artikel)}`)
export const ersetzeDublette = (a: Gruppenartikel, durch: string) => anfrage<void>('POST', `${D}/ersetzen/${a.id}`, { durch, version: a.version })
export const keinDuplikat = (a: Gruppenartikel, b: Gruppenartikel, grund: string) =>
  anfrage<void>('POST', `${D}/kein-duplikat`, { a: a.nummer, versionA: a.version, b: b.nummer, versionB: b.version, grund })
export const nimmEntscheidZurueck = (id: string) => anfrage<void>('DELETE', `${D}/kein-duplikat/${id}`)

/** Wo der Artikel steht, je Zeile eine Stelle; leer = nirgends. */
export const verwendungszeilen = (v: Verwendung): string[] => [
  ...v.belege, ...(v.weitereBelege > 0 ? [`und ${v.weitereBelege} weitere Belege`] : []),
  ...(v.chargen > 0 ? [v.chargen === 1 ? 'eine Charge' : `${v.chargen} Chargen`] : []), ...v.zuschnitte.map((z) => `Zuschnitt ${z}`),
]

/** Sicherer Treffer ohne Grund: hält das Anlegen an wie der Server. */
export const GRUND_FEHLT = 'Den vorhandenen Artikel verwenden oder begründen, warum es ein eigener ist.'
export const haeltAn = (dubletten: readonly Dublette[], grund: string): boolean => !grund.trim() && dubletten.some((d) => d.sicher)
/** Grund für die Eingabe; er gilt nur für die Treffer, die der Benutzer gesehen hat. */
export const mitGrund = <E extends object>(e: E, dubletten: readonly Dublette[], grund: string): E & { dublettengrund?: string; dublettenGesehen?: string[] } =>
  (grund.trim() ? { ...e, dublettengrund: grund.trim(), dublettenGesehen: dubletten.filter((d) => d.sicher).map((d) => d.nummer) } : e)

/** Merkmale eines Artikels in einer Zeile. */
export const merkmaleText = (a: Gruppenartikel): string =>
  [a.artBezeichnung, a.werkstoff, a.sorte, a.farbe, a.masskurz, a.hersteller, a.herstellerTeilenummer].filter(Boolean).join(' · ')

/** Artikel, der statt eines neuen zu verwenden ist: der Treffer selbst oder sein Nachfolger. */
export const zuVerwenden = (d: Dublette): string => d.nachfolger?.nummer ?? d.nummer

// ---------- Eingaben mitnehmen ----------

export interface Mitgebracht { zu: string; form: ArtikelFormular; schritt: Schritt; /** Zurück in der Anlage: dort wieder einsetzen. */ zurueck?: boolean }
/** Nur im Speicher der Seite: überlebt den Wechsel zum Artikel und zurück, nicht das Schließen. */
let mitgebracht: Mitgebracht | null = null
export const nimmMit = (m: Mitgebracht | null) => { mitgebracht = m }
export const getMitgebracht = (): Mitgebracht | null => mitgebracht

type Feld = (typeof WERTFELDER)[number] | 'hersteller' | 'bezeichnung' | 'mass1' | 'mass2' | 'mass3'
const NAMEN: Readonly<Record<Feld, string>> = {
  bezeichnung: 'Bezeichnung', werkstoff: 'Werkstoff', sorte: 'Sorte', farbe: 'Farbe', mass1: 'Maß 1', mass2: 'Maß 2', mass3: 'Maß 3', laenge: 'Länge', breite: 'Breite', dichteGcm3: 'Dichte', ausgangsartikel: 'Ausgangsplatte', endstaerke: 'Endstärke', dickentoleranzMm: 'Dickentoleranz',
  hersteller: 'Hersteller', herstellerTeilenummer: 'Hersteller-Teilenummer', zeichnungsnummer: 'Zeichnungsnummer', kunde: 'Kunde', kundenSachnummer: 'Kunden-Sachnummer', stueckgewichtKg: 'Stückgewicht',
  zustand: 'Zustand', ausfuehrung: 'Ausführung', beschichtung: 'Beschichtung', farbton: 'Farbton', glanzgrad: 'Glanzgrad', norm: 'Norm',
}
/** Was den vorhandenen Artikel ergänzen darf, ohne ihn zu einem anderen zu machen. */
const ERGAENZBAR: readonly Feld[] = ['norm', 'beschichtung', 'farbton', 'glanzgrad', 'hersteller', 'herstellerTeilenummer', 'kundenSachnummer', 'stueckgewichtKg', 'dichteGcm3', 'dickentoleranzMm']
const gleich = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase()

/** Vergleich der mitgebrachten Eingaben mit dem Artikel: was dort leer ist und ergänzt werden darf, was anders lautet und welcher Index fehlt. */
export function vergleicheMitgebracht(neu: ArtikelFormular, artikel: ArtikelFormular, indizes: readonly string[]): { leer: { feld: Feld; name: string; wert: string }[]; anders: { name: string; neu: string; vorhanden: string }[]; index: string | null } {
  const felder = (Object.keys(NAMEN) as Feld[]).filter((f) => neu[f].trim() !== '')
  const index = neu.zeichnungsindex.trim()
  return {
    leer: felder.filter((f) => ERGAENZBAR.includes(f) && artikel[f].trim() === '').map((feld) => ({ feld, name: NAMEN[feld], wert: neu[feld].trim() })),
    anders: felder.filter((f) => !gleich(artikel[f], neu[f]) && !(ERGAENZBAR.includes(f) && artikel[f].trim() === '')).map((f) => ({ name: NAMEN[f], neu: neu[f].trim(), vorhanden: artikel[f] })),
    index: index && !indizes.some((i) => gleich(i, index)) ? index : null,
  }
}

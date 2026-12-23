// Belegangaben (OMB1): welche Angaben zum Artikel ein Beleg nennt, je Artikelvorlage und Belegart. Welche Stufe nicht änderbar ist, sagt der Server.
import { anfrage, type Aenderung } from './api'
import type { Protokollnamen } from './protokoll'

const B = '/api/material/belegangaben'

export type Stufe = 'Pflicht' | 'Bedingt' | 'Sinnvoll' | 'Entfaellt' | 'Intern'
export const STUFE: Readonly<Record<Stufe, string>> = { Pflicht: 'Pflicht', Bedingt: 'bedingt', Sinnvoll: 'wenn da', Entfaellt: 'nein', Intern: 'nur intern' }
/** Zum Wählen; „nur intern“ legt das Programm fest. */
export const WAEHLBAR: readonly Stufe[] = ['Pflicht', 'Bedingt', 'Sinnvoll', 'Entfaellt']
export const BELEGZWECK: Readonly<Record<string, string>> = {
  Lieferantenanfrage: 'Lieferantenanfrage', Bestellung: 'Bestellung', Angebot: 'Angebot', Auftragsbestaetigung: 'Auftragsbestätigung', Lieferschein: 'Lieferschein', Rechnung: 'Rechnung',
}

export interface Belegvorlagenliste { belegarten: string[]; stufen: Stufe[]; vorlagen: { vorlage: string; bezeichnung: string; art: string; angepasst: boolean }[] }
export interface Belegregel {
  angabe: string
  beschriftung: string
  /** Zeile unter der Bezeichnung, 1 bis 3. */
  zeile: number
  /** Was „bedingt“ bei dieser Angabe heißt. */
  bedingung: string
  stufen: Stufe[]
  vorgabe: Stufe[]
  /** Je Belegart: nicht änderbar. */
  fest: boolean[]
}
export interface Belegangabenvorlage { vorlage: string; bezeichnung: string; angepasst: boolean; version: number; regeln: Belegregel[] }
export interface Belegmuster { bezeichnung: string; zeilen: string[] }

const alsEingabe = (regeln: readonly Belegregel[]) => regeln.map((r) => ({ angabe: r.angabe, stufen: r.stufen }))
export const getBelegvorlagen = (signal?: AbortSignal) => anfrage<Belegvorlagenliste>('GET', B, undefined, signal)
export const getBelegangaben = (vorlage: string, signal?: AbortSignal) => anfrage<Belegangabenvorlage>('GET', `${B}/${vorlage}`, undefined, signal)
export const updateBelegangaben = (v: Belegangabenvorlage, regeln: readonly Belegregel[]) => anfrage<Belegangabenvorlage>('PUT', `${B}/${v.vorlage}`, { regeln: alsEingabe(regeln), version: v.version })
export const resetBelegangaben = (v: Belegangabenvorlage) => anfrage<Belegangabenvorlage>('DELETE', `${B}/${v.vorlage}?version=${v.version}`)
export const getBelegmuster = (vorlage: string, regeln: readonly Belegregel[], zweck: string, englisch: boolean, signal?: AbortSignal) =>
  anfrage<Belegmuster>('POST', `${B}/${vorlage}/vorschau`, { regeln: alsEingabe(regeln), zweck, englisch }, signal)
export const getBelegangabenAenderungen = (vorlage: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${B}/${vorlage}/aenderungen`, undefined, signal)

/** Neue Stufe einer Angabe; feste Felder bleiben. */
export const mitStufe = (regeln: readonly Belegregel[], angabe: string, spalte: number, stufe: Stufe): Belegregel[] =>
  regeln.map((r) => (r.angabe === angabe && !r.fest[spalte] ? { ...r, stufen: r.stufen.map((s, i) => (i === spalte ? stufe : s)) } : r))

/** Verschiebt eine Angabe innerhalb ihrer Zeile im Beleg; am Rand bleibt alles, wie es ist. */
export function verschiebe(regeln: readonly Belegregel[], angabe: string, richtung: -1 | 1): Belegregel[] {
  const neu = [...regeln]
  const i = neu.findIndex((r) => r.angabe === angabe)
  const zeile = neu[i]?.zeile
  let j = i + richtung
  while (neu[j] && neu[j]?.zeile !== zeile) j += richtung
  const hier = neu[i]
  const dort = neu[j]
  if (hier && dort) { neu[i] = dort; neu[j] = hier }
  return neu
}

/** Feldnamen im Änderungsprotokoll. */
export const BELEGANGABENFELDER: Protokollnamen = { felder: { Angabe: 'Angabe', Reihenfolge: 'Reihenfolge', ...BELEGZWECK } }

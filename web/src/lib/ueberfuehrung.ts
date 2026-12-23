// Überführung (BP08 einlesen, BP09 zuordnen) und Partnernummer an Belegen. Was passt, was doppelt ist und was sich ändert, sagt der Server.
import { anfrage } from './api'
import type { Partnerrolle } from './partner'

const P = '/api/partner'
const K = '/api/kalkulation/partnerbezug'

// ---------- Partner am Beleg ----------

export interface Partnerhinweise { nummer: string; name: string; kurzname: string; meldungen: { art: 'Ersetzt' | 'Sperre' | 'Rezyklat'; warnung: boolean; text: string }[] }
export const getPartnerhinweise = (nummer: string, artikel?: string, signal?: AbortSignal) =>
  anfrage<Partnerhinweise | undefined>('GET', `${P}/hinweise?nummer=${encodeURIComponent(nummer)}${artikel ? `&artikel=${encodeURIComponent(artikel)}` : ''}`, undefined, signal)

export interface Kalkulationskunde { nummer: number; kunde: string | null; partner: string | null }
export const getKalkulationskunde = async (nummer: number, signal?: AbortSignal) => (await anfrage<Kalkulationskunde[]>('GET', `${K}?nummern=${nummer}`, undefined, signal))[0] ?? null
/** Nach dem Sichern: gewählter Partner; ohne Wahl übernimmt der Server den der Anfrage oder des Artikels. */
export const setzeKalkulationskunde = (nummer: number, partner?: string) => anfrage<Kalkulationskunde>('PUT', `${K}/${nummer}`, { partner: partner ?? null })

// ---------- Zuordnungsliste ----------

export interface Fundstelle { objektart: string; anzahl: number; beispiele: string[] }
export interface Freitextzeile { text: string; bezug: 'Kunde' | 'Lieferant'; anzahl: number; fundstellen: Fundstelle[] }
export interface Partnervorschlag { nummer: string; name: string; plz: string | null; ort: string | null; grund: string; eindeutig: boolean }
export interface Freitextgruppe { schluessel: string; bezug: 'Kunde' | 'Lieferant'; anzahl: number; texte: Freitextzeile[]; vorschlaege: Partnervorschlag[] }
export interface Zuordnungsliste { schreibweisen: number; objekte: number; gruppen: Freitextgruppe[] }
export interface Konflikt { modul: string; objektart: string; objekte: string[]; grund: string }
export interface Vorschauzeile { text: string; bezug: 'Kunde' | 'Lieferant'; partner: string; partnername: string; anzahl: number; fundstellen: Fundstelle[]; konflikte: Konflikt[] }
export interface Zuordnungsvorschau { ausfuehrbar: number; objekte: number; zeilen: Vorschauzeile[] }
export interface Lauf {
  id: string
  status: 'Laeuft' | 'Ausgefuehrt' | 'Zurueckgenommen' | 'Unvollstaendig'
  objekte: number
  ausgefuehrtAm: string
  ausgefuehrtVon: string
  zurueckgenommenAm: string | null
  zurueckgenommenVon: string | null
  ruecknehmbar: boolean
  zeilen: { text: string; partner: string; partnername: string }[]
  version: number
}
export interface Zuordnungswahl { text: string; bezug: 'Kunde' | 'Lieferant'; partner: string }

export const getZuordnungsliste = (signal?: AbortSignal) => anfrage<Zuordnungsliste>('GET', `${P}/zuordnung`, undefined, signal)
export const getZuordnungsvorschau = (zeilen: readonly Zuordnungswahl[], signal?: AbortSignal) => anfrage<Zuordnungsvorschau>('POST', `${P}/zuordnung/vorschau`, { zeilen }, signal)
export const fuehreZuordnungAus = (zeilen: readonly Zuordnungswahl[]) => anfrage<{ lauf: string; objekte: number; schreibweisen: number; offen: Vorschauzeile[] }>('POST', `${P}/zuordnung`, { zeilen })
export const getLaeufe = (signal?: AbortSignal) => anfrage<Lauf[]>('GET', `${P}/zuordnung/laeufe`, undefined, signal)
export const nimmLaufZurueck = (l: Lauf) => anfrage<void>('POST', `${P}/zuordnung/laeufe/${l.id}/zuruecknehmen`, { version: l.version })
/** Ein Teil, zwei Artikel: diesen sperren und auf den verweisen, der gilt. */
export const ersetzeArtikel = (id: string, durch: string, version: number) => anfrage<void>('POST', `/api/material/artikel/${id}/ersetzen`, { durch, version })

/** „14 Artikel, 3 Betriebsmittel“ */
export const fundstellenText = (f: readonly Fundstelle[]): string => f.map((x) => `${x.anzahl} ${x.anzahl === 1 ? x.objektart : (MEHRZAHL[x.objektart] ?? x.objektart)}`).join(', ')
const MEHRZAHL: Readonly<Record<string, string>> = { Kalkulation: 'Kalkulationen', Anfrage: 'Anfragen', Fremdarbeitsgang: 'Fremdarbeitsgänge', Fremdleistungspreis: 'Fremdleistungspreise' }

export const LAUFSTATUS: Readonly<Record<Lauf['status'], string>> = { Laeuft: 'läuft', Ausgefuehrt: 'ausgeführt', Zurueckgenommen: 'zurückgenommen', Unvollstaendig: 'nur zum Teil zurückgenommen' }

/** Schlüssel einer Schreibweise in der Auswahl. */
export const textschluessel = (z: { text: string; bezug: string }): string => `${z.bezug}\n${z.text}`

/** Wahl je Schreibweise → Eingabe für den Server; was nicht mehr in der Liste steht, fällt weg. */
export const zuordnungenAus = (liste: Zuordnungsliste, wahl: Readonly<Record<string, string>>): Zuordnungswahl[] =>
  liste.gruppen.flatMap((g) => g.texte).flatMap((t) => { const partner = wahl[textschluessel(t)]; return partner ? [{ text: t.text, bezug: t.bezug, partner }] : [] })

/** Alle eindeutigen Vorschläge für Schreibweisen ohne eigene Wahl. */
export const mitEindeutigen = (liste: Zuordnungsliste, wahl: Readonly<Record<string, string>>): Record<string, string> => ({
  ...Object.fromEntries(liste.gruppen.flatMap((g) => { const v = g.vorschlaege.find((x) => x.eindeutig); return v ? g.texte.map((t) => [textschluessel(t), v.nummer]) : [] })),
  ...Object.fromEntries(Object.entries(wahl).filter(([, p]) => p)),
})

// ---------- Einlesen ----------

export type Importbefund = 'Neu' | 'Vorhanden' | 'Pruefen' | 'Fehler'
export interface Importspalte { kopf: string; feld: string; person: boolean; beispiele: string[] }
export interface Importzeile { zeile: number; befund: Importbefund; name: string | null; ort: string | null; rollen: Partnerrolle[]; aktiv: boolean; grund: string | null; partner: string | null; meldungen: string[]; hinweise: string[] }
export interface Importvorschau {
  problem: string | null
  zeichensatz: string
  trennzeichen: string
  mitKopf: boolean
  gemerkt: boolean
  spalten: Importspalte[]
  hinweise: string[]
  gesamt: number
  neu: number
  vorhanden: number
  pruefen: number
  fehler: number
  zeilen: Importzeile[]
}
export interface Importstamm { felder: { wert: string; text: string; hilfe: string; person: boolean; pflicht: boolean }[]; zeichensaetze: { wert: string; text: string }[]; maxZeilen: number; zeilenJeArt: number }
export interface Importlauf { id: string; dateiname: string; zeilen: number; angelegt: number; vorhanden: number; ausgelassen: number; ersteNummer: string | null; letzteNummer: string | null; ausgefuehrtVon: string; ausgefuehrtAm: string }
export interface Importergebnis { id: string; angelegt: number; vorhanden: number; ausgelassen: number; ersteNummer: string | null; letzteNummer: string | null }

/** Was der Benutzer zur Datei entschieden hat; null = der Server erkennt es. */
export interface Importwahl {
  zeichensatz: string | null
  mitKopf: boolean | null
  spalten: string[] | null
  rolle: Partnerrolle
  aktivWennVollstaendig: boolean
  anlegen: number[]
  alleAnlegen: boolean
  fehlerAuslassen: boolean
}
export const LEERE_WAHL: Importwahl = { zeichensatz: null, mitKopf: null, spalten: null, rolle: 'Kunde', aktivWennVollstaendig: false, anlegen: [], alleAnlegen: false, fehlerAuslassen: false }
export interface Importdatei { dateiname: string; inhalt: string }

export const IMPORTVORLAGE = `${P}/import/vorlage`
export const getImportstamm = (signal?: AbortSignal) => anfrage<Importstamm>('GET', `${P}/import/stamm`, undefined, signal)
export const getImportlaeufe = (signal?: AbortSignal) => anfrage<Importlauf[]>('GET', `${P}/import/laeufe`, undefined, signal)
export const getImportvorschau = (d: Importdatei, w: Importwahl, signal?: AbortSignal) => anfrage<Importvorschau>('POST', `${P}/import/vorschau`, { ...d, ...w }, signal)
export const fuehreImportAus = (d: Importdatei, w: Importwahl, v: Importvorschau) => anfrage<Importergebnis>('POST', `${P}/import`, { ...d, ...w, spalten: v.spalten.map((s) => s.feld), erwartet: anzulegen(v, w) })

/** So viele Partner entstehen mit den Entscheidungen; dieselbe Zahl erwartet der Server. */
export const anzulegen = (v: Importvorschau, w: Importwahl): number => v.neu + (w.alleAnlegen ? v.pruefen : v.zeilen.filter((z) => z.befund === 'Pruefen' && w.anlegen.includes(z.zeile)).length)

/** Warum sich die Datei noch nicht einlesen lässt; null = bereit. */
export function importhindernis(v: Importvorschau, w: Importwahl): string | null {
  if (v.problem) return v.problem
  if (v.fehler > 0 && !w.fehlerAuslassen) return `${v.fehler === 1 ? 'Eine Zeile ist' : `${v.fehler} Zeilen sind`} fehlerhaft: Datei berichtigen oder „Fehlerhafte Zeilen auslassen“ wählen.`
  return anzulegen(v, w) === 0 ? 'Es gibt nichts anzulegen: Alle Zeilen stehen schon im Stamm oder sind ausgelassen.' : null
}

/** Datei als Base64, in Stücken: Ein einziger Aufruf mit Millionen Zeichen sprengt den Stapel. */
export function base64(bytes: Uint8Array): string {
  let text = ''
  for (let i = 0; i < bytes.length; i += 32_768) text += String.fromCharCode(...bytes.subarray(i, i + 32_768))
  return btoa(text)
}

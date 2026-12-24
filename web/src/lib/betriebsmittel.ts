// Betriebsmittel und Energie (Kern-Datenmodell Paket B2): Betriebsmittel anlegen/ändern/anzeigen (CF01–CF03),
// Energiepreise (OP4E) und Energiebedarf je Arbeitsplatz (CR02). Typen, Aufrufe und reine Formularfunktionen;
// Fristzustand, Einsetzbarkeit und Energiekosten rechnet der Server.

import { listenUrl } from './listenseite'
import { anfrage, type Aenderung } from './api'
import { feldwert, parseNumber, zahlmeldung } from './format'
import { zahlText } from './material'
import { sucher } from './suche'

const R = '/api/ressourcen'
const B = `${R}/betriebsmittel`
const E = `${R}/energiepreise`
const get = <T,>(url: string, signal?: AbortSignal) => anfrage<T>('GET', url, undefined, signal)

export type Betriebsmittelart = 'Werkzeug' | 'Vorrichtung' | 'Form' | 'Pressform' | 'Pruefmittel' | 'Sonstiges'
export type Betriebsmittelstatus = 'Verfuegbar' | 'Wartung' | 'Extern' | 'Gesperrt' | 'Ausgemustert'
export type Eigentum = 'Eigen' | 'Kunde'
export type Fristzustand = 'Keine' | 'InOrdnung' | 'BaldFaellig' | 'Ueberfaellig'
export type Energieart = 'Strom' | 'Gas' | 'Druckluft'
export const ENERGIEARTEN: readonly Energieart[] = ['Strom', 'Gas', 'Druckluft']

export interface Wahl<T extends string = string> { wert: T; text: string }
export interface Standmengeneinheit { kennung: string; anzeige: string; dimension: string }
export interface Betriebsmittelstamm {
  arten: Wahl<Betriebsmittelart>[]
  status: Wahl<Betriebsmittelstatus>[]
  eigentum: Wahl<Eigentum>[]
  standmengeneinheiten: Standmengeneinheit[]
  vorlaufTage: number
}

export interface Betriebsmittel {
  id: string
  nummer: string
  bezeichnung: string
  art: Betriebsmittelart
  artText: string
  status: Betriebsmittelstatus
  statusText: string
  eigentum: Eigentum
  kunde: string | null
  /** Partnernummer zum Kunden; null = nur Text. */
  partner: string | null
  kundenkennzeichnung: string | null
  arbeitsplatz: string | null
  arbeitsplatzBezeichnung: string | null
  standort: string | null
  faelligAm: string | null
  frist: Fristzustand
  einsetzbar: boolean
  standmengeWert: number | null
  standmengeEinheit: string | null
  standmengeAnzeige: string | null
  /** Fehlt ohne ressourcen.saetze.sehen. */
  anschaffungswertEuro?: number | null
  /** Nur Pressform: Innenmaß in mm. */
  formatLaengeMm?: number | null
  formatBreiteMm?: number | null
  /** Nur Pressform: Pressrand je Seite; null = Vorgabe aus OMB2. */
  besaeumrandMm?: number | null
  bemerkung: string | null
  version: number
  geaendertAm: string
}

export interface BetriebsmittelEingabe {
  nummer: string | null
  bezeichnung: string
  art: string
  status: string
  eigentum: string
  kunde: string | null
  /** Leer = bewusst nur Text. */
  partner: string
  kundenkennzeichnung: string | null
  arbeitsplatz: string | null
  standort: string | null
  faelligAm: string | null
  standmengeWert: number | null
  standmengeEinheit: string | null
  anschaffungswertEuro: number | null
  formatLaengeMm: number | null
  formatBreiteMm: number | null
  besaeumrandMm: number | null
  bemerkung: string | null
  version: number
}

export interface Betriebsmittelfilter { nummer?: string; art?: string; arbeitsplatz?: string; nummern?: readonly string[] }

export const betriebsmittelUrl = (f: Betriebsmittelfilter): string => listenUrl(B, { ...f })

export const getBetriebsmittelstamm = (signal?: AbortSignal) => get<Betriebsmittelstamm>(`${B}/stamm`, signal)
export const getBetriebsmittelliste = (f: Betriebsmittelfilter = {}, signal?: AbortSignal) => get<Betriebsmittel[]>(betriebsmittelUrl(f), signal)
export const getBetriebsmittelvorschlag = (signal?: AbortSignal) => get<{ nummer: string }>(`${B}/vorschlag`, signal)
export const findBetriebsmittel = async (nummer: string, signal?: AbortSignal) =>
  (await getBetriebsmittelliste({ nummer }, signal))[0] ?? null
export const createBetriebsmittel = (e: BetriebsmittelEingabe) => anfrage<Betriebsmittel>('POST', B, e)
export const updateBetriebsmittel = (id: string, e: BetriebsmittelEingabe) => anfrage<Betriebsmittel>('PUT', `${B}/${id}`, e)
export const deleteBetriebsmittel = (id: string, version: number) => anfrage<void>('DELETE', `${B}/${id}?version=${version}`)
export const getBetriebsmittelAenderungen = (id: string, signal?: AbortSignal) => get<Aenderung[]>(`${B}/${id}/aenderungen`, signal)

// ---------- Energie ----------

export interface Energiepreis {
  id: string
  energieart: Energieart
  gueltigAb: string
  /** Fehlt ohne ressourcen.saetze.sehen. */
  energiepreisEuro?: number
  preismenge: number
  preiseinheit: string
  preiseinheitAnzeige: string
  aktuell: boolean
  version: number
  geaendertAm: string
}
export interface EnergiepreisEingabe { energieart: string; gueltigAb: string | null; energiepreisEuro: number | null; preismenge: number | null; preiseinheit: string; version: number }

export interface Energiebedarf { energieart: string | null; einheit: string | null; anschlussleistung: number | null; leistungBetrieb: number | null; leistungBereitschaft: number | null }
export interface Energiekostenzeile { energieart: Energieart; preisstand: string | null; betriebEuroJeStunde: number; bereitschaftEuroJeStunde: number; rechenweg: string }
export interface ArbeitsplatzEnergie {
  arbeitsplatz: string
  stichtag: string
  bedarf: Energiebedarf[]
  /** Fehlt ohne ressourcen.saetze.sehen (Preise und Rechenweg). */
  energiekosten?: { zeilen: Energiekostenzeile[]; betriebEuroJeStunde: number; bereitschaftEuroJeStunde: number }
  hinweise: string[]
}

export const getEnergiepreise = (energieart?: string, signal?: AbortSignal) =>
  get<Energiepreis[]>(energieart ? `${E}?energieart=${encodeURIComponent(energieart)}` : E, signal)
export const createEnergiepreis = (e: EnergiepreisEingabe) => anfrage<Energiepreis>('POST', E, e)
export const updateEnergiepreis = (id: string, e: EnergiepreisEingabe) => anfrage<Energiepreis>('PUT', `${E}/${id}`, e)
export const deleteEnergiepreis = (id: string, version: number) => anfrage<void>('DELETE', `${E}/${id}?version=${version}`)
export const getEnergiepreisAenderungen = (id: string, signal?: AbortSignal) => get<Aenderung[]>(`${E}/${id}/aenderungen`, signal)
export const getArbeitsplatzEnergie = (id: string, stichtag?: string, signal?: AbortSignal) =>
  get<ArbeitsplatzEnergie>(`${R}/arbeitsplaetze/${id}/energie${stichtag ? `?stichtag=${stichtag}` : ''}`, signal)

// ---------- Texte ----------

export const ART_TEXT: Readonly<Record<Betriebsmittelart, string>> = {
  Werkzeug: 'Werkzeug', Vorrichtung: 'Vorrichtung', Form: 'Form', Pressform: 'Pressform', Pruefmittel: 'Prüfmittel', Sonstiges: 'Sonstiges',
}
export const FRIST_TEXT: Readonly<Record<Fristzustand, string>> = {
  Keine: '–', InOrdnung: 'In Ordnung', BaldFaellig: 'Bald fällig', Ueberfaellig: 'Überfällig',
}
export const euroText = (n: number, stellen = 2) =>
  `${new Intl.NumberFormat('de-DE', { minimumFractionDigits: stellen, maximumFractionDigits: Math.max(stellen, 2) }).format(n)}\u00A0€`
/** Preis eines Energiepreises, z. B. „0,24 € je 1 kWh“. */
export const preisText = (p: Pick<Energiepreis, 'energiepreisEuro' | 'preismenge' | 'preiseinheitAnzeige'>) =>
  p.energiepreisEuro === undefined ? '–' : `${zahlText(p.energiepreisEuro, 6)}\u00A0€ je ${zahlText(p.preismenge, 3)} ${p.preiseinheitAnzeige}`

// ---------- Formular Betriebsmittel ----------

export interface BetriebsmittelFormular {
  nummer: string
  bezeichnung: string
  art: string
  status: string
  eigentum: string
  kunde: string
  partner: string
  kundenkennzeichnung: string
  arbeitsplatz: string
  standort: string
  faelligAm: string
  standmengeWert: string
  standmengeEinheit: string
  anschaffungswertEuro: string
  formatLaengeMm: string
  formatBreiteMm: string
  besaeumrandMm: string
  bemerkung: string
}
export type BetriebsmittelFeldfehler = Partial<Record<string, string>>

export const leeresBetriebsmittelformular = (): BetriebsmittelFormular => ({
  nummer: '', bezeichnung: '', art: 'Werkzeug', status: 'Verfuegbar', eigentum: 'Eigen', kunde: '', partner: '', kundenkennzeichnung: '',
  arbeitsplatz: '', standort: '', faelligAm: '', standmengeWert: '', standmengeEinheit: '', anschaffungswertEuro: '', formatLaengeMm: '', formatBreiteMm: '', besaeumrandMm: '', bemerkung: '',
})

const t = (s: string | null | undefined) => s ?? ''
const z = (n: number | null | undefined) => (n === null || n === undefined ? '' : zahlText(n, 3))

export function betriebsmittelformularAus(b: Betriebsmittel): BetriebsmittelFormular {
  return {
    nummer: b.nummer, bezeichnung: b.bezeichnung, art: b.art, status: b.status, eigentum: b.eigentum, kunde: t(b.kunde), partner: t(b.partner),
    kundenkennzeichnung: t(b.kundenkennzeichnung), arbeitsplatz: t(b.arbeitsplatz), standort: t(b.standort), faelligAm: t(b.faelligAm),
    standmengeWert: z(b.standmengeWert), standmengeEinheit: t(b.standmengeEinheit),
    anschaffungswertEuro: b.anschaffungswertEuro === undefined || b.anschaffungswertEuro === null ? '' : zahlText(b.anschaffungswertEuro, 2),
    formatLaengeMm: feldwert(b.formatLaengeMm), formatBreiteMm: feldwert(b.formatBreiteMm), besaeumrandMm: feldwert(b.besaeumrandMm), bemerkung: t(b.bemerkung),
  }
}

/** Vorlage für CF01: alles außer Nummer, Kennzeichnung, Frist und Bemerkung. */
export function betriebsmittelformularAusVorlage(b: Betriebsmittel): BetriebsmittelFormular {
  return { ...betriebsmittelformularAus(b), nummer: '', kundenkennzeichnung: '', faelligAm: '', bemerkung: '' }
}

/** Leer → null, ungültig → undefined. */
function zahl(text: string): number | null | undefined {
  if (!text.trim()) return null
  const n = parseNumber(text)
  return Number.isFinite(n) ? n : undefined
}
const leer = (s: string) => (s.trim() ? s.trim() : null)

/** Formular → Eingabe; Zahlen deutsch („1.450,5“). Formfehler im Browser, Fachregeln prüft der Server. */
export function betriebsmittelformularZuEingabe(f: BetriebsmittelFormular, version: number): { eingabe: BetriebsmittelEingabe; fehler: BetriebsmittelFeldfehler } {
  const fehler: BetriebsmittelFeldfehler = {}
  if (!f.bezeichnung.trim()) fehler.bezeichnung = 'Die Bezeichnung fehlt.'
  const kunde = f.eigentum === 'Kunde'
  if (kunde && !f.kunde.trim()) fehler.kunde = 'Bei Kundeneigentum den Kunden angeben.'
  const standmenge = zahl(f.standmengeWert)
  if (standmenge === undefined) fehler.standmengeWert = zahlmeldung(f.standmengeWert, 'Die Standmenge ist keine Zahl, z. B. 250.000.')
  else if (standmenge !== null && !f.standmengeEinheit) fehler.standmengeEinheit = 'Die Einheit der Standmenge wählen.'
  const wert = zahl(f.anschaffungswertEuro)
  if (wert === undefined) fehler.anschaffungswertEuro = zahlmeldung(f.anschaffungswertEuro, 'Der Anschaffungswert ist keine Zahl, z. B. 1.450,00.')
  const pressform = f.art === 'Pressform'
  const format = (feld: 'formatLaengeMm' | 'formatBreiteMm') => {
    const n = pressform ? zahl(f[feld]) : null
    if (n === undefined || (n !== null && !Number.isInteger(n))) fehler[feld] = zahlmeldung(f[feld], 'Eine ganze Zahl in mm, z. B. 6.140.')
    return n ?? null
  }
  const formatLaengeMm = format('formatLaengeMm')
  const formatBreiteMm = format('formatBreiteMm')
  const rand = pressform ? zahl(f.besaeumrandMm) : null
  if (rand === undefined) fehler.besaeumrandMm = zahlmeldung(f.besaeumrandMm, 'Der Besäumrand ist keine Zahl, z. B. 15.')
  if (f.faelligAm && !/^\d{4}-\d{2}-\d{2}$/.test(f.faelligAm)) fehler.faelligAm = 'Das Datum ist ungültig.'
  return {
    eingabe: {
      nummer: leer(f.nummer),
      bezeichnung: f.bezeichnung.trim(),
      art: f.art,
      status: f.status,
      eigentum: f.eigentum,
      kunde: kunde ? leer(f.kunde) : null,
      partner: kunde ? f.partner : '',
      kundenkennzeichnung: kunde ? leer(f.kundenkennzeichnung) : null,
      arbeitsplatz: leer(f.arbeitsplatz),
      standort: leer(f.standort),
      faelligAm: f.faelligAm || null,
      standmengeWert: standmenge ?? null,
      standmengeEinheit: standmenge === null || standmenge === undefined ? null : f.standmengeEinheit || null,
      anschaffungswertEuro: wert ?? null,
      formatLaengeMm,
      formatBreiteMm,
      besaeumrandMm: rand ?? null,
      bemerkung: leer(f.bemerkung),
      version,
    },
    fehler,
  }
}

/** Suche (lib/suche) über Nummer, Bezeichnung, Kunde, Kennzeichnung, Arbeitsplatz und Standort; Filter Art und Eigentum. */
export function filterBetriebsmittel(liste: readonly Betriebsmittel[], suche: string, art: string, eigentum: string): Betriebsmittel[] {
  const trifft = sucher(suche)
  return liste.filter(
    (b) =>
      (!art || b.art === art) &&
      (!eigentum || b.eigentum === eigentum) &&
      trifft(b.nummer, b.bezeichnung, b.art, b.kunde, b.kundenkennzeichnung, b.arbeitsplatz, b.arbeitsplatzBezeichnung, b.standort),
  )
}

// ---------- Formular Energiebedarf (CR02) ----------

export interface EnergiebedarfZeile { energieart: string; einheit: string; anschlussleistung: string; leistungBetrieb: string; leistungBereitschaft: string }

export const leereEnergiezeile = (vorhanden: readonly EnergiebedarfZeile[]): EnergiebedarfZeile => ({
  energieart: ENERGIEARTEN.find((a) => !vorhanden.some((v) => v.energieart === a)) ?? 'Strom',
  einheit: 'KW', anschlussleistung: '', leistungBetrieb: '', leistungBereitschaft: '',
})

export const energiezeilenAus = (bedarf: readonly Energiebedarf[] | undefined): EnergiebedarfZeile[] =>
  (bedarf ?? []).map((b) => ({
    energieart: t(b.energieart), einheit: t(b.einheit) || 'KW', anschlussleistung: z(b.anschlussleistung),
    leistungBetrieb: z(b.leistungBetrieb), leistungBereitschaft: z(b.leistungBereitschaft),
  }))

/** Zeilen → Eingabe; Schlüssel der Fehler wie beim Server (energiebedarf[i].feld). */
export function energiezeilenZuEingabe(zeilen: readonly EnergiebedarfZeile[]): { bedarf: Energiebedarf[]; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  const bedarf = zeilen.map((r, i) => {
    const feld = (name: keyof EnergiebedarfZeile, pflicht: boolean) => {
      const n = zahl(r[name])
      if (n === undefined || (pflicht && n === null)) fehler[`energiebedarf[${i}].${name}`] = `Zeile ${i + 1}: ${zahlmeldung(r[name], pflicht ? 'Anschlussleistung als Zahl angeben.' : 'keine Zahl.')}`
      return n ?? null
    }
    return {
      energieart: r.energieart || null,
      einheit: r.einheit || null,
      anschlussleistung: feld('anschlussleistung', true),
      leistungBetrieb: feld('leistungBetrieb', false),
      leistungBereitschaft: feld('leistungBereitschaft', false),
    }
  })
  return { bedarf, fehler }
}

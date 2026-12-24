// Material (Kern-Datenmodell Paket A): Einheiten (CUNI), Werkstoffe (MW01/MW02), Artikel (MM01–MM03).
// Typen und Aufrufe der API sowie die reinen Formularfunktionen; gerechnet wird nur auf dem Server.

import { anfrage, type Aenderung } from './api'
import { formatNumber, parseNumber, zahlmeldung } from './format'
import { listenUrl, type Listenseite } from './listenseite'
import { normalisiere } from './suche'

const MAT = '/api/material'
const get = <T,>(url: string, signal?: AbortSignal) => anfrage<T>('GET', url, undefined, signal)

// ---------- Einheiten ----------

export interface FesteEinheit { kennung: string; anzeige: string; dimension: string; faktor: number; kleinste: string; nachkommastellen: number }
export interface Zaehleinheit { kennung: string; bezeichnung: string; gesperrt: boolean }
export interface Mengeneinheit extends Zaehleinheit { id: string; version: number; verwendung: string[] }
export interface Einheitenliste { feste: FesteEinheit[]; eigene: Mengeneinheit[] }
export interface MengeneinheitEingabe { kennung: string; bezeichnung: string; gesperrt: boolean; version: number }

const DIMENSIONEN: Readonly<Record<string, string>> = { Anzahl: 'Anzahl', Masse: 'Masse', Laenge: 'Länge', Flaeche: 'Fläche', Volumen: 'Volumen', Zeit: 'Zeit', Energie: 'Energie', Leistung: 'Leistung' }
/** Dimension zum Lesen (Laenge → Länge). */
export const dimensionText = (d: string) => DIMENSIONEN[d] ?? d

const ME = '/api/system/mengeneinheiten'
export const getMengeneinheiten = (signal?: AbortSignal) => get<Einheitenliste>(ME, signal)
export const createMengeneinheit = (e: MengeneinheitEingabe) => anfrage<Mengeneinheit>('POST', ME, e)
export const updateMengeneinheit = (id: string, e: MengeneinheitEingabe) => anfrage<Mengeneinheit>('PUT', `${ME}/${id}`, e)
export const deleteMengeneinheit = (id: string, version: number) => anfrage<void>('DELETE', `${ME}/${id}?version=${version}`)
export const getMengeneinheitAenderungen = (id: string, signal?: AbortSignal) => get<Aenderung[]>(`${ME}/${id}/aenderungen`, signal)

// ---------- Werkstoffe ----------

export interface Zerspanungsgruppe { kennung: string; bezeichnung: string }
/** Sorte im Stamm des Werkstoffs; ihr Kennzeichen geht der Regel nach dem Namen (`istRein`) vor. */
export interface Sorte { id: string; bezeichnung: string; neuware: boolean; farben: string[]; gesperrt: boolean; anzahlArtikel: number }
export interface SorteEingabe { id: string | null; bezeichnung: string; neuware: boolean; farben: string[]; gesperrt: boolean }
/** REIN als eigenes Wort ist Neuware, alles andere Rezyklat – wie `Sortenregeln.IstRein` auf dem Server (`tests/sortenfaelle.json`). */
export const istRein = (sorte: string): boolean => sorte.split(/[ \-/,()]/).some((t) => t.toUpperCase() === 'REIN')
export interface WerkstoffStamm { arten: string[]; zerspanungsgruppen: Zerspanungsgruppe[] }
export interface Werkstoff {
  id: string
  nummer: string
  bezeichnung: string
  kurzname: string | null
  art: string
  dichteGcm3: number
  zerspanungsgruppe: string | null
  zerspanungsgruppeBezeichnung: string | null
  norm: string | null
  werkstoffnummer: string | null
  gesperrt: boolean
  anzahlArtikel: number
  version: number
  geaendertAm: string
  sorten: Sorte[]
}
export interface WerkstoffEingabe {
  nummer: string
  bezeichnung: string
  kurzname: string | null
  art: string | null
  dichteGcm3: number | null
  zerspanungsgruppe: string | null
  norm: string | null
  werkstoffnummer: string | null
  gesperrt: boolean
  version: number
  /** Vollständiger neuer Stand des Sortenstamms. */
  sorten: SorteEingabe[]
}

export const getWerkstoffStamm = (signal?: AbortSignal) => get<WerkstoffStamm>(`${MAT}/werkstoffe/stamm`, signal)
/**
 * Werkstoff zu einer Eingabe am Artikel, wie der Server beim Sichern: zuerst die Nummer, sonst Nummer, Werkstoffnummer,
 * Bezeichnung oder Kurzname in Vergleichsform („c45“ → 1.0503). Gesperrte zählen nur ohne freien Treffer; mehrere = mehrdeutig.
 */
export function werkstoffeZu<W extends { nummer: string; bezeichnung: string; kurzname?: string | null; werkstoffnummer?: string | null; gesperrt?: boolean }>(liste: readonly W[], eingabe: string): W[] {
  const genau = liste.filter((w) => w.nummer === eingabe.trim())
  if (genau.length > 0) return genau
  const s = normalisiere(eingabe)
  if (!s) return []
  const nummer = liste.filter((w) => normalisiere(w.nummer) === s)
  const treffer = nummer.length > 0 ? nummer : liste.filter((w) => [w.werkstoffnummer, w.bezeichnung, w.kurzname].some((x) => normalisiere(x) === s))
  const frei = treffer.filter((w) => !w.gesperrt)
  return frei.length > 0 ? frei : treffer
}
/** Alle Werkstoffe (kleiner Stamm); mit `nummern` nur diese. */
export const getWerkstoffe = (suche = '', signal?: AbortSignal, nummern?: readonly string[]) => get<Werkstoff[]>(listenUrl(`${MAT}/werkstoffe`, { suche, nummern }), signal)
export const findWerkstoff = async (nummer: string, signal?: AbortSignal) =>
  (await get<Werkstoff[]>(`${MAT}/werkstoffe?nummer=${encodeURIComponent(nummer)}`, signal))[0] ?? null
export const createWerkstoff = (e: WerkstoffEingabe) => anfrage<Werkstoff>('POST', `${MAT}/werkstoffe`, e)
export const updateWerkstoff = (id: string, e: WerkstoffEingabe) => anfrage<Werkstoff>('PUT', `${MAT}/werkstoffe/${id}`, e)
export const deleteWerkstoff = (id: string, version: number) => anfrage<void>('DELETE', `${MAT}/werkstoffe/${id}?version=${version}`)
export const getWerkstoffAenderungen = (id: string, signal?: AbortSignal) => get<Aenderung[]>(`${MAT}/werkstoffe/${id}/aenderungen`, signal)

// ---------- Artikel ----------

export interface Massfeld { feld: Massfeldname; bezeichnung: string; pflicht: boolean }
export type Massfeldname = 'mass1' | 'mass2' | 'mass3' | 'laenge' | 'breite'
export interface Form { form: string; bezeichnung: string; felder: Massfeld[]; basiseinheit: string; formel: string; brauchtDichte: boolean }
export interface ArtikelStamm { arten: string[]; rezyklat: string[]; formen: Form[]; einheiten: { feste: FesteEinheit[]; eigene: Zaehleinheit[] } }
export type Herkunft = 'Berechnet' | 'Manuell'
export interface Umrechnungszeile {
  einheit: string
  anzeige: string
  zaehler: number
  nenner: number
  herkunft: Herkunft
  einsInBasis: number
  basisInEinheit: number
  rechenweg: string | null
}
/** Regel eines Feldes in einer Vorlage, wie sie der Server prüft. */
export type Feldregel = 'Entfaellt' | 'Kann' | 'Pflicht' | 'Vorbelegt' | 'Fest'
export interface Artikelart { art: string; ziffer: number; bezeichnung: string; beschreibung: string; kreis: string }
export interface Artikelvorlage {
  kennung: string
  art: string
  bezeichnung: string
  /** Erlaubte Formen, die erste ist die Vorgabe. */
  formen: string[]
  basiseinheit: string
  lagereinheit: string
  /** Vorschläge der geführten Anlage; null = keine eigene. */
  einkaufseinheit: string | null
  verkaufseinheit: string | null
  /** Die geführte Anlage bietet nur Kunststoffe an. */
  nurKunststoff: boolean
  /** Zeichnungsteil, für das es Vorartikel gibt. */
  vorartikel: boolean
  felder: Readonly<Record<string, Feldregel>>
}
export interface Artikelvorlagen { arten: Artikelart[]; vorlagen: Artikelvorlage[]; oberflaechen: string[]; kantenausfuehrungen: string[]; glanzgrade?: { wert: string; text: string }[] }
export type Artikelstatus = 'Vorartikel' | 'Freigegeben' | 'Archiviert'
/** Voraussichtliche Nummer; vergeben wird erst beim Sichern. `nummer` null = Nummernkreis voll. */
export interface Nummernvorschau { nummer: string | null; frei: number | null; warnung: boolean }

export interface Artikel {
  id: string
  nummer: string
  /** Nummer vor der Umnummerierung bzw. aus dem Vorsystem. */
  altnummer: string | null
  bezeichnung: string
  art: string
  ziffer: number
  artBezeichnung: string
  vorlage: string | null
  vorlageBezeichnung: string | null
  status: Artikelstatus
  oberflaeche: string | null
  ausgangsartikel: string | null
  endstaerke: number | null
  dickentoleranzMm: number | null
  kantenausfuehrung: string | null
  hersteller?: string | null
  zustand?: string | null
  ausfuehrung?: string | null
  beschichtung?: string | null
  farbton?: string | null
  glanzgrad?: string | null
  norm?: string | null
  herstellerTeilenummer: string | null
  stueckgewichtKg: number | null
  kunde: string | null
  /** Partnernummer zum Kunden; null = nur Text. */
  partner: string | null
  kundenSachnummer: string | null
  ersetztDurch: string | null
  lagergefuehrt: boolean
  werkstoff: string | null
  werkstoffBezeichnung: string | null
  werkstoffKurzname: string | null
  werkstoffnummer: string | null
  werkstoffGesperrt: boolean
  form: string
  formBezeichnung: string
  mass1: number | null
  mass2: number | null
  mass3: number | null
  laenge: number | null
  breite: number | null
  masskurz: string
  dichteGcm3: number | null
  dichteWirksam: number
  dichtequelle: 'Artikel' | 'Werkstoff' | null
  farbe: string | null
  sorte: string | null
  rezyklat: string
  chargenpflichtig: boolean
  basiseinheit: string
  lagereinheit: string
  einkaufseinheit: string | null
  verkaufseinheit: string | null
  einheiten: Umrechnungszeile[]
  gesperrt: boolean
  /** Fehlt nur bei Sperren aus der Zeit vor der Pflicht. */
  sperrgrund: string | null
  /** Trotz welcher Artikel und warum es ein eigener ist. */
  dublettengrund?: string | null
  /** Werkstoff wie auf der Zeichnung („42CrMo4+QT“); bleibt auch nach der Zuordnung stehen. */
  werkstoffText: string | null
  /** Angaben der Zeichnung; Vergleichswerte. */
  oberflaecheText?: string | null
  /** Vorschläge für die Felder darüber aus den Texten der Zeichnung; übernommen wird nur mit einem Klick. */
  lautZeichnung?: { zustand: string | null; beschichtung: string | null; farbton: string | null; glanzgrad: string | null } | null
  gewichtZeichnungKg?: number | null
  version: number
  geaendertAm: string
  zeichnungsteil: boolean
  zeichnungsnummer: string | null
  /** Aktueller Index: Vorschlag für neue Vorgänge; ältere freigegebene bleiben bestellbar. */
  zeichnungsindex: string | null
  weitereFreigegebene: number
  indizes: ArtikelIndex[]
}
export type Indexstatus = 'InArbeit' | 'Freigegeben' | 'Gesperrt'
export interface ArtikelIndex {
  id: string
  index: string
  status: Indexstatus
  aktuell: boolean
  gueltigAb: string | null
  aenderungsgrund: string
  aenderungsnotiz: string | null
  sperrgrund: string | null
  freigegebenAm: string | null
  erstelltAm: string
}
export interface IndexEingabe { index: string; gueltigAb: string | null; aenderungsgrund: string; aenderungsnotiz: string | null; version: number }
export interface BrueckeEingabe { einheit: string; zaehler: number; nenner: number }
export interface ArtikelEingabe {
  bezeichnung: string
  art: string | null
  vorlage: string | null
  oberflaeche: string | null
  ausgangsartikel: string | null
  endstaerke: number | null
  dickentoleranzMm: number | null
  kantenausfuehrung: string | null
  hersteller?: string | null
  zustand?: string | null
  ausfuehrung?: string | null
  beschichtung?: string | null
  farbton?: string | null
  glanzgrad?: string | null
  norm?: string | null
  herstellerTeilenummer: string | null
  stueckgewichtKg: number | null
  kunde: string | null
  /** Leer = bewusst nur Text. */
  partner: string
  kundenSachnummer: string | null
  ersetztDurch: string | null
  werkstoff: string | null
  form: string | null
  mass1: number | null
  mass2: number | null
  mass3: number | null
  laenge: number | null
  breite: number | null
  dichteGcm3: number | null
  farbe: string | null
  sorte: string | null
  rezyklat: string | null
  chargenpflichtig: boolean | null
  basiseinheit: string | null
  lagereinheit: string | null
  einkaufseinheit: string | null
  verkaufseinheit: string | null
  einheiten: BrueckeEingabe[]
  gesperrt: boolean
  /** Pflicht beim Sperren; an einem gesperrten Artikel weggelassen = der bisherige bleibt. */
  sperrgrund?: string | null
  /** Warum es trotz sicherer Treffer ein eigener Artikel ist; gilt für die gezeigten Nummern. */
  dublettengrund?: string | null
  dublettenGesehen?: string[]
  version: number
  zeichnungsteil: boolean
  zeichnungsnummer: string | null
  /** Nur beim ersten Index (Anlegen); weitere über „Neuer Index“. */
  zeichnungsindex: string | null
}
/** Vorhandener Artikel, der derselbe sein kann; ein sicherer Treffer braucht zum Sichern einen Grund. */
export interface Dublette {
  nummer: string
  bezeichnung: string
  status: Artikelstatus
  gesperrt: boolean
  grund: string
  sicher: boolean
  /** Dieselbe Zeichnung in einem anderen Stand. */
  neuerIndex: boolean
  /** Der Treffer ist gesperrt und ersetzt; zu verwenden ist dieser. */
  nachfolger: { nummer: string; bezeichnung: string } | null
  /** null auch, wenn der Benutzer Kunden nicht sehen darf. */
  kunde: string | null
}
export interface ArtikelVorschau {
  fehler: Record<string, string>
  basiseinheit: string | null
  einheiten: Umrechnungszeile[]
  dichteWirksam: number
  /** Aus den Angaben gebildete Bezeichnung; null, solange etwas fehlt oder die Vorlage keine kennt. */
  bezeichnungsvorschlag: string | null
  /** Einordnung, wie sie gesichert würde. */
  rezyklat: string | null
  chargenpflichtig: boolean
  /** Steht die Sorte im Stamm des Werkstoffs? null = keine Sorte oder kein Kunststoff. */
  sorteBekannt: boolean | null
  dubletten: Dublette[]
}
export interface Mengeausgabe { wert: number; einheit: string; anzeige: string; gerundet: number }
export interface Umrechnungsergebnis { ergebnis: Mengeausgabe; weg: Mengeausgabe[]; betrag: number | null }
export interface Umrechnungsanfrage {
  basiseinheit: string
  einheiten: BrueckeEingabe[]
  wert: number
  von: string
  nach: string
  preis?: { betrag: number; preismenge: number; einheit: string } | null
  artikel?: string | null
}

/** Welche Artikel die Liste zeigt; Vorgabe des Servers: nur freigegebene. */
export type Artikelauswahl = 'Freigegeben' | 'MitVorartikeln' | 'Vorartikel' | 'Archiviert' | 'Alle'
export interface Artikelfilter {
  suche?: string
  werkstoff?: string
  form?: string | readonly string[]
  art?: string | readonly string[]
  auswahl?: Artikelauswahl
  /** Ohne Angabe beides. */
  gesperrt?: boolean
  chargenpflichtig?: boolean
  nummern?: readonly string[]
  sortierung?: string
  seite?: number
  groesse?: number
}
/** Seite der Artikelliste; `gesperrt`: gesperrte im gewählten Status, `vorartikel`: unter den Treffern bei „Mit Vorartikeln“. */
export interface Artikelliste extends Listenseite<Artikel> { gesperrt: number; vorartikel: number }
export const getArtikelStamm = (signal?: AbortSignal) => get<ArtikelStamm>(`${MAT}/artikel/stamm`, signal)
export const getArtikelvorlagen = (signal?: AbortSignal) => get<Artikelvorlagen>(`${MAT}/artikelvorlagen`, signal)
export const getNaechsteNummer = (art: string, signal?: AbortSignal) => get<Nummernvorschau>(`${MAT}/artikel/naechste-nummer?art=${encodeURIComponent(art)}`, signal)
export const artikelUrl = (f: Artikelfilter): string => listenUrl(`${MAT}/artikel`, { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getArtikelliste = (f: Artikelfilter, signal?: AbortSignal) => get<Artikelliste>(artikelUrl(f), signal)
export const findArtikel = async (nummer: string, signal?: AbortSignal) =>
  (await get<Artikelliste>(`${MAT}/artikel?nummer=${encodeURIComponent(nummer)}`, signal)).zeilen[0] ?? null
export interface Werkstoffvorschlag { nummer: string; bezeichnung: string }
/** Passende Werkstoffe zum Text einer Zeichnung („C45 (1.0503)“), der beste zuerst. */
export const getWerkstoffvorschlaege = (text: string, signal?: AbortSignal) => get<Werkstoffvorschlag[]>(`${MAT}/werkstoffe/vorschlaege?text=${encodeURIComponent(text)}`, signal)
export const createArtikel = (e: ArtikelEingabe) => anfrage<Artikel>('POST', `${MAT}/artikel`, e)
export const updateArtikel = (id: string, e: ArtikelEingabe) => anfrage<Artikel>('PUT', `${MAT}/artikel/${id}`, e)
export const deleteArtikel = (id: string, version: number) => anfrage<void>('DELETE', `${MAT}/artikel/${id}?version=${version}`)
/** Prüft und rechnet wie beim Sichern, ohne zu sichern; mit `freigabe` gelten schon die Pflichtangaben der Freigabe zum Auftrag. */
export const vorschauArtikel = (e: ArtikelEingabe, id: string | null, signal?: AbortSignal, freigabe = false) =>
  anfrage<ArtikelVorschau>('POST', `${MAT}/artikel/vorschau${id ? `?id=${id}${freigabe ? '&freigabe=true' : ''}` : ''}`, e, signal)
export const umrechnen = (a: Umrechnungsanfrage, signal?: AbortSignal) => anfrage<Umrechnungsergebnis>('POST', `${MAT}/umrechnen`, a, signal)
export const createIndex = (artikelId: string, e: IndexEingabe) => anfrage<Artikel>('POST', `${MAT}/artikel/${artikelId}/indizes`, e)
export const indexAktion = (artikelId: string, indexId: string, aktion: 'freigeben' | 'aktuell' | 'sperren', version: number, grund?: string) =>
  anfrage<Artikel>('POST', `${MAT}/artikel/${artikelId}/indizes/${indexId}/${aktion}`, { version, grund: grund ?? null })
export const deleteIndex = (artikelId: string, indexId: string, version: number) =>
  anfrage<Artikel>('DELETE', `${MAT}/artikel/${artikelId}/indizes/${indexId}?version=${version}`)
export const getArtikelAenderungen = (id: string, signal?: AbortSignal) => get<Aenderung[]>(`${MAT}/artikel/${id}/aenderungen`, signal)

// ---------- Zahlen ----------

/** Zahl fürs Formular: deutsch, ohne Tausenderpunkte und ohne überflüssige Nullen (2.81 → "2,81", 20 → "20"). */
export function zahlText(n: number | null | undefined, max = 4): string {
  if (n === null || n === undefined) return ''
  return new Intl.NumberFormat('de-DE', { useGrouping: false, maximumFractionDigits: max }).format(n)
}

/** Menge zum Lesen: deutsch mit Tausenderpunkten, höchstens max Nachkommastellen (70,9125; 1.256,637). */
export function mengeText(n: number, max = 4): string {
  return new Intl.NumberFormat('de-DE', { maximumFractionDigits: max }).format(n)
}

/** Leeres Feld → null, ungültig → undefined (Fehler), sonst die Zahl. */
function zahl(text: string): number | null | undefined {
  if (!text.trim()) return null
  const n = parseNumber(text)
  return Number.isFinite(n) ? n : undefined
}
const leer = (s: string) => (s.trim() ? s.trim() : null)

// ---------- Werkstoffformular ----------

/** Zeile des Sortenstamms; `farben` als Text, mehrere mit Semikolon. */
export interface SorteFormular { key: string; id: string | null; bezeichnung: string; neuware: boolean; /** Kennzeichen folgt noch dem Namen (neue Zeile, nicht von Hand gesetzt). */ nachName?: boolean; farben: string; gesperrt: boolean; anzahlArtikel: number }
export interface WerkstoffFormular {
  sorten: SorteFormular[]
  nummer: string
  bezeichnung: string
  kurzname: string
  art: string
  dichteGcm3: string
  zerspanungsgruppe: string
  norm: string
  werkstoffnummer: string
}
export type WerkstoffFeldfehler = Partial<Record<string, string>>

let sortenzeile = 0
export const neueSorte = (): SorteFormular => ({ key: `neu-${++sortenzeile}`, id: null, bezeichnung: '', neuware: false, nachName: true, farben: '', gesperrt: false, anzahlArtikel: 0 })
const sorteAus = (s: Sorte): SorteFormular => ({ key: s.id, id: s.id, bezeichnung: s.bezeichnung, neuware: s.neuware, farben: s.farben.join('; '), gesperrt: s.gesperrt, anzahlArtikel: s.anzahlArtikel })

export const leeresWerkstoffformular = (): WerkstoffFormular => ({ sorten: [], nummer: '', bezeichnung: '', kurzname: '', art: '', dichteGcm3: '', zerspanungsgruppe: '', norm: '', werkstoffnummer: '' })

export function werkstoffformularAus(w: Werkstoff): WerkstoffFormular {
  return {
    nummer: w.nummer, bezeichnung: w.bezeichnung, kurzname: w.kurzname ?? '', art: w.art, dichteGcm3: zahlText(w.dichteGcm3),
    zerspanungsgruppe: w.zerspanungsgruppe ?? '', norm: w.norm ?? '', werkstoffnummer: w.werkstoffnummer ?? '',
    sorten: w.sorten.map(sorteAus),
  }
}

/** Vorlage: alles außer Nummer und Bezeichnung übernehmen, die Sorten als neue Zeilen. */
export const werkstoffformularAusVorlage = (w: Werkstoff): WerkstoffFormular => ({
  ...werkstoffformularAus(w), nummer: '', bezeichnung: '', sorten: w.sorten.map((s) => ({ ...sorteAus(s), key: neueSorte().key, id: null, anzahlArtikel: 0 })),
})

export function werkstoffformularZuEingabe(f: WerkstoffFormular, gesperrt: boolean, version: number): { eingabe: WerkstoffEingabe; fehler: WerkstoffFeldfehler } {
  const fehler: WerkstoffFeldfehler = {}
  const dichte = zahl(f.dichteGcm3)
  if (dichte === undefined) fehler.dichteGcm3 = zahlmeldung(f.dichteGcm3, 'Dichte als Zahl eingeben, z. B. 2,81.')
  return {
    eingabe: {
      nummer: f.nummer.trim(), bezeichnung: f.bezeichnung.trim(), kurzname: leer(f.kurzname), art: leer(f.art), dichteGcm3: dichte ?? null,
      zerspanungsgruppe: leer(f.zerspanungsgruppe), norm: leer(f.norm), werkstoffnummer: leer(f.werkstoffnummer), gesperrt, version,
      sorten: f.sorten.map((x) => ({ id: x.id, bezeichnung: x.bezeichnung.trim(), neuware: x.neuware, farben: x.farben.split(';').map((y) => y.trim()).filter(Boolean), gesperrt: x.gesperrt })),
    },
    fehler,
  }
}

// ---------- Artikelformular ----------

export interface BrueckeFormular { einheit: string; zaehler: string; nenner: string }
export interface ArtikelFormular {
  vorlage: string
  oberflaeche: string
  ausgangsartikel: string
  endstaerke: string
  dickentoleranzMm: string
  kantenausfuehrung: string
  hersteller: string
  zustand: string
  ausfuehrung: string
  beschichtung: string
  farbton: string
  glanzgrad: string
  norm: string
  herstellerTeilenummer: string
  stueckgewichtKg: string
  kunde: string
  /** Partnernummer zum Kunden oder leer. */
  partner: string
  kundenSachnummer: string
  ersetztDurch: string
  /** Beim Anlegen leer = der Server bildet sie aus den Angaben. */
  bezeichnung: string
  art: string
  werkstoff: string
  form: string
  mass1: string
  mass2: string
  mass3: string
  laenge: string
  breite: string
  dichteGcm3: string
  farbe: string
  sorte: string
  /** '' = der Server leitet es aus Vorlage und Sorte ab. */
  rezyklat: string
  /** '' = Standard der Artikelart, sonst 'ja' | 'nein'. */
  chargenpflicht: '' | 'ja' | 'nein'
  basiseinheit: string
  lagereinheit: string
  einkaufseinheit: string
  verkaufseinheit: string
  einheiten: BrueckeFormular[]
  zeichnungsteil: boolean
  zeichnungsnummer: string
  zeichnungsindex: string
}
export type ArtikelFeldfehler = Partial<Record<string, string>>

export const MASSFELDER: readonly Massfeldname[] = ['mass1', 'mass2', 'mass3', 'laenge', 'breite']

export const leeresArtikelformular = (): ArtikelFormular => ({
  vorlage: '', oberflaeche: '', ausgangsartikel: '', endstaerke: '', dickentoleranzMm: '', kantenausfuehrung: '', hersteller: '', herstellerTeilenummer: '', zustand: '', ausfuehrung: '', beschichtung: '', farbton: '', glanzgrad: '', norm: '', stueckgewichtKg: '', kunde: '', partner: '', kundenSachnummer: '', ersetztDurch: '',
  bezeichnung: '', art: '', werkstoff: '', form: '', mass1: '', mass2: '', mass3: '', laenge: '', breite: '', dichteGcm3: '',
  farbe: '', sorte: '', rezyklat: '', chargenpflicht: '', basiseinheit: 'KG', lagereinheit: 'KG', einkaufseinheit: '', verkaufseinheit: '', einheiten: [],
  zeichnungsteil: false, zeichnungsnummer: '', zeichnungsindex: '',
})

export function artikelformularAus(a: Artikel): ArtikelFormular {
  return {
    vorlage: a.vorlage ?? '', oberflaeche: a.oberflaeche ?? '', ausgangsartikel: a.ausgangsartikel ?? '', endstaerke: zahlText(a.endstaerke, 3),
    dickentoleranzMm: zahlText(a.dickentoleranzMm, 3), kantenausfuehrung: a.kantenausfuehrung ?? '', hersteller: a.hersteller ?? '', herstellerTeilenummer: a.herstellerTeilenummer ?? '',
    zustand: a.zustand ?? '', ausfuehrung: a.ausfuehrung ?? '', beschichtung: a.beschichtung ?? '', farbton: a.farbton ?? '', glanzgrad: a.glanzgrad ?? '', norm: a.norm ?? '',
    stueckgewichtKg: zahlText(a.stueckgewichtKg, 9), kunde: a.kunde ?? '', partner: a.partner ?? '', kundenSachnummer: a.kundenSachnummer ?? '', ersetztDurch: a.ersetztDurch ?? '',
    bezeichnung: a.bezeichnung, art: a.art, werkstoff: a.werkstoff ?? '', form: a.form,
    mass1: zahlText(a.mass1, 3), mass2: zahlText(a.mass2, 3), mass3: zahlText(a.mass3, 3), laenge: zahlText(a.laenge, 3), breite: zahlText(a.breite, 3),
    dichteGcm3: zahlText(a.dichteGcm3), farbe: a.farbe ?? '', sorte: a.sorte ?? '', rezyklat: a.rezyklat, chargenpflicht: a.chargenpflichtig ? 'ja' : 'nein',
    basiseinheit: a.basiseinheit, lagereinheit: a.lagereinheit, einkaufseinheit: a.einkaufseinheit ?? '', verkaufseinheit: a.verkaufseinheit ?? '',
    // Die Umrechnung aus dem Stückgewicht bildet der Server neu; als Zeile von Hand stünde sie doppelt.
    einheiten: a.einheiten.filter((e) => e.herkunft === 'Manuell' && !(a.stueckgewichtKg !== null && e.einheit === (a.basiseinheit === 'STK' ? 'KG' : 'STK'))).map((e) => ({ einheit: e.einheit, zaehler: zahlText(e.zaehler, 9), nenner: zahlText(e.nenner, 9) })),
    zeichnungsteil: a.zeichnungsteil, zeichnungsnummer: a.zeichnungsnummer ?? '', zeichnungsindex: a.zeichnungsindex ?? '',
  }
}

/** Kopie: ohne Bezeichnung (entsteht neu), Zeichnung und Kunden-Sachnummer (eine Zeichnung gehört zu genau einem Artikel); Einordnung und Chargenpflicht folgen wieder den Angaben. */
export const artikelformularAusVorlage = (a: Artikel): ArtikelFormular => ({ ...artikelformularAus(a), bezeichnung: '', zeichnungsnummer: '', zeichnungsindex: '', kundenSachnummer: '', ersetztDurch: '', rezyklat: '' })

/** Regel eines Feldes; ohne Vorlage (Artikel aus der Zeit davor) sind alle Felder möglich. */
export const feldregel = (v: Artikelvorlage | undefined, feld: string): Feldregel => v?.felder[feld] ?? 'Kann'
/** Felder zum Ausfüllen: was entfällt oder fest von der Platte kommt, steht nicht im Formular. */
export const zeigtFeld = (v: Artikelvorlage | undefined, feld: string): boolean => !['Entfaellt', 'Fest'].includes(feldregel(v, feld))

type Wertfeld = 'werkstoff' | 'sorte' | 'farbe' | 'laenge' | 'breite' | 'dichteGcm3' | 'ausgangsartikel' | 'endstaerke' | 'dickentoleranzMm' | 'hersteller' | 'herstellerTeilenummer'
  | 'zustand' | 'ausfuehrung' | 'beschichtung' | 'farbton' | 'glanzgrad' | 'norm'
  | 'zeichnungsnummer' | 'kunde' | 'kundenSachnummer' | 'stueckgewichtKg'
export const WERTFELDER: readonly Wertfeld[] = ['werkstoff', 'sorte', 'farbe', 'laenge', 'breite', 'dichteGcm3', 'ausgangsartikel', 'endstaerke', 'dickentoleranzMm', 'hersteller', 'herstellerTeilenummer',
  'zustand', 'ausfuehrung', 'beschichtung', 'farbton', 'glanzgrad', 'norm',
  'zeichnungsnummer', 'kunde', 'kundenSachnummer', 'stueckgewichtKg']

/**
 * Vorlage wählen: Art, Form, Einheiten und Schalter vorbelegen; Felder, die es bei ihr nicht gibt, leeren. Eingaben, die weiter
 * passen, bleiben stehen (`wechsleVorlage` in lib/artikelanlage nennt, was wegfällt).
 */
export function mitVorlage(f: ArtikelFormular, v: Artikelvorlage): ArtikelFormular {
  const zeichnung = feldregel(v, 'zeichnungsnummer')
  return {
    ...f, ...Object.fromEntries(WERTFELDER.filter((feld) => !zeigtFeld(v, feld)).map((feld) => [feld, ''])),
    art: v.art, vorlage: v.kennung, form: v.formen.includes(f.form) ? f.form : (v.formen[0] ?? ''),
    basiseinheit: v.basiseinheit, lagereinheit: v.lagereinheit, einkaufseinheit: v.einkaufseinheit ?? '', verkaufseinheit: v.verkaufseinheit ?? '',
    oberflaeche: feldregel(v, 'oberflaeche') === 'Vorbelegt' ? f.oberflaeche || 'Gehobelt' : '',
    kantenausfuehrung: zeigtFeld(v, 'kantenausfuehrung') ? f.kantenausfuehrung || 'Saegerau' : '',
    rezyklat: '', chargenpflicht: zeigtFeld(v, 'chargenpflichtig') ? f.chargenpflicht : '',
    zeichnungsteil: zeichnung === 'Pflicht' || (zeichnung === 'Kann' && f.zeichnungsteil),
    zeichnungsindex: zeigtFeld(v, 'zeichnungsnummer') ? f.zeichnungsindex : '',
  }
}

/** Hinweis zur Nummer in MM01: vergeben wird sie erst beim Sichern. */
export function nummernhinweis(v: Nummernvorschau | null): string {
  if (!v) return 'Die Nummer vergibt das System beim Sichern.'
  if (v.nummer === null) return 'Der Nummernkreis dieser Art ist voll. Der Administrator erweitert ihn in SNRO.'
  const frei = v.warnung && v.frei !== null ? ` Nur noch ${mengeText(v.frei, 0)} Nummern frei.` : ''
  return `Die Nummer vergibt das System beim Sichern, voraussichtlich ${v.nummer}.${frei}`
}

export const UMRECHNUNG_UNLESBAR = 'Beide Mengen der Umrechnung als Zahl eingeben.'

/** Formular → Eingabe; Maße nur, soweit die Form sie kennt. Unlesbare Zahlen werden Feldfehler. */
export function artikelformularZuEingabe(f: ArtikelFormular, form: Form | undefined, gesperrt: boolean, version: number): { eingabe: ArtikelEingabe; fehler: ArtikelFeldfehler } {
  const fehler: ArtikelFeldfehler = {}
  const felder = new Set(form?.felder.map((m) => m.feld) ?? MASSFELDER)
  const mass = (feld: Massfeldname): number | null => {
    if (!felder.has(feld)) return null
    const n = zahl(f[feld])
    if (n === undefined) fehler[feld] = zahlmeldung(f[feld], 'Maß in mm als Zahl eingeben, z. B. 20 oder 60,3.')
    return n ?? null
  }
  const dichte = zahl(f.dichteGcm3)
  if (dichte === undefined) fehler.dichteGcm3 = zahlmeldung(f.dichteGcm3, 'Dichte als Zahl eingeben, z. B. 0,95.')
  const endstaerke = zahl(f.endstaerke)
  if (endstaerke === undefined) fehler.endstaerke = zahlmeldung(f.endstaerke, 'Endstärke in mm als Zahl eingeben, z. B. 23.')
  const toleranz = zahl(f.dickentoleranzMm)
  if (toleranz === undefined) fehler.dickentoleranzMm = zahlmeldung(f.dickentoleranzMm, 'Dickentoleranz in mm als Zahl eingeben, z. B. 0,3.')
  const stueckgewicht = zahl(f.stueckgewichtKg)
  if (stueckgewicht === undefined) fehler.stueckgewichtKg = zahlmeldung(f.stueckgewichtKg, 'Stückgewicht in kg als Zahl eingeben, z. B. 0,35.')
  const einheiten: BrueckeEingabe[] = []
  f.einheiten.forEach((b, i) => {
    if (!b.einheit && !b.zaehler.trim() && !b.nenner.trim()) return
    const z = zahl(b.zaehler)
    const n = zahl(b.nenner)
    if (z === undefined || n === undefined || z === null || n === null) {
      fehler[`einheiten[${i}]`] = zahlmeldung(b.zaehler, zahlmeldung(b.nenner, UMRECHNUNG_UNLESBAR))
      return
    }
    einheiten.push({ einheit: b.einheit, zaehler: z, nenner: n })
  })
  return {
    eingabe: {
      vorlage: leer(f.vorlage), oberflaeche: leer(f.oberflaeche), ausgangsartikel: leer(f.ausgangsartikel), endstaerke: endstaerke ?? null, stueckgewichtKg: stueckgewicht ?? null,
      dickentoleranzMm: toleranz ?? null, kantenausfuehrung: leer(f.kantenausfuehrung), hersteller: leer(f.hersteller), herstellerTeilenummer: leer(f.herstellerTeilenummer),
      zustand: leer(f.zustand), ausfuehrung: leer(f.ausfuehrung), beschichtung: leer(f.beschichtung), farbton: leer(f.farbton), glanzgrad: leer(f.glanzgrad), norm: leer(f.norm),
      kunde: leer(f.kunde), partner: f.partner, kundenSachnummer: leer(f.kundenSachnummer), ersetztDurch: leer(f.ersetztDurch),
      bezeichnung: f.bezeichnung.trim(), art: leer(f.art), werkstoff: leer(f.werkstoff), form: leer(f.form),
      mass1: mass('mass1'), mass2: mass('mass2'), mass3: mass('mass3'), laenge: mass('laenge'), breite: mass('breite'), dichteGcm3: dichte ?? null,
      farbe: leer(f.farbe), sorte: leer(f.sorte), rezyklat: leer(f.rezyklat), chargenpflichtig: f.chargenpflicht === '' ? null : f.chargenpflicht === 'ja',
      basiseinheit: leer(f.basiseinheit), lagereinheit: leer(f.lagereinheit), einkaufseinheit: leer(f.einkaufseinheit), verkaufseinheit: leer(f.verkaufseinheit),
      einheiten, gesperrt, version,
      zeichnungsteil: f.zeichnungsteil, zeichnungsnummer: leer(f.zeichnungsnummer), zeichnungsindex: leer(f.zeichnungsindex),
    },
    fehler,
  }
}

export const OBERFLAECHE: Readonly<Record<string, string>> = { Gehobelt: 'gehobelt', Pressblank: 'pressblank (ungehobelt)' }
export const GLANZGRAD: Readonly<Record<string, string>> = { Matt: 'matt', Seidenmatt: 'seidenmatt', Seidenglaenzend: 'seidenglänzend', Glaenzend: 'glänzend', Hochglaenzend: 'hochglänzend' }
export const KANTENAUSFUEHRUNG: Readonly<Record<string, string>> = { Saegerau: 'sägerau', Gefast: 'gefast', Gehobelt: 'gehobelt' }
export const ARTIKELSTATUS: Readonly<Record<Artikelstatus, string>> = { Vorartikel: 'Vorartikel', Freigegeben: 'freigegeben', Archiviert: 'archiviert' }

/** Einheiten zur Auswahl: feste zuerst (nach Dimension), dann eigene Zähleinheiten (gesperrte nur, wenn schon gewählt). */
export function einheitenauswahl(stamm: ArtikelStamm | null, gewaehlt: readonly string[] = []): { kennung: string; text: string }[] {
  if (!stamm) return gewaehlt.filter(Boolean).map((k) => ({ kennung: k, text: k }))
  return [
    ...stamm.einheiten.feste.map((e) => ({ kennung: e.kennung, text: `${e.anzeige} (${dimensionText(e.dimension)})` })),
    ...stamm.einheiten.eigene.filter((e) => !e.gesperrt || gewaehlt.includes(e.kennung)).map((e) => ({ kennung: e.kennung, text: `${e.kennung} · ${e.bezeichnung}` })),
  ]
}

/** Anzeige einer Einheit (M2 → m², eigene bleiben Kennung). */
export function anzeigeEinheit(stamm: ArtikelStamm | null, kennung: string): string {
  return stamm?.einheiten.feste.find((e) => e.kennung === kennung)?.anzeige ?? kennung
}

/** Zeile der Umrechnungstabelle in Worten: „1 Stk = 70,9125 kg“. */
export function brueckeText(z: Pick<Umrechnungszeile, 'anzeige' | 'einsInBasis'>, basis: string): string {
  return `1 ${z.anzeige} = ${mengeText(z.einsInBasis, 6)} ${basis}`
}

/**
 * Umrechnung für die Artikelliste, immer für eine Lagereinheit: „1 Stk = 70,9125 kg“. Lagert der Artikel in der
 * Basis (Stückteil mit kg), steht die erste weitere Einheit dahinter: „1 Stk = 0,0324 kg“ statt „1 kg = 30,864198 Stk“.
 */
export function listenbruecke(a: Pick<Artikel, 'einheiten' | 'lagereinheit'>, basis: string): string {
  const lager = a.einheiten.find((e) => e.einheit === a.lagereinheit)
  if (lager) return brueckeText(lager, basis)
  const z = a.einheiten[0]
  return z ? `1 ${basis} = ${mengeText(z.basisInEinheit, 6)} ${z.anzeige}` : '–'
}

/** Index für Liste und Kopf: „B“, mit älteren freigegebenen „B (+1 freigegeben)“; ohne Zeichnung leer. */
export function indexText(a: Pick<Artikel, 'zeichnungsindex' | 'weitereFreigegebene'>): string {
  if (!a.zeichnungsindex) return ''
  return a.weitereFreigegebene > 0 ? `${a.zeichnungsindex} (+${a.weitereFreigegebene} freigegeben)` : a.zeichnungsindex
}

export const INDEXSTATUS: Readonly<Record<Indexstatus, string>> = { InArbeit: 'in Arbeit', Freigegeben: 'freigegeben', Gesperrt: 'gesperrt' }

/** Preis in Euro mit zwei Stellen (für den Proberechner). */
export const betragText = (n: number) => `${formatNumber(n, 2)}\u00A0€`

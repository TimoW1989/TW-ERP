// Chargen (Kern-Datenmodell Paket B1): Charge anlegen/ändern/anzeigen (MSC1–MSC3), Verwendungsnachweis (MB56),
// Zeugnisse und Rezyklatprüfung. Typen, Aufrufe und reine Formularfunktionen; Masse und Rezyklatanteil rechnet der Server.

import { anfrage, type Aenderung } from './api'
import { parseNumber, zahlmeldung } from './format'
import { listenUrl, type Listenseite } from './listenseite'
import { mengeText, zahlText } from './material'

const C = '/api/material/chargen'
const get = <T,>(url: string, signal?: AbortSignal) => anfrage<T>('GET', url, undefined, signal)

export type Chargenstatus = 'Frei' | 'Gesperrt'
export type Bezugsart = 'Einsatz' | 'Teilung'
export interface Stufe { wert: string; text: string; herkunft: string }
export interface Wahl { wert: string; text: string }
export interface Chargenstamm { stufen: Stufe[]; status: Chargenstatus[]; bezugsarten: Bezugsart[]; zeugnisarten: Wahl[] }

export interface ChargeKurz {
  id: string
  nummer: string
  artikel: string
  artikelBezeichnung: string
  artikelRezyklat: string
  artikelIndex: string | null
  stufe: string
  stufeText: string
  herkunft: string
  menge: number
  einheit: string
  einheitAnzeige: string
  masseKg: number
  rezyklatAnteilProzent: number
  status: Chargenstatus
  entstandenAm: string
  schmelze: string | null
  anzahlEltern: number
  anzahlKinder: number
  werkstoff: string | null
  werkstoffBezeichnung: string | null
  lieferantenCharge: string | null
  verwendetKg: number
  /** Entstehung − Verwendung; kein Lagerbestand, negativ = überbucht. */
  nichtVerwendetKg: number
  nichtVerwendeteMenge: number
}
export interface Bezug { charge: ChargeKurz; art: Bezugsart; menge: number; einheit: string; einheitAnzeige: string; masseKg: number; ueberbuchungsgrund: string | null }
export interface Rezyklatzeile { charge: string; stufe: string; masseKg: number; anteilProzent: number; rezyklatKg: number }
export interface Rezyklatweg { art: string; zeilen: Rezyklatzeile[]; summeMasseKg: number; summeRezyklatKg: number; anteilProzent: number; text: string }
export interface Zeugnis {
  id: string
  art: string
  artText: string
  nummer: string
  aussteller: string
  datum: string | null
  dokument: string | null
  chargen: string[]
  version: number
  geaendertAm: string
}
export interface Chargenzeugnis { zeugnis: Zeugnis; charge: string; vonVorfahre: boolean }
export interface Charge {
  id: string
  nummer: string
  artikel: string
  artikelBezeichnung: string
  artikelRezyklat: string
  artikelSorte: string | null
  chargenpflichtig: boolean
  zeichnungsteil: boolean
  artikelIndex: string | null
  stufe: string
  stufeText: string
  herkunft: string
  menge: number
  einheit: string
  einheitAnzeige: string
  laengeMm: number | null
  breiteMm: number | null
  dickeMm: number | null
  masseKg: number
  masseHerkunft: 'Berechnet' | 'Umrechnung' | 'Eingegeben'
  masseRechenweg: string
  rezyklatAnteilProzent: number
  rezyklatEingabe: number | null
  rezyklatweg: Rezyklatweg
  entstandenAm: string
  haltbarBis: string | null
  lieferant: string | null
  lieferantenCharge: string | null
  schmelze: string | null
  status: Chargenstatus
  sperrgrund: string | null
  herkunftsbeleg: string | null
  /** Beleg, der Mengen und Herkunft führt (Fertigungsauftrag); hier bleiben Status und Texte. */
  fuehrung?: string | null
  eltern: Bezug[]
  kinder: Bezug[]
  verwendetKg: number
  nichtVerwendetKg: number
  nichtVerwendeteMenge: number
  /** Hinweise des Servers, z. B. „schwerer als die eingesetzte Menge“. */
  hinweise: string[]
  gesperrteVorfahren: string[]
  zeugnisse: Chargenzeugnis[]
  version: number
  geaendertAm: string
}
export interface BezugEingabe { charge: string; art: Bezugsart; menge: number; einheit: string; masseKg: number | null; ueberbuchungsgrund: string | null }
export interface ChargeEingabe {
  nummer: string | null
  artikel: string
  stufe: string | null
  menge: number
  einheit: string
  artikelIndex: string | null
  laengeMm: number | null
  breiteMm: number | null
  dickeMm: number | null
  masseKg: number | null
  rezyklatAnteilProzent: number | null
  entstandenAm: string | null
  haltbarBis: string | null
  lieferant: string | null
  lieferantenCharge: string | null
  schmelze: string | null
  status: Chargenstatus
  sperrgrund: string | null
  herkunftsbeleg: string | null
  eltern: BezugEingabe[]
  version: number
}
/** Rest einer Eltern-Charge ohne die Bezüge der bearbeiteten Charge. */
export interface ElternRest { charge: string; art: Bezugsart; nichtVerwendetKg: number; nichtVerwendeteMenge: number; einheit: string; einheitAnzeige: string; bezugKg: number | null; ueberbucht: boolean }
export interface ChargeVorschau { fehler: Record<string, string>; masseKg: number | null; einsatzKg: number; eltern: ElternRest[]; hinweise: string[] }
export interface VerwendungKnoten { ebene: number; charge: ChargeKurz; ueber: string; menge: number; einheit: string; einheitAnzeige: string; masseKg: number; pfad: string[] }
export type Richtung = 'rueckwaerts' | 'vorwaerts'
export interface Verwendung { charge: ChargeKurz; richtung: Richtung; knoten: VerwendungKnoten[]; abgeschnitten: boolean; gesperrte: string[]; rezyklatQuellen: string[] }
export interface Rezyklatbefund { zulaessig: boolean; anteilProzent: number; begruendung: string; ursachen: string[] }
export interface ZeugnisEingabe { art: string; nummer: string; aussteller: string; datum: string | null; dokument: string | null; chargen: string[]; version: number }
export interface Chargenfilter { suche?: string; artikel?: string; stufe?: string; status?: string; nummern?: readonly string[]; sortierung?: string; seite?: number; groesse?: number }

export const chargenUrl = (f: Chargenfilter): string => listenUrl(C, { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getChargenstamm = (signal?: AbortSignal) => get<Chargenstamm>(`${C}/stamm`, signal)
export const getChargen = (f: Chargenfilter, signal?: AbortSignal) => get<Listenseite<ChargeKurz>>(chargenUrl(f), signal)
export const getChargenvorschlag = (signal?: AbortSignal) => get<{ nummer: string }>(`${C}/vorschlag`, signal)
export const getCharge = (id: string, signal?: AbortSignal) => get<Charge>(`${C}/${id}`, signal)
/** Charge über die Nummer (null, wenn es sie nicht gibt). */
export async function findCharge(nummer: string, signal?: AbortSignal): Promise<Charge | null> {
  const treffer = (await get<Listenseite<ChargeKurz>>(`${C}?nummer=${encodeURIComponent(nummer.trim())}`, signal)).zeilen[0]
  return treffer ? getCharge(treffer.id, signal) : null
}
export const chargendruckUrl = (id: string, was: 'aufkleber' | 'sperrkarte'): string => `/api/material/chargen/${id}/${was}`
export const getVerwendung = (id: string, richtung: Richtung, signal?: AbortSignal) => get<Verwendung>(`${C}/${id}/verwendung?richtung=${richtung}`, signal)
export const getChargeAenderungen = (id: string, signal?: AbortSignal) => get<Aenderung[]>(`${C}/${id}/aenderungen`, signal)
/** Rechnet wie beim Sichern (Masse, Reste der Eltern, Hinweise), ohne zu sichern. */
export const vorschauCharge = (e: ChargeEingabe, id: string | null, signal?: AbortSignal) =>
  anfrage<ChargeVorschau>('POST', `${C}/vorschau${id ? `?id=${id}` : ''}`, e, signal)
export const createCharge = (e: ChargeEingabe) => anfrage<Charge>('POST', C, e)
export const updateCharge = (id: string, e: ChargeEingabe) => anfrage<Charge>('PUT', `${C}/${id}`, e)
export const deleteCharge = (id: string, version: number) => anfrage<void>('DELETE', `${C}/${id}?version=${version}`)
export const pruefeRezyklat = (charge: string, signal?: AbortSignal) =>
  get<Rezyklatbefund>(`/api/material/rezyklat/pruefung?charge=${encodeURIComponent(charge)}&vorgabe=KeinRezyklat`, signal)
const Z = '/api/material/zeugnisse'
export const createZeugnis = (e: ZeugnisEingabe) => anfrage<Zeugnis>('POST', Z, e)
export const updateZeugnis = (id: string, e: ZeugnisEingabe) => anfrage<Zeugnis>('PUT', `${Z}/${id}`, e)
export const deleteZeugnis = (id: string, version: number) => anfrage<void>('DELETE', `${Z}/${id}?version=${version}`)

// ---------- Anzeige ----------

/** Prozent mit bis zu 2 Nachkommastellen („20 %“, „12,5 %“). */
export const prozentText = (n: number) => `${mengeText(n, 2)}\u00A0%`
/** Masse mit bis zu 3 Nachkommastellen („27,9 kg“, „1.141,825 kg“). */
export const kgText = (n: number) => `${mengeText(n, 3)}\u00A0kg`
/** „29,5 m (291,006 kg)“: Rest einer Charge in ihrer Einheit und in kg; bei Masseeinheiten nur kg. */
export function restText(r: { nichtVerwendetKg: number; nichtVerwendeteMenge: number; einheit: string; einheitAnzeige: string }): string {
  return r.einheit === 'KG' ? kgText(r.nichtVerwendetKg) : `${mengeText(r.nichtVerwendeteMenge)}\u00A0${r.einheitAnzeige} (${kgText(r.nichtVerwendetKg)})`
}
export const statusText = (s: Chargenstatus) => (s === 'Gesperrt' ? 'gesperrt' : 'frei')
export const MASSE_HERKUNFT: Readonly<Record<Charge['masseHerkunft'], string>> = {
  Berechnet: 'aus Maß und Dichte',
  Umrechnung: 'Umrechnung des Artikels',
  Eingegeben: 'eingegeben',
}

// ---------- Formular ----------

export interface BezugFormular { charge: string; art: Bezugsart; menge: string; einheit: string; masseKg: string; grund: string }
export interface ChargeFormular {
  nummer: string
  artikel: string
  stufe: string
  menge: string
  einheit: string
  artikelIndex: string
  laengeMm: string
  breiteMm: string
  dickeMm: string
  masseKg: string
  rezyklatAnteilProzent: string
  entstandenAm: string
  haltbarBis: string
  lieferant: string
  lieferantenCharge: string
  schmelze: string
  status: Chargenstatus
  sperrgrund: string
  herkunftsbeleg: string
  eltern: BezugFormular[]
}
export type ChargeFeldfehler = Partial<Record<string, string>>

const zahl = (n: number | null | undefined) => zahlText(n, 6)

export const leeresChargenformular = (heute: string): ChargeFormular => ({
  nummer: '', artikel: '', stufe: 'Zukauf', menge: '', einheit: '', artikelIndex: '', laengeMm: '', breiteMm: '', dickeMm: '', masseKg: '',
  rezyklatAnteilProzent: '', entstandenAm: heute, haltbarBis: '', lieferant: '', lieferantenCharge: '', schmelze: '', status: 'Frei',
  sperrgrund: '', herkunftsbeleg: '', eltern: [],
})

export const leererBezug = (): BezugFormular => ({ charge: '', art: 'Einsatz', menge: '', einheit: 'KG', masseKg: '', grund: '' })

/** Formular aus einer gespeicherten Charge; Masse nur, wenn sie eingegeben war (sonst rechnet der Server neu). */
export function chargenformularAus(c: Charge): ChargeFormular {
  return {
    nummer: c.nummer, artikel: c.artikel, stufe: c.stufe, menge: zahl(c.menge), einheit: c.einheit, artikelIndex: c.artikelIndex ?? '',
    laengeMm: zahl(c.laengeMm), breiteMm: zahl(c.breiteMm), dickeMm: zahl(c.dickeMm), masseKg: c.masseHerkunft === 'Eingegeben' ? zahl(c.masseKg) : '',
    rezyklatAnteilProzent: zahl(c.rezyklatEingabe), entstandenAm: c.entstandenAm, haltbarBis: c.haltbarBis ?? '', lieferant: c.lieferant ?? '',
    lieferantenCharge: c.lieferantenCharge ?? '', schmelze: c.schmelze ?? '', status: c.status, sperrgrund: c.sperrgrund ?? '',
    herkunftsbeleg: c.herkunftsbeleg ?? '',
    eltern: c.eltern.map((e) => ({ charge: e.charge.nummer, art: e.art, menge: zahl(e.menge), einheit: e.einheit, masseKg: '', grund: e.ueberbuchungsgrund ?? '' })),
  }
}

/** Neue Charge aus einer Eltern-Charge (MSC1 mit Nummer): ein Bezug über den noch nicht verwendeten Rest (leer, wenn nichts übrig ist), Artikel übernommen. */
export function chargenformularAusEltern(e: Charge, heute: string): ChargeFormular {
  const folge: Readonly<Record<string, string>> = { Zukauf: 'Pressung', Mischung: 'Pressung', Pressung: 'Platte', Platte: 'Zuschnitt', Reststueck: 'Mahlgut' }
  const stufe = folge[e.stufe] ?? 'Zuschnitt'
  return {
    ...leeresChargenformular(heute),
    artikel: e.artikel,
    stufe,
    einheit: e.einheit,
    eltern: [{ charge: e.nummer, art: stufe === 'Platte' || stufe === 'Zuschnitt' ? 'Teilung' : 'Einsatz', menge: e.nichtVerwendeteMenge > 0 ? zahl(e.nichtVerwendeteMenge) : '', einheit: e.einheit, masseKg: '', grund: '' }],
  }
}

const text = (s: string) => (s.trim() ? s.trim() : null)

function positiv(fehler: ChargeFeldfehler, feld: string, s: string, pflicht: boolean, bezeichnung: string): number | null {
  if (!s.trim()) {
    if (pflicht) fehler[feld] = `${bezeichnung} fehlt.`
    return null
  }
  const n = parseNumber(s)
  if (!Number.isFinite(n) || !(n > 0)) {
    fehler[feld] = `${bezeichnung}: ${zahlmeldung(s, 'eine Zahl größer als 0 eingeben.')}`
    return null
  }
  return n
}

/** Formular → Eingabe; Pflicht- und Zahlenfehler sofort, alle Fachregeln (Masse, Anteil, Ring) prüft der Server. */
export function chargenformularZuEingabe(f: ChargeFormular, version: number): { eingabe: ChargeEingabe; fehler: ChargeFeldfehler } {
  const fehler: ChargeFeldfehler = {}
  if (!f.artikel.trim()) fehler.artikel = 'Der Artikel fehlt.'
  if (!f.einheit.trim()) fehler.einheit = 'Die Einheit fehlt.'
  const menge = positiv(fehler, 'menge', f.menge, true, 'Die Menge')
  let anteil: number | null = null
  if (f.rezyklatAnteilProzent.trim()) {
    anteil = parseNumber(f.rezyklatAnteilProzent)
    if (!Number.isFinite(anteil) || anteil < 0 || anteil > 100) {
      fehler.rezyklatAnteilProzent = zahlmeldung(f.rezyklatAnteilProzent, 'Der Regeneratanteil liegt zwischen 0 und 100 %.')
      anteil = null
    }
  }
  if (f.status === 'Gesperrt' && !f.sperrgrund.trim()) fehler.sperrgrund = 'Gesperrte Chargen brauchen einen Grund.'
  const eltern: BezugEingabe[] = []
  f.eltern.forEach((b, i) => {
    if (!b.charge.trim() && !b.menge.trim()) return
    if (!b.charge.trim()) fehler[`eltern[${i}].charge`] = 'Die Eltern-Charge fehlt.'
    const m = positiv(fehler, `eltern[${i}].menge`, b.menge, true, 'Die Menge')
    const kg = positiv(fehler, `eltern[${i}].masseKg`, b.masseKg, false, 'Die Masse')
    eltern.push({ charge: b.charge.trim(), art: b.art, menge: m ?? 0, einheit: b.einheit.trim(), masseKg: kg, ueberbuchungsgrund: text(b.grund) })
  })
  return {
    eingabe: {
      nummer: text(f.nummer),
      artikel: f.artikel.trim(),
      stufe: f.stufe || null,
      menge: menge ?? 0,
      einheit: f.einheit.trim(),
      artikelIndex: text(f.artikelIndex),
      laengeMm: positiv(fehler, 'laengeMm', f.laengeMm, false, 'Die Länge'),
      breiteMm: positiv(fehler, 'breiteMm', f.breiteMm, false, 'Die Breite'),
      dickeMm: positiv(fehler, 'dickeMm', f.dickeMm, false, 'Die Dicke'),
      masseKg: positiv(fehler, 'masseKg', f.masseKg, false, 'Die Masse'),
      rezyklatAnteilProzent: anteil,
      entstandenAm: text(f.entstandenAm),
      haltbarBis: text(f.haltbarBis),
      lieferant: text(f.lieferant),
      lieferantenCharge: text(f.lieferantenCharge),
      schmelze: text(f.schmelze),
      status: f.status,
      sperrgrund: f.status === 'Gesperrt' ? text(f.sperrgrund) : null,
      herkunftsbeleg: text(f.herkunftsbeleg),
      eltern,
      version,
    },
    fehler,
  }
}

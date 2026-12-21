// Formularzustand der Kalkulation (KA01/KA02): Texte wie eingegeben, Umwandlung in den Kalkulationsauftrag,
// Arbeitsplatzwahl mit Stammsatz, Übersteuern und Abweichung vom Stamm.
import type { ArbeitsgangAbgleich, ArbeitsplatzAuswahl, Detailauftrag, Detailergebnis, Kalkulationsauftrag, Zuschlagssaetze } from './api'
import { formatNumber, parseNumber } from './format'

export interface AgZeile {
  key: number
  nummer: string
  arbeitsplatz: string
  bezeichnung: string
  tr: string
  te: string
  satz: string
  uebersteuert: boolean
  /** Detailkalkulation; tr/te kommen daraus, bis sie von Hand geändert werden (zeitenUebersteuert). */
  detail: Detailauftrag | null
  zeitenUebersteuert: boolean
}
export interface FlZeile { key: number; bezeichnung: string; preis: string }
export interface ZuschlagsFormular { mgk: string; fl: string; vwgk: string; vtgk: string; gewinn: string; skonto: string }
export interface KalkulationsFormular {
  bezeichnung: string
  losgroesse: string
  mek: string
  materialHinweis: string
  sekf: string
  arbeitsgaenge: AgZeile[]
  fremdleistungen: FlZeile[]
  zuschlaege: ZuschlagsFormular
}
/** Stammdaten je Arbeitsplatznummer: aus der Auswahl (aktive) und dem Abgleich der gespeicherten Kalkulation. */
export interface StammEintrag { bezeichnung: string; satz: number; gesperrt: boolean }
export type Stamm = Readonly<Record<string, StammEintrag>>

let naechsterKey = 1
const key = () => naechsterKey++

const zahl = (n: number, stellen = 2) => formatNumber(n, stellen)
/** Zahl für ein Eingabefeld: ohne unnötige Nachkommastellen („15“, „0,62“). */
export const feldwert = (n: number | undefined) => (n === undefined ? '' : zahl(n, 4).replace(/,?0+$/, ''))

export const STANDARD_ZUSCHLAEGE: ZuschlagsFormular = { mgk: '8', fl: '10', vwgk: '9', vtgk: '6', gewinn: '12', skonto: '2' }

export function leereAgZeile(nummer = '0010'): AgZeile {
  return { key: key(), nummer, arbeitsplatz: '', bezeichnung: '', tr: '0', te: '', satz: '', uebersteuert: false, detail: null, zeitenUebersteuert: false }
}

export function leereFlZeile(): FlZeile {
  return { key: key(), bezeichnung: '', preis: '' }
}

export function leeresKalkulationsFormular(): KalkulationsFormular {
  return { bezeichnung: '', losgroesse: '', mek: '', materialHinweis: '', sekf: '0', arbeitsgaenge: [leereAgZeile()], fremdleistungen: [], zuschlaege: { ...STANDARD_ZUSCHLAEGE } }
}

/** Nächste AG-Nummer im Zehnerschritt: 0010, 0020, … */
export function naechsteAgNummer(zeilen: readonly AgZeile[]): string {
  const max = zeilen.reduce((m, z) => Math.max(m, Number.parseInt(z.nummer, 10) || 0), 0)
  return String(Math.floor(max / 10) * 10 + 10).padStart(4, '0')
}

/** Ohne kalkulation.details.sehen fehlen Sätze, Zuschläge und Kosten im Auftrag: Felder bleiben dann leer (nur Anzeige). */
export function formularAusAuftrag(a: Kalkulationsauftrag): KalkulationsFormular {
  const z: Partial<Zuschlagssaetze> = a.zuschlaege ?? {}
  return {
    bezeichnung: a.bezeichnung,
    losgroesse: String(a.losgroesse),
    mek: feldwert(a.materialeinzelkostenJeStueck),
    materialHinweis: a.materialHinweis ?? '',
    sekf: feldwert(a.sondereinzelkostenFertigungJeLos),
    arbeitsgaenge: a.arbeitsgaenge.map((g) => ({
      key: key(),
      nummer: g.nummer,
      arbeitsplatz: g.arbeitsplatz ?? '',
      bezeichnung: g.bezeichnung,
      tr: feldwert(g.ruestzeitMin),
      te: feldwert(g.stueckzeitMin),
      satz: feldwert(g.stundensatzEuro),
      uebersteuert: g.satzUebersteuert ?? false,
      detail: g.detail ?? null,
      zeitenUebersteuert: g.detail ? (g.zeitenUebersteuert ?? false) : false,
    })),
    fremdleistungen: a.fremdleistungen.map((f) => ({ key: key(), bezeichnung: f.bezeichnung, preis: feldwert(f.preisJeStueck) })),
    zuschlaege: {
      mgk: feldwert(z.materialgemeinkostenProzent),
      fl: feldwert(z.fremdleistungszuschlagProzent),
      vwgk: feldwert(z.verwaltungsgemeinkostenProzent),
      vtgk: feldwert(z.vertriebsgemeinkostenProzent),
      gewinn: feldwert(z.gewinnProzent),
      skonto: feldwert(z.skontoProzent),
    },
  }
}

/** Stamm aus der Auswahl (aktive Arbeitsplätze) und dem Abgleich (auch gesperrte, die die Kalkulation schon nutzt). */
export function stammAus(auswahl: readonly ArbeitsplatzAuswahl[], abgleich: readonly ArbeitsgangAbgleich[] = []): Stamm {
  const s: Record<string, StammEintrag> = {}
  for (const a of abgleich) {
    if (a.bekannt && a.stammsatzEuro != null) s[a.arbeitsplatz] = { bezeichnung: a.bezeichnung ?? '', satz: a.stammsatzEuro, gesperrt: a.gesperrt }
  }
  for (const a of auswahl) s[a.nummer] = { bezeichnung: a.bezeichnung, satz: a.stundensatzEuro ?? 0, gesperrt: a.gesperrt }
  return s
}

/**
 * Arbeitsplatz in der Zeile setzen. Bekannt und nicht gesperrt: Satz aus dem Stamm (nicht übersteuert), Bezeichnung
 * vorbelegt, wenn sie leer ist oder noch die des vorigen Arbeitsplatzes war.
 */
export function waehleArbeitsplatz(zeile: AgZeile, eingabe: string, stamm: Stamm): AgZeile {
  const nummer = eingabe.trim()
  const neu = stamm[nummer]
  const vorher = stamm[zeile.arbeitsplatz.trim()]
  if (!neu || neu.gesperrt) return { ...zeile, arbeitsplatz: eingabe }
  const bezeichnungVorbelegen = !zeile.bezeichnung.trim() || zeile.bezeichnung === vorher?.bezeichnung
  return { ...zeile, arbeitsplatz: nummer, bezeichnung: bezeichnungVorbelegen ? neu.bezeichnung : zeile.bezeichnung, satz: feldwert(neu.satz), uebersteuert: false }
}

/** Satz von Hand: übersteuert, sobald er vom Stammsatz des gewählten Arbeitsplatzes abweicht. */
export function setzeSatz(zeile: AgZeile, text: string, stamm: Stamm): AgZeile {
  const s = stamm[zeile.arbeitsplatz.trim()]
  const wert = parseNumber(text)
  return { ...zeile, satz: text, uebersteuert: s !== undefined && !Number.isNaN(wert) && wert !== s.satz }
}

export type AgHinweis =
  | { art: 'keiner' }
  | { art: 'unbekannt' }
  | { art: 'gesperrt' }
  | { art: 'uebersteuert'; stammsatz: number }
  | { art: 'abweichung'; stammsatz: number }

/** Hinweis je Zeile: Stammsatz geändert (nicht übersteuert, Satz ≠ Stamm), übersteuert, gesperrt oder unbekannt. */
export function agHinweis(zeile: AgZeile, stamm: Stamm): AgHinweis {
  const nummer = zeile.arbeitsplatz.trim()
  if (!nummer) return { art: 'keiner' }
  const s = stamm[nummer]
  if (!s) return { art: 'unbekannt' }
  if (s.gesperrt) return { art: 'gesperrt' }
  if (zeile.uebersteuert) return { art: 'uebersteuert', stammsatz: s.satz }
  const wert = parseNumber(zeile.satz)
  return !Number.isNaN(wert) && wert !== s.satz ? { art: 'abweichung', stammsatz: s.satz } : { art: 'keiner' }
}

/** Stammsatz übernehmen (eine Zeile oder alle mit Abweichung). */
export function uebernimmStammsatz(zeile: AgZeile, stamm: Stamm): AgZeile {
  const s = stamm[zeile.arbeitsplatz.trim()]
  return s ? { ...zeile, satz: feldwert(s.satz), uebersteuert: false } : zeile
}

/** tr oder te von Hand: mit Detail gilt die Zeit danach als übersteuert. */
export function setzeZeit(zeile: AgZeile, feld: 'tr' | 'te', text: string): AgZeile {
  return { ...zeile, [feld]: text, zeitenUebersteuert: zeile.detail !== null || zeile.zeitenUebersteuert }
}

/** Detail übernehmen: tr/te aus dem Ergebnis, nicht mehr übersteuert. */
export function uebernimmDetail(zeile: AgZeile, detail: Detailauftrag, ergebnis: Detailergebnis): AgZeile {
  return { ...zeile, detail, tr: feldwert(ergebnis.trMin), te: feldwert(ergebnis.teMin), zeitenUebersteuert: false }
}

export type Feldfehler = Record<string, string>

/** Formular → Kalkulationsauftrag. Fehlerschlüssel: Feldname bzw. „ag-<key>-<feld>“ / „fl-<key>-<feld>“. */
export function formularZuAuftrag(f: KalkulationsFormular): { auftrag: Kalkulationsauftrag | null; fehler: Feldfehler } {
  const fehler: Feldfehler = {}
  const num = (schluessel: string, text: string, name: string, leerErlaubt = false): number => {
    if (!text.trim()) {
      if (leerErlaubt) return 0
      fehler[schluessel] = `${name} fehlt.`
      return 0
    }
    const n = parseNumber(text)
    if (Number.isNaN(n)) fehler[schluessel] = `${name}: keine Zahl.`
    return n
  }

  if (!f.bezeichnung.trim()) fehler.bezeichnung = 'Bezeichnung fehlt.'
  const los = num('losgroesse', f.losgroesse, 'Losgröße')
  if (!fehler.losgroesse && !Number.isInteger(los)) fehler.losgroesse = 'Losgröße muss eine ganze Zahl sein.'
  const mek = num('mek', f.mek, 'Materialeinzelkosten', true)
  const sekf = num('sekf', f.sekf, 'Sondereinzelkosten', true)

  const arbeitsgaenge = f.arbeitsgaenge.map((z) => {
    if (!z.nummer.trim()) fehler[`ag-${z.key}-nummer`] = 'AG-Nummer fehlt.'
    if (!z.bezeichnung.trim()) fehler[`ag-${z.key}-bezeichnung`] = `Arbeitsgang ${z.nummer}: Bezeichnung fehlt.`
    return {
      nummer: z.nummer.trim(),
      bezeichnung: z.bezeichnung.trim(),
      ruestzeitMin: num(`ag-${z.key}-tr`, z.tr, `Arbeitsgang ${z.nummer}: Rüstzeit`, true),
      stueckzeitMin: num(`ag-${z.key}-te`, z.te, `Arbeitsgang ${z.nummer}: Stückzeit`),
      stundensatzEuro: num(`ag-${z.key}-satz`, z.satz, `Arbeitsgang ${z.nummer}: Satz`),
      arbeitsplatz: z.arbeitsplatz.trim() || null,
      satzUebersteuert: z.arbeitsplatz.trim() ? z.uebersteuert : false,
      ...(z.detail ? { detail: z.detail, zeitenUebersteuert: z.zeitenUebersteuert } : {}),
    }
  })
  const fremdleistungen = f.fremdleistungen.map((z) => {
    if (!z.bezeichnung.trim()) fehler[`fl-${z.key}-bezeichnung`] = 'Fremdleistung: Bezeichnung fehlt.'
    return { bezeichnung: z.bezeichnung.trim(), preisJeStueck: num(`fl-${z.key}-preis`, z.preis, `Fremdleistung ${z.bezeichnung}: Preis`) }
  })
  const zf = f.zuschlaege
  const zuschlaege = {
    materialgemeinkostenProzent: num('mgk', zf.mgk, 'MGK', true),
    fremdleistungszuschlagProzent: num('fl', zf.fl, 'Zuschlag Fremdleistung', true),
    verwaltungsgemeinkostenProzent: num('vwgk', zf.vwgk, 'VwGK', true),
    vertriebsgemeinkostenProzent: num('vtgk', zf.vtgk, 'VtGK', true),
    gewinnProzent: num('gewinn', zf.gewinn, 'Gewinn', true),
    skontoProzent: num('skonto', zf.skonto, 'Skonto', true),
  }

  if (Object.keys(fehler).length > 0) return { auftrag: null, fehler }
  return {
    auftrag: {
      bezeichnung: f.bezeichnung.trim(),
      losgroesse: los,
      materialeinzelkostenJeStueck: mek,
      materialHinweis: f.materialHinweis.trim() || null,
      arbeitsgaenge,
      sondereinzelkostenFertigungJeLos: sekf,
      fremdleistungen,
      zuschlaege,
    },
    fehler,
  }
}

/** Staffel-Eingabe „50 200 500“ oder „50; 200; 500“ → aufsteigende, eindeutige ganze Zahlen > 0 (höchstens 10). */
export function parseStaffel(text: string): number[] {
  const zahlen = text.split(/[\s;,]+/).map((t) => Number(t.replace(/\./g, ''))).filter((n) => Number.isInteger(n) && n > 0)
  return [...new Set(zahlen)].sort((a, b) => a - b).slice(0, 10)
}

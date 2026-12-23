// Verkaufspreise (VK11–VK13, VK33): Typen, Aufrufe und reine Formularfunktionen. Welcher Preis gilt, entscheidet nur der Server.
import { anfrage, type Aenderung } from './api'
import { isoDate } from './datum'
import { feldwert, formatNumber, parseNumber, preiswert } from './format'
import { listenUrl, type Listenseite } from './listenseite'
import type { Artikel } from './material'

const L = '/api/preise/listen'
const get = <T,>(url: string, signal?: AbortSignal) => anfrage<T>('GET', url, undefined, signal)

export type Listenstand = 'Entwurf' | 'Kuenftig' | 'Gueltig' | 'Abgelaufen' | 'Abgeloest' | 'Zurueckgezogen'
export const STAND: Readonly<Record<Listenstand, { text: string; tone: 'neutral' | 'information' | 'positive' | 'warning' | 'negative' }>> = {
  Entwurf: { text: 'Entwurf', tone: 'information' },
  Kuenftig: { text: 'gilt ab später', tone: 'information' },
  Gueltig: { text: 'gültig', tone: 'positive' },
  Abgelaufen: { text: 'abgelaufen', tone: 'warning' },
  Abgeloest: { text: 'abgelöst', tone: 'neutral' },
  Zurueckgezogen: { text: 'zurückgezogen', tone: 'negative' },
}

export type Preisbasis = 'KG' | 'M2' | 'M' | 'STK'
export const PREISBASIS: Readonly<Record<Preisbasis, string>> = { KG: 'kg', M2: 'm²', M: 'm', STK: 'Stk' }
export const BASISWAHL = (Object.keys(PREISBASIS) as Preisbasis[]).map((b) => ({ wert: b, text: PREISBASIS[b] }))

export type Ablaufverhalten = 'Standardpreis' | 'Weitergelten' | 'KeinPreis'
export const ABLAUF_TEXT: Readonly<Record<Ablaufverhalten, string>> = { Standardpreis: 'Standardpreis mit Warnung', Weitergelten: 'alter Preis gilt mit Warnung weiter', KeinPreis: 'kein Preis' }
export interface Preiseinstellung { abgelaufenesKundenblatt: Ablaufverhalten; freigabeDurchAndere: boolean; basisvorgabe: Preisbasis; version: number }

export interface Staffelstufe { abMenge: number; preis: number }
export interface Preiszeile {
  id: string
  nr: number
  artikel: string | null
  index: string | null
  artikelBezeichnung: string | null
  werkstoff: string | null
  sorte: string | null
  form: string | null
  farbe: string | null
  oberflaeche: string | null
  dickeVon: number | null
  dickeBis: number | null
  basis: Preisbasis
  preismenge: number
  staffel: Staffelstufe[]
  bemerkung: string | null
}
export interface PreislisteZeile {
  id: string
  nummer: string
  versionsnummer: number
  bezeichnung: string
  kunde: string | null
  kundenname: string | null
  waehrung: string
  gueltigAb: string
  gueltigBis: string | null
  stand: Listenstand
  zeilen: number
  geaendertAm: string
}
export interface Listenversion { versionsnummer: number; stand: Listenstand; gueltigAb: string; gueltigBis: string | null; freigegebenVon: string | null; freigegebenAm: string | null; rueckzugsgrund: string | null }
export interface Preisliste extends Omit<PreislisteZeile, 'zeilen'> {
  bemerkung: string | null
  erstelltVon: string
  freigegebenVon: string | null
  freigegebenAm: string | null
  rueckzugsgrund: string | null
  zeilen: Preiszeile[]
  versionen: Listenversion[]
  /** Andere freigegebene Listen gleicher Geltung im selben Zeitraum. */
  ueberschneidungen: string[]
  /** Die Einstellung verlangt eine zweite Person, und der Benutzer hat diese Version selbst bearbeitet. */
  freigabeDurchAndere: boolean
  version: number
}

export type Preishinweisart = 'KundenblattAbgelaufen' | 'StaffelGuenstiger' | 'StandardGuenstiger' | 'Waehrung' | 'Rundung' | 'KundeErsetzt'
export interface Preisherkunft { quelle: string; liste: string; version: number; zeile: number; text: string }
export interface Preisangabe { betrag: number; ungerundet: number; preismenge: number; einheit: string; waehrung: string; positionswert: number; gewichtKg: number | null; herkunft: Preisherkunft }
export interface Preisergebnis {
  preis: Preisangabe | null
  keinPreis: string | null
  hinweise: { art: Preishinweisart; text: string; warnung: boolean }[]
  rechenweg: { bezeichnung: string; rechnung: string; ergebnis: string }[]
}
export interface Preisfrage { artikel: string; index: string | null; kunde: string | null; menge: number; einheit: string; stichtag: string; preismenge: number | null }

export interface Preislistenfilter { suche?: string; stand?: string; standard?: string; kunde?: string; nummern?: readonly string[]; sortierung?: string; seite?: number }
export const preislistenUrl = (f: Preislistenfilter): string => listenUrl(L, { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getPreislisten = (f: Preislistenfilter, signal?: AbortSignal) => get<Listenseite<PreislisteZeile>>(preislistenUrl(f), signal)
export const getPreisliste = (nummer: string, version?: number, signal?: AbortSignal) => get<Preisliste>(listenUrl(`${L}/nummer/${encodeURIComponent(nummer)}`, { version }), signal)
export const createPreisliste = (e: PreislisteEingabe) => anfrage<Preisliste>('POST', L, e)
export const updatePreisliste = (id: string, e: PreislisteEingabe) => anfrage<Preisliste>('PUT', `${L}/${id}`, e)
export const deletePreisliste = (l: Preisliste) => anfrage<void>('DELETE', `${L}/${l.id}?version=${l.version}`)
export const neueVersion = (l: Preisliste) => anfrage<Preisliste>('POST', `${L}/${l.id}/version`, { version: l.version })
export const gibFrei = (l: Preisliste) => anfrage<Preisliste>('POST', `${L}/${l.id}/freigeben`, { version: l.version })
export const zieheZurueck = (l: Preisliste, grund: string) => anfrage<Preisliste>('POST', `${L}/${l.id}/zurueckziehen`, { version: l.version, grund })
export const getPreislisteAenderungen = (id: string, signal?: AbortSignal) => get<Aenderung[]>(`${L}/${id}/aenderungen`, signal)
export const fragePreis = (f: Preisfrage, signal?: AbortSignal) => anfrage<Preisergebnis>('POST', '/api/preise/auskunft', f, signal)
export const getPreiseinstellung = (signal?: AbortSignal) => get<Preiseinstellung>('/api/preise/einstellung', signal)
export const updatePreiseinstellung = (e: Preiseinstellung) => anfrage<Preiseinstellung>('PUT', '/api/preise/einstellung', e)

// ---------- Anzeige ----------

const NBSP = '\u00A0'
const zeichen = (waehrung: string) => (waehrung === 'EUR' ? '€' : waehrung)
/** Preis mit mindestens zwei Nachkommastellen: „6,80 €“, „0,0125 €“. */
export const geldText = (betrag: number, waehrung: string): string => `${preiswert(betrag)}${NBSP}${zeichen(waehrung)}`
/** „kg“, bei anderer Preismenge „100 Stk“. */
export const jeText = (preismenge: number, einheit: string): string => `${preismenge === 1 ? '' : `${feldwert(preismenge)}${NBSP}`}${PREISBASIS[einheit as Preisbasis] ?? einheit}`
export const dickeText = (von: number | null, bis: number | null): string =>
  von === null && bis === null ? 'alle Dicken' : von === null ? `bis ${feldwert(bis)}${NBSP}mm` : bis === null ? `ab ${feldwert(von)}${NBSP}mm` : von === bis ? `${feldwert(von)}${NBSP}mm` : `${feldwert(von)}–${feldwert(bis)}${NBSP}mm`

/** Einheiten, in denen sich der Artikel verkaufen lässt; die übliche zuerst. */
export const einheitenZu = (a: Pick<Artikel, 'verkaufseinheit' | 'lagereinheit' | 'basiseinheit' | 'einheiten'>): string[] => [...new Set([a.verkaufseinheit ?? a.lagereinheit, a.lagereinheit, a.basiseinheit, ...a.einheiten.map((e) => e.einheit)])]

/** Staffel im Änderungsprotokoll (JSON) als „6,80; ab 100: 6,20“; null, wenn der Wert anders aufgebaut ist. */
export function staffelAusJson(json: string): string | null {
  try {
    const stufen = JSON.parse(json) as unknown
    if (!Array.isArray(stufen) || !stufen.every((s): s is Staffelstufe => typeof s === 'object' && s !== null && 'abMenge' in s && 'preis' in s && typeof s.abMenge === 'number' && typeof s.preis === 'number')) return null
    return stufen.map((s, i) => (i === 0 ? preiswert(s.preis) : `ab ${feldwert(s.abMenge)}: ${preiswert(s.preis)}`)).join('; ')
  } catch {
    return null
  }
}

// ---------- Formular ----------

export interface StufeFormular { key: number; ab: string; preis: string }
export interface ZeileFormular {
  key: number
  id: string | null
  art: 'artikel' | 'gruppe'
  artikel: string
  index: string
  artikelBezeichnung: string
  werkstoff: string
  sorte: string
  form: string
  farbe: string
  oberflaeche: string
  dickeVon: string
  dickeBis: string
  basis: Preisbasis
  preismenge: string
  staffel: StufeFormular[]
  bemerkung: string
}
export interface PreislisteFormular { bezeichnung: string; kunde: string; waehrung: string; gueltigAb: string; gueltigBis: string; bemerkung: string; zeilen: ZeileFormular[] }

export interface ZeileEingabe {
  id: string | null
  artikel: string | null
  index: string | null
  werkstoff: string | null
  sorte: string | null
  form: string | null
  farbe: string | null
  oberflaeche: string | null
  dickeVon: number | null
  dickeBis: number | null
  basis: Preisbasis
  preismenge: number
  staffel: Staffelstufe[]
  bemerkung: string | null
}
export interface PreislisteEingabe { bezeichnung: string; kunde: string | null; waehrung: string | null; gueltigAb: string | null; gueltigBis: string | null; bemerkung: string | null; zeilen: ZeileEingabe[]; version: number }
export type Feldfehler = Partial<Record<string, string>>

export const STUFEN_MAX = 10
let naechster = 1
export const neueStufe = (ab = '', preis = ''): StufeFormular => ({ key: naechster++, ab, preis })

/** Neue Zeile; eine Preisgruppe übernimmt Werkstoff, Sorte und Form der vorigen, weil meist nur die Dicke wechselt. */
export function neueZeile(art: ZeileFormular['art'], basis: Preisbasis, vorige?: ZeileFormular): ZeileFormular {
  const wie = art === 'gruppe' && vorige?.art === 'gruppe' ? vorige : undefined
  return {
    key: naechster++, id: null, art, artikel: '', index: '', artikelBezeichnung: '', werkstoff: wie?.werkstoff ?? '', sorte: wie?.sorte ?? '', form: wie?.form ?? 'Platte', farbe: '', oberflaeche: '',
    dickeVon: '', dickeBis: '', basis: wie?.basis ?? (art === 'artikel' ? 'STK' : basis), preismenge: '1', staffel: [neueStufe('0'), ...(wie?.staffel.slice(1).map((s) => neueStufe(s.ab)) ?? [])], bemerkung: '',
  }
}

export const leereListe = (heute = new Date()): PreislisteFormular => ({ bezeichnung: `Preisliste ${heute.getFullYear()}`, kunde: '', waehrung: '', gueltigAb: isoDate(heute), gueltigBis: '', bemerkung: '', zeilen: [] })

export const formularAus = (l: Preisliste): PreislisteFormular => ({
  bezeichnung: l.bezeichnung, kunde: l.kunde ?? '', waehrung: l.waehrung, gueltigAb: l.gueltigAb, gueltigBis: l.gueltigBis ?? '', bemerkung: l.bemerkung ?? '',
  zeilen: l.zeilen.map((z) => ({
    key: naechster++, id: z.id, art: z.artikel === null ? 'gruppe' : 'artikel', artikel: z.artikel ?? '', index: z.index ?? '', artikelBezeichnung: z.artikelBezeichnung ?? '', werkstoff: z.werkstoff ?? '', sorte: z.sorte ?? '', form: z.form ?? '',
    farbe: z.farbe ?? '', oberflaeche: z.oberflaeche ?? '', dickeVon: feldwert(z.dickeVon), dickeBis: feldwert(z.dickeBis), basis: z.basis, preismenge: feldwert(z.preismenge),
    staffel: z.staffel.map((s) => neueStufe(feldwert(s.abMenge), preiswert(s.preis))), bemerkung: z.bemerkung ?? '',
  })),
})

const text = (t: string) => t.trim() || null
/** Unberührte Zeile (nur Vorbelegung): zählt beim Sichern nicht. */
export const istLeer = (z: ZeileFormular): boolean => z.id === null && [z.artikel, z.index, z.dickeVon, z.dickeBis, z.farbe, z.oberflaeche, z.bemerkung, ...z.staffel.map((s) => s.preis)].every((t) => !t.trim())

/**
 * Eingabe für den Server. Hier fällt nur auf, was keine Zahl ist; alles Fachliche prüft der Server. `zeilennummern` ordnet die gesendeten Zeilen
 * denen des Formulars zu (leere fehlen), siehe `fehlerImFormular`.
 */
export function formularZuEingabe(f: PreislisteFormular, version: number): { eingabe: PreislisteEingabe; fehler: Feldfehler; zeilennummern: number[] } {
  const fehler: Feldfehler = {}
  const zahl = (wert: string, feld: string): number | null => {
    if (!wert.trim()) return null
    const n = parseNumber(wert)
    if (Number.isNaN(n)) fehler[feld] = `„${wert.trim()}“ ist keine Zahl.`
    return Number.isNaN(n) ? null : n
  }
  const zeilennummern = f.zeilen.flatMap((z, i) => (istLeer(z) ? [] : [i]))
  const zeilen = zeilennummern.map((i): ZeileEingabe => {
    const z = f.zeilen[i] as ZeileFormular
    const p = `zeilen[${i}]`
    const gruppe = z.art === 'gruppe'
    const staffel = z.staffel.flatMap((s, n): Staffelstufe[] => {
      if (n > 0 && !s.ab.trim() && !s.preis.trim()) return []
      const abMenge = n === 0 ? 0 : zahl(s.ab, `${p}.staffel`)
      const preis = zahl(s.preis, `${p}.staffel`)
      if (abMenge !== null && preis !== null) return [{ abMenge, preis }]
      fehler[`${p}.staffel`] ??= n === 0 ? 'Der Preis fehlt.' : 'Zu jeder Stufe gehören Menge und Preis.'
      return []
    })
    return {
      id: z.id, artikel: gruppe ? null : text(z.artikel), index: gruppe ? null : text(z.index), werkstoff: gruppe ? text(z.werkstoff) : null, sorte: gruppe ? text(z.sorte) : null, form: gruppe ? text(z.form) : null,
      farbe: gruppe ? text(z.farbe) : null, oberflaeche: gruppe ? text(z.oberflaeche) : null, dickeVon: gruppe ? zahl(z.dickeVon, `${p}.dickeVon`) : null, dickeBis: gruppe ? zahl(z.dickeBis, `${p}.dickeBis`) : null,
      basis: z.basis, preismenge: zahl(z.preismenge, `${p}.preismenge`) ?? 1, staffel, bemerkung: text(z.bemerkung),
    }
  })
  return {
    eingabe: { bezeichnung: f.bezeichnung.trim(), kunde: text(f.kunde), waehrung: text(f.waehrung), gueltigAb: text(f.gueltigAb), gueltigBis: text(f.gueltigBis), bemerkung: text(f.bemerkung), zeilen, version },
    fehler, zeilennummern,
  }
}

/** Feldfehler des Servers (`zeilen[0].staffel`) auf die Zeilen des Formulars übertragen. */
export const fehlerImFormular = (fields: Readonly<Record<string, string>>, zeilennummern: readonly number[]): Feldfehler =>
  Object.fromEntries(Object.entries(fields).map(([k, v]) => [k.replace(/^zeilen\[(\d+)\]/, (_, i: string) => `zeilen[${zeilennummern[Number(i)] ?? i}]`), v]))

/** Fehlertexte für die Meldung oben: mit Zeilennummer, höchstens drei. */
export function fehlerzusammenfassung(fehler: Feldfehler): string {
  const alle = Object.entries(fehler).flatMap(([k, v]) => (v ? [`${/^zeilen\[(\d+)\]/.exec(k) ? `Zeile ${formatNumber(Number(/\d+/.exec(k)?.[0]) + 1, 0)}: ` : ''}${v}`] : []))
  return alle.length > 3 ? `${alle.slice(0, 3).join(' ')} Und ${alle.length - 3} weitere.` : alle.join(' ')
}

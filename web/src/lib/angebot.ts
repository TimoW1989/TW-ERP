// Angebote (VA21–VA23): Typen, Aufrufe und reine Formularfunktionen. Preise, Nachlass und Summe rechnet nur der Server; die Seite schickt den
// Stand des Formulars an „rechnen“ und zeigt die Antwort. So kann keine zweite Rechnung abweichen.
import { anfrage, type Aenderung } from './api'
import { feldwert, formatNumber, parseNumber, preiswert, zahlmeldung } from './format'
import { listenUrl, type Listenseite } from './listenseite'

const A = '/api/angebot/angebote'
const get = <T,>(url: string, signal?: AbortSignal) => anfrage<T>('GET', url, undefined, signal)

export type Angebotsstatus = 'Entwurf' | 'Freigegeben' | 'Versendet' | 'Abgeloest' | 'Verworfen'
export const ANGEBOTSSTATUS: Readonly<Record<Angebotsstatus, { text: string; tone: 'neutral' | 'information' | 'positive' | 'warning' | 'negative' }>> = {
  Entwurf: { text: 'Entwurf', tone: 'information' },
  Freigegeben: { text: 'ausgegeben', tone: 'positive' },
  Versendet: { text: 'versendet', tone: 'positive' },
  Abgeloest: { text: 'abgelöst', tone: 'neutral' },
  Verworfen: { text: 'verworfen', tone: 'neutral' },
}
export type Positionsart = 'Kalkulation' | 'Einmalkosten' | 'Frei' | 'Text'
export type Versandweg = 'EMail' | 'Post' | 'Portal' | 'Persoenlich'
export const VERSANDWEG: Readonly<Record<Versandweg, string>> = { EMail: 'E-Mail', Post: 'Post', Portal: 'Portal des Kunden', Persoenlich: 'persönlich' }

export interface AngebotZeile {
  id: string
  nummer: string
  versionsnummer: number
  kunde: string
  partner: string | null
  anfrage: number | null
  kundenreferenz: string | null
  status: Angebotsstatus
  angebotsdatum: string
  gueltigBis: string
  netto: number | null
  angebotswert: number
  waehrung: string
  betreuer: string | null
  geaendertAm: string
}
export interface Mengenzeile {
  id: string
  menge: number
  einheit: string
  einheitText: string
  preiseinheit: number
  /** Kalkulierter Preis je Preiseinheit; null ohne Kalkulation zu dieser Menge. */
  ausgangspreis: number | null
  nachlass: number | null
  preis: number | null
  stueckpreis: number | null
  wert: number | null
  /** In %, positiv = Nachlass. */
  abweichung: number | null
  hinweis: string | null
}
export interface Angebotsposition {
  id: string
  nummer: number
  art: Positionsart
  anfrageposition: number | null
  artikel: string | null
  index: string | null
  zeichnungsnummer: string | null
  kundenSachnummer: string | null
  bezeichnung: string
  text: string | null
  lieferzeitAt: number | null
  kalkulation: number | null
  kalkulationsversion: number | null
  preisgrund: string | null
  mengen: Mengenzeile[]
  neuer: { version: number; text: string } | null
  hinweise: string[]
  /** Angaben laut Anfrage oder von Hand; leer gilt der Artikel. */
  werkstoff: string | null
  oberflaeche: string | null
  gewichtKg: number | null
  bezeichnungEn: string | null
  /** Der Kunde stellt Material bei; die Lieferzeit zählt dann ab dessen Eingang. */
  beistellung: boolean
  eigentum: Werkzeugeigentum | null
  /** Einmalkosten: Id der Position, für die sie anfallen. */
  bezug: string | null
  /** Zeilen unter der Bezeichnung, wie sie im Beleg stehen, ohne den eigenen Text. */
  belegzeilen: string[]
  abweichungen: Angabenabweichung[]
}
export type Werkzeugeigentum = 'Kunde' | 'Lieferant'
export const EIGENTUM: Readonly<Record<Werkzeugeigentum, string>> = { Kunde: 'gehört dem Kunden', Lieferant: 'bleibt bei uns' }
/** Angabe an der Position, die vom Artikel abweicht; das Leeren des Felds übernimmt den Artikel. */
export interface Angabenabweichung { feld: 'werkstoff' | 'oberflaeche' | 'gewichtKg'; angebot: string; stamm: string }
export type Belegsprache = 'de' | 'en'
export interface Angebotshinweis { art: 'Fehlt' | 'Warnung' | 'Information'; text: string; anfrageposition: number | null; sprungziel?: string | null }
export interface Angebotsversion {
  id: string
  versionsnummer: number
  status: Angebotsstatus
  angebotsdatum: string
  netto: number | null
  angebotswert: number
  ausgegebenVon: string | null
  ausgegebenAm: string | null
  versendetAm: string | null
  aenderungsgrund: string | null
}
export interface Angebot {
  id: string
  nummer: string
  versionsnummer: number
  status: Angebotsstatus
  partner: string | null
  kunde: string
  anfrage: number | null
  kundenreferenz: string | null
  betreuer: string | null
  angebotsdatum: string
  gueltigBis: string
  sprache: Belegsprache
  anfragedatum: string | null
  betreuerTelefon: string | null
  betreuerEMail: string | null
  waehrung: string
  anschrift: string
  /** Fehlt ohne partner.ansprechpartner.sehen. */
  ansprechpartner?: string | null
  ansprechpartnerEMail?: string | null
  /** Fehlt ohne partner.konditionen.sehen. */
  zahlungsbedingung?: string | null
  lieferbedingung?: string | null
  kopftext: string | null
  kopftextEigen: boolean
  fusstext: string | null
  fusstextEigen: boolean
  positionen: Angebotsposition[]
  summe: { netto: number | null; staffel: boolean; angebotswert: number; steuer: number | null; endbetrag: number | null }
  steuersatz: number | null
  abweichung: { nachlaesse: number; groesste: number | null; aufschlaege: number; ohneKalkulation: number }
  freigabe: { gruende: string[]; sperrt: boolean }
  hinweise: Angebotshinweis[]
  beleg: { dokument: string; version: number; pruefsumme: string | null; demobeleg: boolean } | null
  belegfaehig: boolean
  ausgegebenVon: string | null
  ausgegebenAm: string | null
  versandweg: Versandweg | null
  versandempfaenger?: string | null
  versendetVon: string | null
  versendetAm: string | null
  aenderungsgrund: string | null
  verwerfungsgrund: string | null
  versionen: Angebotsversion[]
  erstelltVon: string
  geaendertAm: string
  version: number
}
export interface Angebotsstamm { einheiten: { wert: string; text: string; nachkommastellen: number }[]; preiseinheiten: number[] }

export interface Angebotsfilter { suche?: string; status?: string; anfrage?: number; sortierung?: string; seite?: number; groesse?: number; nummern?: readonly string[] }
export const angeboteUrl = (f: Angebotsfilter): string => listenUrl(A, { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getAngebote = (f: Angebotsfilter, signal?: AbortSignal) => get<Listenseite<AngebotZeile>>(angeboteUrl(f), signal)
export const getAngebotsstamm = (signal?: AbortSignal) => get<Angebotsstamm>('/api/angebot/stamm', signal)
export const getAngebot = (nummer: string, version?: number, signal?: AbortSignal) => get<Angebot>(`${A}/nummer/${encodeURIComponent(nummer)}${version ? `?version=${version}` : ''}`, signal)
export const createAngebot = (anfragenummer: number, trotzdem = false) => anfrage<Angebot>('POST', A, { anfrage: anfragenummer, trotzdem })

type Satz = Pick<Angebot, 'id' | 'version'>
const aktion = (a: Satz, name: string, mehr: object = {}) => anfrage<Angebot>('POST', `${A}/${a.id}/${name}`, { version: a.version, ...mehr })
export const updateAngebot = (a: Satz, e: AngebotEingabe) => anfrage<Angebot>('PUT', `${A}/${a.id}`, e)
export const rechne = (a: Satz, e: AngebotEingabe, signal?: AbortSignal) => anfrage<Angebot>('POST', `${A}/${a.id}/rechnen`, e, signal)
export const holeKundendaten = (a: Satz) => aktion(a, 'kundendaten')
export const holeAnfrageposition = (a: Satz, position: number) => aktion(a, 'anfrageposition', { position })
export const holeNeueKalkulation = (a: Satz, position: string) => aktion(a, `positionen/${position}/neue-kalkulation`)
export const neueAngebotsversion = (a: Satz, grund: string) => aktion(a, 'version', { grund })
export const verwirfAngebot = (a: Satz, grund: string) => aktion(a, 'verwerfen', { grund })
export const gibAus = (a: Satz) => aktion(a, 'ausgeben')
export const meldeVersand = (a: Satz, weg: Versandweg, empfaenger: string) => aktion(a, 'versendet', { weg, empfaenger })
export const vorschauUrl = (a: Satz) => `${A}/${a.id}/vorschau?stand=${a.version}`
export const getAngebotAenderungen = (id: string, signal?: AbortSignal) => get<Aenderung[]>(`${A}/${id}/aenderungen`, signal)
export const angebotsbezug = (nummer: string) => ({ modul: 'angebot', objektart: 'Angebot', schluessel: nummer })

// ---------- Anzeige ----------

const NBSP = '\u00A0'
export const angebotskennung = (a: Pick<Angebot, 'nummer' | 'versionsnummer'>) => `${a.nummer}/${a.versionsnummer}`
/** „3,1 % Nachlass“, „2 % Aufschlag“; ohne Abweichung leer. */
export function abweichungText(prozent: number | null): string {
  if (prozent === null || prozent === 0) return ''
  return `${formatNumber(Math.abs(prozent), 2).replace(/,?0+$/, '')}${NBSP}% ${prozent > 0 ? 'Nachlass' : 'Aufschlag'}`
}
export function abweichungen(a: Pick<Angebot, 'abweichung'>): string {
  const { nachlaesse, groesste, aufschlaege, ohneKalkulation } = a.abweichung
  const zeilen = (n: number) => (n === 1 ? '1 Zeile' : `${n} Zeilen`)
  return [
    nachlaesse > 0 ? `${zeilen(nachlaesse)} mit Nachlass, größter ${abweichungText(groesste).replace(' Nachlass', '')}` : null,
    aufschlaege > 0 ? `${zeilen(aufschlaege)} mit Aufschlag` : null,
    ohneKalkulation > 0 ? `${zeilen(ohneKalkulation)} mit Preis ohne Kalkulation` : null,
  ].filter(Boolean).join('; ')
}

// ---------- Formular ----------

export interface ZeileFormular {
  key: number
  id: string | null
  menge: string
  einheit: string
  /** Leer = der Server schlägt vor. */
  preiseinheit: string
  nachlass: string
  /** Preis von Hand; null = der gerechnete. */
  preis: string | null
}
export interface PositionFormular {
  key: number
  id: string | null
  art: Positionsart
  nummer: number | null
  bezeichnung: string
  zeichnungsnummer: string
  index: string
  kundenSachnummer: string
  text: string
  lieferzeitAt: string
  preisgrund: string
  werkstoff: string
  oberflaeche: string
  gewichtKg: string
  bezeichnungEn: string
  beistellung: boolean
  eigentum: Werkzeugeigentum | ''
  mengen: ZeileFormular[]
}
export interface AngebotFormular {
  sprache: Belegsprache
  anfragedatum: string
  kundenreferenz: string
  angebotsdatum: string
  gueltigBis: string
  anschrift: string
  ansprechpartner: string
  ansprechpartnerEMail: string
  zahlungsbedingung: string
  lieferbedingung: string
  /** null = Vorgabetext des Textbausteins. */
  kopftext: string | null
  fusstext: string | null
  positionen: PositionFormular[]
}
export interface AngebotEingabe {
  version: number
  sprache: Belegsprache
  anfragedatum: string | null
  kundenreferenz: string | null
  angebotsdatum: string | null
  gueltigBis: string | null
  anschrift: string
  ansprechpartner: string | null
  ansprechpartnerEMail: string | null
  zahlungsbedingung: string | null
  lieferbedingung: string | null
  kopftext: string | null
  fusstext: string | null
  positionen: {
    id: string | null
    art: Positionsart
    nummer: number | null
    bezeichnung: string
    zeichnungsnummer: string | null
    index: string | null
    kundenSachnummer: string | null
    text: string | null
    lieferzeitAt: number | null
    preisgrund: string | null
    werkstoff: string | null
    oberflaeche: string | null
    gewichtKg: number | null
    mengen: { id: string | null; menge: number | null; einheit: string; preiseinheit: number | null; preis: number | null; nachlass: number | null }[]
  }[]
}
export type Feldfehler = Partial<Record<string, string>>

export const MENGENZEILEN_MAX = 10
let naechster = 1
export const neueMenge = (einheit = 'STK', menge = ''): ZeileFormular => ({ key: naechster++, id: null, menge, einheit, preiseinheit: '', nachlass: '', preis: null })
export const neuePosition = (art: 'Frei' | 'Text'): PositionFormular => ({
  key: naechster++, id: null, art, nummer: null, bezeichnung: '', zeichnungsnummer: '', index: '', kundenSachnummer: '', text: '', lieferzeitAt: '', preisgrund: '', werkstoff: '', oberflaeche: '', gewichtKg: '', bezeichnungEn: '', beistellung: false, eigentum: '', mengen: art === 'Frei' ? [neueMenge('STK', '1')] : [],
})

/**
 * Andere Preiseinheit für die ganze Position. Ein getippter Preis bleibt derselbe je Stück (5,35 je 1 → 53,50 je 10); `alt` ist die Preiseinheit,
 * zu der er gehört.
 */
export function mitPreiseinheit(p: PositionFormular, neu: string, alt: (z: ZeileFormular) => number): PositionFormular {
  return {
    ...p, mengen: p.mengen.map((z) => {
      const preis = parseNumber(z.preis ?? '')
      return { ...z, preiseinheit: neu, preis: z.preis === null || Number.isNaN(preis) ? z.preis : preiswert(Math.round((Math.round(preis * 100) * Number(neu)) / alt(z)) / 100) }
    }),
  }
}

/** Von Hand ist ein Preis, der weder der kalkulierte ist noch aus einem Nachlass folgt. */
const vonHand = (z: Mengenzeile) => z.nachlass === null && z.preis !== null && z.preis !== z.ausgangspreis

export const formularAus = (a: Angebot): AngebotFormular => ({
  sprache: a.sprache, anfragedatum: a.anfragedatum ?? '',
  kundenreferenz: a.kundenreferenz ?? '', angebotsdatum: a.angebotsdatum, gueltigBis: a.gueltigBis, anschrift: a.anschrift, ansprechpartner: a.ansprechpartner ?? '', ansprechpartnerEMail: a.ansprechpartnerEMail ?? '',
  zahlungsbedingung: a.zahlungsbedingung ?? '', lieferbedingung: a.lieferbedingung ?? '', kopftext: a.kopftextEigen ? (a.kopftext ?? '') : null, fusstext: a.fusstextEigen ? (a.fusstext ?? '') : null,
  positionen: a.positionen.map((p) => ({
    key: naechster++, id: p.id, art: p.art, nummer: p.nummer, bezeichnung: p.bezeichnung, zeichnungsnummer: p.zeichnungsnummer ?? '', index: p.index ?? '', kundenSachnummer: p.kundenSachnummer ?? '', text: p.text ?? '',
    lieferzeitAt: feldwert(p.lieferzeitAt), preisgrund: p.preisgrund ?? '', werkstoff: p.werkstoff ?? '', oberflaeche: p.oberflaeche ?? '', gewichtKg: feldwert(p.gewichtKg),
    bezeichnungEn: p.bezeichnungEn ?? '', beistellung: p.beistellung, eigentum: p.eigentum ?? '',
    mengen: p.mengen.map((z) => ({ key: naechster++, id: z.id, menge: feldwert(z.menge), einheit: z.einheit, preiseinheit: String(z.preiseinheit), nachlass: feldwert(z.nachlass), preis: vonHand(z) ? preiswert(z.preis) : null })),
  })),
})

const text = (t: string) => t.trim() || null
const unberuehrt = (p: PositionFormular) => p.id === null && [p.bezeichnung, p.zeichnungsnummer, p.index, p.kundenSachnummer, p.text, p.lieferzeitAt, p.preisgrund, p.werkstoff, p.oberflaeche, p.gewichtKg, p.bezeichnungEn, ...p.mengen.map((z) => z.preis ?? '')].every((t) => !t.trim())

/** Eingabe für den Server; hier fällt nur auf, was keine Zahl ist. `plaetze` ordnet die gesendeten Positionen denen des Formulars zu (unberührte neue fehlen). */
export function formularZuEingabe(f: AngebotFormular, version: number): { eingabe: AngebotEingabe; fehler: Feldfehler; plaetze: number[] } {
  const fehler: Feldfehler = {}
  const zahl = (wert: string | null, feld: string): number | null => {
    if (!wert?.trim()) return null
    const n = parseNumber(wert)
    if (Number.isNaN(n)) fehler[feld] = zahlmeldung(wert, `„${wert.trim()}“ ist keine Zahl.`)
    return Number.isNaN(n) ? null : n
  }
  const plaetze = f.positionen.flatMap((p, i) => (unberuehrt(p) ? [] : [i]))
  const positionen = plaetze.map((i) => {
    const p = f.positionen[i] as PositionFormular
    const o = `positionen[${i}]`
    return {
      id: p.id, art: p.art, nummer: p.nummer, bezeichnung: p.bezeichnung.trim(), zeichnungsnummer: text(p.zeichnungsnummer), index: text(p.index), kundenSachnummer: text(p.kundenSachnummer), text: text(p.text),
      lieferzeitAt: zahl(p.lieferzeitAt, `${o}.lieferzeitAt`), preisgrund: text(p.preisgrund), werkstoff: text(p.werkstoff), oberflaeche: text(p.oberflaeche), gewichtKg: zahl(p.gewichtKg, `${o}.gewichtKg`),
      bezeichnungEn: text(p.bezeichnungEn), beistellung: p.beistellung, eigentum: p.eigentum || null,
      mengen: p.mengen.map((z, j) => ({
        id: z.id, menge: zahl(z.menge, `${o}.mengen[${j}].menge`), einheit: z.einheit, preiseinheit: z.preiseinheit ? Number(z.preiseinheit) : null,
        preis: zahl(z.preis, `${o}.mengen[${j}].preis`), nachlass: zahl(z.nachlass, `${o}.mengen[${j}].nachlass`),
      })),
    }
  })
  return {
    eingabe: {
      version, sprache: f.sprache, anfragedatum: text(f.anfragedatum), kundenreferenz: text(f.kundenreferenz), angebotsdatum: text(f.angebotsdatum), gueltigBis: text(f.gueltigBis), anschrift: f.anschrift, ansprechpartner: text(f.ansprechpartner), ansprechpartnerEMail: text(f.ansprechpartnerEMail),
      zahlungsbedingung: text(f.zahlungsbedingung), lieferbedingung: text(f.lieferbedingung), kopftext: f.kopftext, fusstext: f.fusstext, positionen,
    },
    fehler, plaetze,
  }
}

/** Feldfehler des Servers auf die Positionen des Formulars übertragen. */
export const fehlerImFormular = (fields: Readonly<Record<string, string>>, plaetze: readonly number[]): Feldfehler =>
  Object.fromEntries(Object.entries(fields).map(([k, v]) => [k.replace(/^positionen\[(\d+)\]/, (_, i: string) => `positionen[${plaetze[Number(i)] ?? i}]`), v]))

/** Fehlertexte für die Meldung oben, höchstens drei; die Position steht mit ihrer Nummer im Angebot dabei. */
export function fehlerzusammenfassung(fehler: Feldfehler, positionen: readonly PositionFormular[]): string {
  const alle = Object.entries(fehler).flatMap(([k, v]) => {
    if (!v) return []
    const i = /^positionen\[(\d+)\]/.exec(k)?.[1]
    const p = i === undefined ? undefined : positionen[Number(i)]
    return [p ? `Position ${p.nummer ?? (p.bezeichnung.trim() || 'neu')}: ${v}` : v]
  })
  return alle.length > 3 ? `${alle.slice(0, 3).join(' ')} Und ${alle.length - 3} weitere.` : alle.join(' ')
}

/**
 * Gerechnete Zeile zu einer Zeile des Formulars. Gesicherte Positionen kennt die Antwort mit ihrer Id, neue stehen darin an der Stelle, an der sie
 * geschickt wurden (`gesendet`); die Menge ist je Position eindeutig. Ohne Treffer null: lieber kein Preis als der einer anderen Zeile.
 */
export function gerechneteZeile(antwort: Angebot, gesendet: readonly number[], position: PositionFormular, menge: string): Mengenzeile | null {
  const p = position.id ? antwort.positionen.find((x) => x.id === position.id) : gesendet.includes(position.key) ? antwort.positionen[gesendet.indexOf(position.key)] : undefined
  const wert = parseNumber(menge)
  return p?.mengen.find((m) => m.menge === wert) ?? null
}

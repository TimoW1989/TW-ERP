// Anfrage aus Mail, Anschreiben oder eingefügtem Text: Gelesen und bewertet wird am Server. Hier steht, was davon in ein Feld kommt, was nur angeboten wird
// und wie es mit Zeichnungen und schon Getipptem zusammengeht. Getipptes überschreibt nichts davon.
import { anfrage as sende } from './api'
import { dateischluessel, mengenAus, type Kopfformular, type Position, type Zeilenfeld } from './anfragen'
import { formatDate } from './datum'
import { teilzeilen, type Teilzeile } from './teile'
import { belege, type Ausleseergebnis, type Feldlage, type Zeichnungsdatei, type Zeilenlage } from './zeichnungen'

type Stufe = 'Sicher' | 'Wahrscheinlich' | 'Unsicher'
/** `quelle`: „Mail, Zeile 5“; `zitat`: die Zeile, aus der der Wert stammt. */
export interface Textwert { wert: string; stufe: Stufe; quelle: string; zitat: string; hinweis: string | null }
export interface Textposition { felder: Partial<Record<Zeilenfeld, Textwert[]>> }
export interface Kundenvorschlag { name: string; partner: string | null; stufe: Stufe; quelle: string }
export interface Mailanhang { nummer: number; dateiname: string; groesse: number; eingebettet: boolean; hindernis: string | null }
export interface Textantwort {
  stand: Ausleseergebnis['stand']
  meldung: string | null
  kunden: Kundenvorschlag[]
  kopf: Partial<Record<'kundenreferenz' | 'eingang' | 'angebotsfrist' | 'wunschtermin' | 'mengen' | 'ansprechpartner' | 'firma', Textwert[]>>
  positionen: Textposition[]
  anhaenge: Mailanhang[]
  hinweise: string[]
}

const TEXT = '/api/kalkulation/anfragen/text'
export const liesText = (text: string, signal?: AbortSignal) => sende<Textantwort>('POST', TEXT, { text }, signal)
export const liesSchriftstueck = (v: { id: string; version: number }, dateiname: string, signal?: AbortSignal) =>
  sende<Textantwort>('POST', TEXT, { dokument: { dokument: v.id, version: v.version }, dateiname }, signal)

export const istMail = (name: string): boolean => /\.(eml|msg)$/i.test(name)

const ANREDE = /^\s*(sehr geehrte|guten (tag|morgen)|hallo|moin|hi\b|dear\b|hello\b|good (morning|afternoon)|(mit )?(freundlichen|besten|viele|beste) gr(ü|ue)(ß|ss)e|(best |kind )?regards|betreff\s*:|subject\s*:|von\s*:|from\s*:)/im
/** Eingefügter Text ist eine Nachricht, keine Teileliste: Anrede, Gruß oder Mailkopf, oder ganze Sätze ohne Spalten. */
export function istNachricht(text: string): boolean {
  if (ANREDE.test(text)) return true
  const zeilen = text.split(/\r?\n/).filter((z) => z.trim())
  return !/[\t;]/.test(text) && zeilen.some((z) => z.trim().split(/\s+/).length > 6)
}

// ---------- Kopf ----------

export type Kopffeld = 'kunde' | 'kundenreferenz' | 'eingang' | 'angebotsfrist' | 'wunschtermin' | 'ansprechpartner' | 'staffel'
export interface Kopflage extends Feldlage {
  /** Partnernummer je Kundenname. */
  partner?: Readonly<Record<string, string | null>>
}
export type Kopflagen = Partial<Record<Kopffeld, Kopflage>>

const DATUM: readonly Kopffeld[] = ['eingang', 'angebotsfrist', 'wunschtermin']
/** Wert, wie er im Formular steht. */
function formwert(feld: Kopffeld, wert: string): string {
  if (feld === 'staffel') return mengenAus(wert)?.join(' ') ?? ''
  const m = DATUM.includes(feld) ? /^(\d{2})\.(\d{2})\.(\d{4})$/.exec(wert) : null
  return m ? `${m[3]}-${m[2]}-${m[1]}` : DATUM.includes(feld) ? '' : wert
}
/** Wert, wie ihn ein Mensch liest. */
export const anzeigewert = (feld: Kopffeld, wert: string): string => (DATUM.includes(feld) ? formatDate(wert) : feld === 'staffel' ? wert.replaceAll(' ', ' / ') : wert)

const fund = (w: Textwert): string => `${w.quelle}: „${w.zitat}“`
const mitHinweis = (w: Textwert): string => [w.hinweis, fund(w)].filter(Boolean).join(' ')

function lageAusWerten(werte: readonly Textwert[]): Feldlage {
  const [bester] = werte
  const vorbelegt = bester && bester.stufe !== 'Unsicher' ? bester : null
  return {
    wert: vorbelegt?.wert ?? null, pruefen: vorbelegt && vorbelegt.stufe !== 'Sicher' ? mitHinweis(vorbelegt) : null,
    angebote: werte.filter((w) => w !== vorbelegt).map((w) => ({ wert: w.wert, hinweis: mitHinweis(w), fundstelle: null, datei: '' })),
    fundstelle: null, datei: null, quelle: vorbelegt ? fund(vorbelegt) : null,
  }
}

/**
 * Was die Nachricht zum Kopf sagt. Leere Felder werden gefüllt, sicher oder mit „bitte prüfen“; in ausgefüllten steht Abweichendes nur zur Wahl.
 * `frei`: Felder mit einer Vorgabe des Systems (Eingang heute), die niemand eingetragen hat.
 */
export function kopfAusText(a: Textantwort, form: Kopfformular, frei: readonly Kopffeld[] = []): { teil: Partial<Kopfformular>; lagen: Kopflagen } {
  const teil: Partial<Kopfformular> = {}
  const lagen: Kopflagen = {}
  const setze = (feld: Kopffeld, lage: Kopflage) => {
    const steht = frei.includes(feld) ? '' : form[feld].trim()
    if (lage.wert === null && lage.angebote.length === 0) return
    if (!steht && lage.wert !== null) {
      teil[feld] = lage.wert
      if (feld === 'kunde') teil.partner = lage.partner?.[lage.wert] ?? null
    }
    lagen[feld] = lage
  }
  const kunden = a.kunden.map((k): Textwert => ({ wert: k.name, stufe: k.stufe, quelle: '', zitat: '', hinweis: k.quelle }))
  if (kunden.length > 0) {
    const [erster] = a.kunden
    const l = lageAusWerten(kunden)
    setze('kunde', {
      ...l, pruefen: l.wert !== null && erster?.stufe !== 'Sicher' ? erster?.quelle ?? null : null, quelle: l.wert !== null ? erster?.quelle ?? null : null,
      angebote: l.angebote.map((x, i) => ({ ...x, hinweis: a.kunden[l.wert === null ? i : i + 1]?.quelle ?? '' })), partner: Object.fromEntries(a.kunden.map((k) => [k.name, k.partner])),
    })
  }
  for (const [feld, name] of [['kundenreferenz', 'kundenreferenz'], ['eingang', 'eingang'], ['angebotsfrist', 'angebotsfrist'], ['wunschtermin', 'wunschtermin'], ['ansprechpartner', 'ansprechpartner'], ['staffel', 'mengen']] as const) {
    const werte = (a.kopf[name] ?? []).map((w) => ({ ...w, wert: formwert(feld, w.wert) })).filter((w) => w.wert)
    if (werte.length > 0) setze(feld, lageAusWerten(werte))
  }
  return { teil, lagen }
}

// ---------- Teile ----------

const nummer = (z: Teilzeile): string => dateischluessel(z.werte.zeichnungsnummer ?? '')
const name = (text: string | null | undefined): string => (text ?? '').trim().toLowerCase()

/** Zeile, die dasselbe Teil meint: gleiche Nummer (auch mit anderem Index, dann fällt der Widerspruch auf), ohne Nummer der gleiche Name. Nur eindeutig. */
function zeileZu(lage: Zeilenlage, zeilen: readonly Teilzeile[]): Teilzeile | null {
  const eindeutig = (l: readonly Teilzeile[]) => (l.length === 1 ? l[0] ?? null : null)
  const nr = dateischluessel(lage.zeichnungsnummer?.wert ?? '')
  if (nr) {
    const gleiche = zeilen.filter((z) => nummer(z) === nr)
    return eindeutig(gleiche.filter((z) => name(z.werte.index) === name(lage.index?.wert))) ?? eindeutig(gleiche)
  }
  const benennung = name(lage.bezeichnung?.wert)
  return benennung ? eindeutig(zeilen.filter((z) => name(z.werte.bezeichnung) === benennung)) : null
}

/** Gelesene Teile in die Tabelle: zu ihrer Zeile, wenn es sie schon gibt, sonst als neue in der Reihenfolge der Nachricht. */
export function teileAusText(zeilen: readonly Teilzeile[], teile: readonly Textposition[], dateien: readonly Zeichnungsdatei[], positionen: readonly Position[]): Teilzeile[] {
  let stand = [...zeilen]
  // Zwei Zeilen derselben Nachricht sind zwei Teile, auch mit gleicher Nummer und anderem Index.
  const vergeben = new Set<number>()
  for (const t of teile) {
    const text = Object.fromEntries(Object.entries(t.felder).map(([feld, werte]) => [feld, lageAusWerten(werte)])) as Zeilenlage
    const hier = zeileZu(text, stand.filter((z) => !vergeben.has(z.key)))
    if (hier) {
      const eigene = hier.dateien || hier.text ? hier.eigene ?? [] : (Object.keys(hier.werte) as Zeilenfeld[]).filter((f) => hier.werte[f]?.trim())
      stand = stand.map((z) => (z === hier ? belege({ ...z, text, eigene }, dateien, positionen) : z))
      vergeben.add(hier.key)
    } else {
      const [neu] = teilzeilen([{}])
      if (!neu) continue
      stand.push(belege({ ...neu, text, eigene: [] }, dateien, positionen))
      vergeben.add(neu.key)
    }
  }
  return stand
}

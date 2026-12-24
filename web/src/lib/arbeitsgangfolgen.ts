// Arbeitsgangfolgen (KA14) und Ähnlichteile: Arbeitsgänge in eine Kalkulation übernehmen, statt sie einzeln einzugeben.
import { anfrage, type Aenderung, type Kalkulationsauftrag, type Versionsstatus, type Zeitbezug } from './api'
import { parseNumber, zahlmeldung } from './format'
import { feldwert, formularAusAuftrag, istLeereZeile, leereAgZeile, leererFremdarbeitsgang, waehleArbeitsplatz, type AgZeile, type Feldfehler, type Stamm } from './kalkulationFormular'

const G = '/api/kalkulation/arbeitsgangfolgen'

export interface Folgenzeile {
  nummer: string
  bezeichnung: string
  arbeitsplatz: string | null
  ruestzeitMin: number
  stueckzeitMin: number | null
  bedienanteil: number
  zeitbezug: Zeitbezug
  teileJeAufspannung: number | null
  fremdArt: string | null
}
export interface Arbeitsgangfolge { id: string; version: number; bezeichnung: string; verfahren: string | null; zeilen: Folgenzeile[]; hinweise: string[] }
export interface Folgenliste { folgen: Arbeitsgangfolge[]; verfahren: string[] }
export interface Folgenangabe { bezeichnung: string; verfahren: string | null; zeilen: Folgenzeile[] }

export const getFolgen = (signal?: AbortSignal) => anfrage<Folgenliste>('GET', G, undefined, signal)
export const createFolge = (f: Folgenangabe) => anfrage<Arbeitsgangfolge>('POST', G, f)
export const updateFolge = (alt: Pick<Arbeitsgangfolge, 'id' | 'version'>, folge: Folgenangabe) => anfrage<Arbeitsgangfolge>('PUT', `${G}/${alt.id}`, { version: alt.version, folge })
export const deleteFolge = (f: Pick<Arbeitsgangfolge, 'id' | 'version'>) => anfrage<void>('DELETE', `${G}/${f.id}?version=${f.version}`)
export const getFolgenAenderungen = (id: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${G}/${id}/aenderungen`, undefined, signal)

export const VERFAHREN_TEXT: Readonly<Record<string, string>> = {
  drehteil: 'Drehteil', fraesteil: 'Frästeil', blechteil: 'Blechteil', spritzgussteil: 'Spritzgussteil', 'fertigteil-sonstig': 'Sonstiges Fertigteil', montagebaugruppe: 'Montagebaugruppe', schweissbaugruppe: 'Schweißbaugruppe',
}
export const verfahrenText = (v: string | null | undefined): string => (v ? (VERFAHREN_TEXT[v] ?? v) : '')

/** Vorschlag zum Verfahren des Teils: die erste passende Folge; ohne Verfahren keiner. */
export const folgeZu = (folgen: readonly Arbeitsgangfolge[], verfahren: string | null | undefined): Arbeitsgangfolge | null => (verfahren ? (folgen.find((f) => f.verfahren === verfahren) ?? null) : null)

/**
 * Folge → Zeilen der Kalkulation, wie von Hand eingegeben: Sätze und fehlende Bezeichnung kommen aus dem Arbeitsplatzstamm, der Preis einer Fremdleistung danach
 * aus KA12. Die Zeiten sind Schätzungen.
 */
export const zeilenAusFolge = (f: Pick<Arbeitsgangfolge, 'zeilen'>, stamm: Stamm): AgZeile[] => f.zeilen.map((z) => {
  if (z.fremdArt) {
    const fremd = leererFremdarbeitsgang(z.nummer)
    return { ...fremd, bezeichnung: z.bezeichnung, fremd: fremd.fremd ? { ...fremd.fremd, art: z.fremdArt } : null }
  }
  const zeile = { ...leereAgZeile(z.nummer), bezeichnung: z.bezeichnung, tr: feldwert(z.ruestzeitMin), te: feldwert(z.stueckzeitMin), bed: feldwert(z.bedienanteil), zeitbezug: z.zeitbezug, jeAufspannung: feldwert(z.teileJeAufspannung) }
  return z.arbeitsplatz ? waehleArbeitsplatz(zeile, z.arbeitsplatz, stamm) : zeile
})

/** Zeilen → Folge („aus dieser Kalkulation anlegen“, KA14): ohne Sätze, Preise und Detail. Fehler wie im Formular („ag-<key>-<feld>“). */
export function folgeAusZeilen(zeilen: readonly AgZeile[]): { zeilen: Folgenzeile[]; fehler: Feldfehler } {
  const fehler: Feldfehler = {}
  const zahl = (z: AgZeile, feld: string, text: string, was: string, leer: number | null): number | null => {
    if (!text.trim()) return leer
    const n = parseNumber(text)
    if (Number.isNaN(n)) fehler[`ag-${z.key}-${feld}`] = `Arbeitsgang ${z.nummer}: ${zahlmeldung(text, `${was} ist keine Zahl.`)}`
    return n
  }
  const neu = zeilen.filter((z) => !istLeereZeile(z)).map((z): Folgenzeile => {
    if (!z.nummer.trim()) fehler[`ag-${z.key}-nummer`] = 'AG-Nummer fehlt.'
    if (!z.bezeichnung.trim()) fehler[`ag-${z.key}-bezeichnung`] = `Arbeitsgang ${z.nummer}: Bezeichnung fehlt.`
    if (z.fremd && !z.fremd.art) fehler[`ag-${z.key}-art`] = `Arbeitsgang ${z.nummer}: Für die Folge eine Fremdleistung aus KA12 wählen.`
    return {
      nummer: z.nummer.trim(), bezeichnung: z.bezeichnung.trim(), arbeitsplatz: z.fremd ? null : z.arbeitsplatz.trim() || null, ruestzeitMin: z.fremd ? 0 : (zahl(z, 'tr', z.tr, 'Rüstzeit', 0) ?? 0), stueckzeitMin: z.fremd ? null : zahl(z, 'te', z.te, 'Stückzeit', null),
      bedienanteil: zahl(z, 'bed', z.bed, 'Bedienanteil', 1) ?? 1, zeitbezug: z.zeitbezug, teileJeAufspannung: z.zeitbezug === 'JeAufspannung' ? zahl(z, 'jeAufspannung', z.jeAufspannung, 'Teile je Aufspannung', null) : null, fremdArt: z.fremd?.art || null,
    }
  })
  return { zeilen: neu, fehler }
}

// ---------- Ähnlichteile ----------

export interface Aehnlichteil {
  id: string
  nummer: number
  versionsnummer: number
  status: Versionsstatus
  bezeichnung: string
  artikel: string | null
  zeichnungsnummer: string | null
  index: string | null
  kunde: string | null
  arbeitsgaenge: number
  losgroesse: number
  preiseinheit: number
  preisJePreiseinheit: number | null
  stand: string
  alterTage: number
  /** 0 bis 100; daraus folgt die Reihenfolge, jeder Punkt steht als Grund daneben. */
  punkte: number
  gruende: string[]
  /** Position in derselben Anfrage. */
  position: number | null
}
export interface Aehnlichkopie { nummer: number; versionsnummer: number; bezeichnung: string; abweichungen: string[]; auftrag: Kalkulationsauftrag; /** Material: was nicht vom eigenen Teil stammt oder noch fehlt. */ pruefen: string[] }
export interface Aehnlichkeitsanfrage { artikel: string | null; bezeichnung?: string | null; kunde?: string | null; werkstoff?: string | null; gewichtKg?: number | null; anfrageposition?: string | null; /** Geöffnete Kalkulation: kein Ähnlichteil ihrer selbst. */ kalkulation?: number | null }

export const getAehnliche = (e: Aehnlichkeitsanfrage, signal?: AbortSignal) => anfrage<Aehnlichteil[]>('POST', '/api/kalkulation/aehnlich', e, signal)
/** Mit Ziel gehört das Material der Kopie zu diesem Teil: Sein Werkstoff und seine Maße haben Vorrang. */
export const getKopie = (id: string, ziel: { anfrageposition?: string; artikel?: string } = {}) => {
  const q = new URLSearchParams(Object.entries(ziel).filter(([, v]) => v)).toString()
  return anfrage<Aehnlichkopie>('GET', `/api/kalkulation/${id}/kopie${q ? `?${q}` : ''}`)
}

/** Arbeitsgänge eines ähnlichen Teils: Ein Detail kommt zum Anpassen mit (F6), seine Zeit gilt für das andere Teil und zählt hier als geschätzt. */
export const zeilenAusKopie = (k: Aehnlichkopie): AgZeile[] => formularAusAuftrag(k.auftrag).arbeitsgaenge.map((z) => (z.detail ? { ...z, zeitenUebersteuert: true } : z))

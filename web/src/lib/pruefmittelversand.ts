// Ausgabe und Rückgabe (PM21), Sendungen ans Labor und Kosten (PM31): Typen, Aufrufe und reine Funktionen. Ob etwas ausgegeben werden darf und wann es wieder frei ist, entscheidet nur der Server.
import type { BadgeTone } from '../components/StatusBadge'
import { anfrage, type Aenderung } from './api'
import { feldwert, parseNumber, zahlmeldung } from './format'
import { listenUrl, type Listenseite } from './listenseite'
import type { Ausleihzeile, Positionsstand, Pruefmittel, Status, Urteil, Vorgangsstatus, Weg } from './pruefmittel'

const API = '/api/pruefmittel'
const sendung = (nummer: string) => `${API}/sendungen/${encodeURIComponent(nummer)}`

// ---- Ausgabe ----

export interface Ausgabeziele { /** Name des angemeldeten Benutzers. */ ich: string; personen: string[]; arbeitsplaetze: { nummer: string; bezeichnung: string }[] }
export const ausgabenUrl = (f: { suche?: string; verlauf?: boolean; nummern?: readonly string[]; seite?: number }): string => listenUrl(`${API}/ausgaben`, { suche: f.suche, verlauf: f.verlauf || undefined, nummern: f.nummern, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getAusgabeziele = (signal?: AbortSignal) => anfrage<Ausgabeziele>('GET', `${API}/ausgaben/ziele`, undefined, signal)
/** Wer es gerade hat; null = niemand. */
export const getOffeneAusgabe = async (nummer: string): Promise<Ausleihzeile | null> => (await anfrage<Listenseite<Ausleihzeile>>('GET', ausgabenUrl({ nummern: [nummer] }))).zeilen[0] ?? null
export const gibAus = (pruefmittel: string, an: string, arbeitsplatz: string) => anfrage<Ausleihzeile>('POST', `${API}/ausgaben`, { pruefmittel, an: an.trim() || null, arbeitsplatz: arbeitsplatz.trim() || null })
/** Mit der Ausgabe, die gemeint ist: So nimmt niemand zurück, was inzwischen ein anderer bekommen hat. */
export const nimmZurueck = (a: Pick<Ausleihzeile, 'pruefmittel' | 'id'>) => anfrage<Ausleihzeile>('POST', `${API}/ausgaben/${encodeURIComponent(a.pruefmittel)}/rueckgabe`, { ausgabe: a.id })
/** „Demo Werker an Platz 2101“. */
export const werHat = (a: Pick<Ausleihzeile, 'an' | 'arbeitsplatz'>): string => `${a.an}${a.arbeitsplatz ? ` an Platz ${a.arbeitsplatz}` : ''}`

// ---- Sendung ----

export type Sendungsstatus = 'Entwurf' | 'Unterwegs' | 'Erledigt' | 'Storniert'
export const SENDUNGSSTATUS: Readonly<Record<Sendungsstatus, { text: string; tone: BadgeTone }>> = { Entwurf: { text: 'Noch im Haus', tone: 'information' }, Unterwegs: { text: 'Unterwegs', tone: 'warning' }, Erledigt: { text: 'Alles zurück', tone: 'positive' }, Storniert: { text: 'Storniert', tone: 'neutral' } }
export const POSITIONSSTAND: Readonly<Record<Positionsstand, { text: string; tone: BadgeTone }>> = { Vorgesehen: { text: 'Noch im Haus', tone: 'information' }, Unterwegs: { text: 'Unterwegs', tone: 'warning' }, Zurueck: { text: 'Zurück', tone: 'positive' }, NichtZurueck: { text: 'Kommt nicht zurück', tone: 'negative' }, Storniert: { text: 'Storniert', tone: 'neutral' } }

export interface Sendungszeile { nummer: string; labor: string | null; status: Sendungsstatus; versandtag: string | null; ruecktermin: string; ueberfaellig: boolean; anzahl: number; /** Noch unterwegs. */ offen: number; /** Zurück, aber noch nicht bewertet. */ ohneKalibrierung: number; /** Fehlt ohne das Recht. */ kostenEuro?: number | null }
export interface Position {
  pruefmittel: string
  bezeichnung: string
  seriennummer: string | null
  weg: Weg
  justieren: boolean
  stand: Positionsstand
  faelligAm: string | null
  status: Status
  hindernis: string | null
  /** Vor dem Versand zu wissen: noch ausgegeben oder ohne Ersatz am Arbeitsplatz. */
  hinweis: string | null
  zurueckAm: string | null
  zurueckVon: string | null
  kalibrierung: string | null
  kalibrierstatus: Vorgangsstatus | null
  /** So kam es zurück; erst mit dem Abschluss. */
  urteil: Urteil | null
  kostenEuro?: number | null
}
export interface Sendung {
  nummer: string
  version: number
  status: Sendungsstatus
  labor: string | null
  anschrift: string | null
  ruecktermin: string
  ueberfaellig: boolean
  bemerkung: string | null
  versandtag: string | null
  versendetVon: string | null
  stornogrund: string | null
  storniertVon: string | null
  erstelltVon: string
  kostenEuro?: number | null
  positionen: Position[]
}
export interface Laborvorschlag { /** Leer = am Prüfmittel ist keines eingetragen. */ labor: string; nummern: string[] }

export const sendungenUrl = (f: { suche?: string; alle?: boolean; sortierung?: string; seite?: number }): string => listenUrl(`${API}/sendungen`, { suche: f.suche, alle: f.alle || undefined, sortierung: f.sortierung, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getVorschlag = (signal?: AbortSignal) => anfrage<Laborvorschlag[]>('GET', `${API}/sendungen/vorschlag`, undefined, signal)
export const legeSendungAn = (e: { labor?: string; nummern?: readonly string[] }) => anfrage<Sendung>('POST', `${API}/sendungen`, e)
export const getSendung = (nummer: string, signal?: AbortSignal) => anfrage<Sendung>('GET', sendung(nummer), undefined, signal)
export const getSendungsaenderungen = (nummer: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${sendung(nummer)}/aenderungen`, undefined, signal)
export const aendereSendung = (nummer: string, version: number, f: Sendungsform) => anfrage<Sendung>('PUT', sendung(nummer), { version, labor: f.labor.trim() || null, anschrift: f.anschrift.trim() || null, ruecktermin: f.ruecktermin || null, bemerkung: f.bemerkung.trim() || null, positionen: f.positionen })
export const versende = (s: Pick<Sendung, 'nummer' | 'version'>) => anfrage<Sendung>('POST', `${sendung(s.nummer)}/versenden`, { version: s.version })
/** Mit `pruefmittel` nur dieses, sonst alles, was noch unterwegs ist. */
export const storniereSendung = (s: Pick<Sendung, 'nummer' | 'version'>, grund?: string, pruefmittel?: string) => anfrage<Sendung>('POST', `${sendung(s.nummer)}/storno`, { version: s.version, grund, pruefmittel })
export const bucheRuecklauf = (pruefmittel: string) => anfrage<{ sendung: string; /** Jemand anderes war schneller. */ schonZurueck: boolean; pruefmittel: Pruefmittel }>('POST', `${API}/sendungen/ruecklauf`, { pruefmittel })
export const sichereKosten = (s: Pick<Sendung, 'nummer' | 'version'>, k: { kostenEuro: number } | { positionen: { pruefmittel: string; kostenEuro: number | null }[] }) => anfrage<Sendung>('PUT', `${sendung(s.nummer)}/kosten`, { version: s.version, ...k })
export const begleitscheinUrl = (nummer: string): string => `${sendung(nummer)}/begleitschein.pdf`

export interface Sendungsform { labor: string; anschrift: string; ruecktermin: string; bemerkung: string; positionen: readonly { pruefmittel: string; weg: Weg; justieren: boolean }[] }
export const LEERE_SENDUNG: Sendungsform = { labor: '', anschrift: '', ruecktermin: '', bemerkung: '', positionen: [] }
export const sendungAus = (s: Sendung): Sendungsform => ({ labor: s.labor ?? '', anschrift: s.anschrift ?? '', ruecktermin: s.ruecktermin, bemerkung: s.bemerkung ?? '', positionen: s.positionen.map(({ pruefmittel, weg, justieren }) => ({ pruefmittel, weg, justieren })) })

/** Darauf wartet noch ein Zeugnis: ohne Kalibrierung zu dieser Sendung und nicht verloren oder storniert. */
export const brauchtZeugnis = (p: Position): boolean => (p.stand === 'Unterwegs' || p.stand === 'Zurueck') && p.kalibrierung === null

// ---- Zeugnisse zuordnen ----

const zeichen = (text: string) => text.toUpperCase().replace(/[^A-Z0-9]/g, '')
/** Kürzer kommt zu leicht zufällig in einem Dateinamen vor. */
const KENNUNG_MIN = 4
/**
 * Prüfmittel, dessen Nummer oder Seriennummer im Dateinamen steht, sonst leer. Nur ein Vorschlag, und nur wenn genau eines passt; steckt eine Kennung in einer anderen (4711 in 47110), gilt die längere.
 */
export function zeugnisvorschlag(dateiname: string, positionen: readonly Pick<Position, 'pruefmittel' | 'seriennummer'>[]): string {
  const name = zeichen(dateiname.replace(/\.[^.]*$/, ''))
  const treffer = positionen.flatMap((p) => [p.pruefmittel, p.seriennummer ?? ''].map(zeichen).filter((k) => k.length >= KENNUNG_MIN && name.includes(k)).map((k) => ({ k, nummer: p.pruefmittel })))
  const nummern = new Set(treffer.filter((t) => !treffer.some((x) => x.k !== t.k && x.k.includes(t.k))).map((t) => t.nummer))
  return nummern.size === 1 ? [...nummern][0] ?? '' : ''
}

// ---- Kosten ----

export interface Kostenzeile { nummer: string; bezeichnung: string; labor: string | null; anschaffungswertEuro?: number | null; kalibrierungen: number; kostenEuro?: number; kosten12MonateEuro?: number }
export interface Kostenseite extends Listenseite<Kostenzeile> { kostenEuro?: number; kosten12MonateEuro?: number }
export const kostenUrl = (f: { suche?: string; sortierung?: string; seite?: number }): string => listenUrl(`${API}/kosten`, { suche: f.suche, sortierung: f.sortierung, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })

/** Getippte Beträge je Prüfmittel; was keine Zahl ist, steht in `fehler`. */
export function kostenZuEingabe(betraege: Readonly<Record<string, string>>): { positionen: { pruefmittel: string; kostenEuro: number | null }[]; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  const positionen = Object.entries(betraege).map(([pruefmittel, text]) => {
    const n = text.trim() ? parseNumber(text) : null
    if (n !== null && Number.isNaN(n)) fehler[pruefmittel] = zahlmeldung(text, `„${text.trim()}“ ist keine Zahl.`)
    return { pruefmittel, kostenEuro: n !== null && Number.isNaN(n) ? null : n }
  })
  return { positionen, fehler }
}
export const kostenAus = (s: Sendung): Record<string, string> => Object.fromEntries(s.positionen.filter((p) => p.stand !== 'Storniert').map((p) => [p.pruefmittel, feldwert(p.kostenEuro)]))

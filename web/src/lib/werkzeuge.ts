// Werkzeuge (WZ01–WZ51, OWZ1): Typen, Aufrufe und reine Funktionen. Bestand, Vorschläge und Rüstbedarf rechnet nur der Server.
import type { BadgeTone } from '../components/StatusBadge'
import type { Auswahltreffer } from '../components/Auswahlliste'
import { ApiError, anfrage, type Aenderung } from './api'
import { feldwert, formatNumber, parseNumber, zahlmeldung } from './format'
import { listenUrl, type Listenseite } from './listenseite'
import { bestaetige } from './rueckfrage'

const API = '/api/werkzeuge'
const K = `${API}/komponenten`
const T = `${API}/komplettwerkzeuge`
const L = `${API}/listen`
const B = `${API}/bestellvorschlaege`
const an = (basis: string, ...teile: (string | number)[]) => [basis, ...teile.map((t) => encodeURIComponent(t))].join('/')

export type Zustand = 'Neu' | 'Gebraucht' | 'ZumSchleifen' | 'BeimSchleifer' | 'Schrott'
export type Buchungsart = 'Zugang' | 'Entnahme' | 'Rueckgabe' | 'Umlagerung' | 'Bruch' | 'Verschleiss' | 'Schliff' | 'Korrektur'
export type Standgroessenart = 'Zeit' | 'Weg' | 'Stueck'
export const WERKZEUGART = {
  Schaftfraeser: 'Schaftfräser', Planfraeser: 'Planfräser', Bohrer: 'Bohrer', Gewindewerkzeug: 'Gewindewerkzeug', Reibahle: 'Reibahle', Wendeschneidplatte: 'Wendeschneidplatte', Traeger: 'Plattenträger', Halter: 'Halter', Drehhalter: 'Drehhalter', Zwischenstueck: 'Spannzange, Verlängerung',
  Saegeblatt: 'Sägeblatt', Messer: 'Messer', Verschleissteil: 'Verschleißteil', Sonstiges: 'Sonstiges',
} as const
export type Werkzeugart = keyof typeof WERKZEUGART
export type Lagerortart = 'Schrank' | 'Schublade' | 'Fach' | 'Wagen' | 'Maschine'
export type Komponentenzustand = 'Nachbestellen' | 'ZumSchleifen' | 'BeimSchleifer' | 'Gesperrt'

export const ZUSTAND: Readonly<Record<Zustand, string>> = { Neu: 'neu', Gebraucht: 'gebraucht', ZumSchleifen: 'zum Schleifen', BeimSchleifer: 'beim Schleifer', Schrott: 'Schrott' }
export const ZUSTANDSTON: Readonly<Record<Zustand, BadgeTone>> = { Neu: 'positive', Gebraucht: 'information', ZumSchleifen: 'warning', BeimSchleifer: 'warning', Schrott: 'neutral' }
export const STANDGROESSE: Readonly<Record<Standgroessenart, { text: string; einheit: string; eingriff: string }>> = {
  Zeit: { text: 'Minuten im Schnitt', einheit: 'min', eingriff: 'Minuten im Schnitt je Teil' }, Weg: { text: 'Meter Weg', einheit: 'm', eingriff: 'Meter Weg je Teil' }, Stueck: { text: 'Teile oder Schnitte', einheit: 'Stück', eingriff: 'Schnitte je Teil' },
}
export const LAGERORTART: Readonly<Record<Lagerortart, string>> = { Schrank: 'Schrank', Schublade: 'Schublade', Fach: 'Fach', Wagen: 'Wagen', Maschine: 'an der Maschine' }

export interface Merkmal { kuerzel: string; bezeichnung: string; einheit: string | null; istText: boolean }
export interface Klasse { schluessel: string; version: number; abWerk: boolean; bezeichnung: string; art: Werkzeugart; standgroessenart: Standgroessenart | null; standgroesse: number | null; standgroesseAbWerk: boolean; merkmale: Merkmal[]; gesperrt: boolean }
export interface Lagerort { id: string; version: number; elternId: string | null; art: Lagerortart; bezeichnung: string; pfad: string; arbeitsplatz: string | null; gesperrt: boolean; stueck: number }
export interface Bestandszeile { lagerortId: string; lagerort: string; zustand: Zustand; menge: number }
export interface Merkmalwert { kuerzel: string; zahl: number | null; text: string | null }

export interface Komponentenzeile {
  nummer: string; version: number; bezeichnung: string; klasse: string; kurztext: string | null; hersteller: string | null; bestellnummer: string | null; bestandNeu: number; meldebestand: number | null; bestellt: number; nachbestellen: boolean; gesperrt: boolean; bestand: Bestandszeile[]
}
export interface Komponentenseite extends Listenseite<Komponentenzeile> { aehnlich: boolean; zahlen: Partial<Record<Komponentenzustand, number>> }
export interface Komponente {
  nummer: string
  version: number
  bezeichnung: string
  klasse: string
  klasseText: string
  art: Werkzeugart
  kurztext: string | null
  merkmale: Merkmalwert[]
  schneidstoff: string | null
  schneiden: number | null
  hersteller: string | null
  bestellnummer: string | null
  lieferant: string | null
  partner: string | null
  /** Fehlt ohne das Recht. */
  preisEuro?: number | null
  packung: number
  standgroessenart: Standgroessenart | null
  standgroesse: number | null
  standgroesseKlasse: number | null
  klasseAbWerk: boolean
  standgroesseNachSchliff: number | null
  hoechsteNachschliffe: number | null
  meldebestand: number | null
  hoechstbestand: number | null
  bestellmenge: number | null
  lieferzeitTage: number | null
  bemerkung: string | null
  gesperrt: boolean
  bestandNeu: number
  bestellt: number
  bestelltAm: string | null
  bestellvorschlag: number
  meldebestandVorschlag: { meldebestand: number; verbrauch: number; arbeitstage: number; lieferzeitTage: number; sicherheitTage: number } | null
  bestand: Bestandszeile[]
  verwendung: { nummer: string; bezeichnung: string }[]
}
/** Wofür gebucht wird, z. B. ein Arbeitsgang; der Schlüssel gehört dem anderen Modul. */
export interface Bezug { modul: string; objektart: string; schluessel: string; /** Der Arbeitsgang ist beendet und die Buchung gehört trotzdem dazu. */ trotzEnde?: boolean }
export interface Buchungszeile { /** Auftrag, für den gebucht wurde. */ bezug?: { text: string; transaktion: string | null } | null; id: string; art: Buchungsart; artText: string; menge: number; von: string | null; vonZustand: Zustand | null; nach: string | null; nachZustand: Zustand | null; bemerkung: string | null; zeit: string; person: string | null; zurueckgenommen: boolean; istRuecknahme: boolean; zuruecknehmbar: boolean }
export interface Buchung { schluessel: string; art: Buchungsart; menge: number | null; vonLagerortId: string | null; vonZustand: Zustand | null; nachLagerortId: string | null; nachZustand: Zustand | null; bemerkung: string | null; bezug?: Bezug | null }

export interface Komplettwerkzeugzeile { nummer: string; version: number; bezeichnung: string; klasse: string; durchmesserMm: number | null; laengeMm: number | null; aufnahme: string | null; teile: number; gesperrt: boolean }
export interface Stuecklistenzeile { komponente: string; bezeichnung: string; kurztext: string | null; menge: number; schneidet: boolean; gesperrt: boolean; bestandNeu: number; orte: Bestandszeile[] }
export interface Komplettwerkzeug {
  nummer: string; version: number; bezeichnung: string; klasse: string; klasseText: string; art: Werkzeugart
  laengeMm: number | null; laengeToleranzMm: number | null; durchmesserMm: number | null; durchmesserToleranzMm: number | null; auskraglaengeMm: number | null; auskraglaengeToleranzMm: number | null
  schneiden: number | null; standgroessenart: Standgroessenart | null; standgroesse: number | null; standgroesseKlasse: number | null; klasseAbWerk: boolean; aufnahme: string | null; bemerkung: string | null; gesperrt: boolean
  stueckliste: Stuecklistenzeile[]; maschinen: { arbeitsplatz: string; bezeichnung: string | null }[]; schnittwerte: { gruppe: string; gruppeText: string; vc: number | null; vorschub: number | null }[]
  /** Werkzeuglisten, in denen es steht. */
  verwendung: string[]
}

export type Listenstatus = 'InArbeit' | 'Freigegeben'
export const LISTENSTATUS: Readonly<Record<Listenstatus, { text: string; tone: BadgeTone }>> = { InArbeit: { text: 'In Arbeit', tone: 'warning' }, Freigegeben: { text: 'Freigegeben', tone: 'positive' } }
export interface Listenkopf { nummer: string; arbeitsplatz: string; programm: string; bezeichnung: string | null; artikel: string | null; index: string | null; arbeitsgang: string | null; versionsnummer: number; status: Listenstatus; freigegebeneVersion: number | null; werkzeuge: number; gesperrt: boolean }
export interface Listenzeile { zeile: number; platz: string | null; komplettwerkzeug: string | null; betriebsmittel: string | null; bezeichnung: string | null; eingriffJeTeil: number | null; standgroessenart: Standgroessenart | null; standgroesse: number | null; bemerkung: string | null; gesperrt: boolean; bedarf: number | null; anzahl: number | null }
export interface Werkzeugliste {
  nummer: string; kopfversion: number; arbeitsplatz: string; arbeitsplatzText: string | null; programm: string; gesperrt: boolean; versionsnummer: number; version: number; status: Listenstatus; bezeichnung: string | null; artikel: string | null; index: string | null; arbeitsgang: string | null
  freigegebenVon: string | null; freigegebenAm: string | null; schonFreigegeben: boolean; zeilen: Listenzeile[]; versionen: { versionsnummer: number; status: Listenstatus; freigegebenVon: string | null; freigegebenAm: string | null }[]; verwendung: { beleg: string; transaktion: string | null }[]
}
export interface Vorschlagszeile { nummer: string; version: number; bezeichnung: string; kurztext: string | null; hersteller: string | null; bestellnummer: string | null; lieferant: string | null; partner: string | null; bestandNeu: number; meldebestand: number; packung: number; vorschlag: number; bestellt: number; bestelltAm: string | null; preisEuro?: number | null; wertEuro?: number | null }
export interface Einstellung { version: number; verbrauchTage: number; lieferzeitTage: number; sicherheitTage: number }

// ---- Aufrufe ----

const hole = <X>(url: string) => (signal?: AbortSignal) => anfrage<X>('GET', url, undefined, signal)
export interface Komponentenfilter { suche?: string; zustand?: string; klasse?: string; lagerort?: string; durchmesser?: string; nummern?: readonly string[]; sortierung?: string; seite?: number; groesse?: number }
/** Ein Komma in der Maske ist in der Adresse ein Punkt; was keine Zahl ist, filtert nicht. */
const punktzahl = (text: string | undefined) => { const n = parseNumber(text ?? ''); return text?.trim() && !Number.isNaN(n) ? n : undefined }
export const komponentenUrl = (f: Komponentenfilter): string => listenUrl(K, { ...f, durchmesser: punktzahl(f.durchmesser), seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getKomponenten = (f: Komponentenfilter, signal?: AbortSignal) => hole<Komponentenseite>(komponentenUrl(f))(signal)
export const getKomponente = (nummer: string, signal?: AbortSignal) => hole<Komponente>(an(K, nummer))(signal)
export const legeKomponenteAn = (eingabe: object) => anfrage<Komponente>('POST', K, eingabe)
export const aendereKomponente = (nummer: string, eingabe: object) => anfrage<Komponente>('PUT', an(K, nummer), eingabe)
export const loescheKomponente = (k: Pick<Komponente, 'nummer' | 'version'>) => anfrage<null>('DELETE', `${an(K, k.nummer)}?version=${k.version}`)
export const getKomponentenaenderungen = (nummer: string, signal?: AbortSignal) => hole<Aenderung[]>(`${an(K, nummer)}/aenderungen`)(signal)
export const buchungenUrl = (nummer: string, seite: number) => listenUrl(`${an(K, nummer)}/buchungen`, { seite: seite > 1 ? seite : undefined, groesse: 10 })
/** Der Server kennt den Arbeitsgang als beendet: erst fragen, dann dieselbe Buchung noch einmal senden. */
export async function fuerBeleg<E extends { bezug?: Bezug | null }, T>(eingabe: E, sende: (e: E) => Promise<T>): Promise<T> {
  try {
    return await sende(eingabe)
  } catch (e) {
    const beendet = e instanceof ApiError ? (e.warnungen as readonly { art?: string; beleg?: string }[]).find((w) => w.art === 'beendet') : undefined
    if (!beendet || !eingabe.bezug) throw e
    if (await bestaetige({ titel: 'Trotzdem auf diesen Auftrag buchen?', text: `${beendet.beleg ?? 'Der Arbeitsgang'} ist schon beendet. Gehört die Buchung zu einem anderen Auftrag, bitte abbrechen und dessen Karte scannen.`, aktion: 'Trotzdem buchen', ton: 'normal' })) return sende({ ...eingabe, bezug: { ...eingabe.bezug, trotzEnde: true } })
    throw new ApiError(400, 'Es ist nichts gebucht. Bitte die richtige Karte scannen oder ohne Auftrag buchen.')
  }
}
export const buche = (nummer: string, b: Buchung) => fuerBeleg(b, (e) => anfrage<Komponente>('POST', `${an(K, nummer)}/buchungen`, e))
export const nimmZurueck = (nummer: string, buchung: string, schluessel: string) => anfrage<Komponente>('POST', `${an(K, nummer)}/buchungen/${buchung}/zuruecknehmen`, { schluessel })
export const fachetikettenUrl = (nummern: readonly string[]): string => listenUrl(`${K}/etiketten.pdf`, { nummern })

export interface Einlesespalte { titel: string | null; feld: string; beispiele: string[] }
export interface Vorschauzeile { zeile: number; bezeichnung: string | null; klasse: string | null; kurztext: string | null; hersteller: string | null; bestellnummer: string | null; lieferant: string | null; preisEuro?: number | null; bestand: number | null; lagerort: string | null; vorhanden: string | null; fehler: string[] }
export interface Einlesevorschau { trennung: string; mitKopf: boolean; spalten: Einlesespalte[]; felder: { feld: string; text: string }[]; hinweise: string[]; /** Texte der Spalte „Klasse“, die nicht eindeutig oder unbekannt sind; Vorschläge als Schlüssel. */ klassenfragen: { text: string; vorschlaege: string[] }[]; zeilen: Vorschauzeile[] }
export interface Einleseeingabe { text: string; spalten: readonly string[] | null; mitKopf: boolean | null; klasse: string | null; klassen: Readonly<Record<string, string>>; fehlerAuslassen: boolean }
export const getEinlesevorschau = (e: Einleseeingabe, signal?: AbortSignal) => anfrage<Einlesevorschau>('POST', `${K}/einlesen`, e, signal)
export const uebernimmTabelle = (e: Einleseeingabe) => anfrage<{ nummern: string[]; uebersprungen: number; ausgelassen: number }>('POST', `${K}/uebernehmen`, e)

export interface Typfilter { suche?: string; klasse?: string; arbeitsplatz?: string; gesperrte?: boolean; nummern?: readonly string[]; sortierung?: string; seite?: number; groesse?: number }
export const komplettwerkzeugeUrl = (f: Typfilter): string => listenUrl(T, { ...f, gesperrte: f.gesperrte || undefined, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getKomplettwerkzeuge = (f: Typfilter, signal?: AbortSignal) => hole<Listenseite<Komplettwerkzeugzeile>>(komplettwerkzeugeUrl(f))(signal)
export const getKomplettwerkzeug = (nummer: string, signal?: AbortSignal) => hole<Komplettwerkzeug>(an(T, nummer))(signal)
export const legeKomplettwerkzeugAn = (eingabe: object) => anfrage<Komplettwerkzeug>('POST', T, eingabe)
export const aendereKomplettwerkzeug = (nummer: string, eingabe: object) => anfrage<Komplettwerkzeug>('PUT', an(T, nummer), eingabe)
export const loescheKomplettwerkzeug = (t: Pick<Komplettwerkzeug, 'nummer' | 'version'>) => anfrage<null>('DELETE', `${an(T, t.nummer)}?version=${t.version}`)
export const getKomplettwerkzeugaenderungen = (nummer: string, signal?: AbortSignal) => hole<Aenderung[]>(`${an(T, nummer)}/aenderungen`)(signal)

export interface Listenfilter { suche?: string; arbeitsplatz?: string; gesperrte?: boolean; nummern?: readonly string[]; sortierung?: string; seite?: number; groesse?: number }
export const werkzeuglistenUrl = (f: Listenfilter): string => listenUrl(L, { ...f, gesperrte: f.gesperrte || undefined, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getWerkzeuglisten = (f: Listenfilter, signal?: AbortSignal) => hole<Listenseite<Listenkopf>>(werkzeuglistenUrl(f))(signal)
export const getWerkzeugliste = (nummer: string, f: { version?: number; neueste?: boolean; stueck?: number }, signal?: AbortSignal) => hole<Werkzeugliste>(listenUrl(an(L, nummer), { ...f }))(signal)
export const legeWerkzeuglisteAn = (eingabe: object) => anfrage<Werkzeugliste>('POST', L, eingabe)
export const aendereWerkzeugliste = (nummer: string, versionsnummer: number, eingabe: object) => anfrage<Werkzeugliste>('PUT', an(L, nummer, versionsnummer), eingabe)
export const loescheWerkzeugliste = (l: Pick<Werkzeugliste, 'nummer' | 'versionsnummer' | 'version'>) => anfrage<null>('DELETE', `${an(L, l.nummer, l.versionsnummer)}?stand=${l.version}`)
export const gibWerkzeuglisteFrei = (nummer: string, versionsnummer: number, version: number) => anfrage<Werkzeugliste>('POST', `${an(L, nummer, versionsnummer)}/freigeben`, { version })
export const neueListenversion = (nummer: string) => anfrage<Werkzeugliste>('POST', `${an(L, nummer)}/versionen`)
export const sperreWerkzeugliste = (nummer: string, version: number, gesperrt: boolean) => anfrage<Werkzeugliste>('PUT', `${an(L, nummer)}/gesperrt`, { version, gesperrt })
export const getListenaenderungen = (nummer: string, signal?: AbortSignal) => hole<Aenderung[]>(`${an(L, nummer)}/aenderungen`)(signal)

export const vorschlaegeUrl = (f: { suche?: string; bestellt?: boolean; seite?: number; groesse?: number }): string => listenUrl(B, { ...f, bestellt: f.bestellt || undefined, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getVorschlaege = (f: { bestellt?: boolean; seite?: number; groesse?: number }, signal?: AbortSignal) => hole<Listenseite<Vorschlagszeile>>(vorschlaegeUrl(f))(signal)
export const merkeBestellt = (positionen: readonly { nummer: string; menge: number; bisher: number }[]) => anfrage<null>('POST', `${B}/bestellt`, { positionen })

export const getKlassen = hole<Klasse[]>(`${API}/klassen`)
export const pflegeKlasse = (schluessel: string, eingabe: object) => anfrage<Klasse[]>('PUT', an(`${API}/klassen`, schluessel), eingabe)
export const getLagerorte = hole<Lagerort[]>(`${API}/lagerorte`)
export const legeLagerortAn = (eingabe: object) => anfrage<Lagerort[]>('POST', `${API}/lagerorte`, eingabe)
export const aendereLagerort = (id: string, eingabe: object) => anfrage<Lagerort[]>('PUT', an(`${API}/lagerorte`, id), eingabe)
export const loescheLagerort = (l: Pick<Lagerort, 'id' | 'version'>) => anfrage<null>('DELETE', `${an(`${API}/lagerorte`, l.id)}?version=${l.version}`)
export const getWerkzeugeinstellung = hole<Einstellung>(`${API}/einstellung`)
export const aendereWerkzeugeinstellung = (e: object) => anfrage<Einstellung>('PUT', `${API}/einstellung`, e)

// ---- Auswahl am Server ----

const HOECHSTENS = 20
/** Komponenten für die Stückliste: Nummer, Bezeichnung mit Maßen, Bestellnummer. */
export const sucheKomponente = async (suche: string, signal: AbortSignal): Promise<Auswahltreffer> => {
  const l = await getKomponenten({ suche, groesse: HOECHSTENS }, signal)
  return { eintraege: l.zeilen.map((k) => ({ wert: k.nummer, text: k.nummer, zellen: [k.nummer, [k.bezeichnung, k.kurztext].filter(Boolean).join(' · '), k.bestellnummer ?? '–'], gesperrt: k.gesperrt })), treffer: l.treffer }
}
/** Komplettwerkzeuge für die Werkzeugliste: Nummer, Bezeichnung, Durchmesser und Länge. */
export const sucheKomplettwerkzeug = async (suche: string, signal: AbortSignal): Promise<Auswahltreffer> => {
  const l = await getKomplettwerkzeuge({ suche, groesse: HOECHSTENS }, signal)
  return { eintraege: l.zeilen.map((t) => ({ wert: t.nummer, text: t.nummer, zellen: [t.nummer, t.bezeichnung, massText(t)], gesperrt: t.gesperrt })), treffer: l.treffer }
}

// ---- Anzeige ----

/** Zahl ohne überflüssige Nachkommastellen, mit Einheit. */
export const mass = (n: number | null | undefined, einheit?: string | null): string => (n === null || n === undefined ? '–' : `${feldwert(n)}${einheit ? `\u00A0${einheit}` : ''}`)
/** „Ø 12, Länge 125 mm“. */
export const massText = (t: Pick<Komplettwerkzeugzeile, 'durchmesserMm' | 'laengeMm'>): string => [t.durchmesserMm === null ? null : `Ø ${mass(t.durchmesserMm)}`, t.laengeMm === null ? null : `Länge ${mass(t.laengeMm)}`].filter(Boolean).join(', ') + (t.durchmesserMm === null && t.laengeMm === null ? '–' : '\u00A0mm')
export const stueck = (n: number): string => `${formatNumber(n, 0)} Stück`
/** Woher und wohin eine Buchung ging: „Fach 1 (neu) → Wagen 1 (gebraucht)“. */
export function wegtext(b: Pick<Buchungszeile, 'von' | 'vonZustand' | 'nach' | 'nachZustand'>): string {
  const platz = (ort: string | null, zustand: Zustand | null) => (ort === null ? null : zustand ? `${ort} (${ZUSTAND[zustand]})` : ort)
  const [von, nach] = [platz(b.von, b.vonZustand), platz(b.nach, b.nachZustand)]
  return von && nach ? `${von} → ${nach}` : von ? `aus ${von}` : nach ? `nach ${nach}` : 'ohne Bestand'
}
/** Stückliste zum Einfügen in den Shop eines Händlers: Bestellnummer und Menge, durch Tab getrennt. Ohne Bestellnummer steht die Bezeichnung da. */
export const shopliste = (zeilen: readonly Pick<Vorschlagszeile, 'bestellnummer' | 'bezeichnung'>[], mengen: readonly number[]): string => zeilen.map((z, i) => `${z.bestellnummer ?? z.bezeichnung}\t${mengen[i] ?? 0}`).join('\n')
/** Ein Feld einer CSV-Datei; was ein Tabellenprogramm als Formel ausführte, beginnt mit einem Hochkomma. */
const csvfeld = (wert: string | number | null | undefined): string => {
  const text = wert === null || wert === undefined ? '' : typeof wert === 'number' ? feldwert(wert).replace(/\./g, '') : /^[=+\-@\t\r]/.test(wert) ? `'${wert}` : wert
  return /[;"\r\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text
}
export const bestelltabelle = (zeilen: readonly Vorschlagszeile[], mengen: readonly number[]): string =>
  [['Bestellnummer', 'Hersteller', 'Bezeichnung', 'Menge', 'Unsere Nummer'], ...zeilen.map((z, i) => [z.bestellnummer, z.hersteller, [z.bezeichnung, z.kurztext].filter(Boolean).join(' '), mengen[i], z.nummer])].map((z) => z.map(csvfeld).join(';')).join('\r\n')

// ---- Eingaben ----

export type Feldfehler = Readonly<Partial<Record<string, string>>>
/** Zahl oder null; ein Text, der keine Zahl ist, steht in `fehler`. */
export function lies(text: string, feld: string, fehler: Record<string, string>, ganz = false): number | null {
  if (!text.trim()) return null
  const n = parseNumber(text)
  if (Number.isNaN(n)) { fehler[feld] = zahlmeldung(text, `„${text.trim()}“ ist keine Zahl.`); return null }
  if (ganz && !Number.isInteger(n)) { fehler[feld] = 'Bitte eine ganze Zahl.'; return null }
  return n
}
const text = (wert: string) => wert.trim() || null

const KTEXTE = ['bezeichnung', 'klasse', 'schneidstoff', 'hersteller', 'bestellnummer', 'lieferant', 'partner', 'bemerkung'] as const
const KZAHLEN = ['preisEuro', 'standgroesse', 'standgroesseNachSchliff'] as const
const KGANZE = ['schneiden', 'packung', 'hoechsteNachschliffe', 'meldebestand', 'hoechstbestand', 'bestellmenge', 'lieferzeitTage'] as const
export type Komponentenfeld = (typeof KTEXTE)[number] | (typeof KZAHLEN)[number] | (typeof KGANZE)[number] | 'bestand' | 'lagerortId'
export type Komponentenform = Record<Komponentenfeld, string> & { merkmale: Readonly<Record<string, string>>; gesperrt: boolean }

export const leereKomponente = (): Komponentenform => ({ ...(Object.fromEntries([...KTEXTE, ...KZAHLEN, ...KGANZE, 'bestand', 'lagerortId'].map((k) => [k, ''])) as Record<Komponentenfeld, string>), packung: '1', merkmale: {}, gesperrt: false })
export const komponenteAus = (k: Komponente): Komponentenform => ({
  ...leereKomponente(), ...Object.fromEntries(KTEXTE.map((f) => [f, k[f] ?? ''])), ...Object.fromEntries([...KZAHLEN, ...KGANZE].map((f) => [f, feldwert(k[f])])),
  merkmale: Object.fromEntries(k.merkmale.map((m) => [m.kuerzel, m.text ?? feldwert(m.zahl)])), gesperrt: k.gesperrt,
})
/** Ähnliches Werkzeug: alles außer der Bestellnummer und dem, was am Bestand hängt. */
export const komponenteAusVorlage = (k: Komponente): Komponentenform => ({ ...komponenteAus(k), bestellnummer: '', bemerkung: '', gesperrt: false })
/** Klasse gewählt: Ihr Name füllt die leere oder noch vorgeschlagene Bezeichnung. */
export function mitKlasse(form: Komponentenform, neu: Klasse | undefined, alt: Klasse | undefined): Komponentenform {
  const vorgeschlagen = !form.bezeichnung.trim() || form.bezeichnung === alt?.bezeichnung
  return { ...form, klasse: neu?.schluessel ?? '', bezeichnung: vorgeschlagen ? neu?.bezeichnung ?? '' : form.bezeichnung }
}
export function komponenteZuEingabe(form: Komponentenform, klasse: Klasse | undefined, version: number, neu: boolean): { eingabe: object; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  const eingabe: Record<string, unknown> = { version, gesperrt: form.gesperrt }
  for (const f of KTEXTE) eingabe[f] = text(form[f])
  for (const f of KZAHLEN) eingabe[f] = lies(form[f], f, fehler)
  for (const f of KGANZE) eingabe[f] = lies(form[f], f, fehler, true)
  // Leer heißt für den Server „Name ohne Partner“.
  eingabe.partner = form.lieferant.trim() ? form.partner : null
  eingabe.merkmale = (klasse?.merkmale ?? []).flatMap((m) => {
    const wert = form.merkmale[m.kuerzel] ?? ''
    if (!wert.trim()) return []
    return [m.istText ? { kuerzel: m.kuerzel, zahl: null, text: wert.trim() } : { kuerzel: m.kuerzel, zahl: lies(wert, `merkmale.${m.kuerzel}`, fehler), text: null }]
  })
  if (neu) { eingabe.bestand = lies(form.bestand, 'bestand', fehler, true); eingabe.lagerortId = form.lagerortId || null }
  return { eingabe, fehler }
}

let folge = 0
/** Eigener Schlüssel je Zeile, damit React beim Einfügen und Löschen die richtige behält. */
export const zeilenkey = (): string => `z${++folge}`

const TZAHLEN = ['laengeMm', 'laengeToleranzMm', 'durchmesserMm', 'durchmesserToleranzMm', 'auskraglaengeMm', 'auskraglaengeToleranzMm', 'standgroesse'] as const
export type Typfeld = 'bezeichnung' | 'klasse' | 'aufnahme' | 'bemerkung' | 'schneiden' | (typeof TZAHLEN)[number]
export interface Stuecklistenform { key: string; komponente: string; menge: string }
export interface Schnittwertform { key: string; gruppe: string; vc: string; vorschub: string }
export type Typform = Record<Typfeld, string> & { gesperrt: boolean; stueckliste: readonly Stuecklistenform[]; maschinen: readonly string[]; schnittwerte: readonly Schnittwertform[] }
export const leererTyp = (): Typform => ({ ...(Object.fromEntries(['bezeichnung', 'klasse', 'aufnahme', 'bemerkung', 'schneiden', ...TZAHLEN].map((k) => [k, ''])) as Record<Typfeld, string>), gesperrt: false, stueckliste: [], maschinen: [], schnittwerte: [] })
export const typAus = (t: Komplettwerkzeug): Typform => ({
  ...leererTyp(), bezeichnung: t.bezeichnung, klasse: t.klasse, aufnahme: t.aufnahme ?? '', bemerkung: t.bemerkung ?? '', schneiden: feldwert(t.schneiden), ...Object.fromEntries(TZAHLEN.map((f) => [f, feldwert(t[f])])), gesperrt: t.gesperrt,
  stueckliste: t.stueckliste.map((z) => ({ key: zeilenkey(), komponente: z.komponente, menge: feldwert(z.menge) })), maschinen: t.maschinen.map((m) => m.arbeitsplatz),
  schnittwerte: t.schnittwerte.map((s) => ({ key: zeilenkey(), gruppe: s.gruppe, vc: feldwert(s.vc), vorschub: feldwert(s.vorschub) })),
})
export function typZuEingabe(form: Typform, version: number): { eingabe: object; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  // Leere Zeilen zählen nicht; Meldungen nennen die Stelle im Formular, nicht die gekürzte.
  const teile = form.stueckliste.filter((z) => z.komponente.trim())
  const werte = form.schnittwerte.filter((s) => s.gruppe || s.vc.trim() || s.vorschub.trim())
  return {
    eingabe: {
      version, bezeichnung: text(form.bezeichnung), klasse: text(form.klasse), aufnahme: text(form.aufnahme), bemerkung: text(form.bemerkung), gesperrt: form.gesperrt, schneiden: lies(form.schneiden, 'schneiden', fehler, true),
      ...Object.fromEntries(TZAHLEN.map((f) => [f, lies(form[f], f, fehler)])),
      stueckliste: teile.map((z, i) => ({ komponente: z.komponente.trim(), menge: lies(z.menge, `stueckliste[${i}].menge`, fehler, true) })), maschinen: form.maschinen,
      schnittwerte: werte.map((s, i) => ({ gruppe: text(s.gruppe), vc: lies(s.vc, `schnittwerte[${i}].vc`, fehler), vorschub: lies(s.vorschub, `schnittwerte[${i}].vorschub`, fehler) })),
    },
    fehler,
  }
}

export interface Listenzeilenform { key: string; platz: string; werkzeug: string; betriebsmittel: string; eingriffJeTeil: string; bemerkung: string }
export type Listenfeld = 'arbeitsplatz' | 'programm' | 'bezeichnung' | 'artikel' | 'index' | 'arbeitsgang'
export type Listenform = Record<Listenfeld, string> & { zeilen: readonly Listenzeilenform[] }
export const leereListenzeile = (platz = ''): Listenzeilenform => ({ key: zeilenkey(), platz, werkzeug: '', betriebsmittel: '', eingriffJeTeil: '', bemerkung: '' })
export const leereListe = (): Listenform => ({ arbeitsplatz: '', programm: '', bezeichnung: '', artikel: '', index: '', arbeitsgang: '', zeilen: [leereListenzeile('1')] })
export const listeAus = (l: Werkzeugliste): Listenform => ({
  arbeitsplatz: l.arbeitsplatz, programm: l.programm, bezeichnung: l.bezeichnung ?? '', artikel: l.artikel ?? '', index: l.index ?? '', arbeitsgang: l.arbeitsgang ?? '',
  zeilen: l.zeilen.map((z) => ({ key: zeilenkey(), platz: z.platz ?? '', werkzeug: z.komplettwerkzeug ?? '', betriebsmittel: z.betriebsmittel ?? '', eingriffJeTeil: feldwert(z.eingriffJeTeil), bemerkung: z.bemerkung ?? '' })),
})
/** Der nächste Platz zählt weiter: nach „7“ kommt „8“, nach „T07“ „T08“. */
export function naechsterPlatz(zeilen: readonly Pick<Listenzeilenform, 'platz'>[]): string {
  const t = /^(.*?)(\d+)$/.exec(zeilen.at(-1)?.platz.trim() ?? '')
  return t?.[2] ? `${t[1] ?? ''}${String(Number(t[2]) + 1).padStart(t[2].length, '0')}` : ''
}
const gefuellt = (z: Listenzeilenform) => Boolean(z.werkzeug.trim() || z.betriebsmittel.trim() || z.eingriffJeTeil.trim() || z.bemerkung.trim())
export function listeZuEingabe(form: Listenform, version: number): { eingabe: object; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  return {
    eingabe: {
      version, arbeitsplatz: text(form.arbeitsplatz), programm: text(form.programm), bezeichnung: text(form.bezeichnung), artikel: text(form.artikel), index: text(form.index), arbeitsgang: text(form.arbeitsgang),
      zeilen: form.zeilen.filter(gefuellt).map((z, i) => ({ platz: text(z.platz), komplettwerkzeug: text(z.werkzeug), betriebsmittel: text(z.betriebsmittel), eingriffJeTeil: lies(z.eingriffJeTeil, `zeilen[${i}].eingriffJeTeil`, fehler), bemerkung: text(z.bemerkung) })),
    },
    fehler,
  }
}
/** Stelle einer Zeile in der gesendeten Liste, wo leere Zeilen fehlen; -1 = nicht gesendet. */
export const gesendeteStelle = <Z extends { key: string }>(zeilen: readonly Z[], key: string, zaehlt: (z: Z) => boolean): number => zeilen.filter(zaehlt).findIndex((z) => z.key === key)
export const listenzeileZaehlt = gefuellt
export const stuecklistenzeileZaehlt = (z: Stuecklistenform): boolean => Boolean(z.komponente.trim())
export const schnittwertZaehlt = (s: Schnittwertform): boolean => Boolean(s.gruppe || s.vc.trim() || s.vorschub.trim())

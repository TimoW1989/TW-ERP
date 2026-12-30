// API-Client für den .NET-Host. Fehler kommen als ProblemDetails (RFC 9457); detail wird zur Meldung.
// Schreibende Anfragen tragen den CSRF-Kopf X-TW-Anfrage; 401 außerhalb der Anmeldung meldet „abgemeldet“.

import type { Energiebedarf } from './betriebsmittel'
import { listenUrl, type Listenseite } from './listenseite'

export interface Modul { id: string; name: string; version: string; dependsOn: string[] }
/** Transaktionscode mit Titel und Bereich aus den Modulmanifesten. */
export interface TransaktionInfo { code: string; bezeichnung: string; bereich: string }
/** Anonym: Produkt, Version, Anmeldeart (normal | gast ohne Datenbank in Development | gesperrt) und ob die Einrichtung fehlt. */
export interface SystemInfo {
  produkt: string
  version: string
  /** Betriebsumgebung der Installation; null in der Entwicklung und der Testversion. */
  umgebung?: 'prod' | 'dev' | null
  umgebungName?: string | null
  /** Andere Umgebung derselben Installation für die Umgebungswahl der Anmeldeseite; null, wenn nicht eingetragen. */
  partner?: { kennung: 'prod' | 'dev'; name: string; adresse: string } | null
  anmeldung: 'normal' | 'gast' | 'gesperrt'
  einrichtungNoetig: boolean
  /** Nur während der Einrichtung: es gibt noch keinen Mandanten, die Einrichtung legt den ersten an. */
  ersterMandantNoetig?: boolean
}
export interface MandantInfo { nummer: string; name: string; istDemo: boolean; gesperrt?: boolean }
/** Angemeldeter Benutzer mit aktivem Mandanten und wirksamen Berechtigungen (GET /api/system/ich). */
export interface Ich {
  benutzer: { id: string; anmeldename: string; name: string; demo: boolean; systemverwalter: boolean; passwortWechselNoetig: boolean }
  mandant: MandantInfo
  mandanten: MandantInfo[]
  art: 'buero' | 'werker' | 'gast'
  berechtigungen: string[]
  module: Modul[]
  transaktionen: TransaktionInfo[]
  sitzungEndet: string | null
}

export const CSRF_KOPF = 'X-TW-Anfrage'
const ANMELDUNG = '/api/system/anmeldung'
const ICH = '/api/system/ich'
const OHNE_ABMELDEMELDUNG = [ANMELDUNG, '/api/system/einrichtung']
const abmeldeHoerer = new Set<() => void>()
/** Wird gerufen, sobald der Server eine Anfrage mit 401 abweist (Sitzung abgelaufen oder beendet). */
export function beiAbmeldung(hoerer: () => void): () => void {
  abmeldeHoerer.add(hoerer)
  return () => { abmeldeHoerer.delete(hoerer) }
}
const verweigerungHoerer = new Set<() => void>()
/** Wird gerufen, wenn der Server eine Anfrage mit 403 abweist: Die geladenen Rechte sind womöglich veraltet. */
export function beiVerweigerung(hoerer: () => void): () => void {
  verweigerungHoerer.add(hoerer)
  return () => { verweigerungHoerer.delete(hoerer) }
}
const schreibHoerer = new Set<(url: string) => void>()
/** Wird nach jeder erfolgreichen schreibenden Anfrage gerufen (z. B. für Zähler, die davon abhängen können). */
export function beiSchreiben(hoerer: (url: string) => void): () => void {
  schreibHoerer.add(hoerer)
  return () => { schreibHoerer.delete(hoerer) }
}
export type SchemaArt = 'Position' | 'Zwischensumme' | 'Ergebnis'
/** Zeile des Kalkulationsschemas je Staffelmenge (ungerundet); Kostenfelder fehlen ohne kalkulation.details.sehen. */
export interface SchemaZeile {
  zeile: string
  bezeichnung: string
  betrag: number
  art: SchemaArt
  /** Ungerundeter Betrag je Staffelmenge (Regelwerk 2); im Schnappschuss Regelwerk 1 fehlt er. */
  exakt?: number
  /** Betrag je Preiseinheit (ungerundet). */
  jePreiseinheit?: number
  basis?: number | null
  satzProzent?: number | null
  rechenweg?: string | null
  /** Nur auf Summenzeilen: Abstand der gerundeten Anzeige zur Summe der gerundeten Positionen. */
  rundungsdifferenz?: number | null
  /** Zeilen mit Satz: aus dem Schema oder in der Kalkulation übersteuert. */
  herkunft?: Satzherkunft | null
}
export interface Arbeitsgang {
  nummer: string
  bezeichnung: string
  fremd: boolean
  zeitJeStueckMin: number
  // Sensible Felder (kalkulation.details.sehen) fehlen ohne Feldberechtigung ganz: daher optional.
  ruestkosten?: number
  laufkosten?: number
  verbrauchskosten?: number
  fremdkosten?: number
  kostenJeLos?: number
  kostenJeStueck?: number
  mindestpreisGreift: boolean
  kostenweg?: string | null
  /** Fremdarbeitsgang: Preis je Basiseinheit, mit dem gerechnet ist (bei einer Staffel der dieser Menge). */
  preisEuro?: number | null
}
export type Einmalkostenart = 'Programmierung' | 'Vorrichtung' | 'Werkzeug' | 'Erstmuster' | 'Sonstiges'
export type Verrechnung = 'Separat' | 'Umlegen' | 'Amortisation'
export type Eigentum = 'Eigen' | 'Kunde'
export type Abrechnungsbasis = 'JeStueck' | 'JeKg' | 'JeM2' | 'Pauschal'
/** Separat ausgewiesene Einmalkosten als Angebotswert (Betrag + Zuschlag). */
export interface EinmalkostenAusweis {
  art: Einmalkostenart
  bezeichnung: string
  eigentum: Eigentum
  betragEuro?: number
  zuschlagProzent?: number
  zuschlagEuro?: number
  angebotswert: number
  /** Unterteil, zu dem sie gehören („12/2 Lasche“); fehlt bei den eigenen. */
  teil?: string | null
}
export interface Mengenangabe { menge: number; fertigungslos: number; lose: number; fertigungsmenge: number }
export interface Kalkulation {
  regelwerk: number
  bezeichnung: string
  losgroesse: number
  mengen: Mengenangabe
  preiseinheit: number
  /** Schema und Version, z. B. „STANDARD 1“ (Regelwerk 1: „RW1“). */
  schemaKennung: string
  schemaBezeichnung?: string | null
  schema?: SchemaZeile[]
  arbeitsgaenge: Arbeitsgang[]
  materialkosten?: number
  fertigungskosten?: number
  herstellkosten?: number
  herstellkostenJeStueck?: number
  selbstkosten?: number
  /** Verkaufspreis der Staffelmenge, ungerundet. */
  verkaufspreisExakt?: number
  /** Belegwert: Preis je Preiseinheit auf Cent. */
  preisJePreiseinheit: number
  /** Positionswert = Preis je PE × Menge / PE auf Cent. */
  positionswert: number
  rundungPreiseinheit?: number
  preiseinheitVorschlag: number | null
  einmalkostenSeparat: EinmalkostenAusweis[]
  einmalkostenSeparatSumme: number
  hinweise: string[]
  /** Material passt nicht zum Rohteil der Detailkalkulation; leer oder fehlend = nichts aufgefallen. */
  materialwarnungen?: string[] | null
  /** Bedarf je Materialposition; fehlt in älteren Schnappschüssen. */
  material?: Materialbedarf[] | null
  /** Unterteile einer Baugruppe in der Reihenfolge des Auftrags. */
  unterteile?: Unterteilkosten[] | null
}
/** Unterteil für seinen Bedarf in dieser Staffelmenge; Kosten fehlen ohne Recht. */
export interface Unterteilkosten {
  nummer: number
  versionsnummer: number
  bezeichnung: string
  /** Je Baugruppe. */
  menge: number
  bedarf: number
  fertigungsmenge: number
  materialkosten?: number
  fertigungskosten?: number
  fremdkosten?: number
  herstellkosten?: number
  herstellkostenJeStueck?: number
  unterteile: Unterteilkosten[]
}
/** Bedarf einer Materialposition für die Staffelmenge; Kosten fehlen ohne Recht. */
export interface Materialbedarf {
  bezeichnung: string
  /** Ganze Zuschnitte über alle Lose; null bei fester Menge je Teil. */
  zuschnitte: number | null
  freiePlaetze: number | null
  einsatz: number
  einheit: string
  einsatzKg: number | null
  abtragMm: number | null
  spaeneKg: number | null
  kostenJeLos?: number
  kostenJeStueck?: number
  kostenweg?: string
}
export interface Staffelpreis {
  losgroesse: number
  herstellkosten?: number
  fremdkosten?: number
  preiseinheit: number
  preisJePreiseinheit: number
  positionswert: number
  verkaufspreisExakt?: number
  /** Selbstkosten je Preiseinheit; nur mit kalkulation.preisgrenze.sehen. */
  preisgrenze?: number | null
}

export interface FehlendeAngabe { text: string; sprungziel: string | null }

export class ApiError extends Error {
  readonly status: number
  /** Feldfehler aus ValidationProblemDetails (errors), Schlüssel wie die JSON-Felder. */
  readonly fields: Readonly<Record<string, string>>
  /** Bei 409: die aktuelle Version auf dem Server, sofern bekannt. */
  readonly aktuelleVersion: number | null
  /** Angaben, ohne die der Server nicht weitermacht, einzeln und mit Sprungziel (`#/…`), wo es eines gibt. */
  readonly fehlend: readonly FehlendeAngabe[]
  /** Hinweise, die der Benutzer erst bestätigen muss, in der Form des Endpunkts. */
  readonly warnungen: readonly unknown[]
  constructor(status: number, message: string, fields: Record<string, string> = {}, aktuelleVersion: number | null = null, fehlend: readonly FehlendeAngabe[] = [], warnungen: readonly unknown[] = []) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.fields = fields
    this.aktuelleVersion = aktuelleVersion
    this.fehlend = fehlend
    this.warnungen = warnungen
  }
}

/** Keine brauchbare Antwort: Die Buchung kann trotzdem angekommen sein. */
export const ungewiss = (e: unknown): boolean => e instanceof ApiError && [0, 502, 503, 504].includes(e.status)

/** So oft wiederholt eine lesende Anfrage, wenn der Server ausgelastet ist (503 mit Retry-After); schreibende meldet er sofort. */
const WIEDERHOLUNGEN = 2
const warte = (ms: number, signal?: AbortSignal) => new Promise<void>((weiter, abbruch) => {
  const ende = () => { clearTimeout(uhr); abbruch(new DOMException('Abgebrochen', 'AbortError')) }
  const uhr = setTimeout(() => { signal?.removeEventListener('abort', ende); weiter() }, ms)
  if (signal?.aborted) ende()
  else signal?.addEventListener('abort', ende, { once: true })
})

/** Zählt gelungene Anmeldungen: Eine Anfrage von davor, deren 401 erst danach eintrifft, sagt nichts über die neue Sitzung. */
let anmeldestand = 0

async function request<T>(method: string, url: string, body?: unknown, signal?: AbortSignal, versuch = 0): Promise<T> {
  let res: Response
  const vorher = anmeldestand
  const headers: Record<string, string> = { Accept: 'application/json' }
  if (body !== undefined) headers['Content-Type'] = 'application/json'
  if (method !== 'GET') headers[CSRF_KOPF] = '1'
  try {
    res = await fetch(url, method === 'GET' ? { headers, signal } : { method, headers, signal, body: body === undefined || body instanceof Blob ? body : JSON.stringify(body) })
  } catch (e) {
    if (e instanceof DOMException && e.name === 'AbortError') throw e
    throw new ApiError(0, 'Server nicht erreichbar. Verbindung prüfen.')
  }
  if (method === 'GET' && res.status === 503 && versuch < WIEDERHOLUNGEN) {
    const sekunden = Number(res.headers.get('Retry-After'))
    if (sekunden > 0) {
      await warte(Math.min(sekunden, 5) * 1000, signal)
      return request<T>(method, url, body, signal, versuch + 1)
    }
  }
  // Der Server hat sie ungeprüft abgewiesen, nichts ist geschehen: mit der neuen Sitzung noch einmal.
  if (res.status === 401 && vorher !== anmeldestand) return request<T>(method, url, body, signal, versuch)
  if (!res.ok) {
    let message = `Anfrage fehlgeschlagen (Status ${res.status}).`
    const fields: Record<string, string> = {}
    let aktuelleVersion: number | null = null
    let fehlend: FehlendeAngabe[] = []
    let warnungen: unknown[] = []
    try {
      const problem = (await res.json()) as { detail?: unknown; title?: unknown; errors?: unknown; aktuelleVersion?: unknown; fehlend?: unknown; warnungen?: unknown }
      if (typeof problem.detail === 'string' && problem.detail) message = problem.detail
      else if (typeof problem.title === 'string' && problem.title) message = problem.title
      if (problem.errors && typeof problem.errors === 'object') {
        for (const [k, v] of Object.entries(problem.errors as Record<string, unknown>)) {
          const text: unknown = Array.isArray(v) ? v.find((x) => typeof x === 'string') : v
          if (typeof text === 'string') fields[k] = text
        }
      }
      if (typeof problem.aktuelleVersion === 'number') aktuelleVersion = problem.aktuelleVersion
      if (Array.isArray(problem.fehlend)) fehlend = problem.fehlend as FehlendeAngabe[]
      if (Array.isArray(problem.warnungen)) warnungen = problem.warnungen
    } catch {
      // kein JSON – Standardmeldung bleibt
    }
    if (res.status === 401 && !OHNE_ABMELDEMELDUNG.includes(url)) for (const h of [...abmeldeHoerer]) h()
    if (res.status === 403 && url !== ICH) for (const h of [...verweigerungHoerer]) h()
    throw new ApiError(res.status, message, fields, aktuelleVersion, fehlend, warnungen)
  }
  if (method === 'POST' && url === ANMELDUNG) anmeldestand++
  if (method !== 'GET') for (const h of [...schreibHoerer]) h(url)
  let inhalt: string
  try {
    inhalt = await res.text()
  } catch (e) {
    if (e instanceof DOMException && e.name === 'AbortError') throw e
    throw new ApiError(0, 'Die Verbindung zum Server ist abgebrochen. Bitte noch einmal versuchen.')
  }
  // Leer ist erlaubt, gleich mit welchem Status: 204, aber auch 202 „angenommen, läuft“.
  if (!inhalt.trim()) return undefined as T
  try {
    return JSON.parse(inhalt) as T
  } catch {
    throw new ApiError(res.status, 'Die Antwort des Servers war nicht lesbar. Bitte die Seite neu laden.')
  }
}

/**
 * Meldung für den Benutzer. Nur ApiError trägt einen Text in Klartext; alles andere (TypeError, SyntaxError …) ist ein Fehler im
 * Programm, sein englischer Text hilft niemandem und steht nur in der Konsole.
 */
export function fehlertext(e: unknown): string {
  if (e instanceof ApiError) return e.message
  console.error(e)
  return 'Unerwarteter Fehler in der Oberfläche. Bitte die Seite neu laden und noch einmal versuchen.'
}

const getJson = <T,>(url: string, signal?: AbortSignal) => request<T>('GET', url, undefined, signal)
/** Für weitere Clients im Projekt (Benutzerverwaltung): dieselbe Fehler-, Kopf- und 401-Behandlung. */
export const anfrage = request

export const getSystem = (signal?: AbortSignal) => getJson<SystemInfo>('/api/system', signal)
export const getIch = (signal?: AbortSignal) => getJson<Ich>(ICH, signal)

export const getKalkulation = (losgroesse: number, signal?: AbortSignal) =>
  getJson<Kalkulation>(`/api/kalkulation/beispiel?losgroesse=${encodeURIComponent(String(losgroesse))}`, signal)

export const getStaffel = (signal?: AbortSignal) => getJson<Staffelpreis[]>('/api/kalkulation/beispiel/staffel', signal)

// ---------- Ressourcen: Arbeitsplätze, Schichtmodelle, Betriebskalender ----------

const FP = '/api/ressourcen'

/** Fertigungstechnologie aus dem festen Katalog des Moduls Ressourcen; „sonstige“ hat keine Detailkalkulation. */
export interface Technologie { kennung: string; bezeichnung: string }
/** technologie: Vorgabe für alle Arbeitsplätze der Gruppe ohne eigene. */
export interface Arbeitsplatzgruppe { id: string; nummer: string; bezeichnung: string; anzahlArbeitsplaetze: number; version: number; technologie: string | null }
/** Wochentag 1 = Montag … 7 = Sonntag, Uhrzeiten „HH:mm“. */
export interface Schicht { wochentag: number; beginn: string; ende: string; pauseMinuten: number }
/** anzahlArbeitsplaetze: so viele Arbeitsplätze nutzen das Modell (eine Änderung wirkt auf ihre Kapazität). */
export interface Schichtmodell { id: string; name: string; schichten: Schicht[]; stundenJeWoche: number; version: number; anzahlArbeitsplaetze: number }

export interface ArbeitsplatzEingabe {
  nummer: string
  bezeichnung: string
  gruppeId: string | null
  kostenstelle: string
  maschinenstundensatzEuro: number | null
  lohnstundensatzEuro: number | null
  plaetze: number | null
  nutzungsgradProzent: number | null
  schichtmodellId: string | null
  gesperrt: boolean
  /** Maschinenparameter für die Detailkalkulation; leer = keine Begrenzung bzw. Vorgabe. */
  drehzahlMax?: number | null
  antriebsleistungKw?: number | null
  werkzeugwechselS?: number | null
  /** Größter Vorschub, Verfahrwege und Vakuumplatte (Fräsen, Bohren); leer = keine Prüfung. */
  vorschubMaxMmMin?: number | null
  verfahrwegXMm?: number | null
  verfahrwegYMm?: number | null
  verfahrwegZMm?: number | null
  vakuumLaengeMm?: number | null
  vakuumBreiteMm?: number | null
  /** Grenzen der Plattensäge und größter Span beim Hobeln für den Verschnittplan (KA31). */
  saegeSchnittlaengeMm?: number | null
  saegeSchnitthoeheMm?: number | null
  saegeAnschlagMm?: number | null
  saegeTeilMinMm?: number | null
  saegeSchnittstufen?: number | null
  saegePlattenmasseKg?: number | null
  saegeKlemmrandMm?: number | null
  hobelSpanMm?: number | null
  /** Plattenpresse: Platten je Zyklus und Bereich der Rohdicke, beide Grenzen einschließlich. */
  pressEtagen?: number | null
  pressDickeVonMm?: number | null
  pressDickeBisMm?: number | null
  /** Vorgaben für die Detailkalkulation; leer = Standard (zv 10 %, 30 min, 5 min, 2 s, Faktor 1). */
  verteilzeitProzent?: number | null
  grundruestzeitMin?: number | null
  ruestzeitJeWerkzeugMin?: number | null
  werkstueckwechselS?: number | null
  nebenzeitJeSchnittS?: number | null
  kalibrierfaktor?: number | null
  /** Energiebedarf je Energieart (W oder kW); fehlt das Feld, bleibt der gespeicherte Bedarf unverändert. */
  energiebedarf?: Energiebedarf[] | null
  /** Kalkulation rechnet Energie getrennt (Betrieb/Bereitschaft je Stunde); sonst steckt sie im Maschinenstundensatz. */
  energieGetrennt?: boolean | null
  /** Eigene Technologien, erste = Haupttechnologie; leere Liste = Vorgabe der Gruppe, ohne das Feld bleibt alles. */
  technologien?: string[] | null
  version: number
}
export interface Arbeitsplatz extends Omit<ArbeitsplatzEingabe, 'kostenstelle' | 'maschinenstundensatzEuro' | 'lohnstundensatzEuro'> {
  id: string
  gruppeId: string
  gruppeNummer: string
  gruppeBezeichnung: string
  // Ohne ressourcen.saetze.sehen fehlen Sätze und Kostenstelle.
  kostenstelle?: string | null
  maschinenstundensatzEuro?: number
  lohnstundensatzEuro?: number
  stundensatzEuro?: number
  plaetze: number
  nutzungsgradProzent: number
  schichtmodellId: string
  schichtmodellName: string
  kapazitaetStundenJeWoche: number
  geaendertAm: string
  /** Wirksam: eigene oder die Vorgabe der Gruppe (technologienAusGruppe); leer = Technologie fehlt. */
  technologien: string[]
  technologienAusGruppe: boolean
}

export interface KapazitaetTag { datum: string; wochentag: number; schichtstunden: number; stunden: number; kalendertag: string | null }
export interface KapazitaetWoche { jahr: number; kalenderwoche: number; von: string; bis: string; arbeitstage: number; stunden: number }
export interface Kapazitaet { von: string; bis: string; tage: KapazitaetTag[]; wochen: KapazitaetWoche[]; summe: number }

export type Kalenderart = 'Feiertag' | 'Betriebsurlaub'
export interface Kalendertag { id: string; datum: string; bezeichnung: string; art: Kalenderart; version: number }
export interface KalendertageAngelegt { angelegt: Kalendertag[]; vorhanden: number }

/** Alle Arbeitsplätze (kleiner Stamm); mit `nummern` nur diese. */
export const getArbeitsplaetze = (signal?: AbortSignal, nummern?: readonly string[]) => getJson<Arbeitsplatz[]>(listenUrl(`${FP}/arbeitsplaetze`, { nummern }), signal)

/** Arbeitsplatz zur Nummer oder null, wenn es ihn beim Mandanten nicht gibt. */
export const findArbeitsplatz = async (nummer: string, signal?: AbortSignal): Promise<Arbeitsplatz | null> =>
  (await getJson<Arbeitsplatz[]>(`${FP}/arbeitsplaetze?nummer=${encodeURIComponent(nummer)}`, signal))[0] ?? null

export const createArbeitsplatz = (e: ArbeitsplatzEingabe) => request<Arbeitsplatz>('POST', `${FP}/arbeitsplaetze`, e)
export const updateArbeitsplatz = (id: string, e: ArbeitsplatzEingabe) => request<Arbeitsplatz>('PUT', `${FP}/arbeitsplaetze/${id}`, e)
export const deleteArbeitsplatz = (id: string, version: number) => request<void>('DELETE', `${FP}/arbeitsplaetze/${id}?version=${version}`)

export const getKapazitaet = (id: string, von: string, bis: string, signal?: AbortSignal) =>
  getJson<Kapazitaet>(`${FP}/arbeitsplaetze/${id}/kapazitaet?von=${von}&bis=${bis}`, signal)

export const getTechnologien = (signal?: AbortSignal) => getJson<Technologie[]>(`${FP}/technologien`, signal)
export const getGruppen = (signal?: AbortSignal) => getJson<Arbeitsplatzgruppe[]>(`${FP}/gruppen`, signal)
export const getSchichtmodelle = (signal?: AbortSignal) => getJson<Schichtmodell[]>(`${FP}/schichtmodelle`, signal)

export const getKalender = (jahr: number, signal?: AbortSignal) => getJson<Kalendertag[]>(`${FP}/kalender?jahr=${jahr}`, signal)
export const createKalenderzeitraum = (z: { von: string; bis: string; bezeichnung: string; art: Kalenderart }) =>
  request<KalendertageAngelegt>('POST', `${FP}/kalender/zeitraum`, z)
export interface Bundesland { kuerzel: string; name: string }
/** Vorschlag für den Betriebskalender; art „Betriebsurlaub“ = betriebsfrei (24./31.12.), hinweis z. B. „nur in Gemeinden …“. */
export interface Feiertagsvorschlag { datum: string; bezeichnung: string; art: Kalenderart; hinweis: string | null }
export interface Feiertagsauswahl { bundesland: string; heiligabendSilvester: boolean }

const feiertagsAbfrage = (jahr: number, a: Feiertagsauswahl) =>
  `jahr=${jahr}${a.bundesland ? `&bundesland=${encodeURIComponent(a.bundesland)}` : ''}${a.heiligabendSilvester ? '&heiligabendSilvester=true' : ''}`
export const getBundeslaender = (signal?: AbortSignal) => getJson<Bundesland[]>(`${FP}/feiertage/bundeslaender`, signal)
export const getFeiertagsvorschlag = (jahr: number, a: Feiertagsauswahl, signal?: AbortSignal) =>
  getJson<Feiertagsvorschlag[]>(`${FP}/feiertage/vorschlag?${feiertagsAbfrage(jahr, a)}`, signal)
export const uebernehmeFeiertage = (jahr: number, a: Feiertagsauswahl = { bundesland: '', heiligabendSilvester: false }) =>
  request<KalendertageAngelegt>('POST', `${FP}/kalender/feiertage?${feiertagsAbfrage(jahr, a)}`)
export const deleteKalendertag = (id: string, version: number) => request<void>('DELETE', `${FP}/kalender/${id}?version=${version}`)

export const createGruppe = (g: { nummer: string; bezeichnung: string; technologie: string | null }) => request<Arbeitsplatzgruppe>('POST', `${FP}/gruppen`, g)
export const updateGruppe = (g: Arbeitsplatzgruppe) => request<Arbeitsplatzgruppe>('PUT', `${FP}/gruppen/${g.id}`, { nummer: g.nummer, bezeichnung: g.bezeichnung, technologie: g.technologie, version: g.version })
export const deleteGruppe = (id: string, version: number) => request<void>('DELETE', `${FP}/gruppen/${id}?version=${version}`)
export const createSchichtmodell = (m: { name: string; schichten: Schicht[] }) => request<Schichtmodell>('POST', `${FP}/schichtmodelle`, m)
export const updateSchichtmodell = (id: string, m: { name: string; schichten: Schicht[]; version: number }) => request<Schichtmodell>('PUT', `${FP}/schichtmodelle/${id}`, m)
export const deleteSchichtmodell = (id: string, version: number) => request<void>('DELETE', `${FP}/schichtmodelle/${id}?version=${version}`)

// ---------- Kapazitätsübersicht (CM01) ----------

export interface UebersichtWoche { jahr: number; kalenderwoche: number; von: string; bis: string; freieTage: { datum: string; bezeichnung: string }[] }
/** stunden je Woche in der Reihenfolge von wochen; belastungStunden bleibt bis zur Plantafel null. */
export interface UebersichtZeile { nummer: string; bezeichnung: string; stunden: number[]; summe: number; belastungStunden: number | null }
export interface UebersichtGruppe extends UebersichtZeile { arbeitsplaetze: UebersichtZeile[] }
export interface Kapazitaetsuebersicht {
  von: string
  bis: string
  wochen: UebersichtWoche[]
  gruppen: UebersichtGruppe[]
  stunden: number[]
  summe: number
  gesperrteNichtEnthalten: number
}

export const getKapazitaetsuebersicht = (ab: string, wochen: number, signal?: AbortSignal) =>
  getJson<Kapazitaetsuebersicht>(`${FP}/kapazitaet/uebersicht?ab=${ab}&wochen=${wochen}`, signal)

// ---------- Gespeicherte Kalkulationen (KA01/KA02/KA03) ----------

const KA = '/api/kalkulation'

/** Fremdarbeitsgang: Preis je Stück, kg, m² oder pauschal je Los, Mindestpreis und Transport je Los. */
export interface Fremdbezug {
  basis: Abrechnungsbasis
  preisEuro?: number
  mindestpreisEuro?: number
  transportEuro?: number
  lieferzeitAt?: number | null
  lieferant?: string | null
  /** Partnernummer; null = Freitext. */
  lieferantennummer?: string | null
  /** Fremdleistungsart aus KA12. */
  art?: string | null
  /** Preis aus KA12, von dem die Werte stammen; null = von Hand. */
  preisquelle?: string | null
  preisstand?: string | null
  staffel?: Preisstufe[] | null
}
/** Ab dieser Bezugsmenge (Stk, kg, m²) gilt der Preis für die ganze Menge. */
export interface Preisstufe { abMenge: number; preisEuro?: number }
/** Übernommener Preis einer Fremdleistung, der nicht mehr der heutige ist; `heute` zum Übernehmen. */
export interface Fremdabgleich { index: number; arbeitsgang: string; artbezeichnung: string; abweichung: 'Geaendert' | 'Entfallen' | 'Abgelaufen' | 'LieferantGesperrt'; heute: Fremdbezug | null }
export interface AuftragArbeitsgang {
  nummer: string
  bezeichnung: string
  ruestzeitMin: number
  stueckzeitMin: number
  maschinensatzEuro?: number
  lohnsatzEuro?: number
  ruestlohnsatzEuro?: number | null
  bedienanteil?: number
  energieBetriebEuro?: number
  energieBereitschaftEuro?: number
  verbrauchJeStueckEuro?: number
  arbeitsplatz?: string | null
  satzUebersteuert?: boolean
  /** Altbestand: der alte Gesamtsatz steht ungeteilt im Maschinensatz. */
  satzUngeteilt?: boolean
  /** Detailkalkulation des Arbeitsgangs (tr/te daraus übernommen, solange nicht übersteuert). */
  detail?: Detailauftrag | null
  zeitenUebersteuert?: boolean
  fremd?: Fremdbezug | null
  /** te je Teil (Vorgabe), je Zuschnitt oder je Aufspannung mit so vielen Teilen. */
  zeitbezug?: Zeitbezug
  teileJeAufspannung?: number | null
  /** Eingaben des Kostenbausteins, mit dem tr, te und Verbrauch gerechnet wurden. */
  baustein?: Bausteineingabe | null
}
export interface Bausteineingabe { typ: string; werte: Record<string, number | null> }
export type Zeitbezug = 'JeTeil' | 'JeZuschnitt' | 'JeAufspannung'
/** Kalkuliertes Teil: Artikel mit Index oder ausdrücklich ohne Artikel. */
export interface Teilbezug { artikel: string | null; index: string | null; zeichnungsnummer: string | null; kunde: string | null; ohneArtikel: boolean }
/** Von Hand, aus den Materialpreisen (VK16) oder, solange die nicht übernommen sind, aus den Richtpreisen (KA13). */
export type Materialpreisherkunft = 'Manuell' | 'Richtpreis' | 'Materialpreis'
export interface Materialposition {
  bezeichnung: string
  art: 'Zuschnitt' | 'Menge'
  artikel: string | null
  werkstoff: string | null
  form: string | null
  /** Platte und Blech: Ausgangsdicke; Rundstange: Durchmesser. */
  mass1: number | null
  mass2: number | null
  mass3: number | null
  laenge: number | null
  breite: number | null
  endstaerke: number | null
  dichteGcm3: number | null
  teileJeZuschnitt: number
  mengeJeTeil: number
  verschnittProzent: number
  einheit: string
  preisEuro?: number | null
  preisherkunft: Materialpreisherkunft
  /** Beginn der Gültigkeit bzw. Tag der Eingabe von Hand. */
  preisstand: string | null
  /** Woher der Preis kommt, ohne Betrag. */
  preisnachweis?: string | null
  /** Tag, für den gefragt wurde. */
  preisstichtag?: string | null
  beigestellt: boolean
  /** Rechnet der Server aus Maß und Dichte. */
  kgJeZuschnitt: number | null
  gewichtsweg?: string | null
  /** Rohmaß und Verschnitt aus dem Verschnittplan (KA31): Tag und Format; null = von Hand. */
  verschnittnachweis?: string | null
  /** Teile je Los, für die der Plan galt. */
  verschnittmenge?: number | null
}
export interface Einmalkosten {
  art: Einmalkostenart
  bezeichnung: string
  betragEuro?: number
  verrechnung: Verrechnung
  amortisationsmenge?: number | null
  jeLos?: boolean
  eigentum?: Eigentum
  betriebsmittel?: string | null
}
/** Übersteuerter Satz einer Schemazeile (Prozent; bei Festbeträgen der Betrag in €). */
export interface Satzwert { zeile: string; wert: number }
/** Kennung und Version des Kalkulationsschemas. */
export interface Schemabezug { kennung: string; version: number }
export interface Kalkulationsauftrag {
  bezeichnung: string
  losgroesse: number
  materialeinzelkostenJeStueck?: number
  materialHinweis: string | null
  arbeitsgaenge: AuftragArbeitsgang[]
  einmalkosten: Einmalkosten[]
  /** Nur Übersteuerungen; alle anderen Sätze kommen aus dem Schema (ohne kalkulation.details.sehen ausgeblendet). */
  saetze?: Satzwert[]
  /** Schema der Kalkulation; null = Vorgabeschema des Mandanten. */
  schema?: Schemabezug | null
  preiseinheit?: number
  fertiggewichtKg?: number | null
  oberflaecheM2?: number | null
  einstellteile?: number
  ausschussProzent?: number
  materialpositionen?: Materialposition[] | null
  teil?: Teilbezug | null
  /** Weitere Mengen neben der Losgröße. */
  staffelmengen?: number[] | null
  unterteile?: Unterteil[] | null
}
/** Teil einer Baugruppe: Version seiner Kalkulation und deren Eingaben als Kopie, die der Server führt. */
export interface Unterteil {
  nummer: number
  versionsnummer: number
  menge: number
  status: Versionsstatus
  uebernommenAm?: string | null
  auftrag?: Kalkulationsauftrag | null
  /** Fehlt ohne Recht auf die Kosten; der Browser reicht es nur durch. */
  teilschema?: unknown
  kalkulation?: string | null
}
/** Arbeitsplatz zur Auswahl im Arbeitsgang: Sätze einzeln, Energie am Stichtag nur mit „Energie getrennt“. */
export interface ArbeitsplatzAuswahl {
  nummer: string
  bezeichnung: string
  gruppe: string
  /** Wirksame Technologien, erste = Haupttechnologie; leer = fehlt. */
  technologien: Technologie[]
  stundensatzEuro?: number
  maschinenstundensatzEuro?: number
  lohnstundensatzEuro?: number
  energieGetrennt: boolean
  energieBetriebEuro?: number
  energieBereitschaftEuro?: number
  gesperrt: boolean
}
export interface ArbeitsgangAbgleich {
  index: number
  arbeitsgang: string
  arbeitsplatz: string
  bekannt: boolean
  bezeichnung: string | null
  stammsatzEuro?: number | null
  stammMaschinensatzEuro?: number | null
  stammLohnsatzEuro?: number | null
  energieGetrennt: boolean
  stammEnergieBetriebEuro?: number | null
  stammEnergieBereitschaftEuro?: number | null
  gesperrt: boolean
  abweichung: boolean
  ungeteilt: boolean
}
export interface KalkulationUebersicht {
  id: string
  nummer: number
  bezeichnung: string
  losgroesse: number
  herstellkostenJeStueck?: number
  verkaufspreisJeStueck?: number
  preiseinheit: number
  preisJePreiseinheit: number
  positionswert: number
  regelwerk: number
  version: number
  erstelltAm: string
  geaendertAm: string
  /** „STANDARD 1“; Regelwerk 1 ohne Schema. */
  kalkulationsschema?: string | null
  /** Laufende Version („12/2“); `version` ist der Stand für die Konflikterkennung. */
  versionsnummer: number
  status: Versionsstatus
  /** Geltende freigegebene Version, auch wenn die neueste noch in Arbeit ist. */
  freigegebeneVersion: number | null
  artikel: string | null
  index: string | null
  zeichnungsnummer: string | null
  kunde: string | null
}
export type Versionsstatus = 'InArbeit' | 'Freigegeben' | 'Abgeloest' | 'Verworfen'
export interface Kalkulationsliste extends Listenseite<KalkulationUebersicht> { inArbeit: number; freigegeben: number }
export interface Versionszeile {
  id: string
  versionsnummer: number
  status: Versionsstatus
  aenderungsgrund: string | null
  verwerfungsgrund: string | null
  geaendertAm: string
  freigegebenAm: string | null
  freigegebenVon: string | null
  index: string | null
  preiseinheit: number
  staffel: Staffelpreis[]
  /** Einmalkosten außerhalb des Stückpreises und die Namen derer, die darin stecken. */
  separat?: { bezeichnung: string; angebotswert: number }[]
  imPreis?: string[]
}
export interface Werkstoffhinweis { text: string; angabe: string; artikel: string | null }
export interface Versionsangaben {
  versionsnummer: number
  status: Versionsstatus
  /** Feld → Klartext, leer = freigebbar (nur in Arbeit). */
  freigabehindernisse: Readonly<Record<string, string>>
  /** Sperrt nicht, verlangt aber einen Grund (Werkstoff weicht vom Teil ab). */
  freigabewarnungen: string[]
  /** Was sich nicht prüfen ließ: Die Freigabe verlangt eine Bestätigung. `artikel`: hier lässt sich der Werkstoff zuordnen. */
  freigabehinweise?: Werkstoffhinweis[]
  versionen: Versionszeile[]
}
/** Artikel des Teils, wie er heute im Stamm steht. */
export interface Teilhinweis {
  artikel: string
  bezeichnung: string
  artikelstatus: string
  gesperrt: boolean
  indexstatus: string | null
  neuererIndex: string | null
  neuererIndexstatus: string | null
  zerspanungsgruppe: string | null
}
/** Heutiger Preis eines Materials; ohne Preis sagt `meldung`, warum. */
export interface Materialpreis { preisEuro?: number | null; einheit: string; preisstand: string | null; gueltigBis: string | null; preisherkunft: Materialpreisherkunft; preisstichtag: string; preisnachweis: string | null; meldung: string | null; hinweis: string | null }
export interface Materialabgleich { position: number; preis: Materialpreis | null; abweichung: boolean; alt: boolean; meldung: string | null }
/**
 * Eingefrorener Stand beim Sichern: Regelwerk 1 (Altbestand, Schemazeilen) oder Regelwerk 2 mit Schemaversion und
 * vollständigem Ergebnis; spätere Schemaänderungen ändern ihn nicht.
 */
export interface Schnappschuss {
  regelwerk: number
  zeitpunkt: string
  losgroesse: number
  preiseinheit: number
  schema?: SchemaZeile[]
  herstellkostenJeStueck?: number
  verkaufspreisJeStueck?: number
  preisJePreiseinheit: number
  positionswert: number
  ergebnis?: Kalkulation | null
  schemaBezug?: Schemabezug | null
  schemaBezeichnung?: string | null
  benutzer?: string | null
  /** Preise aller Staffelmengen; fehlt in Schnappschüssen von früher. */
  staffel?: Staffelpreis[] | null
}
export interface GespeicherteKalkulation {
  id: string
  nummer: number
  mandant: string
  version: number
  erstelltAm: string
  geaendertAm: string
  auftrag: Kalkulationsauftrag
  ergebnis: Kalkulation
  abgleich: ArbeitsgangAbgleich[]
  regelwerk: number
  schnappschuss: Schnappschuss | null
  fassung: Versionsangaben
  teilhinweis: Teilhinweis | null
  materialabgleich: Materialabgleich[]
  fremdabgleich?: Fremdabgleich[]
  unterteilabgleich?: Unterteilabgleich[]
  verwendetIn?: Baugruppenverwendung[]
}
/** Unterteil gegen den heutigen Stand seiner Kalkulation. */
export interface Unterteilabgleich {
  position: number
  nummer: number
  versionsnummer: number
  /** Heutiger Status der übernommenen Version; null = gelöscht. */
  status: Versionsstatus | null
  geaendert: boolean
  neueVersion: number | null
  hinweise: string[]
  uebernehmbar: boolean
}
/** Baugruppe, in der diese Kalkulation als Teil steckt. */
export interface Baugruppenverwendung { id: string; nummer: number; versionsnummer: number; status: Versionsstatus; bezeichnung: string; menge: number; teilversion: number }
/** Vorgaben einer neuen Kalkulation: Preiseinheiten, Verrechnung je Einmalkostenart, Vorgabeschema. */
export interface Kalkulationsvorgaben {
  preiseinheiten: number[]
  verrechnung: Record<Einmalkostenart, Verrechnung>
  schema?: Schemabezug
  regelwerk: number
}

export interface Kalkulationsfilter { suche?: string; status?: string; groesse?: number; nummern?: readonly string[]; sortierung?: string; seite?: number }
export const kalkulationenUrl = (f: Kalkulationsfilter): string => listenUrl(KA, { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getKalkulationen = (f: Kalkulationsfilter, signal?: AbortSignal) => getJson<Kalkulationsliste>(kalkulationenUrl(f), signal)

/** Gespeicherte Kalkulation zur Nummer (neueste oder die genannte Version) oder null, wenn es sie beim Mandanten nicht gibt. */
export const findKalkulation = async (nummer: number, signal?: AbortSignal, version?: number): Promise<GespeicherteKalkulation | null> => {
  const treffer = (await getJson<Kalkulationsliste>(`${KA}?nummer=${nummer}`, signal)).zeilen[0]
  if (!treffer) return null
  const neueste = await getJson<GespeicherteKalkulation>(`${KA}/${treffer.id}`, signal)
  if (version === undefined || version === neueste.fassung.versionsnummer) return neueste
  const gesucht = neueste.fassung.versionen.find((v) => v.versionsnummer === version)
  return gesucht ? getJson<GespeicherteKalkulation>(`${KA}/${gesucht.id}`, signal) : null
}

export const getBeispielauftrag = (signal?: AbortSignal) => getJson<Kalkulationsauftrag>(`${KA}/beispiel/auftrag`, signal)
export const getKalkulationsArbeitsplaetze = (signal?: AbortSignal, stichtag?: string) =>
  getJson<ArbeitsplatzAuswahl[]>(`${KA}/arbeitsplaetze${stichtag ? `?stichtag=${encodeURIComponent(stichtag)}` : ''}`, signal)
export const getKalkulationsvorgaben = (signal?: AbortSignal) => getJson<Kalkulationsvorgaben>(`${KA}/vorgaben`, signal)
export const berechne = (a: Kalkulationsauftrag, signal?: AbortSignal) => request<Kalkulation>('POST', `${KA}/berechnen`, a, signal)
export const berechneStaffel = (a: Kalkulationsauftrag, losgroessen: readonly number[], signal?: AbortSignal) =>
  request<Staffelpreis[]>('POST', `${KA}/staffel?${losgroessen.map((n) => `losgroessen=${n}`).join('&')}`, a, signal)
/** `position`: Id der Anfrageposition, zu der die Kalkulation entsteht; der Server verknüpft beide zusammen. */
export const createKalkulation = (a: Kalkulationsauftrag, position?: string) => request<GespeicherteKalkulation>('POST', position ? `${KA}?anfrageposition=${position}` : KA, a)
export const updateKalkulation = (id: string, version: number, auftrag: Kalkulationsauftrag) =>
  request<GespeicherteKalkulation>('PUT', `${KA}/${id}`, { version, auftrag })
export const deleteKalkulation = (id: string, version: number) => request<void>('DELETE', `${KA}/${id}?version=${version}`)
/** Staffel einer gesicherten Kalkulation, auf dem Server gerechnet (auch ohne Sätze im Browser). */
export const getKalkulationStaffel = (id: string, losgroessen: readonly number[], signal?: AbortSignal) =>
  getJson<Staffelpreis[]>(`${KA}/${id}/staffel?${losgroessen.map((l) => `losgroessen=${l}`).join('&')}`, signal)

// ---------- Kalkulationsschemata (KS01–KS03) ----------

export type Satzherkunft = 'Schema' | 'Uebersteuert'
export type Zeilentyp = 'Kostenart' | 'ZuschlagVomHundert' | 'ZuschlagImHundert' | 'Summe' | 'EinmalkostenSeparat' | 'Festbetrag'
export type Kostenart =
  | 'Material' | 'Ruesten' | 'Laufen' | 'Verbrauch' | 'EinmalkostenUmgelegt' | 'Fremdleistung'
  | 'RuestenMaschine' | 'RuestenLohn' | 'RuestenEnergie' | 'LaufenMaschine' | 'LaufenLohn' | 'LaufenEnergie'
export type Schemarolle = 'Keine' | 'Materialkosten' | 'Fertigungskosten' | 'Herstellkosten' | 'Selbstkosten' | 'Verkaufspreis'
export type Festbetragsbezug = 'JeStueck' | 'JeLos' | 'JeStaffelmenge'
export type Schemastatus = 'Entwurf' | 'Aktiv' | 'Abgeloest'
/** Zeile eines Schemas; Satz und Betrag fehlen ohne kalkulation.details.sehen. */
export interface Schemazeilenvorgabe {
  nummer: string
  bezeichnung: string
  typ: Zeilentyp
  kostenarten: Kostenart[]
  basis: string[]
  satzProzent?: number
  rolle: Schemarolle
  zwischensumme: boolean
  uebersteuerbar: boolean
  betragEuro?: number
  bezug: Festbetragsbezug
  imAngebotAusweisen: boolean
}
/** Prüfmeldung; feld wie „zeilen[3].basis“ oder „kennung“. */
export interface Schemafehler { feld: string; meldung: string }
export interface SchemaAuswahl { kennung: string; schemaVersion: number; bezeichnung: string; status: Schemastatus; vorgabe: boolean; zeilen: Schemazeilenvorgabe[] }
export interface SchemaUebersicht {
  id: string
  kennung: string
  schemaVersion: number
  bezeichnung: string
  status: Schemastatus
  gueltigAb: string | null
  vorgabe: boolean
  zeilen: number
  verwendungen: number
  version: number
  geaendertAm: string
}
export interface SchemaDetail extends Omit<SchemaUebersicht, 'zeilen'> {
  erstelltAm: string
  zeilen: Schemazeilenvorgabe[]
  fehler: Schemafehler[]
  versionen: number[]
}
export interface SchemaProbeErgebnis {
  fehler: Schemafehler[]
  kalkulation: string
  ergebnis: Kalkulation | null
  vergleichSchema: string
  vergleichPreisJePreiseinheit: number | null
}

const KS = `${KA}/schemata`
/** Aktive Schemata zur Wahl in der Kalkulation, dazu die gewünschte Version (auch abgelöst); ohne Datenbank STANDARD 1. */
export const getSchemaAuswahl = (signal?: AbortSignal, bezug?: Schemabezug | null) =>
  getJson<SchemaAuswahl[]>(`${KS}/auswahl${bezug ? `?kennung=${encodeURIComponent(bezug.kennung)}&version=${bezug.version}` : ''}`, signal)
export const getSchemata = (signal?: AbortSignal) => getJson<SchemaUebersicht[]>(KS, signal)
export const getSchema = (id: string, signal?: AbortSignal) => getJson<SchemaDetail>(`${KS}/${id}`, signal)
export const getSchemaAenderungen = (id: string, signal?: AbortSignal) => getJson<Aenderung[]>(`${KS}/${id}/aenderungen`, signal)
export const probeSchema = (p: { kennung: string; bezeichnung: string; zeilen: Schemazeilenvorgabe[]; kalkulationId?: string | null }, signal?: AbortSignal) =>
  request<SchemaProbeErgebnis>('POST', `${KS}/probe`, p, signal)
export const createSchema = (s: { kennung: string; bezeichnung: string; zeilen: Schemazeilenvorgabe[] }) => request<SchemaDetail>('POST', KS, s)
export const updateSchema = (id: string, s: { version: number; bezeichnung: string; zeilen: Schemazeilenvorgabe[] }) => request<SchemaDetail>('PUT', `${KS}/${id}`, s)
export const deleteSchema = (id: string, version: number) => request<void>('DELETE', `${KS}/${id}?version=${version}`)
export const aktiviereSchema = (id: string, version: number, gueltigAb?: string | null) => request<SchemaDetail>('POST', `${KS}/${id}/aktivieren`, { version, gueltigAb: gueltigAb ?? null })
export const neueSchemaVersion = (id: string, version: number) => request<SchemaDetail>('POST', `${KS}/${id}/neue-version`, { version })
export const setzeSchemaVorgabe = (id: string, version: number) => request<SchemaDetail>('POST', `${KS}/${id}/vorgabe`, { version })
/** Aktives, nirgends verwendetes Schema stilllegen (abgelöst ohne Nachfolger); Vorgabe oder verwendet → 409. */
export const stilllegeSchema = (id: string, version: number) => request<SchemaDetail>('POST', `${KS}/${id}/stilllegen`, { version })

// ---------- Änderungsprotokoll ----------

/** Geändertes Feld; ohne Wert (große Details, Passwort) sind alt und neu null. */
export interface AenderungFeld { feld: string; alt: string | null; neu: string | null }
export interface Aenderung {
  id: string
  zeit: string
  modul: string
  benutzer: string
  objektart: string
  objektschluessel: string
  aktion: 'Angelegt' | 'Geändert' | 'Gelöscht' | 'Hinweis'
  /** Teil des Objekts, um den es geht („Ansprechpartner 1“); setzt die Seite, wenn sie mehrere Protokolle zusammen zeigt. */
  teil?: string
  /** Hintergrundarbeit statt eines Benutzers. */
  vomSystem?: boolean
  /** Kennung und Klartext der Automatik, die gehandelt hat. */
  automatik?: string | null
  automatikBezeichnung?: string | null
  felder: AenderungFeld[]
  /** Felder, die ohne Feldberechtigung ausgeblendet sind. */
  verborgen: number
}
export const getKalkulationAenderungen = (id: string, signal?: AbortSignal) => getJson<Aenderung[]>(`${KA}/${id}/aenderungen`, signal)
export const getArbeitsplatzAenderungen = (id: string, signal?: AbortSignal) => getJson<Aenderung[]>(`${FP}/arbeitsplaetze/${id}/aenderungen`, signal)

// ---------- Detailkalkulation ----------

export type Parametertyp = 'Zahl' | 'Ganzzahl' | 'Schalter' | 'Auswahl'
export interface Auswahlwert { wert: string; bezeichnung: string; zusatz: string | null }
export interface Parameterdefinition {
  name: string
  bezeichnung: string
  einheit: string | null
  typ: Parametertyp
  standard: number | null
  min: number | null
  max: number | null
  optional: boolean
  hinweis: string | null
  gruppe: string
  /** Nur bei typ „Auswahl“ (Kopffelder). */
  auswahlwerte?: Auswahlwert[] | null
}
/** gruppe: Überschrift in der Elementauswahl. */
export interface Elementtypinfo { typ: string; kuerzel: string; bezeichnung: string; gruppe: string; parameter: Parameterdefinition[] }
export interface Elementeingabe { typ: string; bezeichnung: string | null; werkzeug: string | null; werte: Record<string, number | null> }
/** Zeitvorgaben im Kopf; leer (null) = Vorgabe des Arbeitsplatzes, sonst Standard. */
export interface Detailzeiten {
  verteilzeitProzent: number | null
  grundruestzeitMin: number | null
  ruestzeitJeWerkzeugMin: number | null
  nebenzeitJeSchnittS: number | null
}
/** Kopf: Angaben der Technologie als benannte Zahlen und Auswahlen (Namen laut Kopffelder) und die Zeitvorgaben. */
export interface Detailkopf extends Detailzeiten { werte: Record<string, number | null>; auswahl: Record<string, string | null> }
export interface Aufspannung { bezeichnung: string | null; werkstueckwechselS: number | null; ruestzeitMin: number; elemente: Elementeingabe[] }
/** Zeile der Schnittwerttabelle, wie die Rechnung sie verwendet (auch als Stand vom Übernehmen gespeichert). */
export interface Schnittwert {
  werkstoffgruppe: string
  bearbeitung: string
  schneidstoff: string
  vcMMin: number
  fMmU: number | null
  apMm: number | null
  fzMm: number | null
  zaehne: number | null
  aeProzent: number | null
  herkunft: string
  hinweis: string | null
}
/** Zeile einer Richtwerttabelle einer Technologie, wie die Rechnung sie verwendet. */
export interface Richtwertzeile { technologie: string; tabelle: string; schluessel: string[]; werte: Record<string, number>; herkunft: string; hinweis: string | null }
/** schnittwertstand, richtwertstand: beim Übernehmen verwendete Werte („Stand von damals“); null = aktuelle Tabellen. */
export interface Detailauftrag {
  technologie: string
  regelwerk: number
  kopf: Detailkopf
  aufspannungen: Aufspannung[]
  schnittwertstand?: Schnittwert[] | null
  richtwertstand?: Richtwertzeile[] | null
}
export type Schwere = 'Warnung' | 'Fehler'
export interface DetailMeldung { schwere: Schwere; text: string; position: number | null; parameter: string | null; aufspannung: number | null }
export interface Elementergebnis {
  position: number
  aufspannung: number
  typ: string
  kuerzel: string
  bezeichnung: string
  werkzeug: string | null
  thMin: number
  tnMin: number
  trAnteilMin: number
  schnitte: number
  rechenbar: boolean
  rechenweg: string[]
  meldungen: DetailMeldung[]
}
export interface Aufspannungsergebnis { nummer: number; bezeichnung: string; werkstueckwechselMin: number; ruestzeitMin: number; thMin: number; tnMin: number }
export interface Arbeitsplatzvorgaben {
  verteilzeitProzent: number | null
  grundruestzeitMin: number | null
  ruestzeitJeWerkzeugMin: number | null
  werkstueckwechselS: number | null
  nebenzeitJeSchnittS: number | null
  kalibrierfaktor: number | null
}
export interface Maschinendaten { drehzahlMax: number | null; leistungKw: number | null; werkzeugwechselS: number | null; herkunft: string | null; vorgaben: Arbeitsplatzvorgaben | null }
/**
 * Wirksamer Wert einer Vorgabe; herkunft „Eingabe“, „Arbeitsplatz 2101“, „Richtwert Schraubstock“, „Standard“ oder „fehlt“.
 * vorgabeWert, vorgabeHerkunft: was ohne Eingabe gilt.
 */
export interface Vorgabewert { feld: string; wert: number | null; herkunft: string; vorgabeWert?: number | null; vorgabeHerkunft?: string | null }
export interface Schnittwertaenderung { werkstoffgruppe: string; bearbeitung: string; schneidstoff: string; text: string }
export interface Detailergebnis {
  aufspannungen: Aufspannungsergebnis[]
  elemente: Elementergebnis[]
  thMin: number
  tnMin: number
  werkzeugwechsel: number
  werkzeugwechselMin: number
  werkstueckwechselMin: number
  werkzeuge: number
  teMin: number
  trMin: number
  rechenbar: boolean
  rechenweg: string[]
  meldungen: DetailMeldung[]
  maschine: Maschinendaten
  regelwerk: number
  vorgaben: Vorgabewert[]
  verwendeteSchnittwerte: Schnittwert[]
  geaenderteSchnittwerte: Schnittwertaenderung[]
  technologie: string
  /** Je Stück: Belegung der Maschine (= te) und Zeit der Person. */
  maschinenzeitMin: number
  personenzeitMin: number
  /** Für den Arbeitsgang; null = die Technologie trennt nicht, der Bedienanteil des Arbeitsgangs bleibt. */
  bedienanteil: number | null
  verwendeteRichtwerte: Richtwertzeile[]
  geaenderteRichtwerte: string[]
}
/** Beschriftung der Ebene über den Elementen (Aufspannung); ab der zweiten gelten die „weiteren“ Texte. */
export interface Gliederung {
  bezeichnung: string
  mehrzahl: string
  weitere: string
  wechsel: string
  wechselhinweis: string
  weitererWechsel: string
  weitererWechselhinweis: string
  ruesthinweis: string
}
export interface Zeitvorgabefeld { name: keyof Detailzeiten; bezeichnung: string; einheit: string; standard: number }
export interface Richtwertspalte { name: string; bezeichnung: string; einheit: string | null; min: number; max: number; stellen: number }
export interface Richtwerttabelle { kennung: string; bezeichnung: string; schluessel: string[]; spalten: Richtwertspalte[]; hinweis: string | null }
/** Alles, was die Maske einer Technologie braucht; ohne Baustein (baustein = false) kommen die Zeiten von Hand. */
export interface Technologiebeschreibung {
  kennung: string
  bezeichnung: string
  baustein: boolean
  regelwerk: number
  trenntPersonenzeit: boolean
  gliederung: Gliederung | null
  kopffelder: Parameterdefinition[]
  zeitvorgaben: Zeitvorgabefeld[]
  elementtypen: Elementtypinfo[]
  tabellen: Richtwerttabelle[]
}
export interface Werkstoffgruppe { kennung: string; bezeichnung: string; kcNmm2: number; beispiele: string }
export interface Bearbeitung { kennung: string; bezeichnung: string; technologie: string }
/** Stammlisten der Schnittwerttabelle (KA11). */
export interface DetailStamm { werkstoffgruppen: Werkstoffgruppe[]; schneidstoffe: string[]; bearbeitungen: Bearbeitung[] }
export interface RichtwertAusgabe extends Richtwertzeile { id: string; version: number; geaendertAm: string }
export interface Bausteinvorlage { id: string; name: string; elemente: Elementeingabe[]; version: number }
export interface SchnittwertZeile {
  id: string
  werkstoffgruppe: string
  bearbeitung: string
  bearbeitungBezeichnung: string
  technologie: string
  schneidstoff: string
  vcMMin: number
  fMmU: number | null
  apMm: number | null
  fzMm: number | null
  zaehne: number | null
  aeProzent: number | null
  herkunft: string
  hinweis: string | null
  version: number
  geaendertAm: string
}
export interface SchnittwertAenderung {
  vcMMin: number | null
  fMmU: number | null
  apMm: number | null
  fzMm: number | null
  zaehne: number | null
  aeProzent: number | null
  hinweis: string | null
  version: number
}

export const getDetailTechnologien = (signal?: AbortSignal) => getJson<Technologiebeschreibung[]>(`${KA}/detail/technologien`, signal)
export const getRichtwerte = (technologie: string, tabelle: string, signal?: AbortSignal) => getJson<RichtwertAusgabe[]>(`${KA}/richtwerte?technologie=${encodeURIComponent(technologie)}&tabelle=${encodeURIComponent(tabelle)}`, signal)
export const updateRichtwert = (id: string, a: { werte: Record<string, number | null>; hinweis: string | null; version: number }) => request<RichtwertAusgabe>('PUT', `${KA}/richtwerte/${id}`, a)
export const getDetailStamm = (signal?: AbortSignal) => getJson<DetailStamm>(`${KA}/detail/stamm`, signal)
export const berechneDetail = (detail: Detailauftrag, arbeitsplatz: string | null, signal?: AbortSignal) =>
  request<Detailergebnis>('POST', `${KA}/detail/berechnen`, { arbeitsplatz, detail }, signal)
export const getBausteine = (signal?: AbortSignal) => getJson<Bausteinvorlage[]>(`${KA}/detail/vorlagen`, signal)
export const createBaustein = (name: string, elemente: Elementeingabe[]) => request<Bausteinvorlage>('POST', `${KA}/detail/vorlagen`, { name, elemente })
export const deleteBaustein = (id: string) => request<void>('DELETE', `${KA}/detail/vorlagen/${id}`)
export const getSchnittwerte = (signal?: AbortSignal) => getJson<SchnittwertZeile[]>(`${KA}/schnittwerte`, signal)
export const updateSchnittwert = (id: string, a: SchnittwertAenderung) => request<SchnittwertZeile>('PUT', `${KA}/schnittwerte/${id}`, a)
/** `vorhanden` zählt alle Tabellen, `schnittwerte` nur die Schnittwerttabelle (Zerspanung). */
export interface Richtwertergebnis { angelegt: number; vorhanden: number; schnittwerte: number }
export const uebernehmeRichtwerte = () => request<Richtwertergebnis>('POST', `${KA}/schnittwerte/richtwerte`)

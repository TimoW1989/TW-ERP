// Fertigungsaufträge und Rückmeldungen (CO01–CO11, OCO1): Typen, Aufrufe und reine Funktionen. Status, Zeiten und Mengen rechnet nur der Server.
import type { BadgeTone } from '../components/StatusBadge'
import { anfrage, type Aenderung } from './api'
import { feldwert, formatNumber, zahlmeldung } from './format'
import { listenUrl, type Listenseite } from './listenseite'

const F = '/api/fertigung'
const A = `${F}/auftraege`
const pfad = (nummer: string) => `${A}/${encodeURIComponent(nummer)}`

export type Fertigungsart = 'Kunde' | 'Lager' | 'Muster'
export type Fertigungsstatus = 'Angelegt' | 'Freigegeben' | 'InArbeit' | 'Fertig' | 'Abgeschlossen' | 'Abgebrochen'
export type Gangstatus = 'Offen' | 'Laeuft' | 'Unterbrochen' | 'Fertig' | 'Entfallen'
export type Topf = 'Gut' | 'Ausschuss' | 'Nacharbeit' | 'Klaerung'
export type Meldungsart = 'Start' | 'RuestenFertig' | 'Teilmenge' | 'Unterbrechung' | 'Stoerung' | 'Fertig' | 'Klaerung' | 'Storno'
export type Grundart = 'Ausschuss' | 'Nacharbeit' | 'Klaerung' | 'Unterbrechung' | 'Stoerung'
type Zeitphase = 'Ruesten' | 'Fertigen' | 'Ungetrennt'

export const FERTIGUNGSART: Readonly<Record<Fertigungsart, string>> = { Kunde: 'Kundenauftrag', Lager: 'Lager', Muster: 'Muster' }
export const FERTIGUNGSSTATUS: Readonly<Record<Fertigungsstatus, { text: string; tone: BadgeTone }>> = {
  Angelegt: { text: 'Angelegt', tone: 'neutral' }, Freigegeben: { text: 'Freigegeben', tone: 'information' }, InArbeit: { text: 'In Arbeit', tone: 'warning' },
  Fertig: { text: 'Fertig', tone: 'positive' }, Abgeschlossen: { text: 'Abgeschlossen', tone: 'neutral' }, Abgebrochen: { text: 'Abgebrochen', tone: 'negative' },
}
export const GANGSTATUS: Readonly<Record<Gangstatus, { text: string; tone: BadgeTone }>> = {
  Offen: { text: 'Offen', tone: 'neutral' }, Laeuft: { text: 'Läuft', tone: 'warning' }, Unterbrochen: { text: 'Unterbrochen', tone: 'warning' }, Fertig: { text: 'Fertig', tone: 'positive' }, Entfallen: { text: 'Entfällt', tone: 'neutral' },
}
/** Forderungen des Kunden nach ihrer Art; „5 %“ allein sagt nichts. */
export const FORDERUNG: Readonly<Record<string, string>> = {
  Rezyklat: 'Regenerat', Zeugnis: 'Zeugnis', Verpackung: 'Verpackung', Ueberlieferung: 'Überlieferung bis', Unterlieferung: 'Unterlieferung bis', Teillieferung: 'Teillieferung', Erstmuster: 'Erstmuster', Begleitpapiere: 'Begleitpapiere',
}
export const TOPF: Readonly<Record<Topf, string>> = { Gut: 'Gut', Ausschuss: 'Ausschuss', Nacharbeit: 'Nacharbeit', Klaerung: 'In Klärung' }
export const GRUNDART: Readonly<Record<Grundart, string>> = { Ausschuss: 'Ausschuss', Nacharbeit: 'Nacharbeit', Klaerung: 'Klärung', Unterbrechung: 'Unterbrechung', Stoerung: 'Störung' }
export const MELDUNGSART: Readonly<Record<Meldungsart, string>> = {
  Start: 'Start', RuestenFertig: 'Rüsten fertig', Teilmenge: 'Teilmenge', Unterbrechung: 'Unterbrochen', Stoerung: 'Störung', Fertig: 'Fertig', Klaerung: 'Klärung entschieden', Storno: 'Zurückgenommen',
}
export const PHASE: Readonly<Record<Zeitphase, string>> = { Ruesten: 'Rüsten', Fertigen: 'Fertigen', Ungetrennt: 'Rüsten und Fertigen' }

/** Früherer Fertigungsauftrag desselben Teils. */
export interface Planquelle { nummer: string; index: string | null; freigegebenAm: string; arbeitsgaenge: number }
/** `text` null: in Ordnung. */
export interface Pruefzeile { merkmal: string; text: string | null; sperrt: boolean }
export interface Auftragszeile {
  nummer: string
  version: number
  art: Fertigungsart
  status: Fertigungsstatus
  artikel: string | null
  index: string | null
  bezeichnung: string
  menge: number
  gut: number
  endtermin: string | null
  /** Entscheidet der Server nach dem Betriebstag. */
  ueberfaellig: boolean
  /** Auftrag und Kunde fehlen ohne das Recht. */
  auftrag?: string | null
  auftragsposition?: number | null
  kunde?: string | null
  arbeitsgang: string | null
  halt: string[]
  kundenaenderung: boolean
  /** Freigegebener neuer Zeichnungsindex, über den noch zu entscheiden ist. */
  neuerIndex?: string | null
  pruefung: Pruefzeile[] | null
  freigebbar: boolean
}
export type Wartet = 'Freigabe' | 'Halt' | 'Kundenaenderung' | 'Index' | 'Ueberfaellig'
/** `ohneChargeBis`: letzter Tag, an dem sich Stück ohne Charge melden lassen; `null` = Chargenpflicht gilt. */
export interface Fertigungsseite extends Listenseite<Auftragszeile> { aehnlich: boolean; zahlen: Partial<Record<Fertigungsstatus | Wartet, number>>; ohneChargeBis: string | null }
export interface Fertigungsfilter { suche?: string; status?: string; wartetAuf?: string; bis?: string; gruppe?: string; sortierung?: string; seite?: number; groesse?: number; nummern?: readonly string[] }

export interface Mengenstand { gut: number; ausschuss: number; nacharbeit: number; klaerung: number }
/** Vorgabezeiten und Soll fehlen ohne das Recht. */
export interface Gang {
  id: string
  nummer: string
  version: number
  bezeichnung: string
  arbeitsplatz: string | null
  platz: string | null
  gruppe: string | null
  fremd: boolean
  lieferzeitAt: number | null
  mannlos: boolean
  bedienanteil: number
  status: Gangstatus
  phase: Zeitphase | null
  laeuftSeit: string | null
  eingang: number
  offen: number
  mengen: Mengenstand
  ausschussquote: number | null
  ruestzeitMin?: number
  stueckzeitMin?: number
  teileJeEinheit: number
  sollMin?: number
  sollGemeldetMin?: number | null
  istRuestenMin: number
  istFertigenMin: number
  istUngetrenntMin: number
  istMin: number
  abweichungMin?: number | null
  abweichungProzent?: number | null
  programm: string | null
  werkzeugliste: string | null
  werkzeuglistenversion: number | null
  werkzeuge: string | null
  pruefmitteltyp: string | null
  personErfassen: boolean
  nurFertig: boolean
  mitRuesten: boolean
  kalkulationszeile: number | null
}
export interface Material {
  id: string
  zeile: number
  bezeichnung: string
  artikel: string | null
  index: string | null
  werkstoff: string | null
  masse: string | null
  teileJeZuschnitt: number | null
  kgJeZuschnitt: number | null
  mengeJeTeil: number
  einheit: string
  verschnittProzent: number
  beigestellt: boolean
  unterteil: number | null
  bedarf: number
  bedarfKg: number | null
  chargenpflichtig: boolean
  /** Bedarf und Einsatz zählen Zuschnitte. */
  zuschnitte: boolean
  bedarfseinheit: string
  zugeordnetKg: number
  offen: number
  mehrKg: number | null
  mehrProzent: number | null
  einsaetze: Einsatz[]
}
/** Zugeordnetes Material oder zurückgelegter Rest; Zurückgenommenes fehlt. */
export interface Einsatz {
  id: string
  art: 'Einsatz' | 'Rest'
  charge: string | null
  menge: number
  einheit: string
  masseKg: number
  restcharge: string | null
  masse: string | null
  zeit: string
  melder?: string
  grund: string | null
  schmelze: string | null
  lieferantenCharge: string | null
  zeugnisse: string[]
  sperre: string | null
  /** Welche Maße ein Rest braucht. */
  restart: 'platte' | 'stange' | 'menge' | null
  resteinheit: string | null
  restBreiteMm: number | null
  restDickeMm: number | null
  aufkleberFehlt: boolean
}
/** `menge`: was dieser Auftrag noch braucht, `bestellt`: was der Kunde zur ganzen Position bestellt hat. */
export interface Kundenwunsch { menge?: number | null; bestellt?: number | null; artikel?: string | null; index?: string | null; storno?: boolean }
export interface Karte { nummer: number; behaelter: number; von: number; stand: number; gedrucktAm: string; gueltig: boolean }
export interface Fertigungsauftrag {
  nummer: string
  version: number
  art: Fertigungsart
  status: Fertigungsstatus
  artikel: string | null
  index: string | null
  zeichnungsnummer: string | null
  bezeichnung: string
  werkstoff: string | null
  masse: string | null
  oberflaeche: string | null
  menge: number
  einstellteile: number
  ausschussProzent: number
  fertigungsmenge: number
  endtermin: string | null
  partner?: string | null
  kunde?: string | null
  bestellnummer?: string | null
  auftrag?: string | null
  auftragsposition?: number | null
  kalkulation: number | null
  kalkulationsversion: number | null
  beistellung: boolean
  erstmuster: boolean
  zeugnis: string | null
  forderungen: { art: string; wert: string; text: string }[]
  wunsch: Kundenwunsch | null
  bemerkung: string | null
  freigegebenVon: string | null
  freigegebenAm: string | null
  abbruchgrund: string | null
  begonnen: boolean
  arbeitsgaenge: Gang[]
  material: Material[]
  halte: { grund: string; seit: string; vonHand: boolean }[]
  karten: Karte[]
  pruefung: Pruefzeile[]
  zeichnung: { dokument: string; version: number; dateiname: string } | null
  sollGesamtMin?: number
  istGesamtMin: number
  /** Stück, die von Hand angelegte derselben Position beitragen; dieser fertigt nur den Rest. */
  angerechnet?: Anrechnung[]
  /** `abweichung`: Stück, die mit allen Fertigungsaufträgen der Position mehr (über null) oder weniger eingeplant sind als bestellt. */
  bestellung?: { bestellt: number; geliefert: number; abweichung: number } | null
  /** Charge der gefertigten Teile. */
  fertigungslos: string | null
  neuerIndex: string | null
  indexGesperrt: boolean
  schonGemeldet: number
  /** Was am Material fehlt, bevor sich Stück melden lassen. */
  materialhinweis: string | null
  /** Warum Fertigungslos oder Reststück nicht als Charge dastehen. */
  abgleichhindernis: string | null
  /** Gute Stück, die nach dem, was fertig gemeldet ist, zur Menge fehlen. */
  fehlmenge: number
  /** Nur vor der Freigabe; der beste Vorschlag steht vorn. */
  planquellen: Planquelle[]
}
export interface Anrechnung { nummer: string; menge: number }
export interface Mengenzeile { topf: Topf; menge: number; grund?: string | null }
export interface Meldung {
  id: string
  gang: string
  gangnummer: string
  art: Meldungsart
  zeit: string
  quelle: 'Mensch' | 'Maschine'
  melder?: string
  person?: string | null
  phase: Zeitphase | null
  dauerMin: number
  grund: string | null
  begruendung: string | null
  /** Warum mehr Stück gemeldet sind, als Material zugeordnet war. */
  materialgrund?: string | null
  bemerkung: string | null
  zeilen: Mengenzeile[]
  storniert: boolean
  letzte: boolean
}
export interface Scan { fertigungsauftrag: Fertigungsauftrag; karte: number | null; kartenfehler: string | null; naechster: string | null; hinweis: string | null }
export interface Vorratszeile { nummer: string; gang: string; gangnummer: string; gangbezeichnung: string; arbeitsplatz: string | null; artikel: string | null; index: string | null; bezeichnung: string; offen: number; endtermin: string | null; ueberfaellig: boolean; status: Gangstatus; laeuftSeit: string | null; halt: boolean }
export interface Vorrat { plaetze: { nummer: string; bezeichnung: string; offen: number }[]; zeilen: Vorratszeile[] }
export interface Grund { schluessel: string; art: Grundart; bezeichnung: string; gesperrt: boolean; version: number }
export interface Gruppenzeile { gruppe: string; arbeitsplaetze: string[]; nurFertig: boolean; mitPerson: boolean }
/** `ohneChargeBis`: Übergang nach der Einführung; `null` = Chargenpflicht gilt. */
export interface Einstellung { version: number; ohneChargeBis: string | null; gruppen: Gruppenzeile[] }
/** `rest`: was der Position noch an Fertigungsaufträgen fehlt, wie in CO05; `abweichung` wie am Fertigungsauftrag. */
export interface Kundenposition { rest: number; abweichung: number; position: number; bezeichnung: string; artikel: string | null; index: string | null; menge: number; einheit: string; termin: string | null; fertigbar: boolean; ohne: boolean; fertigungsauftraege: string[] }
export interface Kundenauftrag { nummer: string; kunde?: string; positionen: Kundenposition[] }
/** Position, der ein Fertigungsauftrag fehlt, mit der Menge ohne einen; ohne das Recht auf den Kunden fehlen Auftrag, Position und Kunde. */
export interface Fehlzeile { auftrag?: string; auftragsposition?: number; kunde?: string; artikel: string | null; index: string | null; bezeichnung: string; menge: number; rest: number; einheit: string; termin: string | null; halt: boolean; frei: boolean; ausgeblendetVon: string | null; ausgeblendetAm: string | null; abweichung: number; fertigungsauftraege: string[] }
/** `abweichend`: es fehlt kein Fertigungsauftrag, aber die Menge weicht ab. `frei`: freie Teile, über die noch niemand entschieden hat; sie zählen nicht zu `offen`. */
export interface Fehlseite extends Listenseite<Fehlzeile> { offen: number; frei: number; ausgeblendet: number; abweichend: number }
export interface Positionswahl { auftrag: string; auftragsposition: number }
export interface Freigabeantwort { freigegeben: string[]; abgelehnt: { nummer: string; text: string }[] }

/** Rückmeldung, wie sie zum Server geht. Dieselbe noch einmal geschickt bucht nicht doppelt. */
export interface Rueckmeldung {
  schluessel: string
  arbeitsgang: string
  stand: number
  art: Meldungsart
  zeilen?: Mengenzeile[]
  grund?: string
  mehrgrund?: string
  materialgrund?: string
  dauerMin?: number
  karte?: number
  person?: string
}
export interface Meldeantwort { meldung: string; stand: number; schongebucht: boolean }
export interface Zuordnung { schluessel: string; karte?: number; charge?: string; material?: string; menge?: number; grund?: string }
export interface Restmeldung { schluessel: string; charge?: string; material?: string; menge?: number; laengeMm?: number; breiteMm?: number; dickeMm?: number }
export interface Materialantwort { buchung: string; text: string; schongebucht: boolean }
export interface Verfolgungszeile { nummer: string; status: Fertigungsstatus; artikel: string | null; index: string | null; bezeichnung: string; charge: string; masseKg: number; menge: number; gut: number; fertigungslos: string | null; kunde?: string | null; auftrag?: string | null; auftragsposition?: number | null }
export interface Verfolgung { charge: string; entstanden: string | null; auftraege: Verfolgungszeile[]; reste: string[] }
export interface Neuauftrag { art: Fertigungsart; auftrag?: string; position?: number; artikel?: string; index?: string; bezeichnung?: string; menge: number; endtermin?: string; bemerkung?: string; bekannt?: string[]; bestellt?: number }

// ---- Aufrufe ----

export const fertigungUrl = (f: Fertigungsfilter): string => listenUrl(A, { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getFertigungsauftraege = (f: Fertigungsfilter, signal?: AbortSignal) => anfrage<Fertigungsseite>('GET', fertigungUrl(f), undefined, signal)
export const getFertigungsauftrag = (nummer: string, signal?: AbortSignal) => anfrage<Fertigungsauftrag>('GET', pfad(nummer), undefined, signal)
export const legeAn = (e: Neuauftrag) => anfrage<Fertigungsauftrag>('POST', A, e)
export const legeAusAuftragAn = (auftrag: string) => anfrage<{ angelegt: string[] }>('POST', `${A}/aus-auftrag`, { auftrag })
export const getKundenauftrag = (nummer: string, signal?: AbortSignal) => anfrage<Kundenauftrag>('GET', `${F}/kundenauftraege/${encodeURIComponent(nummer)}`, undefined, signal)
export const ohneAuftragUrl = ({ ausgeblendet, frei, abweichend, seite, ...f }: { suche?: string; ausgeblendet?: boolean; frei?: boolean; abweichend?: boolean; sortierung?: string; seite?: number; groesse?: number }): string => listenUrl(`${F}/ohne-auftrag`, { ...f, ausgeblendet: ausgeblendet || undefined, frei: frei || undefined, abweichend: abweichend || undefined, seite: (seite ?? 1) > 1 ? seite : undefined })
export const getOhneAuftrag = (f: Parameters<typeof ohneAuftragUrl>[0], signal?: AbortSignal) => anfrage<Fehlseite>('GET', ohneAuftragUrl(f), undefined, signal)
const gewaehlte = (wahl: readonly Positionswahl[]) => ({ positionen: wahl.map(({ auftrag, auftragsposition }) => ({ auftrag, auftragsposition })) })
export const holeNach = (wahl: readonly Positionswahl[]) => anfrage<{ positionen: (Positionswahl & { angelegt: string[]; grund: string | null; angerechnet?: Anrechnung[] })[] }>('POST', `${F}/ohne-auftrag/anlegen`, gewaehlte(wahl))
export const blendeAus = (wahl: readonly Positionswahl[]) => anfrage<undefined>('POST', `${F}/ohne-auftrag/ausblenden`, gewaehlte(wahl))
export const blendeEin = (wahl: readonly Positionswahl[]) => anfrage<undefined>('POST', `${F}/ohne-auftrag/einblenden`, gewaehlte(wahl))
export const gibFrei = (auftraege: readonly { nummer: string; version: number }[]) => anfrage<Freigabeantwort>('POST', `${A}/freigeben`, { auftraege: auftraege.map(({ nummer, version }) => ({ nummer, version })) })
export const kartenUrl = (nummern: readonly string[]): string => listenUrl(`${A}/karten.pdf`, { nummern })
export type Schritt = 'arbeitsplan' | 'index' | 'abbrechen' | 'abschliessen' | 'kundenaenderung' | 'karten' | 'halt' | 'halt/aufheben'
export const fuehreAus = (a: Pick<Fertigungsauftrag, 'nummer' | 'version'>, schritt: Schritt, angaben: object = {}) => anfrage<Fertigungsauftrag>('POST', `${pfad(a.nummer)}/${schritt}`, { version: a.version, ...angaben })
export const getMeldungen = (nummer: string, signal?: AbortSignal) => anfrage<Meldung[]>('GET', `${pfad(nummer)}/meldungen`, undefined, signal)
export const getFertigungsaenderungen = (nummer: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${pfad(nummer)}/aenderungen`, undefined, signal)
export const scanne = (code: string, arbeitsplatz: string, signal?: AbortSignal) => anfrage<Scan>('GET', listenUrl(`${F}/scan/${encodeURIComponent(code)}`, { arbeitsplatz }), undefined, signal)
export const getVorrat = (arbeitsplatz: string, signal?: AbortSignal) => anfrage<Vorrat>('GET', listenUrl(`${F}/vorrat`, { arbeitsplatz }), undefined, signal)
export const melde = (m: Rueckmeldung) => anfrage<Meldeantwort>('POST', `${F}/rueckmeldungen`, m)
export const nimmZurueck = (id: string, k: { schluessel: string; stand: number; grund: string; zeilen?: Mengenzeile[]; dauerMin?: number; mehrgrund?: string }) => anfrage<Meldeantwort>('POST', `${F}/rueckmeldungen/${id}/storno`, k)
export const klaere = (gang: string, k: { schluessel: string; stand: number; topf: Topf; menge: number; grund?: string }) => anfrage<Meldeantwort>('POST', `${F}/arbeitsgaenge/${gang}/klaerung`, k)
export const ordneZu = (nummer: string, z: Zuordnung) => anfrage<Materialantwort>('POST', `${pfad(nummer)}/material`, z)
export const legeRestZurueck = (nummer: string, r: Restmeldung) => anfrage<Materialantwort>('POST', `${pfad(nummer)}/rest`, r)
const buchung = (id: string) => `${F}/materialbuchungen/${encodeURIComponent(id)}`
export const nimmMaterialZurueck = (id: string, k: { schluessel: string; grund?: string; verbraucht?: number; gemeldet?: number }) => anfrage<Materialantwort>('POST', `${buchung(id)}/storno`, k)
export const restaufkleberUrl = (id: string): string => `${buchung(id)}/aufkleber.pdf`
export const meldeGedruckt = (id: string) => anfrage<undefined>('POST', `${buchung(id)}/gedruckt`)
export const sperrkarteUrl = (nummer: string): string => `${pfad(nummer)}/sperrkarte.pdf`
export const getVerfolgung = (charge: string, signal?: AbortSignal) => anfrage<Verfolgung>('GET', `${F}/chargen/${encodeURIComponent(charge)}/verfolgung`, undefined, signal)
export const getGruende = (signal?: AbortSignal) => anfrage<Grund[]>('GET', `${F}/gruende`, undefined, signal)
export const pflegeGrund = (g: Grund) => anfrage<Grund[]>('PUT', `${F}/gruende/${encodeURIComponent(g.schluessel)}`, { version: g.version, art: g.art, bezeichnung: g.bezeichnung, gesperrt: g.gesperrt })
export const getEinstellung = (signal?: AbortSignal) => anfrage<Einstellung>('GET', `${F}/einstellung`, undefined, signal)
export const aendereEinstellung = (e: { version: number; nurFertig: string[]; mitPerson: string[]; ohneChargeBis: string | null }) => anfrage<Einstellung>('PUT', `${F}/einstellung`, e)

// ---- Anzeige ----

/** Tage bis zum letzten Tag einer Frist; am letzten 0, danach negativ. Beide als „2027-03-30“. */
export const resttage = (bis: string, heute: string): number => Math.round((Date.parse(bis) - Date.parse(heute)) / 86_400_000)
/** „45 min“, ab einer Stunde „1 h 45 min“. */
export function dauer(min: number): string {
  if (Math.abs(min) < 60) return `${formatNumber(min, Number.isInteger(min) || Math.abs(min) >= 10 ? 0 : 1)}\u00A0min`
  const ganz = Math.round(Math.abs(min))
  const rest = ganz % 60
  return `${min < 0 ? '-' : ''}${formatNumber(Math.floor(ganz / 60), 0)}\u00A0h${rest ? ` ${rest}\u00A0min` : ''}`
}
export const stueck = (n: number): string => `${formatNumber(n, 0)}\u00A0St`
export const mitIndex = (artikel: string | null, index: string | null): string => (artikel ? `${artikel}${index ? `/${index}` : ''}` : '')
const mitEinheit = (menge: number, einheit: string, zuschnitte: boolean): string => `${formatNumber(menge, Number.isInteger(menge) ? 0 : 3)}\u00A0${zuschnitte && einheit === 'STK' ? (menge === 1 ? 'Zuschnitt' : 'Zuschnitte') : einheitText(einheit)}`
const EINHEITEN: Readonly<Record<string, string>> = { STK: 'St', KG: 'kg', G: 'g', M: 'm', MM: 'mm', M2: 'm²', L: 'l' }
export const einheitText = (einheit: string): string => EINHEITEN[einheit] ?? einheit
export const kgGenau = (kg: number): string => `${formatNumber(kg, Number.isInteger(kg) ? 0 : 2)}\u00A0kg`
/** „27 Zuschnitte, 76,95 kg“. */
export const einsatztext = (e: Pick<Einsatz, 'menge' | 'einheit' | 'masseKg'>, zuschnitte: boolean): string => `${mitEinheit(e.menge, e.einheit, zuschnitte)}${e.masseKg > 0 && e.einheit !== 'KG' ? `, ${kgGenau(e.masseKg)}` : ''}`
export const offentext = (m: Pick<Material, 'offen' | 'bedarfseinheit' | 'zuschnitte'>): string => mitEinheit(m.offen, m.bedarfseinheit, m.zuschnitte)
/** Nur, was gemeldet ist: „98 gut, 2 Ausschuss“. */
export const mengentext = (m: Mengenstand): string =>
  ([['gut', m.gut], ['Ausschuss', m.ausschuss], ['Nacharbeit', m.nacharbeit], ['in Klärung', m.klaerung]] as const).filter(([, n]) => n !== 0).map(([t, n]) => `${formatNumber(n, 0)} ${t}`).join(', ')
export const zeilentext = (zeilen: readonly Mengenzeile[], gruende: ReadonlyMap<string, string>): string =>
  zeilen.map((z) => `${formatNumber(z.menge, 0)} ${z.topf === 'Gut' ? 'gut' : TOPF[z.topf]}${z.grund ? ` (${gruende.get(z.grund) ?? z.grund})` : ''}`).join(', ')
/** Übernehmen hieße hier: gar nicht weiterfertigen. */
export const beendet = (w: Kundenwunsch | null): boolean => w !== null && (w.storno === true || w.menge === 0)
/** Menge der Position, auch Bruchteile. */
const bestellmenge = (n: number): string => `${formatNumber(n, Number.isInteger(n) ? 0 : 3)}\u00A0St`
/** Was der Kunde jetzt will. Deckt dieser Auftrag nur einen Teil der Bestellung, stehen beide Mengen da. */
export function wunschtext(w: Kundenwunsch): string {
  if (w.storno) return 'Der Kunde hat storniert.'
  if (w.menge === 0) return w.bestellt == null ? 'Der Kunde braucht davon nichts mehr.' : `Bestellt sind jetzt ${bestellmenge(w.bestellt)}. Von diesem Auftrag ist nichts mehr nötig.`
  if (w.menge != null && w.bestellt != null && w.bestellt !== w.menge) return `Bestellt sind jetzt ${bestellmenge(w.bestellt)}${w.artikel ? ` vom Teil ${mitIndex(w.artikel, w.index ?? null)}` : ''}. Dieser Auftrag braucht davon ${stueck(w.menge)}.`
  const teile = [w.menge == null ? null : `${stueck(w.menge)}`, w.artikel ? `Teil ${mitIndex(w.artikel, w.index ?? null)}` : null].filter(Boolean)
  return `Der Kunde will jetzt ${teile.join(' und ')}.`
}
/** „15 St mehr eingeplant als bestellt“; ohne Abweichung leer. */
export const abweichungstext = (n: number): string => (n === 0 ? '' : `${stueck(Math.abs(n))} ${n > 0 ? 'mehr' : 'weniger'} eingeplant als bestellt`)
export const neuerSchluessel = (): string => {
  // randomUUID gibt es nur auf verschlüsselten Seiten; im Betrieb laufen Geräte auch ohne.
  if (typeof crypto.randomUUID === 'function') return crypto.randomUUID()
  const b = crypto.getRandomValues(new Uint8Array(16))
  b[6] = ((b[6] ?? 0) & 0x0f) | 0x40
  b[8] = ((b[8] ?? 0) & 0x3f) | 0x80
  const h = [...b].map((x) => x.toString(16).padStart(2, '0')).join('')
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`
}

// ---- Formular CO02 ----

export interface Gangform {
  key: string
  id: string | null
  nummer: string
  bezeichnung: string
  arbeitsplatz: string
  ruestzeitMin: string
  stueckzeitMin: string
  teileJeEinheit: string
  mannlos: boolean
  bedienanteil: number
  fremd: boolean
  lieferzeitAt: string
  programm: string
  werkzeugliste: string
  werkzeuglistenversion: number | null
  pruefmitteltyp: string
  personErfassen: boolean
  entfaellt: boolean
}
export interface Materialform { key: string; id: string | null; bezeichnung: string; artikel: string; werkstoff: string; masse: string; /** null: kein Zuschnitt, dann gilt die Menge je Teil. */ teileJeZuschnitt: string | null; kgJeZuschnitt: number | null; mengeJeTeil: string; einheit: string; verschnittProzent: string; beigestellt: boolean }
export interface Auftragsform { menge: string; einstellteile: string; ausschussProzent: string; endtermin: string; bemerkung: string; gaenge: Gangform[]; material: Materialform[] }

export const neuerGang = (key: string): Gangform => ({
  key, id: null, nummer: '', bezeichnung: '', arbeitsplatz: '', ruestzeitMin: '', stueckzeitMin: '', teileJeEinheit: '1', mannlos: false, bedienanteil: 1, fremd: false, lieferzeitAt: '', programm: '', werkzeugliste: '', werkzeuglistenversion: null, pruefmitteltyp: '', personErfassen: false, entfaellt: false,
})
export const neuesMaterial = (key: string): Materialform => ({ key, id: null, bezeichnung: '', artikel: '', werkstoff: '', masse: '', teileJeZuschnitt: null, kgJeZuschnitt: null, mengeJeTeil: '1', einheit: 'STK', verschnittProzent: '0', beigestellt: false })

export const formularZu = (a: Fertigungsauftrag): Auftragsform => ({
  menge: feldwert(a.menge), einstellteile: feldwert(a.einstellteile), ausschussProzent: feldwert(a.ausschussProzent), endtermin: a.endtermin ?? '', bemerkung: a.bemerkung ?? '',
  gaenge: a.arbeitsgaenge.map((g) => ({
    key: g.id, id: g.id, nummer: g.nummer, bezeichnung: g.bezeichnung, arbeitsplatz: g.arbeitsplatz ?? '', ruestzeitMin: feldwert(g.ruestzeitMin), stueckzeitMin: feldwert(g.stueckzeitMin), teileJeEinheit: feldwert(g.teileJeEinheit),
    mannlos: g.bedienanteil === 0 && !g.fremd, bedienanteil: g.bedienanteil, fremd: g.fremd, lieferzeitAt: feldwert(g.lieferzeitAt), programm: g.programm ?? '', werkzeugliste: g.werkzeugliste ?? '', werkzeuglistenversion: g.werkzeuglistenversion, pruefmitteltyp: g.pruefmitteltyp ?? '',
    personErfassen: g.personErfassen, entfaellt: g.status === 'Entfallen',
  })),
  material: a.material.map((m) => ({ key: m.id, id: m.id, bezeichnung: m.bezeichnung, artikel: m.artikel ?? '', werkstoff: m.werkstoff ?? '', masse: m.masse ?? '', teileJeZuschnitt: m.teileJeZuschnitt === null ? null : feldwert(m.teileJeZuschnitt), kgJeZuschnitt: m.kgJeZuschnitt, mengeJeTeil: feldwert(m.mengeJeTeil), einheit: m.einheit, verschnittProzent: feldwert(m.verschnittProzent), beigestellt: m.beigestellt })),
})

/** Eingabe für den Server; Felder, die keine Zahl enthalten, stehen in `fehler`. `zeiten`: Der Benutzer sieht die Vorgabezeiten, sonst bleiben sie unberührt. */
export function eingabeZu(f: Auftragsform, a: Fertigungsauftrag, grund: string, zeiten: boolean, zahl: (text: string) => number): { eingabe: object; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  const lies = (feld: string, text: string, leer: number | null): number | null => {
    if (!text.trim()) return leer
    const n = zahl(text)
    if (Number.isNaN(n)) { fehler[feld] = zahlmeldung(text, `„${text.trim()}“ ist keine Zahl.`); return null }
    return n
  }
  const ganz = (feld: string, text: string, leer: number | null): number | null => {
    const n = lies(feld, text, leer)
    if (n !== null && !Number.isInteger(n)) { fehler[feld] = 'Bitte eine ganze Zahl.'; return null }
    return n
  }
  const eingabe = {
    version: a.version, menge: ganz('menge', f.menge, null), einstellteile: ganz('einstellteile', f.einstellteile, 0), ausschussProzent: lies('ausschussProzent', f.ausschussProzent, 0), endtermin: f.endtermin || null, bemerkung: f.bemerkung.trim() || null, grund: grund.trim() || null,
    arbeitsgaenge: f.gaenge.map((g, i) => ({
      id: g.id, bezeichnung: g.bezeichnung.trim(), arbeitsplatz: g.arbeitsplatz.trim() || null, ...(zeiten ? { ruestzeitMin: lies(`arbeitsgaenge[${i}].ruestzeitMin`, g.ruestzeitMin, 0), stueckzeitMin: lies(`arbeitsgaenge[${i}].stueckzeitMin`, g.stueckzeitMin, 0) } : {}),
      teileJeEinheit: ganz(`arbeitsgaenge[${i}].teileJeEinheit`, g.teileJeEinheit, 1), bedienanteil: g.mannlos ? 0 : g.bedienanteil === 0 ? 1 : g.bedienanteil, fremd: g.fremd, lieferzeitAt: ganz(`arbeitsgaenge[${i}].lieferzeitAt`, g.lieferzeitAt, null),
      programm: g.programm.trim() || null, werkzeugliste: g.werkzeugliste.trim() || null, werkzeuglistenversion: g.werkzeuglistenversion, pruefmitteltyp: g.pruefmitteltyp.trim() || null, personErfassen: g.personErfassen, entfaellt: g.entfaellt,
    })),
    material: f.material.map((m, i) => ({
      id: m.id, bezeichnung: m.bezeichnung.trim(), artikel: m.artikel.trim() || null, werkstoff: m.werkstoff.trim() || null, masse: m.masse.trim() || null, teileJeZuschnitt: m.teileJeZuschnitt === null ? null : ganz(`material[${i}].teileJeZuschnitt`, m.teileJeZuschnitt, 1), kgJeZuschnitt: m.kgJeZuschnitt,
      mengeJeTeil: lies(`material[${i}].mengeJeTeil`, m.mengeJeTeil, 0), einheit: m.einheit.trim() || null, verschnittProzent: lies(`material[${i}].verschnittProzent`, m.verschnittProzent, 0), beigestellt: m.beigestellt,
    })),
  }
  return { eingabe, fehler }
}
export const aendere = (nummer: string, eingabe: object) => anfrage<Fertigungsauftrag>('PUT', pfad(nummer), eingabe)

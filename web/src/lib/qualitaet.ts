// Qualität (QM01–QM05, OQM1): Befunde, Reklamationen, Maßnahmen und der Fehlerkatalog. Stand, Fristen und Mengen rechnet nur der Server.
import type { BadgeTone } from '../components/StatusBadge'
import { anfrage, type Aenderung } from './api'
import type { Grundart } from './fertigung'
import { formatNumber, parseNumber, zahlmeldung } from './format'
import { listenUrl, type Listenseite } from './listenseite'

const Q = '/api/qualitaet'
const befund = (nummer: string) => `${Q}/befunde/${encodeURIComponent(nummer)}`
const reklamation = (nummer: string) => `${Q}/reklamationen/${encodeURIComponent(nummer)}`

export const SEHEN = 'qualitaet.befund.sehen'
export const ENTSCHEIDEN = 'qualitaet.befund.entscheiden'
export const ERTEILEN = 'qualitaet.sonderfreigabe.erteilen'
export const REKLAMATION = 'qualitaet.reklamation.bearbeiten'
export const BERICHT = 'qualitaet.bericht.ausgeben'
export const PARTNER = 'qualitaet.partner.sehen'
export const KOSTEN = 'qualitaet.kosten.sehen'
export const EINSTELLEN = 'qualitaet.einstellung.aendern'

export type Herkunft = 'Rueckmeldung' | 'Stoerung' | 'Intern' | 'Kunde' | 'Wareneingang'
export type Befundstatus = 'Offen' | 'Beantragt' | 'Entschieden' | 'Zurueckgenommen'
export type Entscheidart = 'InOrdnung' | 'Sonderfreigabe' | 'Nacharbeit' | 'Ausschuss'
type Entscheidstand = 'Beantragt' | 'Vorgemerkt' | 'Gebucht' | 'Abgelehnt' | 'Zurueckgenommen'
export type Verursacher = 'Eigen' | 'Lieferant' | 'Kunde'
export type Richtung = 'Kunde' | 'Lieferant' | 'Intern'
type Reklamationsstatus = 'Offen' | 'Abgeschlossen'
export type Massnahmenart = 'Sofort' | 'Abstellen' | 'Vorbeugen'
type Massnahmenstatus = 'Offen' | 'Pruefen' | 'Erledigt' | 'Unwirksam' | 'Entfallen'

export const HERKUNFT: Readonly<Record<Herkunft, string>> = { Rueckmeldung: 'Rückmeldung', Stoerung: 'Störknopf', Intern: 'von Hand', Kunde: 'Kunde', Wareneingang: 'Lieferant' }
export const BEFUNDSTATUS: Readonly<Record<Befundstatus, { text: string; tone: BadgeTone }>> = {
  Offen: { text: 'Zu entscheiden', tone: 'warning' }, Beantragt: { text: 'Freigabe beantragt', tone: 'information' }, Entschieden: { text: 'Entschieden', tone: 'positive' }, Zurueckgenommen: { text: 'Zurückgenommen', tone: 'neutral' },
}
export const ENTSCHEID: Readonly<Record<Entscheidart, string>> = { InOrdnung: 'In Ordnung', Nacharbeit: 'Nacharbeit', Ausschuss: 'Ausschuss', Sonderfreigabe: 'Sonderfreigabe' }
export const ENTSCHEIDSTAND: Readonly<Record<Entscheidstand, { text: string; tone: BadgeTone }>> = {
  Beantragt: { text: 'Beantragt', tone: 'information' }, Vorgemerkt: { text: 'Noch nicht gebucht', tone: 'warning' }, Gebucht: { text: 'Gilt', tone: 'positive' }, Abgelehnt: { text: 'Abgelehnt', tone: 'negative' }, Zurueckgenommen: { text: 'Zurückgenommen', tone: 'neutral' },
}
export const VERURSACHER: Readonly<Record<Verursacher, string>> = { Eigen: 'Eigene Fertigung', Lieferant: 'Lieferant', Kunde: 'Kunde' }
export const RICHTUNG: Readonly<Record<Richtung, string>> = { Kunde: 'vom Kunden', Lieferant: 'an Lieferant', Intern: 'intern' }
export const REKLAMATIONSSTATUS: Readonly<Record<Reklamationsstatus, { text: string; tone: BadgeTone }>> = { Offen: { text: 'Offen', tone: 'warning' }, Abgeschlossen: { text: 'Abgeschlossen', tone: 'positive' } }
export const MASSNAHMENART: Readonly<Record<Massnahmenart, string>> = { Sofort: 'Sofortmaßnahme', Abstellen: 'Abstellmaßnahme', Vorbeugen: 'Vorbeugung' }
export const MASSNAHMENSTATUS: Readonly<Record<Massnahmenstatus, { text: string; tone: BadgeTone }>> = {
  Offen: { text: 'Offen', tone: 'warning' }, Pruefen: { text: 'Wirkung prüfen', tone: 'information' }, Erledigt: { text: 'Erledigt', tone: 'positive' }, Unwirksam: { text: 'Nicht wirksam', tone: 'negative' }, Entfallen: { text: 'Entfallen', tone: 'neutral' },
}

export interface Grundwahl { schluessel: string; art: Grundart; bezeichnung: string }
/** Arbeitsgang mit guten Stück, die sich sperren lassen. */
export interface Gangwahl { id: string; nummer: string; bezeichnung: string; gut: number }

export interface Befundzeile {
  nummer: string
  version: number
  herkunft: Herkunft
  status: Befundstatus
  fehler: string
  menge: number | null
  offen: number
  fertigungsauftrag: string | null
  arbeitsgang: string | null
  arbeitsplatz: string | null
  artikel: string | null
  index: string | null
  charge: string | null
  gesperrt: boolean
  reklamation: string | null
  gemeldetAm: string
}
export interface Befundseite extends Listenseite<Befundzeile> { aehnlich: boolean; zahlen: Partial<Record<string, number>> }

export interface Entscheid {
  id: string
  nr: number
  art: Entscheidart
  stand: Entscheidstand
  menge: number | null
  grund: string | null
  auflage: string | null
  /** Der Fertigungsauftrag war schon zu: nur vermerkt. */
  ohneBuchung: boolean
  beantragtVon: string | null
  beantragtAm: string | null
  entschiedenVon: string | null
  entschiedenAm: string | null
  /** Beantragt und erteilt von derselben Person. */
  allein: boolean
  bemerkung: string | null
  darfErteilen: boolean
}
export interface Befund {
  nummer: string
  version: number
  herkunft: Herkunft
  status: Befundstatus
  fehlerart: string
  fehler: string
  /** null: Wie viele Stück es sind, weiß noch niemand. */
  menge: number | null
  offen: number
  verursacher: Verursacher
  beschreibung: string | null
  fertigungsauftrag: string | null
  arbeitsgang: string | null
  arbeitsplatz: string | null
  artikel: string | null
  index: string | null
  bezeichnung: string | null
  charge: string | null
  reklamation: string | null
  auftragGesperrt: boolean
  chargeGesperrt: boolean
  gemeldetAm: string
  gemeldetVon: string | null
  entscheide: Entscheid[]
  gruende: Grundwahl[]
  arbeitsgaenge: Gangwahl[]
  alleinFreigeben: boolean
  hinweis: string | null
}

export interface Reklamationszeile {
  nummer: string
  version: number
  richtung: Richtung
  status: Reklamationsstatus
  /** Fehlt ohne das Recht. */
  partnername?: string | null
  artikel: string | null
  index: string | null
  fehler: string | null
  eingang: string
  frist: string
  ueberfaellig: boolean
  offeneMassnahmen: number
  berechtigt: boolean | null
  kostenEuro?: number | null
}
export interface Reklamationsseite extends Listenseite<Reklamationszeile> { zahlen: Partial<Record<string, number>> }
export interface Massnahme {
  nr: number
  art: Massnahmenart
  status: Massnahmenstatus
  text: string
  personId: string | null
  person: string | null
  frist: string
  ueberfaellig: boolean
  erledigtAm: string | null
  erledigtVon: string | null
  pruefenAm: string | null
  wirksam: boolean | null
  pruefergebnis: string | null
  geprueftAm: string | null
  geprueftVon: string | null
  /** Der angemeldete Benutzer ist verantwortlich. */
  mir: boolean
}
export interface Befundkurz { nummer: string; status: Befundstatus; fehler: string; menge: number | null; artikel: string | null; index: string | null; bezeichnung: string | null; charge: string | null; fertigungsauftrag: string | null; beschreibung: string | null }
export interface Reklamation {
  nummer: string
  version: number
  richtung: Richtung
  status: Reklamationsstatus
  /** Partner, Kundenauftrag und Nummer der anderen Seite fehlen ohne das Recht. */
  partner?: string | null
  partnername?: string | null
  auftrag?: string | null
  fremdreferenz?: string | null
  eingang: string
  frist: string
  ueberfaellig: boolean
  team: string | null
  ursache: string | null
  abschluss: string | null
  berechtigt: boolean | null
  kostenEuro?: number | null
  erstelltVon: string
  abgeschlossenAm: string | null
  abgeschlossenVon: string | null
  dokument: string | null
  dokumentversion: number | null
  berichtversion: number
  berichtAm: string | null
  befunde: Befundkurz[]
  massnahmen: Massnahme[]
  /** Was dem Abschluss als berechtigt noch fehlt. */
  hindernisse: string[]
  wirksamkeitTage: number
}
export interface Massnahmenzeile { reklamation: string; nr: number; art: Massnahmenart; status: Massnahmenstatus; text: string; person: string | null; frist: string; pruefenAm: string | null; ueberfaellig: boolean }
export interface Fehlerart { schluessel: string; art: Grundart; bezeichnung: string; gesperrt: boolean; mitBefund: boolean; abWerk: boolean; version: number }
export interface Qualitaetseinstellung { version: number; alleinFreigeben: boolean; fristTage: number; wirksamkeitTage: number }
export interface Auftragsvorschlag { nummer: string; artikel: string | null; index: string | null; bezeichnung: string; arbeitsgaenge: Gangwahl[] }

/** Was die Erfassung schickt; Leeres fällt weg. */
export interface Meldeeingabe {
  schluessel: string
  fehlerart: string
  menge?: number
  beschreibung?: string
  fertigungsauftrag?: string
  arbeitsgang?: string
  artikel?: string
  index?: string
  charge?: string
  richtung?: Richtung
  partner?: string
  partnername?: string
  auftrag?: string
  fremdreferenz?: string
  frist?: string
}

type Filter = Readonly<Record<string, string | number | undefined>>
const ersteSeite = (f: Filter): Filter => ({ ...f, seite: Number(f.seite ?? 1) > 1 ? f.seite : undefined })
export const befundUrl = (f: Filter): string => listenUrl(`${Q}/befunde`, ersteSeite(f))
export const reklamationUrl = (f: Filter): string => listenUrl(`${Q}/reklamationen`, ersteSeite(f))
export const massnahmenUrl = (f: Filter): string => listenUrl(`${Q}/massnahmen`, ersteSeite(f))
export const getBefunde = (f: { nummern?: string[]; zustand?: string; groesse?: number; fertigungsauftrag?: string }, signal?: AbortSignal) => anfrage<Befundseite>('GET', listenUrl(`${Q}/befunde`, f), undefined, signal)
export const getReklamationen = (f: { nummern?: string[]; zustand?: string; groesse?: number }, signal?: AbortSignal) => anfrage<Reklamationsseite>('GET', listenUrl(`${Q}/reklamationen`, f), undefined, signal)

export const getFehlerwahl = (signal?: AbortSignal) => anfrage<Grundwahl[]>('GET', `${Q}/fehlerwahl`, undefined, signal)
export const getAuftragsvorschlag = (nummer: string, signal?: AbortSignal) => anfrage<Auftragsvorschlag>('GET', `${Q}/fertigungsauftraege/${encodeURIComponent(nummer)}`, undefined, signal)
export const meldeBefund = (e: Meldeeingabe) => anfrage<{ nummer: string; hinweis?: string | null }>('POST', `${Q}/befunde`, e)

export const getBefund = (nummer: string, signal?: AbortSignal) => anfrage<Befund>('GET', befund(nummer), undefined, signal)
export const getBefundaenderungen = (nummer: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${befund(nummer)}/aenderungen`, undefined, signal)
export const aendereBefund = (b: Befund, f: Befundform) => anfrage<Befund>('PUT', befund(b.nummer), { version: b.version, ...f })
export const entscheide = (b: Befund, e: { schluessel: string; art: Entscheidart; menge: number | null; grund?: string; auflage?: string }) => anfrage<Befund>('POST', `${befund(b.nummer)}/entscheide`, { version: b.version, ...e })
export const bucheEntscheid = (b: Befund, id: string) => anfrage<Befund>('POST', `${befund(b.nummer)}/entscheide/${id}/buchen`)
export const gibFrei = (b: Befund, id: string, erteilt: boolean, bemerkung?: string) => anfrage<Befund>('POST', `${befund(b.nummer)}/entscheide/${id}/freigabe`, { version: b.version, erteilt, bemerkung })
export const setzeSperre = (b: Befund, auftrag: boolean, charge: boolean) => anfrage<Befund>('PUT', `${befund(b.nummer)}/sperre`, { version: b.version, auftrag, charge })
export const sperreStueck = (b: Befund, schluessel: string, arbeitsgang: string, menge: number) => anfrage<Befund>('POST', `${befund(b.nummer)}/sperrmenge`, { schluessel, version: b.version, arbeitsgang, menge })
export const reklamiere = (b: Befund, schluessel: string, ziel: { nummer: string } | { richtung: Richtung; partner?: string; partnername?: string }) => anfrage<{ nummer: string }>('POST', `${befund(b.nummer)}/reklamation`, { schluessel, version: b.version, ...ziel })
export const sperrkarteUrl = (nummer: string): string => `${befund(nummer)}/sperrkarte.pdf`

export const getReklamation = (nummer: string, signal?: AbortSignal) => anfrage<Reklamation>('GET', reklamation(nummer), undefined, signal)
export const getReklamationsaenderungen = (nummer: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${reklamation(nummer)}/aenderungen`, undefined, signal)
export const aendereReklamation = (r: Reklamation, e: object) => anfrage<Reklamation>('PUT', reklamation(r.nummer), { version: r.version, ...e })
export const schliesseAb = (r: Reklamation, berechtigt: boolean, abschluss: string) => anfrage<Reklamation>('POST', `${reklamation(r.nummer)}/abschluss`, { version: r.version, berechtigt, abschluss })
export const oeffneWieder = (r: Reklamation) => anfrage<Reklamation>('POST', `${reklamation(r.nummer)}/oeffnen`, { version: r.version })
export const berichtUrl = (nummer: string): string => `${reklamation(nummer)}/bericht.pdf`
export const gibBerichtAus = (r: Reklamation) => anfrage<Reklamation>('POST', `${reklamation(r.nummer)}/bericht`, { version: r.version })
export interface Massnahmeneingabe { art: string; text: string; person: string | null; frist: string | null; pruefenAm: string | null }
/** Ohne Nummer eine neue. */
export const sichereMassnahme = (r: Reklamation, nr: number | null, e: Massnahmeneingabe) => anfrage<Reklamation>(nr === null ? 'POST' : 'PUT', `${reklamation(r.nummer)}/massnahmen${nr === null ? '' : `/${nr}`}`, { version: r.version, ...e })
export const massnahmenschritt = (r: Reklamation, nr: number, schritt: 'erledigt' | 'entfallen') => anfrage<Reklamation>('POST', `${reklamation(r.nummer)}/massnahmen/${nr}/${schritt}`, { version: r.version })
export const beurteile = (r: Reklamation, nr: number, wirksam: boolean, ergebnis: string) => anfrage<Reklamation>('POST', `${reklamation(r.nummer)}/massnahmen/${nr}/wirksamkeit`, { version: r.version, wirksam, ergebnis })
export const getPersonen = (signal?: AbortSignal) => anfrage<{ id: string; name: string }[]>('GET', `${Q}/personen`, undefined, signal)

export const getQualitaetseinstellung = (signal?: AbortSignal) => anfrage<Qualitaetseinstellung>('GET', `${Q}/einstellung`, undefined, signal)
export const aendereQualitaetseinstellung = (e: object) => anfrage<Qualitaetseinstellung>('PUT', `${Q}/einstellung`, e)
export const getFehlerarten = (signal?: AbortSignal) => anfrage<Fehlerart[]>('GET', `${Q}/fehlerarten`, undefined, signal)
export const pflegeFehlerart = (f: Pick<Fehlerart, 'schluessel' | 'version' | 'art' | 'bezeichnung' | 'gesperrt' | 'mitBefund'>) =>
  anfrage<Fehlerart[]>('PUT', `${Q}/fehlerarten/${encodeURIComponent(f.schluessel)}`, { version: f.version, art: f.art, bezeichnung: f.bezeichnung, gesperrt: f.gesperrt, mitBefund: f.mitBefund })

// ---------- Formulare ----------

export interface Befundform { fehlerart: string; beschreibung: string; verursacher: string; artikel: string; index: string; charge: string }
export const LEERER_BEFUND: Befundform = { fehlerart: '', beschreibung: '', verursacher: 'Eigen', artikel: '', index: '', charge: '' }
export const befundformAus = (b: Befund): Befundform => ({ fehlerart: b.fehlerart, beschreibung: b.beschreibung ?? '', verursacher: b.verursacher, artikel: b.artikel ?? '', index: b.index ?? '', charge: b.charge ?? '' })

export interface Reklamationsform { auftrag: string; fremdreferenz: string; frist: string; team: string; ursache: string; abschluss: string; kosten: string }
export const LEERE_REKLAMATION: Reklamationsform = { auftrag: '', fremdreferenz: '', frist: '', team: '', ursache: '', abschluss: '', kosten: '' }
export const reklamationsformAus = (r: Reklamation): Reklamationsform => ({
  auftrag: r.auftrag ?? '', fremdreferenz: r.fremdreferenz ?? '', frist: r.frist, team: r.team ?? '', ursache: r.ursache ?? '', abschluss: r.abschluss ?? '', kosten: r.kostenEuro == null ? '' : formatNumber(r.kostenEuro),
})
/** Kosten schickt nur, wer sie sieht; sonst ließe der Server sie ohnehin stehen. */
export function reklamationseingabe(f: Reklamationsform, mitKosten: boolean): { eingabe: object; fehler: Record<string, string> } {
  const { kosten, ...rest } = f
  const n = kosten.trim() ? parseNumber(kosten) : null
  const falsch = mitKosten && n !== null && Number.isNaN(n)
  return { eingabe: { ...rest, frist: f.frist || null, ...(mitKosten && !falsch ? { kostenEuro: n } : {}) }, fehler: falsch ? { kostenEuro: zahlmeldung(kosten, 'Bitte einen Betrag wie 86,40.') } : {} }
}

/** Ganze Stückzahl aus einem Feld; null, wenn es keine ist. */
export const stueckzahl = (text: string): number | null => { const n = parseNumber(text); return Number.isInteger(n) && n >= 1 ? n : null }

/** Gescannte Karte („FA4000001-02“) oder getippte Nummer; die Nummer der Karte spielt hier keine Rolle. */
export const auftragsnummer = (code: string): string => /^(?:FA)?(\d{4,})(?:[-/]\d+)?$/i.exec(code.trim())?.[1] ?? code.trim()

/** Gründe zum Antippen: erst was Ausschuss macht, dann Unklares, dann Nacharbeit; der Grund des Befunds steht vorn. */
const REIHE: readonly string[] = ['Ausschuss', 'Klaerung', 'Nacharbeit']
export const geordnet = (gruende: readonly Grundwahl[]): Grundwahl[] => [...gruende].sort((a, b) => REIHE.indexOf(a.art) - REIHE.indexOf(b.art))
export const gruendeZu = (gruende: readonly Grundwahl[], art: Entscheidart, zuerst = ''): Grundwahl[] => gruende.filter((g) => g.art === art).sort((a, b) => Number(b.schluessel === zuerst) - Number(a.schluessel === zuerst))

/** „Späne in der Bohrung“ → „E_SPAENE_IN_DER_BOHRUNG“, und daneben frei. */
export function fehlerschluessel(text: string, vergeben: readonly { schluessel: string }[]): string {
  const basis = `E_${text.toUpperCase().replace(/Ä/g, 'AE').replace(/Ö/g, 'OE').replace(/Ü/g, 'UE').replace(/ß|ẞ/g, 'SS').replace(/[^A-Z0-9]+/g, '_').replace(/^_+|_+$/g, '').slice(0, 34)}`
  let schluessel = basis
  for (let n = 2; vergeben.some((g) => g.schluessel === schluessel); n++) schluessel = `${basis.slice(0, 36)}_${n}`
  return schluessel
}

// Geschäftspartner (BP01–BP03, OBB8): Typen, Aufrufe und reine Formularfunktionen. Was fehlt, was wirkt und was doppelt ist, sagt der Server;
// Felder ohne Feldrecht (Kontakte, Konditionen) fehlen in der Antwort.
import { anfrage, type Aenderung } from './api'
import { formatDate } from './datum'
import { formatNumber, parseNumber, zahlmeldung } from './format'
import { listenUrl, type Listenseite } from './listenseite'
import { zahlText } from './material'

const P = '/api/partner'
const get = <T,>(url: string, signal?: AbortSignal) => anfrage<T>('GET', url, undefined, signal)

export type Partnerrolle = 'Kunde' | 'Lieferant' | 'Fremdbearbeiter' | 'Spediteur'
export type Rollenstatus = 'Interessent' | 'Angefragt' | 'Aktiv'
export type Sperrart = 'Auftragssperre' | 'Liefersperre' | 'Bestellsperre' | 'Stammsatzsperre'
export type Adressart = 'Haupt' | 'Rechnung' | 'Liefer' | 'Abhol'
export const PARTNERROLLEN: readonly Partnerrolle[] = ['Kunde', 'Lieferant', 'Fremdbearbeiter', 'Spediteur']
export const ADRESSART: Readonly<Record<Adressart, string>> = { Haupt: 'Hauptadresse', Rechnung: 'Rechnungsadresse', Liefer: 'Lieferadresse', Abhol: 'Abholadresse' }
export const SPERRE: Readonly<Record<Sperrart, string>> = { Auftragssperre: 'Auftragssperre', Liefersperre: 'Liefersperre', Bestellsperre: 'Bestellsperre', Stammsatzsperre: 'Stammsatz gesperrt' }

export interface Wahl { wert: string; text: string }
export interface Vorgabedefinition extends Wahl { eingabe: 'Wahl' | 'Mehrfach' | 'Prozent'; werte: Wahl[]; automatisch: boolean; pruefpunkt: string }
export interface Partnerstamm {
  laender: (Wahl & { eu: boolean; sprache: string })[]
  sprachen: Wahl[]
  waehrungen: string[]
  steuerfaelle: Wahl[]
  adressarten: Wahl[]
  aufgaben: Wahl[]
  belege: Wahl[]
  versandarten: Wahl[]
  verfahren: Wahl[]
  sperren: Wahl[]
  sperrgruende: Wahl[]
  vorgaben: Vorgabedefinition[]
}

export interface RolleKurz { rolle: Partnerrolle; status: Rollenstatus }
export interface PartnerZeile {
  id: string
  nummer: string
  name: string
  name2: string | null
  kurzname: string
  plz: string | null
  ort: string | null
  land: string
  telefon?: string | null
  rollen: RolleKurz[]
  sperren: Sperrart[]
  /** Grund der Stammsatzsperre; fehlt ohne Feldrecht Konditionen. */
  sperrgrund?: string | null
  /** Die getippte Zahl steht nur in Telefon oder Buchungsnummer. */
  nurVorschlag?: boolean
  betreuer: string | null
  geaendertAm: string
}

export interface Rolle extends RolleKurz {
  zahlungsbedingung?: string | null
  lieferbedingung?: string | null
  versandart: string | null
  regelspediteur: string | null
  unsereKundennummer?: string | null
  mindestbestellwertEuro?: number | null
  /** Eigener Mindestauftragswert des Kunden; null = Standard, 0 = keiner. */
  mindestauftragswertEuro?: number | null
  regelLieferzeitTage: number | null
  verfahren: string[]
  /** Was zum Status „aktiv“ fehlt. */
  fehlt?: string[]
}
export interface Adresse {
  id: string
  nummer: number
  art: Adressart
  bezeichnung: string | null
  empfaenger: string | null
  strasse: string | null
  zusatz: string | null
  plz: string | null
  ort: string | null
  land: string
  anlieferzeiten: string | null
  fahrerhinweis: string | null
  rechnungsEMail?: string | null
  eRechnungKennung?: string | null
  vorgabe: boolean
  nichtMehrVerwenden: boolean
  version: number
}
export interface Ansprechpartner {
  id: string
  nummer: number
  name: string
  aufgaben: string[]
  telefon: string | null
  mobil: string | null
  eMail: string | null
  sprache: string | null
  adresse: number | null
  vorgabeFuer: string[]
  bemerkung: string | null
  inaktiv: boolean
  anonymisiertAm: string | null
  version: number
}
export interface Sperre { id: string; art: Sperrart; artText: string; sperrgrund?: string; sperrtext?: string | null; bis: string | null; wirksam: boolean; gesetztAm: string; gesetztVon: string; version: number }
export interface Wirkung { vorhaben: 'Angebot' | 'Auftrag' | 'Lieferschein' | 'Bestellung' | 'Wareneingang'; zulaessigkeit: 'Frei' | 'Warnung' | 'Gesperrt'; meldung: string | null }
export interface Vorgabe {
  id: string
  art: string
  artText: string
  wert: string
  wertText: string
  zusatz: string | null
  lieferadresse: number | null
  artikel: string | null
  geltung: 'Kunde' | 'Lieferadresse' | 'Artikel'
  herkunft: string
  gueltigAb: string
  quelle: string | null
  automatisch: boolean
  pruefpunkt: string
  /** Folgerung, die ein Mensch umsetzt, z. B. Artikel chargenpflichtig machen. */
  vorschlag: string | null
  geaendertVon: string
  geaendertAm: string
  version: number
}
export interface Partner {
  id: string
  nummer: string
  name: string
  name2: string | null
  kurzname: string
  land: string
  sprache: string | null
  spracheWirksam: string
  waehrung: string
  betreuerId: string | null
  betreuer: string | null
  telefon?: string | null
  eMail?: string | null
  ustIdNr?: string | null
  steuernummer?: string | null
  steuerfall?: string | null
  steuerfallWirksam?: string | null
  debitorennummer?: string | null
  kreditorennummer?: string | null
  bemerkung: string | null
  dublettengrund: string | null
  ersetztDurch: string | null
  rollen: Rolle[]
  adressen: Adresse[]
  ansprechpartner?: Ansprechpartner[]
  sperren: Sperre[]
  wirkungen: Wirkung[]
  vorgaben: Vorgabe[]
  /** Gilt für Kunden ohne eigenen Wert; nur mit dem Feldrecht Konditionen. */
  mindestauftragswertStandardEuro?: number
  erstelltAm: string
  geaendertAm: string
  version: number
}

export interface Bedingung {
  id: string
  art: 'Zahlung' | 'Lieferung'
  schluessel: string
  bezeichnung: string
  tageNetto: number | null
  skontoProzent: number | null
  skontoTage: number | null
  ort: string | null
  belegtext: string | null
  belegtextEn: string | null
  vorgabe: boolean
  gesperrt: boolean
  verwendet: number
  version: number
}

export interface Dublettenanfrage { name: string; ort?: string; land?: string; ustIdNr?: string; eMail?: string; telefon?: string; ohne?: string }
export interface Dublette { nummer: string; name: string; plz: string | null; ort: string | null; rollen: RolleKurz[]; gesperrt: boolean; stufe: 'Moeglich' | 'Wahrscheinlich' | 'Sicher'; gruende: string[] }
export interface Rezyklatpruefung { kunde: string; zulaessig: boolean; anteilProzent: number; begruendung: string; ursachen: string[]; vorgabe: { wertText: string; herkunft: string; quelle: string | null } | null; hinweis: string | null }

export interface Partnerfilter { suche?: string; rolle?: string; status?: string; betreuer?: string; gesperrte?: boolean; nummern?: readonly string[]; sortierung?: string; seite?: number; groesse?: number }
export const partnerUrl = (f: Partnerfilter): string => listenUrl(P, { ...f, gesperrte: f.gesperrte || undefined, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getPartnerliste = (f: Partnerfilter, signal?: AbortSignal) => get<Listenseite<PartnerZeile>>(partnerUrl(f), signal)
export const getPartnerstamm = (signal?: AbortSignal) => get<Partnerstamm>(`${P}/stamm`, signal)
export const getPartner = (nummer: string, signal?: AbortSignal) => get<Partner>(`${P}/nummer/${encodeURIComponent(nummer)}`, signal)
export const getBetreuer = (signal?: AbortSignal) => get<{ id: string; name: string }[]>(`${P}/betreuer`, signal)
export const getPartnerAenderungen = async (id: string, signal?: AbortSignal) => (await get<Aenderung[]>(`${P}/${id}/aenderungen`, signal)).map(mitTeil)
export const deletePartner = (id: string, version: number) => anfrage<void>('DELETE', `${P}/${id}?version=${version}`)
const glatt = (t: string | null | undefined) => (t ?? '').trim().replace(/\s+/g, ' ').toLowerCase()
/** Gleicher Name am gleichen Ort (oder ohne Ort eingegeben): fast immer dieselbe Firma. */
export function gleicherPartner(neu: { name: string; ort: string }, d: Pick<Dublette, 'name' | 'ort' | 'plz'>): boolean {
  const [, plz = '', ort = ''] = /^(\d{4,5}(?=\s|$))?\s*(.*)$/.exec(glatt(neu.ort)) ?? []
  return glatt(neu.name) === glatt(d.name) && (!plz || !d.plz || plz === d.plz.trim()) && (!ort || ort === glatt(d.ort))
}
export const sucheDubletten = (a: Dublettenanfrage, signal?: AbortSignal) => anfrage<Dublette[]>('POST', `${P}/dubletten`, a, signal)
export const aktiviereRolle = (p: Partner, rolle: Partnerrolle) => anfrage<Partner>('POST', `${P}/${p.id}/rollen/${rolle}/aktivieren`, { version: p.version })
export const pruefeRezyklatFuerKunde = (kunde: string, charge: string, lieferadresse?: string) => get<Rezyklatpruefung>(listenUrl(`${P}/rezyklat/pruefung`, { kunde, charge, lieferadresse }))

export type Teilart = 'adressen' | 'ansprechpartner' | 'vorgaben' | 'sperren'
/** Teil anlegen (`id` null) oder ändern; Antwort ist der ganze Partner. */
export const sichereTeil = (p: Partner, teil: Teilart, id: string | null, eingabe: unknown) => anfrage<Partner>(id ? 'PUT' : 'POST', `${P}/${p.id}/${teil}${id ? `/${id}` : ''}`, eingabe)
export const hebeSperreAuf = (p: Partner, s: Sperre, grund: string) => anfrage<Partner>('POST', `${P}/${p.id}/sperren/${s.id}/aufheben`, { version: s.version, grund })
export const entferneVorgabe = (p: Partner, v: Vorgabe, grund: string) => anfrage<Partner>('POST', `${P}/${p.id}/vorgaben/${v.id}/entfernen`, { version: v.version, grund })
export const anonymisiere = (p: Partner, a: Ansprechpartner) => anfrage<Partner>('POST', `${P}/${p.id}/ansprechpartner/${a.id}/anonymisieren`, { version: a.version })

export const getBedingungen = (signal?: AbortSignal) => get<Bedingung[]>(`${P}/bedingungen`, signal)
export const sichereBedingung = (id: string | null, e: unknown) => anfrage<Bedingung>(id ? 'PUT' : 'POST', `${P}/bedingungen${id ? `/${id}` : ''}`, e)
/** Standard für Kunden ohne eigenen Mindestauftragswert (netto, €). */
export interface Partnereinstellung { mindestauftragswertEuro: number; version: number }
export const getPartnereinstellung = (signal?: AbortSignal) => get<Partnereinstellung>(`${P}/einstellung`, signal)
export const updatePartnereinstellung = (e: Partnereinstellung) => anfrage<Partnereinstellung>('PUT', `${P}/einstellung`, e)
export const deleteBedingung = (b: Bedingung) => anfrage<void>('DELETE', `${P}/bedingungen/${b.id}?version=${b.version}`)

// ---------- Texte ----------

export const statusText = (s: Rollenstatus): string => (s === 'Aktiv' ? 'aktiv' : s)
/** „Kunde · Lieferant (Angefragt)“: aktiv ist der Regelfall und steht nicht dabei; ein Interessent ist keiner, der „Kunde“ heißen soll. */
export const rollenText = (rollen: readonly RolleKurz[]): string =>
  rollen.map((r) => (r.status === 'Interessent' ? 'Interessent' : r.status === 'Aktiv' ? r.rolle : `${r.rolle} (angefragt)`)).join(' · ')
/** „gesperrt: Zahlungsverzug“; der Grund nur mit Feldrecht. null, wenn der Stammsatz nicht gesperrt ist. */
export const sperrText = (p: { sperren: readonly Sperrart[]; sperrgrund?: string | null }): string | null =>
  p.sperren.includes('Stammsatzsperre') ? ['gesperrt', p.sperrgrund].filter(Boolean).join(': ') : null
export const ortText = (p: { plz: string | null; ort: string | null }): string => [p.plz, p.ort].filter(Boolean).join(' ') || '–'
/** „Musterweg 1, 00001 Musterstadt“; im Ausland mit Länderkürzel vor der PLZ. */
export const adresszeile = (a: Adresse): string => [a.strasse, a.zusatz, [[a.land === 'DE' ? null : a.land, a.plz].filter(Boolean).join('-'), a.ort].filter(Boolean).join(' ')].filter(Boolean).join(', ')
export const textZu = (liste: readonly Wahl[] | undefined, wert: string | null | undefined): string => liste?.find((w) => w.wert === wert)?.text ?? wert ?? '–'

/** Welcher Teil sich geändert hat, steht in der Aktion: „Ansprechpartner 1: Geändert“, „Vorgabe Rezyklat: Angelegt“. */
export function mitTeil(a: Aenderung): Aenderung {
  const [, teil] = a.objektschluessel.split('/')
  return teil ? { ...a, teil: `${a.objektart} ${teil}` } : a
}

// ---------- Formular Kopf und Rollen ----------

export interface RolleFormular {
  rolle: Partnerrolle
  zahlungsbedingung: string
  lieferbedingung: string
  versandart: string
  regelspediteur: string
  unsereKundennummer: string
  mindestbestellwertEuro: string
  /** Nur Kunde; leer = es gilt der Standard. */
  mindestauftragswertEuro: string
  regelLieferzeitTage: string
  verfahren: string[]
}
export interface PartnerFormular {
  name: string
  name2: string
  kurzname: string
  land: string
  sprache: string
  waehrung: string
  betreuerId: string
  telefon: string
  eMail: string
  ustIdNr: string
  steuernummer: string
  steuerfall: string
  debitorennummer: string
  kreditorennummer: string
  bemerkung: string
  dublettengrund: string
  rollen: RolleFormular[]
}
export type Feldfehler = Readonly<Record<string, string | undefined>>

export const leereRolle = (rolle: Partnerrolle): RolleFormular => ({
  rolle, zahlungsbedingung: '', lieferbedingung: '', versandart: '', regelspediteur: '', unsereKundennummer: '', mindestbestellwertEuro: '', mindestauftragswertEuro: '', regelLieferzeitTage: '', verfahren: [],
})
export const leeresPartnerformular = (): PartnerFormular => ({
  name: '', name2: '', kurzname: '', land: 'DE', sprache: '', waehrung: 'EUR', betreuerId: '', telefon: '', eMail: '', ustIdNr: '', steuernummer: '', steuerfall: '', debitorennummer: '', kreditorennummer: '',
  bemerkung: '', dublettengrund: '', rollen: [],
})

/** „250,00“ zum Eingeben; ohne Wert leer. */
export const betrag = (n: number | null | undefined) => (n === null || n === undefined ? '' : formatNumber(n, 2))
const zahl = (n: number | null | undefined) => (n === null || n === undefined ? '' : zahlText(n))

export const partnerformularAus = (p: Partner): PartnerFormular => ({
  name: p.name, name2: p.name2 ?? '', kurzname: p.kurzname, land: p.land, sprache: p.sprache ?? '', waehrung: p.waehrung, betreuerId: p.betreuerId ?? '', telefon: p.telefon ?? '', eMail: p.eMail ?? '',
  ustIdNr: p.ustIdNr ?? '', steuernummer: p.steuernummer ?? '', steuerfall: p.steuerfall ?? '', debitorennummer: p.debitorennummer ?? '', kreditorennummer: p.kreditorennummer ?? '', bemerkung: p.bemerkung ?? '',
  dublettengrund: p.dublettengrund ?? '',
  rollen: p.rollen.map((r) => ({
    rolle: r.rolle, zahlungsbedingung: r.zahlungsbedingung ?? '', lieferbedingung: r.lieferbedingung ?? '', versandart: r.versandart ?? '', regelspediteur: r.regelspediteur ?? '',
    unsereKundennummer: r.unsereKundennummer ?? '', mindestbestellwertEuro: zahl(r.mindestbestellwertEuro), mindestauftragswertEuro: betrag(r.mindestauftragswertEuro), regelLieferzeitTage: zahl(r.regelLieferzeitTage), verfahren: r.verfahren,
  })),
})

export const BETRAG_FEHLER = 'Betrag wie 250 oder 1.250,50 angeben.'

/** Eingabe für den Server und Fehler, die schon hier feststehen (Pflicht, Zahlen); alles andere prüft der Server am Feld. */
export function partnerformularZuEingabe(f: PartnerFormular, version: number): { eingabe: Record<string, unknown>; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  if (!f.name.trim()) fehler.name = 'Der Name fehlt.'
  const lies = (text: string, feld: string, meldung: string): number | null => {
    if (!text.trim()) return null
    const n = parseNumber(text)
    if (Number.isNaN(n)) fehler[feld] = zahlmeldung(text, meldung)
    return n
  }
  const { rollen, betreuerId, sprache, steuerfall, ...rest } = f
  return {
    eingabe: {
      ...rest,
      sprache: sprache || null,
      steuerfall: steuerfall || null,
      betreuerId: betreuerId || null,
      version,
      rollen: rollen.map((r, i) => ({
        ...r,
        mindestbestellwertEuro: lies(r.mindestbestellwertEuro, `rollen[${i}].mindestbestellwertEuro`, BETRAG_FEHLER),
        mindestauftragswertEuro: r.rolle === 'Kunde' ? lies(r.mindestauftragswertEuro, `rollen[${i}].mindestauftragswertEuro`, BETRAG_FEHLER) : null,
        regelLieferzeitTage: ganzeTage(r.regelLieferzeitTage, `rollen[${i}].regelLieferzeitTage`, fehler),
      })),
    },
    fehler,
  }
}

function ganzeTage(text: string, feld: string, fehler: Record<string, string>): number | null {
  if (!text.trim()) return null
  const n = parseNumber(text)
  if (!Number.isInteger(n)) {
    fehler[feld] = 'Ganze Arbeitstage angeben.'
    return null
  }
  return n
}

/** Wirkung der Sperren in einem Satz je Vorhaben; ohne Sperre leer. */
export const wirkungstexte = (wirkungen: readonly Wirkung[]): string[] => wirkungen.flatMap((w) => (w.meldung ? [w.meldung] : [])).filter((t, i, alle) => alle.indexOf(t) === i)

export const sperrzeile = (s: Sperre, stamm: Partnerstamm | null): string =>
  [s.sperrgrund ? textZu(stamm?.sperrgruende, s.sperrgrund) : null, s.sperrtext, s.bis ? `bis ${formatDate(s.bis)}` : null].filter(Boolean).join(' · ')

// Formularzustand der Kalkulation (KA01/KA02): Texte wie eingegeben, Umwandlung in den Kalkulationsauftrag,
// Arbeitsplatzwahl mit Stammsätzen (Maschine, Lohn, Energie), Übersteuern, Fremdarbeitsgänge und Einmalkosten.
import type {
  Abrechnungsbasis,
  ArbeitsgangAbgleich,
  ArbeitsplatzAuswahl,
  AuftragArbeitsgang,
  Bausteineingabe,
  Detailauftrag,
  Detailergebnis,
  Eigentum,
  Einmalkostenart,
  Fremdabgleich,
  Fremdbezug,
  Kalkulationsauftrag,
  Preisstufe,
  SchemaAuswahl,
  Schemabezug,
  Schemazeilenvorgabe,
  Unterteil,
  Verrechnung,
  Zeitbezug,
} from './api'
import { formatDate } from './datum'
import { formatNumber, feldwert, parseNumber, preiswert, zahlmeldung } from './format'
import type { Teilauswahl, Zuschnittform } from './kalkulationsteil'
import { matZeile, matZuAuftrag, type MatZeile } from './materialFormular'

export interface FremdFormular {
  basis: Abrechnungsbasis
  preis: string
  mindest: string
  transport: string
  lieferzeit: string
  lieferant: string
  /** Partnernummer zum Lieferanten; null = Freitext. */
  lieferantennummer: string | null
  /** Fremdleistungsart aus KA12 oder leer. */
  art: string
  /** Preis aus KA12 („Stand von damals“); fällt weg, sobald jemand Preis, Abrechnung, Mindestpreis oder Transport von Hand ändert. */
  quelle: { id: string; stand: string | null; staffel: Preisstufe[] } | null
}
export interface AgZeile {
  key: number
  nummer: string
  arbeitsplatz: string
  bezeichnung: string
  tr: string
  te: string
  /** Maschinensatz €/h. */
  ms: string
  /** Lohnsatz €/h. */
  ls: string
  /** Rüstlohnsatz €/h; leer = wie Lohnsatz. */
  rl: string
  /** Bedienanteil (Mehrmaschinenbedienung), 1 = eine Person je Maschine. */
  bed: string
  /** Energie Betrieb / Bereitschaft €/h (nur Arbeitsplätze mit „Energie getrennt“). */
  eb: string
  es: string
  /** Verbrauchsmaterial € je Stück. */
  verbrauch: string
  uebersteuert: boolean
  /** Altbestand: alter Gesamtsatz steht ungeteilt im Maschinensatz. */
  ungeteilt: boolean
  /** Detailkalkulation; tr/te kommen daraus, bis sie von Hand geändert werden (zeitenUebersteuert). */
  detail: Detailauftrag | null
  zeitenUebersteuert: boolean
  /** Fremdarbeitsgang (Lohnarbeit außer Haus) statt eigener Fertigung. */
  fremd: FremdFormular | null
  /** Worauf sich te bezieht; je Aufspannung mit `jeAufspannung` Teilen. */
  zeitbezug: Zeitbezug
  jeAufspannung: string
  /** Eingaben des Kostenbausteins, mit dem Zeiten und Verbrauch zuletzt gerechnet wurden. */
  baustein: Bausteineingabe | null
}
/** Unterteil einer Baugruppe: Verweis auf eine Version seiner Kalkulation. */
export interface UtZeile {
  key: number
  /** Wie eingegeben, z. B. „12/2“. */
  nummer: string
  /** Stück je Baugruppe. */
  menge: string
  /** Übernommener Stand; null, solange die Nummer keine Kalkulation nennt. */
  teil: Unterteil | null
}
/** Kalkuliertes Teil; Zeichnungsnummer und Werkstoffgruppe kommen aus dem Artikel. */
/** `partner`: Nummer zum gerade gewählten Kunden; fehlt sie, übernimmt der Server die der Anfrage oder des Artikels. */
export interface TeilFormular { artikel: string; index: string; kunde: string; partner?: string; zeichnungsnummer: string; ohneArtikel: boolean }
export interface EkZeile {
  key: number
  art: Einmalkostenart
  bezeichnung: string
  betrag: string
  verrechnung: Verrechnung
  amortisation: string
  jeLos: boolean
  eigentum: Eigentum
  betriebsmittel: string | null
}
export interface KalkulationsFormular {
  teil: TeilFormular
  /** Weitere Staffelmengen neben der Losgröße, wie eingegeben. */
  staffel: string
  material: MatZeile[]
  /** Teile der Baugruppe; leer bei einem Einzelteil. */
  unterteile: UtZeile[]
  bezeichnung: string
  losgroesse: string
  preiseinheit: number
  mek: string
  materialHinweis: string
  fertiggewicht: string
  oberflaeche: string
  einstellteile: string
  ausschuss: string
  arbeitsgaenge: AgZeile[]
  einmalkosten: EkZeile[]
  /** Schema der Kalkulation; null = Vorgabeschema des Mandanten. */
  schema: Schemabezug | null
  /** Übersteuerte Sätze je Schemazeile, wie eingegeben; nicht genannte Zeilen rechnen mit dem Schemasatz. */
  saetze: Readonly<Record<string, string>>
}
/** Stammsätze je Arbeitsplatznummer: aus der Auswahl (aktive) und dem Abgleich der gespeicherten Kalkulation. */
export interface StammEintrag {
  bezeichnung: string
  ms: number
  ls: number
  energieGetrennt: boolean
  eb: number
  es: number
  gesperrt: boolean
  /** Sätze sichtbar (ressourcen.saetze.sehen); ohne Feldrecht nur Nummer, Bezeichnung und Sperre. */
  saetze: boolean
}
export type Stamm = Readonly<Record<string, StammEintrag>>

export const PREISEINHEITEN = [1, 10, 100, 1000] as const
export const EINMALKOSTENARTEN: readonly Einmalkostenart[] = ['Programmierung', 'Vorrichtung', 'Werkzeug', 'Erstmuster', 'Sonstiges']
/** Vorgabe je Art (wie Server-Tabelle Einmalkostenvorgaben): Werkzeug/Vorrichtung separat, sonst umgelegt. */
export const STANDARD_VERRECHNUNG: Readonly<Record<Einmalkostenart, Verrechnung>> = {
  Programmierung: 'Umlegen',
  Vorrichtung: 'Separat',
  Werkzeug: 'Separat',
  Erstmuster: 'Umlegen',
  Sonstiges: 'Umlegen',
}
export const BASIS_TEXT: Readonly<Record<Abrechnungsbasis, string>> = { JeStueck: 'je Stk', JeKg: 'je kg', JeM2: 'je m²', Pauschal: 'pauschal je Los' }

/** Einheit der Bezugsmenge in Staffeln. */
export const BASIS_EINHEIT: Readonly<Record<Abrechnungsbasis, string>> = { JeStueck: 'Stk', JeKg: 'kg', JeM2: 'm²', Pauschal: '' }

export { feldwert, preiswert }

let naechsterKey = 1
const key = () => naechsterKey++

export function leereAgZeile(nummer = '0010'): AgZeile {
  return { key: key(), nummer, arbeitsplatz: '', bezeichnung: '', tr: '0', te: '', ms: '', ls: '0', rl: '', bed: '1', eb: '0', es: '0', verbrauch: '0', uebersteuert: false, ungeteilt: false, detail: null, zeitenUebersteuert: false, fremd: null, zeitbezug: 'JeTeil', jeAufspannung: '', baustein: null }
}

export function leererFremdarbeitsgang(nummer: string): AgZeile {
  return { ...leereAgZeile(nummer), tr: '0', te: '0', ms: '0', fremd: { basis: 'JeStueck', preis: '', mindest: '0', transport: '0', lieferzeit: '', lieferant: '', lieferantennummer: null, art: '', quelle: null } }
}

/** Fremdbezug vom Server ins Formular; ohne Feldrecht fehlen die Beträge. */
export const fremdFormular = (f: Fremdbezug): FremdFormular => ({
  basis: f.basis,
  preis: preiswert(f.preisEuro),
  mindest: feldwert(f.mindestpreisEuro),
  transport: feldwert(f.transportEuro),
  lieferzeit: f.lieferzeitAt == null ? '' : String(f.lieferzeitAt),
  lieferant: f.lieferant ?? '',
  lieferantennummer: f.lieferantennummer ?? null,
  art: f.art ?? '',
  quelle: f.preisquelle ? { id: f.preisquelle, stand: f.preisstand ?? null, staffel: f.staffel ?? [] } : null,
})

/** Preis aus KA12 in den Fremdarbeitsgang; die Bezeichnung folgt der Art, solange sie leer ist oder noch die der vorigen Art war. */
export function uebernimmFremdpreis(zeile: AgZeile, fremd: Fremdbezug, bezeichnung?: string, vorige?: string): AgZeile {
  return { ...zeile, bezeichnung: bezeichnung && (!zeile.bezeichnung.trim() || zeile.bezeichnung === vorige) ? bezeichnung : zeile.bezeichnung, fremd: fremdFormular(fremd) }
}

const PREISFELDER: readonly (keyof FremdFormular)[] = ['basis', 'preis', 'mindest', 'transport']
/** Angabe am Fremdarbeitsgang von Hand: Wer am Preis dreht, löst ihn von KA12 (Staffel und Stand gelten dann nicht mehr). */
export function setzeFremdfeld(zeile: AgZeile, feld: 'basis' | 'preis' | 'mindest' | 'transport' | 'lieferzeit' | 'lieferant', wert: string): AgZeile {
  return zeile.fremd ? { ...zeile, fremd: { ...zeile.fremd, [feld]: wert, ...(PREISFELDER.includes(feld) ? { quelle: null } : {}), ...(feld === 'lieferant' ? { lieferantennummer: null } : {}) } } : zeile
}

/** „ab 100 kg: 0,80 €“. */
export const stufeText = (s: Preisstufe, basis: Abrechnungsbasis): string => `ab ${feldwert(s.abMenge)}${s.abMenge ? ` ${BASIS_EINHEIT[basis]}` : ''}: ${s.preisEuro === undefined ? '–' : `${preiswert(s.preisEuro)} €`}`
/** „ab 0: 0,95 € · ab 100 kg: 0,80 €“; leer bei nur einer Stufe. */
export const staffelText = (staffel: readonly Preisstufe[], basis: Abrechnungsbasis): string => (staffel.length < 2 ? '' : staffel.map((s) => stufeText(s, basis)).join(' · '))

/** Heutige Preise aus KA12 in alle Zeilen, deren übernommener Preis sich geändert hat. */
export function uebernimmFremdpreise(zeilen: readonly AgZeile[], abgleich: readonly Fremdabgleich[]): AgZeile[] {
  return zeilen.map((z) => {
    const a = abgleich.find((x) => x.heute && z.fremd?.quelle && x.heute.preisquelle === z.fremd.quelle.id)
    return a?.heute ? uebernimmFremdpreis(z, a.heute) : z
  })
}

export function leereEkZeile(art: Einmalkostenart = 'Werkzeug', verrechnung: Verrechnung = STANDARD_VERRECHNUNG[art]): EkZeile {
  return { key: key(), art, bezeichnung: '', betrag: '', verrechnung, amortisation: '', jeLos: false, eigentum: 'Eigen', betriebsmittel: null }
}

const LEERES_TEIL: TeilFormular = { artikel: '', index: '', kunde: '', zeichnungsnummer: '', ohneArtikel: false }

export function leeresKalkulationsFormular(): KalkulationsFormular {
  return { teil: LEERES_TEIL, staffel: '', material: [], unterteile: [], bezeichnung: '', losgroesse: '', preiseinheit: 1, mek: '', materialHinweis: '', fertiggewicht: '', oberflaeche: '', einstellteile: '0', ausschuss: '0', arbeitsgaenge: [leereAgZeile()], einmalkosten: [], schema: null, saetze: {} }
}

/** Nächste AG-Nummer im Zehnerschritt: 0010, 0020, … */
export function naechsteAgNummer(zeilen: readonly AgZeile[]): string {
  const max = zeilen.reduce((m, z) => Math.max(m, Number.parseInt(z.nummer, 10) || 0), 0)
  return String(Math.floor(max / 10) * 10 + 10).padStart(4, '0')
}

function agZeile(g: AuftragArbeitsgang): AgZeile {
  return {
    key: key(),
    nummer: g.nummer,
    arbeitsplatz: g.arbeitsplatz ?? '',
    bezeichnung: g.bezeichnung,
    tr: feldwert(g.ruestzeitMin),
    te: feldwert(g.stueckzeitMin),
    ms: feldwert(g.maschinensatzEuro),
    ls: feldwert(g.lohnsatzEuro),
    rl: feldwert(g.ruestlohnsatzEuro),
    bed: feldwert(g.bedienanteil),
    eb: feldwert(g.energieBetriebEuro),
    es: feldwert(g.energieBereitschaftEuro),
    verbrauch: feldwert(g.verbrauchJeStueckEuro),
    uebersteuert: g.satzUebersteuert ?? false,
    ungeteilt: g.satzUngeteilt ?? false,
    detail: g.detail ?? null,
    zeitenUebersteuert: g.detail ? (g.zeitenUebersteuert ?? false) : false,
    fremd: g.fremd ? fremdFormular(g.fremd) : null,
    zeitbezug: g.zeitbezug ?? 'JeTeil',
    jeAufspannung: g.teileJeAufspannung == null ? '' : String(g.teileJeAufspannung),
    baustein: g.baustein ?? null,
  }
}

export const leereUtZeile = (): UtZeile => ({ key: key(), nummer: '', menge: '1', teil: null })
const utZeile = (u: Unterteil): UtZeile => ({ key: key(), nummer: `${u.nummer}/${u.versionsnummer}`, menge: String(u.menge), teil: u })

/** Ohne kalkulation.details.sehen fehlen Sätze, Zuschläge und Kosten im Auftrag: Felder bleiben dann leer (nur Anzeige). */
export function formularAusAuftrag(a: Kalkulationsauftrag): KalkulationsFormular {
  return {
    teil: { artikel: a.teil?.artikel ?? '', index: a.teil?.index ?? '', kunde: a.teil?.kunde ?? '', zeichnungsnummer: a.teil?.zeichnungsnummer ?? '', ohneArtikel: a.teil?.ohneArtikel ?? false },
    staffel: (a.staffelmengen ?? []).join(' '),
    material: (a.materialpositionen ?? []).map(matZeile),
    unterteile: (a.unterteile ?? []).map(utZeile),
    bezeichnung: a.bezeichnung,
    losgroesse: String(a.losgroesse),
    preiseinheit: a.preiseinheit ?? 1,
    mek: feldwert(a.materialeinzelkostenJeStueck),
    materialHinweis: a.materialHinweis ?? '',
    fertiggewicht: feldwert(a.fertiggewichtKg),
    oberflaeche: feldwert(a.oberflaecheM2),
    einstellteile: String(a.einstellteile ?? 0),
    ausschuss: feldwert(a.ausschussProzent ?? 0),
    arbeitsgaenge: a.arbeitsgaenge.map(agZeile),
    einmalkosten: (a.einmalkosten ?? []).map((e) => ({
      key: key(),
      art: e.art,
      bezeichnung: e.bezeichnung,
      betrag: feldwert(e.betragEuro),
      verrechnung: e.verrechnung,
      amortisation: e.amortisationsmenge == null ? '' : String(e.amortisationsmenge),
      jeLos: e.jeLos ?? false,
      eigentum: e.eigentum ?? 'Eigen',
      betriebsmittel: e.betriebsmittel ?? null,
    })),
    schema: a.schema ?? null,
    saetze: Object.fromEntries((a.saetze ?? []).map((x) => [x.zeile, feldwert(x.wert)])),
  }
}

/**
 * Nach dem Sichern: gleiche Zeilen behalten ihren Schlüssel, damit Fokus und aufgeklappte Nebenwerte in der Tabelle stehen bleiben
 * (neue Schlüssel bauen die Zeilen neu auf, und der Fokus ginge mit Strg+S verloren).
 */
export function behalteSchluessel(neu: KalkulationsFormular, bisher: KalkulationsFormular): KalkulationsFormular {
  const gleiche = <T extends { key: number }>(zeilen: T[], alt: readonly T[]) => (zeilen.length === alt.length ? zeilen.map((z, i) => ({ ...z, key: alt[i]?.key ?? z.key })) : zeilen)
  return { ...neu, arbeitsgaenge: gleiche(neu.arbeitsgaenge, bisher.arbeitsgaenge), einmalkosten: gleiche(neu.einmalkosten, bisher.einmalkosten), material: gleiche(neu.material, bisher.material), unterteile: gleiche(neu.unterteile, bisher.unterteile) }
}

/** Stamm aus der Auswahl (aktive Arbeitsplätze) und dem Abgleich (auch gesperrte, die die Kalkulation schon nutzt). */
export function stammAus(auswahl: readonly ArbeitsplatzAuswahl[], abgleich: readonly ArbeitsgangAbgleich[] = []): Stamm {
  const s: Record<string, StammEintrag> = {}
  for (const a of abgleich) {
    if (a.bekannt) {
      s[a.arbeitsplatz] = {
        bezeichnung: a.bezeichnung ?? '',
        ms: a.stammMaschinensatzEuro ?? 0,
        ls: a.stammLohnsatzEuro ?? 0,
        energieGetrennt: a.energieGetrennt,
        eb: a.stammEnergieBetriebEuro ?? 0,
        es: a.stammEnergieBereitschaftEuro ?? 0,
        gesperrt: a.gesperrt,
        saetze: a.stammMaschinensatzEuro != null,
      }
    }
  }
  for (const a of auswahl) {
    s[a.nummer] = {
      bezeichnung: a.bezeichnung,
      ms: a.maschinenstundensatzEuro ?? 0,
      ls: a.lohnstundensatzEuro ?? 0,
      energieGetrennt: a.energieGetrennt,
      eb: a.energieBetriebEuro ?? 0,
      es: a.energieBereitschaftEuro ?? 0,
      gesperrt: a.gesperrt,
      saetze: a.maschinenstundensatzEuro !== undefined,
    }
  }
  return s
}

const mitStamm = (zeile: AgZeile, s: StammEintrag): AgZeile => ({
  ...zeile,
  ms: feldwert(s.ms),
  ls: feldwert(s.ls),
  rl: '',
  eb: feldwert(s.energieGetrennt ? s.eb : 0),
  es: feldwert(s.energieGetrennt ? s.es : 0),
  uebersteuert: false,
  ungeteilt: false,
})

/**
 * Arbeitsplatz in der Zeile setzen. Bekannt und nicht gesperrt: Sätze aus dem Stamm (nicht übersteuert), Bezeichnung
 * vorbelegt, wenn sie leer ist oder noch die des vorigen Arbeitsplatzes war.
 */
export function waehleArbeitsplatz(zeile: AgZeile, eingabe: string, stamm: Stamm): AgZeile {
  const nummer = eingabe.trim()
  const neu = stamm[nummer]
  const vorher = stamm[zeile.arbeitsplatz.trim()]
  if (!neu || neu.gesperrt) return { ...zeile, arbeitsplatz: eingabe }
  const bezeichnungVorbelegen = !zeile.bezeichnung.trim() || zeile.bezeichnung === vorher?.bezeichnung
  const gewaehlt = { ...zeile, arbeitsplatz: nummer, bezeichnung: bezeichnungVorbelegen ? neu.bezeichnung : zeile.bezeichnung }
  return neu.saetze ? mitStamm(gewaehlt, neu) : gewaehlt
}

/** Arbeitsplätze kamen erst nach der Eingabe der Nummer: Zeilen ohne jeden Satz bekommen Bezeichnung und Stammsätze nachträglich. */
export function holeStammNach(zeile: AgZeile, stamm: Stamm): AgZeile {
  const ohneSatz = !zeile.fremd && !zeile.uebersteuert && zeile.ms === '' && zeile.ls === '0' && zeile.rl === ''
  return ohneSatz && zeile.arbeitsplatz.trim() ? waehleArbeitsplatz(zeile, zeile.arbeitsplatz, stamm) : zeile
}

export type SatzFeld = 'ms' | 'ls' | 'rl' | 'eb' | 'es'

const weichtAb = (z: AgZeile, s: StammEintrag) => {
  const n = (t: string) => parseNumber(t || '0')
  return n(z.ms) !== s.ms || n(z.ls) !== s.ls || z.rl.trim() !== '' || n(z.eb) !== (s.energieGetrennt ? s.eb : 0) || n(z.es) !== (s.energieGetrennt ? s.es : 0)
}

/** Satz von Hand: übersteuert, sobald ein Satz vom Stamm des gewählten Arbeitsplatzes abweicht; teilt Altbestand. */
export function setzeSatz(zeile: AgZeile, feld: SatzFeld, text: string, stamm: Stamm): AgZeile {
  const neu = { ...zeile, [feld]: text, ungeteilt: false }
  const s = stamm[zeile.arbeitsplatz.trim()]
  return { ...neu, uebersteuert: s?.saetze === true && weichtAb(neu, s) }
}

export type AgHinweis =
  | { art: 'keiner' }
  | { art: 'unbekannt' }
  | { art: 'gesperrt' }
  | { art: 'uebersteuert'; stamm: StammEintrag }
  | { art: 'abweichung'; stamm: StammEintrag }
  | { art: 'ungeteilt'; stamm: StammEintrag }

/** Hinweis je Zeile: Altbestand ungeteilt, Stammsatz geändert (nicht übersteuert), übersteuert, gesperrt oder unbekannt. */
export function agHinweis(zeile: AgZeile, stamm: Stamm): AgHinweis {
  const nummer = zeile.arbeitsplatz.trim()
  if (zeile.fremd || !nummer) return { art: 'keiner' }
  const s = stamm[nummer]
  if (!s) return { art: 'unbekannt' }
  if (s.gesperrt) return { art: 'gesperrt' }
  if (!s.saetze) return { art: 'keiner' }
  if (zeile.ungeteilt) return { art: 'ungeteilt', stamm: s }
  if (zeile.uebersteuert) return { art: 'uebersteuert', stamm: s }
  return weichtAb(zeile, s) ? { art: 'abweichung', stamm: s } : { art: 'keiner' }
}

/** Stammsätze übernehmen (eine Zeile oder alle mit Abweichung); teilt den alten Gesamtsatz nach dem Stamm auf. */
export function uebernimmStammsatz(zeile: AgZeile, stamm: Stamm): AgZeile {
  const s = stamm[zeile.arbeitsplatz.trim()]
  return s?.saetze && !zeile.fremd ? mitStamm(zeile, s) : zeile
}

/** Summe der Sätze, mit der Laufzeit rechnet: MS + EB + LS × Bedienanteil (€/h). */
export function laufsatz(z: AgZeile): number {
  const n = (t: string) => parseNumber(t || '0')
  return n(z.ms) + n(z.eb) + n(z.ls) * n(z.bed || '1')
}

/** tr oder te von Hand: mit Detail gilt die Zeit danach als übersteuert. */
export function setzeZeit(zeile: AgZeile, feld: 'tr' | 'te', text: string): AgZeile {
  return { ...zeile, [feld]: text, zeitenUebersteuert: zeile.detail !== null || zeile.zeitenUebersteuert }
}

/** Detail übernehmen (te gilt dort immer je Teil): tr/te aus dem Ergebnis, nicht mehr übersteuert; der Bedienanteil nur, wenn die Technologie ihn ermittelt. */
export function uebernimmDetail(zeile: AgZeile, detail: Detailauftrag, ergebnis: Detailergebnis): AgZeile {
  return { ...zeile, detail, tr: feldwert(ergebnis.trMin), te: feldwert(ergebnis.teMin), bed: ergebnis.bedienanteil === null ? zeile.bed : feldwert(ergebnis.bedienanteil), zeitenUebersteuert: false, zeitbezug: 'JeTeil', jeAufspannung: '', baustein: null }
}

/** Woher die Zeit eines eigenen Arbeitsgangs stammt (Leitplanke B6): unverändert aus dem Detail = gerechnet, sonst geschätzt; Fremdarbeitsgänge haben keine. */
export const zeitherkunft = (z: Pick<AgZeile, 'fremd' | 'detail' | 'zeitenUebersteuert'>): 'gerechnet' | 'geschaetzt' | null => (z.fremd ? null : z.detail && !z.zeitenUebersteuert ? 'gerechnet' : 'geschaetzt')
export function zaehleZeiten(zeilen: readonly AgZeile[]): { eigene: number; geschaetzt: number } {
  const l = zeilen.map(zeitherkunft)
  return { eigene: l.filter((h) => h !== null).length, geschaetzt: l.filter((h) => h === 'geschaetzt').length }
}

/** Detail verwerfen: die Zeiten bleiben stehen und werden von Hand gepflegt. */
export const ohneDetail = (zeile: AgZeile): AgZeile => ({ ...zeile, detail: null, zeitenUebersteuert: false })

/** Das Detail rechnet eine Technologie, die der Arbeitsplatz nicht (mehr) hat; ohne Angabe am Arbeitsplatz passt alles. */
export function detailPasstNicht(zeile: AgZeile, auswahl: readonly ArbeitsplatzAuswahl[]): boolean {
  const technologien = auswahl.find((a) => a.nummer === zeile.arbeitsplatz.trim())?.technologien ?? []
  return zeile.detail !== null && technologien.length > 0 && !technologien.some((t) => t.kennung === zeile.detail?.technologie)
}

/** Art der Einmalkosten wechseln: Verrechnung folgt der Vorgabe, solange sie noch die der bisherigen Art war. */
export function setzeEinmalkostenart(zeile: EkZeile, art: Einmalkostenart, vorgabe: Readonly<Record<Einmalkostenart, Verrechnung>> = STANDARD_VERRECHNUNG): EkZeile {
  return { ...zeile, art, verrechnung: zeile.verrechnung === vorgabe[zeile.art] ? vorgabe[art] : zeile.verrechnung }
}

export type Feldfehler = Record<string, string>

/**
 * Formular → Kalkulationsauftrag. Fehlerschlüssel: Feldname bzw. „ag-<key>-<feld>“ / „ek-…“ / „mat-…“. Ob Artikel und Index angegeben
 * sind, prüft erst das Sichern (`teilfehler`): gerechnet wird auch ohne.
 */
export function formularZuAuftrag(f: KalkulationsFormular, formen: readonly Zuschnittform[] = []): { auftrag: Kalkulationsauftrag | null; fehler: Feldfehler } {
  const fehler: Feldfehler = {}
  const num = (schluessel: string, text: string, name: string, leerErlaubt = false, leerWert = 0): number => {
    if (!text.trim()) {
      if (leerErlaubt) return leerWert
      fehler[schluessel] = `${name} fehlt.`
      return 0
    }
    const n = parseNumber(text)
    if (Number.isNaN(n)) fehler[schluessel] = `${name}: ${zahlmeldung(text, 'keine Zahl.')}`
    return n
  }
  const ganz = (schluessel: string, text: string, name: string, leerErlaubt = true): number => {
    const n = num(schluessel, text, name, leerErlaubt)
    if (!fehler[schluessel] && !Number.isInteger(n)) fehler[schluessel] = `${name} muss eine ganze Zahl sein.`
    return n
  }
  const optional = (schluessel: string, text: string, name: string): number | null => (text.trim() ? num(schluessel, text, name) : null)

  if (!f.bezeichnung.trim()) fehler.bezeichnung = 'Bezeichnung fehlt.'
  const los = ganz('losgroesse', f.losgroesse, 'Losgröße', false)
  if (los > MENGE_MAX) fehler.losgroesse = `Losgröße darf höchstens ${formatNumber(MENGE_MAX, 0)} Stück sein.`
  const mek = num('mek', f.mek, 'Materialeinzelkosten', true)
  const fertiggewicht = optional('fertiggewicht', f.fertiggewicht, 'Fertiggewicht')
  const oberflaeche = optional('oberflaeche', f.oberflaeche, 'Oberfläche')
  const einstellteile = ganz('einstellteile', f.einstellteile, 'Einstellteile')
  const ausschuss = num('ausschuss', f.ausschuss, 'Ausschuss', true)

  const arbeitsgaenge = f.arbeitsgaenge.map((z): AuftragArbeitsgang => {
    const ag = `Arbeitsgang ${z.nummer}`
    const k = (feld: string) => `ag-${z.key}-${feld}`
    if (!z.nummer.trim()) fehler[k('nummer')] = 'AG-Nummer fehlt.'
    if (!z.bezeichnung.trim()) fehler[k('bezeichnung')] = `${ag}: Bezeichnung fehlt.`
    if (z.fremd) {
      const lieferzeit = z.fremd.lieferzeit.trim() ? ganz(k('lieferzeit'), z.fremd.lieferzeit, `${ag}: Lieferzeit`) : null
      return {
        nummer: z.nummer.trim(),
        bezeichnung: z.bezeichnung.trim(),
        ruestzeitMin: 0,
        stueckzeitMin: 0,
        maschinensatzEuro: 0,
        fremd: {
          basis: z.fremd.basis,
          preisEuro: num(k('preis'), z.fremd.preis, `${ag}: Preis`),
          mindestpreisEuro: num(k('mindest'), z.fremd.mindest, `${ag}: Mindestpreis`, true),
          transportEuro: num(k('transport'), z.fremd.transport, `${ag}: Transport`, true),
          lieferzeitAt: lieferzeit,
          lieferant: z.fremd.lieferant.trim() || null,
          ...(z.fremd.lieferantennummer ? { lieferantennummer: z.fremd.lieferantennummer } : {}),
          ...(z.fremd.art ? { art: z.fremd.art } : {}),
          ...(z.fremd.quelle ? { preisquelle: z.fremd.quelle.id, preisstand: z.fremd.quelle.stand, staffel: z.fremd.quelle.staffel } : {}),
        },
      }
    }
    const rl = z.rl.trim() ? num(k('rl'), z.rl, `${ag}: Rüstlohnsatz`) : null
    return {
      nummer: z.nummer.trim(),
      bezeichnung: z.bezeichnung.trim(),
      ruestzeitMin: num(k('tr'), z.tr, `${ag}: Rüstzeit`, true),
      stueckzeitMin: num(k('te'), z.te, `${ag}: Stückzeit`),
      maschinensatzEuro: num(k('ms'), z.ms, `${ag}: Maschinensatz`),
      lohnsatzEuro: num(k('ls'), z.ls, `${ag}: Lohnsatz`, true),
      ruestlohnsatzEuro: rl,
      bedienanteil: num(k('bed'), z.bed, `${ag}: Bedienanteil`, true, 1),
      energieBetriebEuro: num(k('eb'), z.eb, `${ag}: Energie Betrieb`, true),
      energieBereitschaftEuro: num(k('es'), z.es, `${ag}: Energie Bereitschaft`, true),
      verbrauchJeStueckEuro: num(k('verbrauch'), z.verbrauch, `${ag}: Verbrauch`, true),
      arbeitsplatz: z.arbeitsplatz.trim() || null,
      satzUebersteuert: z.arbeitsplatz.trim() ? z.uebersteuert : false,
      satzUngeteilt: z.ungeteilt,
      ...(z.detail ? { detail: z.detail, zeitenUebersteuert: z.zeitenUebersteuert } : {}),
      zeitbezug: z.zeitbezug,
      teileJeAufspannung: z.zeitbezug === 'JeAufspannung' ? ganz(k('jeAufspannung'), z.jeAufspannung, `${ag}: Teile je Aufspannung`, false) : null,
      ...(z.baustein ? { baustein: z.baustein } : {}),
    }
  })
  const einmalkosten = f.einmalkosten.map((z) => {
    const k = (feld: string) => `ek-${z.key}-${feld}`
    if (!z.bezeichnung.trim()) fehler[k('bezeichnung')] = 'Einmalkosten: Bezeichnung fehlt.'
    const menge = z.verrechnung === 'Amortisation' ? ganz(k('amortisation'), z.amortisation, `Einmalkosten ${z.bezeichnung}: Amortisationsmenge`, false) : null
    return {
      art: z.art,
      bezeichnung: z.bezeichnung.trim(),
      betragEuro: num(k('betrag'), z.betrag, `Einmalkosten ${z.bezeichnung}: Betrag`),
      verrechnung: z.verrechnung,
      amortisationsmenge: menge,
      jeLos: z.verrechnung === 'Umlegen' ? z.jeLos : false,
      eigentum: z.eigentum,
      betriebsmittel: z.betriebsmittel,
    }
  })
  const materialpositionen = f.material.map((z, i) => matZuAuftrag(z, i + 1, formen, fehler))
  const unterteile = f.unterteile.map((z, i): Unterteil => {
    const k = (feld: string) => `ut-${z.key}-${feld}`
    if (!z.teil) fehler[k('teil')] = `Teil ${i + 1}: Kalkulation wählen.`
    const menge = ganz(k('menge'), z.menge, `Teil ${i + 1}: Menge je Baugruppe`, false)
    if (!fehler[k('menge')] && menge < 1) fehler[k('menge')] = `Teil ${i + 1}: Menge je Baugruppe muss größer 0 sein.`
    return { ...(z.teil ?? { nummer: 0, versionsnummer: 0, status: 'InArbeit' }), menge }
  })
  const staffelmengen = parseStaffel(f.staffel).filter((m) => m !== los)
  if (f.staffel.trim() && staffelfehler(f.staffel)) fehler.staffel = staffelfehler(f.staffel) ?? ''
  const saetze = Object.entries(f.saetze).map(([zeile, t]) => ({ zeile, wert: num(satzSchluessel(zeile), t, `Zeile ${zeile}: Satz`) }))

  if (Object.keys(fehler).length > 0) return { auftrag: null, fehler }
  return {
    auftrag: {
      bezeichnung: f.bezeichnung.trim(),
      losgroesse: los,
      materialeinzelkostenJeStueck: mek,
      materialHinweis: f.materialHinweis.trim() || null,
      arbeitsgaenge,
      einmalkosten,
      saetze,
      schema: f.schema,
      preiseinheit: f.preiseinheit,
      fertiggewichtKg: fertiggewicht,
      oberflaecheM2: oberflaeche,
      einstellteile,
      ausschussProzent: ausschuss,
      materialpositionen,
      teil: {
        artikel: f.teil.ohneArtikel ? null : f.teil.artikel.trim() || null,
        index: f.teil.ohneArtikel ? null : f.teil.index.trim() || null,
        zeichnungsnummer: f.teil.zeichnungsnummer || null,
        kunde: f.teil.kunde.trim() || null,
        ohneArtikel: f.teil.ohneArtikel,
      },
      staffelmengen,
      unterteile,
    },
    fehler,
  }
}

/** Fehlende Angaben zum Teil, die erst beim Sichern zählen (Leitplanke F5). */
export function teilfehler(t: TeilFormular): Feldfehler {
  if (t.ohneArtikel) return {}
  if (!t.artikel.trim()) return { artikel: 'Artikel fehlt. Neues Teil in MM05 erfassen oder „Ohne Artikel“ wählen.' }
  return t.index.trim() ? {} : { index: 'Index fehlt.' }
}

/**
 * Artikel gewählt: Index vorschlagen und alles übernehmen, was der Stamm weiß. Bezeichnung und Fertiggewicht nur, wenn sie leer sind oder
 * noch vom vorher gewählten Artikel stammen (`vorher`).
 */
export function uebernimmTeil(f: KalkulationsFormular, t: Teilauswahl, vorher: Teilauswahl | null): KalkulationsFormular {
  const frei = (wert: string, alt: string | undefined) => !wert.trim() || wert === alt
  // Solange der Stamm kein Stückgewicht hat, ist das der Zeichnung der beste Wert.
  const gewicht = feldwert(t.stueckgewichtKg ?? t.lautZeichnung?.gewichtKg)
  const behaelt = f.teil.artikel === t.nummer && t.indizes.some((i) => i.index === f.teil.index)
  return {
    ...f,
    teil: {
      artikel: t.nummer,
      index: behaelt ? f.teil.index : (t.indexVorschlag ?? ''),
      zeichnungsnummer: t.zeichnungsnummer ?? '',
      kunde: frei(f.teil.kunde, vorher?.kunde ?? undefined) ? (t.kunde ?? '') : f.teil.kunde,
      ohneArtikel: false,
    },
    bezeichnung: frei(f.bezeichnung, vorher?.bezeichnung) ? t.bezeichnung : f.bezeichnung,
    fertiggewicht: gewicht && frei(f.fertiggewicht, vorher ? feldwert(vorher.stueckgewichtKg ?? vorher.lautZeichnung?.gewichtKg) : undefined) ? gewicht : f.fertiggewicht,
  }
}

/** Größte Menge des Rechenkerns (`Rechenkern.Grenzen.Menge`); mehr passt auch nicht in die Zahl, die der Server liest. */
export const MENGE_MAX = 10_000_000
const istMenge = (n: number) => Number.isInteger(n) && n > 0

/** Höchstens zehn ganze Mengen; Meldung oder null. */
export function staffelfehler(text: string): string | null {
  const teile = text.split(/[\s;,]+/).filter(Boolean)
  if (teile.some((t) => !istMenge(parseNumber(t)))) return 'Staffelmengen: nur ganze Zahlen, z. B. 50 200 500.'
  if (teile.some((t) => parseNumber(t) > MENGE_MAX)) return `Staffelmengen dürfen höchstens ${formatNumber(MENGE_MAX, 0)} Stück sein.`
  return new Set(teile.map(parseNumber)).size > 10 ? 'Höchstens 10 Staffelmengen.' : null
}

/** Staffel-Eingabe „50 200 500“ oder „50; 200; 500“ → aufsteigende, eindeutige ganze Zahlen > 0 (höchstens 10). */
export function parseStaffel(text: string): number[] {
  const zahlen = text.split(/[\s;,]+/).map(parseNumber).filter(istMenge)
  return [...new Set(zahlen)].sort((a, b) => a - b).slice(0, 10)
}

// ---------- Schema und Sätze in der Kalkulation ----------

/** Schlüssel des Feldfehlers zum Satz einer Schemazeile (Feld-ID „ka-satz-20“). */
export const satzSchluessel = (zeile: string) => `satz-${zeile}`

/** Zeilen mit Satz: Zuschläge, Einmalkosten separat und Festbeträge (Betrag in €). */
export const hatSatz = (z: Schemazeilenvorgabe) => z.typ !== 'Kostenart' && z.typ !== 'Summe'
/** Satz laut Schema; ohne kalkulation.details.sehen fehlt er (null). */
export const schemasatz = (z: Schemazeilenvorgabe): number | null => (z.typ === 'Festbetrag' ? (z.betragEuro ?? null) : (z.satzProzent ?? null))

export const bezugText = (b: Schemabezug) => `${b.kennung} ${b.version}`
export const gleicherBezug = (a: Schemabezug | null | undefined, b: { kennung: string; schemaVersion: number } | null | undefined) =>
  !!a && !!b && a.kennung === b.kennung && a.version === b.schemaVersion

/**
 * Schema der Kalkulation aus der Auswahl: gewünschte Version, sonst das Vorgabeschema. Neue Kalkulationen (auch
 * Vorlagen) nehmen statt einer abgelösten Version die aktive derselben Kennung, sonst die Vorgabe.
 */
export function schemaAusAuswahl(bezug: Schemabezug | null, auswahl: readonly SchemaAuswahl[], neu: boolean): SchemaAuswahl | undefined {
  const vorgabe = auswahl.find((s) => s.vorgabe) ?? auswahl[0]
  if (!bezug) return vorgabe
  const genau = auswahl.find((s) => gleicherBezug(bezug, s))
  if (genau && (!neu || genau.status === 'Aktiv')) return genau
  return (neu ? auswahl.find((s) => s.kennung === bezug.kennung && s.status === 'Aktiv') : undefined) ?? genau ?? vorgabe
}

/** Neuere aktive Version derselben Kennung, wenn das Schema der Kalkulation abgelöst ist („auf aktuelles Schema umstellen“). */
export const nachfolger = (schema: SchemaAuswahl | undefined, auswahl: readonly SchemaAuswahl[]) =>
  schema && schema.status === 'Abgeloest' ? auswahl.find((s) => s.kennung === schema.kennung && s.status === 'Aktiv' && s.schemaVersion > schema.schemaVersion) : undefined

/**
 * Satz einer Zeile setzen: gleich dem Schemasatz (oder leer) entfernt die Übersteuerung, sonst bleibt der Text wie
 * eingegeben (die Prüfung meldet keine Zahl am Feld).
 */
export function setzeSchemasatz(saetze: Readonly<Record<string, string>>, zeile: Schemazeilenvorgabe, text: string): Record<string, string> {
  const rest = Object.fromEntries(Object.entries(saetze).filter(([k]) => k !== zeile.nummer))
  const n = parseNumber(text)
  return !text.trim() || n === schemasatz(zeile) ? rest : { ...rest, [zeile.nummer]: text }
}

/** Beim Schemawechsel bleiben nur Übersteuerungen von Zeilen, die das neue Schema mit Satz und übersteuerbar hat. */
export function saetzeFuerSchema(saetze: Readonly<Record<string, string>>, schema: SchemaAuswahl): Record<string, string> {
  const erlaubt = new Set(schema.zeilen.filter((z) => hatSatz(z) && z.uebersteuerbar).map((z) => z.nummer))
  return Object.fromEntries(Object.entries(saetze).filter(([k]) => erlaubt.has(k)))
}

// ---------- Anzeige: abweichende Nebenwerte, Reihenfolge der Arbeitsgänge ----------

const istNull = (t: string) => !t.trim() || parseNumber(t) === 0

/** Kopfangaben unter „Weitere Angaben“, die vom Standard abweichen (leer bzw. 0), als „Fertiggewicht 0,59 kg“. */
export function weitereAngaben(f: Pick<KalkulationsFormular, 'fertiggewicht' | 'oberflaeche' | 'einstellteile' | 'ausschuss'>): string[] {
  return [
    f.fertiggewicht.trim() ? `Fertiggewicht ${f.fertiggewicht.trim()} kg` : null,
    f.oberflaeche.trim() ? `Oberfläche ${f.oberflaeche.trim()} m²` : null,
    istNull(f.einstellteile) ? null : `Einstellteile ${f.einstellteile.trim()} Stk`,
    istNull(f.ausschuss) ? null : `Ausschuss ${f.ausschuss.trim()} %`,
  ].filter((t) => t !== null)
}

export const ZEITBEZUG_TEXT: Readonly<Record<Zeitbezug, string>> = { JeTeil: 'je Teil', JeZuschnitt: 'je Zuschnitt', JeAufspannung: 'je Aufspannung' }
/** „te je Zuschnitt“, „te je Aufspannung (8 Teile)“. */
export const zeitbezugText = (z: Pick<AgZeile, 'zeitbezug' | 'jeAufspannung'>) => `te ${ZEITBEZUG_TEXT[z.zeitbezug]}${z.zeitbezug === 'JeAufspannung' ? ` (${z.jeAufspannung.trim() || '?'} Teile)` : ''}`

/** „ (70001)“ hinter dem Namen; leer bei Freitext oder wenn der Name die Nummer schon trägt. */
const lieferantennummerText = (f: FremdFormular): string => (f.lieferantennummer && !f.lieferant.includes(f.lieferantennummer) ? ` (${f.lieferantennummer})` : '')

/** Energie getrennt vom Maschinensatz: aus dem Stamm geschaltet oder in der Zeile eingetragen. */
export const mitEnergie = (z: AgZeile, stamm: Stamm) => stamm[z.arbeitsplatz.trim()]?.energieGetrennt === true || !istNull(z.eb) || !istNull(z.es)

/**
 * Nebenwerte eines Arbeitsgangs, die man auch ohne Aufklappen sehen muss: vom Standard abweichende Werte (Bedienanteil 1, Rüstlohn wie
 * Lohn, kein Verbrauch), Energie, übersteuerte Sätze und Zeiten, Angaben zum Fremdbezug. Leer = die Zeile bleibt einzeilig.
 */
export function abweichendeNebenwerte(z: AgZeile, hinweis: AgHinweis): string[] {
  if (z.fremd) {
    return [
      istNull(z.fremd.transport) ? null : `Transport ${z.fremd.transport.trim()} € je Los`,
      z.fremd.lieferzeit.trim() ? `Lieferzeit ${z.fremd.lieferzeit.trim()} AT` : null,
      z.fremd.lieferant.trim() ? `Lieferant ${z.fremd.lieferant.trim()}${lieferantennummerText(z.fremd)}` : null,
      z.fremd.quelle ? `Preis aus KA12${z.fremd.quelle.stand ? `, Stand ${formatDate(z.fremd.quelle.stand)}` : ''}` : z.fremd.art ? 'Preis von Hand' : null,
    ].filter((t) => t !== null)
  }
  return [
    z.bed.trim() && parseNumber(z.bed) !== 1 ? `Bedienanteil ${z.bed.trim()}` : null,
    z.rl.trim() ? `Rüstlohn ${z.rl.trim()} €/h` : null,
    istNull(z.eb) && istNull(z.es) ? null : `Energie ${z.eb.trim() || '0'} / ${z.es.trim() || '0'} €/h`,
    istNull(z.verbrauch) ? null : `Verbrauch ${z.verbrauch.trim()} € je Stk`,
    hinweis.art === 'uebersteuert' ? 'Sätze übersteuert' : hinweis.art === 'abweichung' ? 'Stamm geändert' : hinweis.art === 'ungeteilt' ? 'Satz ungeteilt' : null,
    z.detail && z.zeitenUebersteuert ? 'tr/te von Hand, nicht aus dem Detail' : null,
    z.zeitbezug === 'JeTeil' ? null : zeitbezugText(z),
    z.baustein ? 'mit Kostenbaustein' : null,
  ].filter((t) => t !== null)
}

/** Zeile ohne Inhalt (nur Vorgabewerte): lässt sich ohne Rückfrage entfernen. */
export const istLeereZeile = (z: AgZeile) =>
  !z.arbeitsplatz.trim() && !z.bezeichnung.trim() && !z.detail && (z.fremd ? !z.fremd.preis.trim() && !z.fremd.lieferant.trim() && !z.fremd.art : !z.te.trim() && istNull(z.tr))

/**
 * Nummer für einen Arbeitsgang hinter `index`: am Ende der nächste Zehner, sonst die Mitte zur folgenden Nummer („0015“ zwischen
 * 0010 und 0020). null, wenn dazwischen keine ganze Zahl frei ist.
 */
export function agNummerNach(zeilen: readonly AgZeile[], index: number): string | null {
  const folge = zeilen[index + 1]
  if (!folge) return naechsteAgNummer(zeilen)
  const von = Number.parseInt(zeilen[index]?.nummer ?? '0', 10) || 0
  const bis = Number.parseInt(folge.nummer, 10) || 0
  const vergeben = new Set(zeilen.map((z) => Number.parseInt(z.nummer, 10)))
  const mitte = Math.floor((von + bis) / 2)
  return mitte > von && mitte < bis && !vergeben.has(mitte) ? String(mitte).padStart(4, '0') : null
}

/** Zeile hinter `index` einfügen; ohne Zeile mit Fokus oder ohne freie Nummer ans Ende. Der Bauer bekommt die Nummer. */
export function fuegeAgEin(zeilen: readonly AgZeile[], index: number | null, zeile: (nummer: string) => AgZeile): { zeilen: AgZeile[]; neu: AgZeile } {
  const zwischen = index === null || index < 0 ? null : agNummerNach(zeilen, index)
  const neu = zeile(zwischen ?? naechsteAgNummer(zeilen))
  const ort = zwischen === null || index === null ? zeilen.length : index + 1
  return { neu, zeilen: [...zeilen.slice(0, ort), neu, ...zeilen.slice(ort)] }
}

/**
 * Arbeitsgang verschieben: die Zeilen tauschen den Platz, die Nummern bleiben in aufsteigender Folge stehen. Am Rand und bei gleichen
 * Nummern ändert sich nichts an der jeweiligen Reihenfolge.
 */
export function verschiebeAg(zeilen: readonly AgZeile[], key: number, richtung: -1 | 1): AgZeile[] {
  const i = zeilen.findIndex((z) => z.key === key)
  const [a, b] = [zeilen[i], zeilen[i + richtung]]
  if (!a || !b) return [...zeilen]
  return zeilen.map((z, j) => (j === i ? { ...b, nummer: a.nummer } : j === i + richtung ? { ...a, nummer: b.nummer } : z))
}

/** Ergebnis eines Kostenbausteins in den Arbeitsgang: Zeiten und Verbrauch je Stück, die Eingaben bleiben hinterlegt. */
export function uebernimmBaustein(zeile: AgZeile, eingabe: Bausteineingabe, e: { trMin: number; teMin: number; verbrauchJeStueckEuro?: number }): AgZeile {
  const mitZeit = setzeZeit(setzeZeit(zeile, 'tr', feldwert(e.trMin)), 'te', feldwert(e.teMin))
  return { ...mitZeit, verbrauch: feldwert(e.verbrauchJeStueckEuro ?? 0), zeitbezug: 'JeTeil', jeAufspannung: '', baustein: eingabe }
}

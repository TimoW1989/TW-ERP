// Prüfmittel (PM01–PM05, PM13, OPM1; das Messprotokoll PM11 steht in messprotokoll.ts, Ausgabe PM21 und Versand PM31 in pruefmittelversand.ts): Typen, Aufrufe und reine Funktionen. Status, Frist und Einsetzbarkeit rechnet nur der Server.
import type { BadgeTone } from '../components/StatusBadge'
import { anfrage, type Aenderung } from './api'
import { feldwert, formatNumber, parseNumber, zahlmeldung } from './format'
import { liesMass, messtext, messzahl } from './messprotokoll'
import { listenUrl, type Listenseite } from './listenseite'
import { formularstand } from './ungesichert'

const API = '/api/pruefmittel'
const P = `${API}/pruefmittel`
const mittel = (nummer: string) => `${P}/${encodeURIComponent(nummer)}`
const vorgang = (nummer: string) => `${API}/kalibrierungen/${encodeURIComponent(nummer)}`

export type Klasse = 'Ueberwacht' | 'Hilfsmittel' | 'Normal'
export type Status = 'Ungeprueft' | 'Frei' | 'Gesperrt' | 'AusserHaus' | 'Verloren' | 'Ausgemustert'
export type Frist = 'Keine' | 'InOrdnung' | 'BaldFaellig' | 'Ueberfaellig'
export type Weg = 'Intern' | 'Extern' | 'ExternAkkreditiert' | 'NurZwischenpruefung' | 'Keiner'
export type Art = 'Erstpruefung' | 'Regel' | 'Ausserplanmaessig' | 'Zwischenpruefung'
export type Urteil = 'Bestanden' | 'NichtBestanden'
export type Vorgangsstatus = 'InArbeit' | 'Erfasst' | 'Abgeschlossen' | 'Storniert'
export type Regel = 'Einfach' | 'Schutzband'
export type Sperrgrund = 'Heruntergefallen' | 'Beschaedigt' | 'Unplausibel' | 'Verloren' | 'Sonstiges'
export type Positionsstand = 'Vorgesehen' | 'Unterwegs' | 'Zurueck' | 'NichtZurueck' | 'Storniert'
export type Zustand = 'Ueberfaellig' | 'BaldFaellig' | 'Gesperrt' | 'Ungeprueft' | 'Bewerten' | 'Unvollstaendig' | 'Ausgemustert'

export const KLASSE: Readonly<Record<Klasse, string>> = { Ueberwacht: 'Überwacht, für die Abnahme', Hilfsmittel: 'Hilfsmittel, nicht für Abnahme', Normal: 'Normal, nur zum Kalibrieren' }
export const STATUS: Readonly<Record<Status, { text: string; tone: BadgeTone }>> = {
  Ungeprueft: { text: 'Ungeprüft', tone: 'warning' }, Frei: { text: 'Frei', tone: 'positive' }, Gesperrt: { text: 'Gesperrt', tone: 'negative' },
  AusserHaus: { text: 'Außer Haus', tone: 'warning' }, Verloren: { text: 'Verloren', tone: 'negative' }, Ausgemustert: { text: 'Ausgemustert', tone: 'neutral' },
}
export const WEG: Readonly<Record<Weg, string>> = { Intern: 'Im Haus', Extern: 'Hersteller oder Labor', ExternAkkreditiert: 'Akkreditiertes Labor', NurZwischenpruefung: 'Nur Zwischenprüfung', Keiner: 'Keine Kalibrierung' }
export const ART: Readonly<Record<Art, string>> = { Erstpruefung: 'Erstprüfung', Regel: 'Regelmäßig', Ausserplanmaessig: 'Außer der Reihe', Zwischenpruefung: 'Zwischenprüfung' }
export const URTEIL: Readonly<Record<Urteil, string>> = { Bestanden: 'Bestanden', NichtBestanden: 'Nicht bestanden' }
export const VORGANGSSTATUS: Readonly<Record<Vorgangsstatus, { text: string; tone: BadgeTone }>> = { InArbeit: { text: 'Angefangen', tone: 'information' }, Erfasst: { text: 'Zu bewerten', tone: 'warning' }, Abgeschlossen: { text: 'Abgeschlossen', tone: 'positive' }, Storniert: { text: 'Storniert', tone: 'neutral' } }
export const REGEL: Readonly<Record<Regel, string>> = { Einfach: 'Bis zur Grenze bestanden', Schutzband: 'Grenze minus Messunsicherheit' }
export const SPERRGRUND: Readonly<Record<Sperrgrund, string>> = { Heruntergefallen: 'Heruntergefallen', Beschaedigt: 'Beschädigt', Unplausibel: 'Anzeige unplausibel', Verloren: 'Verloren', Sonstiges: 'Sonstiges' }
export const auswahl = <K extends string>(texte: Readonly<Record<K, string>>, ohne: readonly K[] = []): { wert: K; text: string }[] => (Object.keys(texte) as K[]).filter((k) => !ohne.includes(k)).map((wert) => ({ wert, text: texte[wert] }))

export interface Pruefmittelzeile {
  nummer: string
  version: number
  bezeichnung: string
  typ: string | null
  klasse: Klasse
  status: Status
  seriennummer: string | null
  ort: string | null
  faelligAm: string | null
  frist: Frist
  einsetzbar: boolean
  hindernis: string | null
  uebersteuertBis: string | null
  /** Was am Stamm noch fehlt, z. B. „Intervall“. */
  fehlt: string[]
  /** Nummer des Vorgangs, der auf die Bewertung wartet. */
  erfasst: string | null
}
export interface Pruefmittelseite extends Listenseite<Pruefmittelzeile> { aehnlich: boolean; zahlen: Partial<Record<Zustand, number>> }
export interface Pruefmittelfilter { suche?: string; zustand?: string; typ?: string; bis?: string; sortierung?: string; seite?: number; groesse?: number; nummern?: readonly string[] }

export interface Vorgang {
  nummer: string
  version: number
  status: Vorgangsstatus
  art: Art
  weg: Weg
  datum: string
  pruefer: string | null
  zeugnisnummer: string | null
  vorgefunden: Urteil | null
  hinterlassen: Urteil | null
  groessteAbweichung: number | null
  einheit: string | null
  fehlergrenze: number | null
  rueckwirkung: string | null
  /** Fehlt ohne das Recht. */
  kostenEuro?: number | null
  bemerkung: string | null
  naechsteFaelligkeit: string | null
  erfasstVon: string
  erfasstAm: string
  abgeschlossenVon: string | null
  abgeschlossenAm: string | null
  stornogrund: string | null
  storniertVon: string | null
  storniertAm: string | null
  /** Mit Messwerten aus PM11; das Urteil kommt dann nur von dort. */
  mitProtokoll: boolean
  /** Sendung ans Labor, zu der sie gehört. */
  sendung: string | null
}
export interface Vorgangsausgabe { pruefmittel: string; bezeichnung: string; seriennummer: string | null; /** Das Prüfmittel ist jetzt gesperrt. */ gesperrt: boolean; vorgang: Vorgang; /** null bei Kalibrierungen, von denen nur das Ergebnis eingetragen ist. */ protokoll: Protokoll | null }

/** Wer ein Prüfmittel hat oder hatte (PM21). */
export interface Ausleihzeile { id: string; pruefmittel: string; bezeichnung: string; seriennummer: string | null; an: string; arbeitsplatz: string | null; seit: string; ausgegebenVon: string; zurueckAm: string | null; zurueckVon: string | null; rueckgabe: 'InOrdnung' | 'Auffaellig' | 'Versendet' | null; /** Warum es heute niemand mehr benutzen darf. */ hindernis: string | null }
/** Letzte Sendung ans Labor (PM31), solange sie offen ist. */
export interface Sendungsbezug { nummer: string; stand: Positionsstand; labor: string | null; versandtag: string | null; ruecktermin: string; /** null = das Zeugnis fehlt noch. */ kalibrierung: string | null }

export type Punkturteil = 'Bestanden' | 'NichtEindeutig' | 'NichtBestanden'
/** Was der Server zu einem Messwert gerechnet hat. */
export interface Wert { ist: number; abweichung: number; auslastung: number; urteil: Punkturteil; /** So weit daneben, dass ein Tippfehler wahrscheinlich ist. */ pruefen: boolean }
export interface Messpunkt { nr: number; text: string | null; soll: number; grenze: number; vorgefunden: Wert | null; hinterlassen: Wert | null }
export interface Normal { nummer: string; bezeichnung: string; seriennummer: string | null; kalibrierung: string; zeugnisnummer: string | null; labor: string | null; kalibriertAm: string; gueltigBis: string | null; /** Warum es inzwischen nicht mehr geht. */ hindernis: string | null }
export interface Protokoll {
  regel: Regel
  messunsicherheit: number | null
  temperatur: number | null
  temperaturVon: number | null
  temperaturBis: number | null
  feuchte: number | null
  feuchteBis: number | null
  justiert: boolean
  entscheidungsgrund: string | null
  normale: Normal[]
  gefordert: { schluessel: string; bezeichnung: string; vorhanden: boolean }[]
  punkte: Messpunkt[]
  vorgefunden: Punkturteil | null
  hinterlassen: Punkturteil | null
  hinweise: string[]
  fehlt: string[]
}
/** Vorgabe für das Messprotokoll, am Typ und am Prüfmittel. */
export interface Plan { regel: Regel; unsicherheit: number | null; temperaturVon: number | null; temperaturBis: number | null; feuchteBis: number | null; normale: string[]; punkte: { soll: number; grenze: number | null; text: string | null }[] }
export interface Meldung { grund: Sperrgrund; grundText: string; text: string | null; zeit: string; von: string; /** Vorgang oder „Freigabe“; null = offen. */ erledigtDurch: string | null }

interface Masse { messbereichVon: number | null; messbereichBis: number | null; einheit: string | null; aufloesung: number | null; fehlergrenzeFest: number | null; fehlergrenzeJeLaenge: number | null }
export interface Typ extends Masse {
  schluessel: string
  /** 0 = noch wie mitgeliefert. */
  version: number
  abWerk: boolean
  bezeichnung: string
  messgroesse: string
  klasse: Klasse
  weg: Weg
  intervallMonate: number | null
  vorEinsatz: string | null
  richtlinie: string | null
  gesperrt: boolean
  plan: Plan
}
export interface Pruefmittel extends Masse {
  nummer: string
  version: number
  bezeichnung: string
  typ: string | null
  typText: string | null
  vorEinsatz: string | null
  richtlinie: string | null
  klasse: Klasse
  status: Status
  hersteller: string | null
  modell: string | null
  seriennummer: string | null
  einschraenkung: string | null
  arbeitsplatz: string | null
  standort: string | null
  eigentum: 'Eigen' | 'Kunde' | 'Mitarbeiter'
  kunde: string | null
  partner: string | null
  mitarbeiter: string | null
  fremdkennzeichnung: string | null
  angeschafftAm: string | null
  /** Fehlt ohne das Recht. */
  anschaffungswertEuro?: number | null
  bemerkung: string | null
  weg: Weg
  intervallMonate: number | null
  labor: string | null
  faelligAm: string | null
  frist: Frist
  einsetzbar: boolean
  hindernis: string | null
  uebersteuertBis: string | null
  uebersteuertGrund: string | null
  uebersteuertVon: string | null
  /** Spätester Tag zum Übersteuern; null = geht nicht. */
  uebersteuerbarBis: string | null
  fehlt: string[]
  artVorschlag: Art
  pruefer: string | null
  umgezogen: boolean
  vorgaenge: Vorgang[]
  meldungen: Meldung[]
  plan: Plan
  /** Nummer des angefangenen Messprotokolls. */
  inArbeit: string | null
  /** Wer es gerade hat; null = niemand oder es wird keine Ausgabe geführt. */
  ausgegeben: Ausleihzeile | null
  sendung: Sendungsbezug | null
  /** Alle Kalibrierungen bisher; fehlt ohne das Recht. */
  kostenEuro?: number | null
}
export interface Einstellung { version: number; vorlaufTage: number; uebersteuernTage: number; uebersteuernMax: number; einheiten: string[] }

export const pruefmittelUrl = (f: Pruefmittelfilter): string => listenUrl(P, { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getPruefmittelliste = (f: Pruefmittelfilter, signal?: AbortSignal) => anfrage<Pruefmittelseite>('GET', pruefmittelUrl(f), undefined, signal)
export const getPruefmittel = (nummer: string, signal?: AbortSignal) => anfrage<Pruefmittel>('GET', mittel(nummer), undefined, signal)
export const getPruefmittelaenderungen = (nummer: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${mittel(nummer)}/aenderungen`, undefined, signal)
export const legePruefmittelAn = (eingabe: object) => anfrage<Pruefmittel>('POST', P, eingabe)
export const aenderePruefmittel = (nummer: string, eingabe: object) => anfrage<Pruefmittel>('PUT', mittel(nummer), eingabe)
/** Mit `ausgabe` war es bei dieser Rückgabe auffällig (PM21). */
export const sperre = (nummer: string, grund: Sperrgrund, text?: string, ausgabe?: string) => anfrage<Pruefmittel>('POST', `${mittel(nummer)}/sperren`, { grund, text, ausgabe })
export const gibFrei = (p: Pick<Pruefmittel, 'nummer' | 'version'>, grund: string) => anfrage<Pruefmittel>('POST', `${mittel(p.nummer)}/freigeben`, { version: p.version, grund })
export const mustereAus = (p: Pick<Pruefmittel, 'nummer' | 'version'>, grund: string) => anfrage<Pruefmittel>('POST', `${mittel(p.nummer)}/ausmustern`, { version: p.version, grund })
export const uebersteuere = (p: Pick<Pruefmittel, 'nummer' | 'version'>, bis: string, grund: string) => anfrage<Pruefmittel>('POST', `${mittel(p.nummer)}/uebersteuern`, { version: p.version, bis: bis || null, grund })
export const etikettenUrl = (nummern: readonly string[]): string => listenUrl(`${P}/etiketten.pdf`, { nummern })
export const erfasseKalibrierung = (nummer: string, eingabe: object) => anfrage<{ vorgang: string; pruefmittel: Pruefmittel }>('POST', `${mittel(nummer)}/kalibrierungen`, eingabe)
export const getVorgang = (nummer: string, signal?: AbortSignal) => anfrage<Vorgangsausgabe>('GET', vorgang(nummer), undefined, signal)
export const getVorgangsaenderungen = (nummer: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${vorgang(nummer)}/aenderungen`, undefined, signal)
export const aendereVorgang = (nummer: string, eingabe: object) => anfrage<Vorgangsausgabe>('PUT', vorgang(nummer), eingabe)
export const storniereVorgang = (v: Pick<Vorgang, 'nummer' | 'version'>, grund: string) => anfrage<Vorgangsausgabe>('POST', `${vorgang(v.nummer)}/storno`, { version: v.version, grund })
export const getTypen = (signal?: AbortSignal) => anfrage<Typ[]>('GET', `${API}/typen`, undefined, signal)
export const pflegeTyp = (schluessel: string, eingabe: object) => anfrage<Typ[]>('PUT', `${API}/typen/${encodeURIComponent(schluessel)}`, eingabe)
export const getPruefmitteleinstellung = (signal?: AbortSignal) => anfrage<Einstellung>('GET', `${API}/einstellung`, undefined, signal)
export const aenderePruefmitteleinstellung = (e: { version: number; vorlaufTage: number | null; uebersteuernTage: number | null }) => anfrage<Einstellung>('PUT', `${API}/einstellung`, e)

// ---- Anzeige ----

/** Zahl ohne überflüssige Nachkommastellen, mit Einheit. */
export const mass = (n: number | null | undefined, einheit?: string | null): string => (n === null || n === undefined ? '–' : `${feldwert(n)}${einheit ? `\u00A0${einheit}` : ''}`)
/** „0–150 mm“, „bis 25 mm“; leer ohne Messbereich. */
export function messbereich(m: Pick<Masse, 'messbereichVon' | 'messbereichBis' | 'einheit'>): string {
  const { messbereichVon: von, messbereichBis: bis, einheit } = m
  if (von === null && bis === null) return ''
  if (bis === null) return `ab ${mass(von, einheit)}`
  return von === null ? `bis ${mass(bis, einheit)}` : `${feldwert(von)}${von < 0 || bis < 0 ? ' bis ' : '–'}${mass(bis, einheit)}`
}
/** Erlaubte Abweichung, z. B. „± 0,03 mm“ oder „± (0,02 mm + 0,0005 · L)“. */
export function grenztext(m: Pick<Masse, 'fehlergrenzeFest' | 'fehlergrenzeJeLaenge' | 'einheit'>): string {
  if (m.fehlergrenzeFest === null) return ''
  return m.fehlergrenzeJeLaenge ? `± (${mass(m.fehlergrenzeFest, m.einheit)} + ${feldwert(m.fehlergrenzeJeLaenge)} · L)` : `± ${mass(m.fehlergrenzeFest, m.einheit)}`
}
export const anzahl = (n: number): string => (n === 1 ? '1 Prüfmittel' : `${formatNumber(n, 0)} Prüfmittel`)

// ---- Kalibrierplan ----

export interface Punktform { key: number; soll: string; grenze: string; text: string }
export interface Planform { regel: Regel; messunsicherheit: string; temperaturVon: string; temperaturBis: string; feuchteBis: string; normale: readonly string[]; punkte: readonly Punktform[] }
export const LEERER_PLAN: Planform = { regel: 'Einfach', messunsicherheit: '', temperaturVon: '', temperaturBis: '', feuchteBis: '', normale: [], punkte: [] }
let zeilenschluessel = 0
export const neuerPunkt = (soll = '', grenze = '', text = ''): Punktform => ({ key: ++zeilenschluessel, soll, grenze, text })
export const planAus = (p: Plan): Planform => ({
  regel: p.regel, messunsicherheit: messtext(p.unsicherheit), temperaturVon: messtext(p.temperaturVon), temperaturBis: messtext(p.temperaturBis), feuchteBis: messtext(p.feuchteBis), normale: p.normale,
  punkte: p.punkte.map((x) => neuerPunkt(messtext(x.soll), messtext(x.grenze), x.text ?? '')),
})
/** Leere Zeilen zählen nicht; `punktzeile` in den Fehlern ist die Stelle in der gesendeten Liste. */
export const belegtePunkte = (f: Planform): Punktform[] => f.punkte.filter((p) => p.soll.trim() || p.grenze.trim() || p.text.trim())
export function planZuEingabe(f: Planform, fehler: Feldfehler): Plan {
  return {
    regel: f.regel, unsicherheit: liesMass(f.messunsicherheit, 'messunsicherheit', fehler), temperaturVon: liesMass(f.temperaturVon, 'temperaturVon', fehler), temperaturBis: liesMass(f.temperaturBis, 'temperaturBis', fehler), feuchteBis: liesMass(f.feuchteBis, 'feuchteBis', fehler), normale: [...f.normale],
    punkte: belegtePunkte(f).map((p, i) => {
      const soll = liesMass(p.soll, `punkt${i + 1}`, fehler)
      if (soll === null && !fehler[`punkt${i + 1}`]) fehler[`punkt${i + 1}`] = 'Bitte das Soll eintragen.'
      return { soll: soll ?? 0, grenze: liesMass(p.grenze, `punkt${i + 1}`, fehler), text: p.text.trim() || null }
    }),
  }
}
const STELLEN = 1e6
/** Messpunkte des Typs, verschoben auf den Messbereich des Geräts: aus 0–25 mm werden bei 25–50 mm 25 bis 50. Was darüber hinausgeht, entfällt. */
export function punktvorschlag(t: Typ | undefined, von: string, bis: string): Punktform[] {
  if (!t) return []
  const start = messzahl(von) ?? Number.NaN
  const ende = messzahl(bis) ?? Number.NaN
  const versatz = Number.isNaN(start) || t.messbereichVon === null ? 0 : start - t.messbereichVon
  return t.plan.punkte.map((p) => ({ ...p, soll: Math.round((p.soll + versatz) * STELLEN) / STELLEN })).filter((p) => Number.isNaN(ende) || p.soll <= ende).map((p) => neuerPunkt(messtext(p.soll), messtext(p.grenze), p.text ?? ''))
}
const gleichePunkte = (a: readonly Punktform[], b: readonly Punktform[]) => formularstand(a) === formularstand(b)
/** Typ oder Messbereich geändert: Die Messpunkte ziehen nach, solange sie noch der Vorschlag sind. */
export function mitPunkten(vorher: Stammform, nachher: Stammform, typ: Typ | undefined, typVorher = typ): Stammform {
  if (vorher.plan.punkte.length > 0 && !gleichePunkte(vorher.plan.punkte, punktvorschlag(typVorher, vorher.messbereichVon, vorher.messbereichBis))) return { ...nachher, plan: { ...nachher.plan, punkte: vorher.plan.punkte } }
  const punkte = punktvorschlag(typ, nachher.messbereichVon, nachher.messbereichBis)
  return gleichePunkte(punkte, nachher.plan.punkte) ? nachher : { ...nachher, plan: { ...nachher.plan, punkte } }
}

// ---- Stammformular ----

const TEXTE = ['bezeichnung', 'typ', 'klasse', 'hersteller', 'modell', 'seriennummer', 'einheit', 'einschraenkung', 'arbeitsplatz', 'standort', 'eigentum', 'kunde', 'partner', 'mitarbeiter', 'fremdkennzeichnung', 'angeschafftAm', 'bemerkung', 'weg', 'labor'] as const
/** Maße am Prüfmittel und am Typ: gelesen wie im Messprotokoll, ein Punkt wird nie gedeutet. */
export const MASSE = ['messbereichVon', 'messbereichBis', 'aufloesung', 'fehlergrenzeFest', 'fehlergrenzeJeLaenge'] as const
const ZAHLEN = ['anschaffungswertEuro', 'intervallMonate'] as const
export type Stammfeld = (typeof TEXTE)[number] | (typeof MASSE)[number] | (typeof ZAHLEN)[number]
export type Stammform = Record<Stammfeld, string> & { plan: Planform }

const LEER = Object.fromEntries([...TEXTE, ...MASSE, ...ZAHLEN].map((k) => [k, ''])) as Record<Stammfeld, string>
export const leererStamm = (): Stammform => ({ ...LEER, plan: LEERER_PLAN, klasse: 'Ueberwacht', weg: 'Intern', eigentum: 'Eigen' })
export const massfelder = (t: Readonly<Record<(typeof MASSE)[number], number | null>>) => Object.fromEntries(MASSE.map((k) => [k, messtext(t[k])])) as Record<(typeof MASSE)[number], string>
export const stammAus = (p: Pruefmittel): Stammform => ({
  ...(Object.fromEntries(TEXTE.map((k) => [k, p[k] ?? ''])) as Record<(typeof TEXTE)[number], string>),
  ...massfelder(p),
  ...(Object.fromEntries(ZAHLEN.map((k) => [k, feldwert(p[k])])) as Record<(typeof ZAHLEN)[number], string>),
  plan: planAus(p.plan),
})
/** Gleiches Gerät noch einmal: alles außer dem, was es nur einmal gibt. */
export const stammAusVorlage = (p: Pruefmittel): Stammform => ({ ...stammAus(p), seriennummer: '', fremdkennzeichnung: '', angeschafftAm: '', bemerkung: '' })

const typwerte = (t: Typ | undefined): Partial<Record<Stammfeld, string>> => (t ? {
  bezeichnung: [t.bezeichnung.split(',')[0], messbereich(t).replace(/\u00A0/g, ' ')].filter(Boolean).join(' '), klasse: t.klasse, weg: t.weg, intervallMonate: feldwert(t.intervallMonate), einheit: t.einheit ?? '',
  ...massfelder(t),
} : {})
/** Typ gewählt: Seine Vorgaben füllen, was leer ist oder noch vom vorigen Typ stammt. Selbst Eingetragenes bleibt. */
export function mitTyp(form: Stammform, neu: Typ | undefined, alt: Typ | undefined): Stammform {
  const ergebnis = { ...form, typ: neu?.schluessel ?? '' }
  if (!neu) return ergebnis
  const vorher = { ...leererStamm(), ...typwerte(alt) }
  for (const [feld, wert] of Object.entries(typwerte(neu)) as [Stammfeld, string][]) if (form[feld] === '' || form[feld] === vorher[feld]) ergebnis[feld] = wert
  // Die Punkte ziehen in `mitPunkten` nach; der übrige Plan bleibt, wenn ihn jemand für dieses Gerät eingetragen hat.
  const unberuehrt = formularstand({ ...form.plan, punkte: [] }) === formularstand({ ...(alt ? planAus(alt.plan) : LEERER_PLAN), punkte: [] })
  return mitPunkten(form, unberuehrt ? { ...ergebnis, plan: { ...planAus(neu.plan), punkte: form.plan.punkte } } : ergebnis, neu, alt)
}

type Feldfehler = Partial<Record<string, string>>
/** Zahl oder null; ein Text, der keine Zahl ist, steht in `fehler`. */
function lies(text: string, feld: string, fehler: Feldfehler): number | null {
  if (!text.trim()) return null
  const n = parseNumber(text)
  if (Number.isNaN(n)) { fehler[feld] = zahlmeldung(text, `„${text.trim()}“ ist keine Zahl.`); return null }
  return n
}
export function stammZuEingabe(form: Stammform, version: number): { eingabe: object; fehler: Feldfehler } {
  const fehler: Feldfehler = {}
  const eingabe: Record<string, unknown> = { version }
  for (const k of TEXTE) eingabe[k] = form[k].trim() || null
  for (const k of MASSE) eingabe[k] = liesMass(form[k], k, fehler)
  for (const k of ZAHLEN) eingabe[k] = lies(form[k], k, fehler)
  if (typeof eingabe.intervallMonate === 'number' && !Number.isInteger(eingabe.intervallMonate)) fehler.intervallMonate = 'Bitte eine ganze Zahl.'
  // Ohne Kunde gilt auch seine Nummer nicht; leer heißt für den Server „nur Text“.
  eingabe.partner = form.eigentum === 'Kunde' ? form.partner : null
  if (form.klasse === 'Hilfsmittel') { eingabe.weg = 'Keiner'; eingabe.intervallMonate = null } else eingabe.plan = planZuEingabe(form.plan, fehler)
  return { eingabe, fehler }
}

// ---- Kalibrierung ----

export interface Kalibrierform { art: string; weg: string; datum: string; pruefer: string; zeugnisnummer: string; vorgefunden: string; hinterlassen: string; groessteAbweichung: string; rueckwirkung: string; kostenEuro: string; bemerkung: string; /** Sendung ans Labor; nie von Hand. */ sendung: string }
export const neueKalibrierung = (p: Pick<Pruefmittel, 'artVorschlag' | 'weg' | 'pruefer' | 'labor'>, heute: string): Kalibrierform => {
  const weg = p.weg === 'Keiner' ? 'Intern' : p.weg
  return { art: p.artVorschlag, weg, datum: heute, pruefer: (ausserHaus(weg) ? p.labor : null) ?? p.pruefer ?? '', zeugnisnummer: '', vorgefunden: '', hinterlassen: '', groessteAbweichung: '', rueckwirkung: '', kostenEuro: '', bemerkung: '', sendung: '' }
}
/** Zeugnis zu einer Sendung: Labor und Weg stehen fest. Das Datum bleibt leer, es steht im Zeugnis und ist fast nie das von heute. */
export const laborkalibrierung = (p: Pick<Pruefmittel, 'artVorschlag' | 'weg' | 'pruefer' | 'labor'>, s: { nummer: string; labor: string | null }, weg: Weg, kosten?: number | null): Kalibrierform => ({ ...neueKalibrierung(p, ''), weg, pruefer: s.labor ?? p.labor ?? '', kostenEuro: feldwert(kosten), sendung: s.nummer })
export const kalibrierungAus = (v: Vorgang): Kalibrierform => ({
  art: v.art, weg: v.weg, datum: v.datum, pruefer: v.pruefer ?? '', zeugnisnummer: v.zeugnisnummer ?? '', vorgefunden: v.vorgefunden ?? '', hinterlassen: v.hinterlassen ?? '', groessteAbweichung: messtext(v.groessteAbweichung), rueckwirkung: v.rueckwirkung ?? '',
  kostenEuro: feldwert(v.kostenEuro), bemerkung: v.bemerkung ?? '', sendung: v.sendung ?? '',
})
export const ausserHaus = (weg: string): boolean => weg === 'Extern' || weg === 'ExternAkkreditiert'
export function kalibrierungZuEingabe(f: Kalibrierform, version: number, abschliessen: boolean): { eingabe: object; fehler: Feldfehler } {
  const fehler: Feldfehler = {}
  const schlecht = f.vorgefunden === 'NichtBestanden'
  const eingabe = {
    version, art: f.art, weg: f.weg, datum: f.datum || null, pruefer: f.pruefer.trim() || null, zeugnisnummer: ausserHaus(f.weg) ? f.zeugnisnummer.trim() || null : null, vorgefunden: f.vorgefunden || null,
    // Was nur bei „nicht bestanden“ gefragt wird, geht auch nur dann mit.
    hinterlassen: schlecht ? f.hinterlassen || null : null, rueckwirkung: schlecht ? f.rueckwirkung.trim() || null : null,
    groessteAbweichung: liesMass(f.groessteAbweichung, 'groessteAbweichung', fehler), kostenEuro: lies(f.kostenEuro, 'kostenEuro', fehler), bemerkung: f.bemerkung.trim() || null, sendung: ausserHaus(f.weg) ? f.sendung || null : null, abschliessen,
  }
  return { eingabe, fehler }
}

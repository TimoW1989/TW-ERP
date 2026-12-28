// Belegdruck (Modul druck): Firmendaten, Bankverbindungen und Prüfliste (OX02), Briefkopf mit Logo, Textbausteine und Muster-Beleg (OVT1).
import { alsBase64 } from './dokumente'
import { anfrage, type Aenderung } from './api'
import { formatDate } from './datum'
import type { Protokollnamen } from './protokoll'

const D = '/api/druck'

export type Textplatz = 'Kopf' | 'Fuss' | 'Position' | Satzplatz
/** Feste Sätze im Konditionenblock und an der Position; ohne eigenen Baustein gilt der mitgelieferte Wortlaut. */
export type Satzplatz = 'Nettohinweis' | 'Zahlungsfrist' | 'Verpackung' | 'Zwischenmengen' | 'Lieferbeginn' | 'Materialeingang' | 'EigentumKunde' | 'EigentumLieferant' | 'Bestellweg' | 'Abweichungen' | 'Aenderungen'
export type Belegsprache = 'De' | 'En'
export type Musterumfang = 'Kurz' | 'Lang' | 'Staffel'

export const PLATZ: Readonly<Record<Textplatz, string>> = { Kopf: 'Vor den Positionen', Fuss: 'Nach den Positionen', Position: 'An einer Position',
  Nettohinweis: 'Hinweis auf Nettopreise', Zahlungsfrist: 'Beginn der Zahlungsfrist', Verpackung: 'Verpackung', Zwischenmengen: 'Preis für Zwischenmengen', Lieferbeginn: 'Beginn der Lieferzeit', Materialeingang: 'Beginn der Lieferzeit bei Beistellung',
  EigentumKunde: 'Einmalkosten: Eigentum des Kunden', EigentumLieferant: 'Einmalkosten: Eigentum bei uns', Bestellweg: 'Wie der Kunde bestellt',
  Abweichungen: 'Abweichungen von der Bestellung', Aenderungen: 'Änderungen gegenüber der vorigen Version',
}
export const SPRACHE: Readonly<Record<Belegsprache, string>> = { De: 'Deutsch', En: 'Englisch' }
export const UMFANG: Readonly<Record<Musterumfang, string>> = { Kurz: 'Eine Seite', Lang: 'Mehrere Seiten', Staffel: 'Preisstaffel' }

export interface Logoangaben { dateiname: string; breite: number; hoehe: number; pruefsumme: string; version: number }
export interface Briefkopf {
  /** null = Firma und Anschrift aus den Firmendaten. */
  absenderzeile: string | null
  kopfzeilen: string | null
  /** Freier Text unter den Angaben aus den Firmendaten. */
  zusatz: string | null
  zusatzEn: string | null
  /** Der Zusatz enthält noch den früheren freien Seitenfuß; bis jemand ihn geprüft hat. */
  zusatzPruefen: boolean
  logo: Logoangaben | null
  /** 0 = noch nicht gepflegt. */
  version: number
}
export interface Textbaustein {
  id: string
  kennung: string
  belegart: string
  platz: Textplatz
  sprache: Belegsprache
  bezeichnung: string
  text: string
  partner: string | null
  partnername: string | null
  vorgabe: boolean
  version: number
}
export interface Rechtsformangaben {
  wert: string
  text: string
  grundlage: string
  hinweis: string | null
  /** HRA oder HRB; null = keine Registerpflicht. */
  register: string | null
  mitKomplementaerin: boolean
  /** Wählbare Funktionen der Vertretung, die erste ist die Vorgabe. */
  funktionen: string[]
  /** Felder in OX02, ohne die es keinen endgültigen Beleg gibt. */
  pflichtfelder: string[]
}
export interface Druckstamm {
  belegarten: { wert: string; text: string }[]
  rechtsformen: Rechtsformangaben[]
  funktionen: { wert: string; text: string }[]
  platzhalter: string[]
  /** Mitgelieferter Wortlaut je fester Stelle; null = keiner, der Satz fehlt dann im Beleg. */
  saetze: { platz: Satzplatz; de: string | null; en: string | null }[]
  logo: { maxBytes: number; maxKante: number }
}

/** Eingaben am Bildschirm: überall Text, auch wo nichts gepflegt ist. */
export interface Briefkopfformular { absenderzeile: string; kopfzeilen: string; zusatz: string; zusatzEn: string }
export const alsFormular = (b: Briefkopf | null): Briefkopfformular =>
  ({ absenderzeile: b?.absenderzeile ?? '', kopfzeilen: b?.kopfzeilen ?? '', zusatz: b?.zusatz ?? '', zusatzEn: b?.zusatzEn ?? '' })

export const getDruckstamm = (signal?: AbortSignal) => anfrage<Druckstamm>('GET', `${D}/stamm`, undefined, signal)
export const getBriefkopf = (signal?: AbortSignal) => anfrage<Briefkopf>('GET', `${D}/briefkopf`, undefined, signal)
export const updateBriefkopf = (f: Briefkopfformular, zusatzPruefen: boolean, version: number) => anfrage<Briefkopf>('PUT', `${D}/briefkopf`, { ...f, zusatzPruefen, version })
export const getBriefkopfAenderungen = (signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${D}/briefkopf/aenderungen`, undefined, signal)
export const updateLogo = async (datei: File, version: number) => anfrage<Briefkopf>('PUT', `${D}/briefkopf/logo`, { dateiname: datei.name, inhalt: await alsBase64(datei), version })
export const deleteLogo = (version: number) => anfrage<void>('DELETE', `${D}/briefkopf/logo?version=${version}`)
/** Die Prüfsumme in der Adresse holt nach einem Tausch das neue Bild. */
export const logoUrl = (l: Logoangaben) => `${D}/briefkopf/logo?stand=${l.pruefsumme.slice(0, 12)}`

export const getTextbausteine = (signal?: AbortSignal) => anfrage<Textbaustein[]>('GET', `${D}/textbausteine`, undefined, signal)
export const sichereTextbaustein = (id: string | null, e: Omit<Textbaustein, 'id' | 'partnername'>) => anfrage<Textbaustein>(id ? 'PUT' : 'POST', `${D}/textbausteine${id ? `/${id}` : ''}`, e)
export const deleteTextbaustein = (t: Textbaustein) => anfrage<void>('DELETE', `${D}/textbausteine/${t.id}?version=${t.version}`)
export const getTextbausteinAenderungen = (id: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${D}/textbausteine/${id}/aenderungen`, undefined, signal)

export const musterUrl = (sprache: Belegsprache, umfang: Musterumfang, belegart = 'Angebot') => `${D}/muster?${new URLSearchParams({ sprache, umfang, belegart }).toString()}`

// ---- Firmendaten (OX02) ----

export interface Vertreter { vorname: string; nachname: string; funktion: string; komplementaerin: boolean }
/** Textfelder der Firma; die Namen sind zugleich die Feldnamen der Prüfliste und der Fehlermeldungen. */
export const FIRMENFELDER = ['firma', 'strasse', 'plz', 'ort', 'sitz', 'telefon', 'eMail', 'internet', 'registergericht', 'registernummer', 'aufsichtsrat', 'ustIdNr', 'steuernummer', 'wirtschaftsIdNr', 'agb', 'agbEn'] as const
export const KOMPLFELDER = ['firma', 'sitz', 'registergericht', 'registernummer', 'aufsichtsrat'] as const
export type Firmenfeld = (typeof FIRMENFELDER)[number]
export type Komplfeld = (typeof KOMPLFELDER)[number]
export type Firmendaten = Record<Firmenfeld, string | null> & { rechtsform: string; vertretung: Vertreter[]; komplementaerin: Record<Komplfeld, string | null> }
export interface Firma { daten: Firmendaten; version: number }
export type Firmenformular = Record<Firmenfeld, string> & { rechtsform: string; vertretung: (Vertreter & { key: number })[]; komplementaerin: Record<Komplfeld, string> }

const texte = <F extends string>(felder: readonly F[], werte?: Partial<Record<F, string | null>>) => Object.fromEntries(felder.map((n) => [n, werte?.[n] ?? ''])) as Record<F, string>
/** Nichts wird vorgeschlagen, nur die Rechtsform ist vorbelegt. */
export const alsFirmenformular = (f: Firmendaten | null): Firmenformular => ({
  ...texte(FIRMENFELDER, f ?? undefined), rechtsform: f?.rechtsform ?? 'GmbH', vertretung: (f?.vertretung ?? []).map(({ vorname, nachname, funktion, komplementaerin }, key) => ({ vorname, nachname, funktion, komplementaerin, key })),
  komplementaerin: texte(KOMPLFELDER, f?.komplementaerin),
})
export const getFirma = (signal?: AbortSignal) => anfrage<Firma>('GET', `${D}/firma`, undefined, signal)
/** Mit der Rechtsform wechselt, wen die Personen vertreten und welche Funktion sie haben können. */
export const updateFirma = (f: Firmenformular, r: Pick<Rechtsformangaben, 'mitKomplementaerin' | 'funktionen'>, version: number) =>
  anfrage<Firma>('PUT', `${D}/firma`, { daten: { ...f, vertretung: f.vertretung.map(({ vorname, nachname, funktion }) => ({ vorname, nachname, funktion: r.funktionen.includes(funktion) ? funktion : r.funktionen[0], komplementaerin: r.mitKomplementaerin })) }, version })
export const getFirmaAenderungen = (signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${D}/firma/aenderungen`, undefined, signal)

/** `feld` null: Die Angabe kommt vom Beleg, `erfuellt` ist dann offen (null). */
export interface Pruefpunkt { bezeichnung: string; grundlage: string; stufe: 'Pflicht' | 'Hinweis'; feld: string | null; erfuellt: boolean | null }
export interface Pruefung { belegart: string; text: string; punkte: Pruefpunkt[] }
export const getPruefliste = (signal?: AbortSignal) => anfrage<Pruefung[]>('GET', `${D}/pruefliste`, undefined, signal)

export interface Bankangaben { iban: string; bic: string | null; bank: string; inhaber: string | null; waehrung: string; standard: boolean; immerNennen: boolean; gueltigAb: string | null; gueltigBis: string | null; belegarten: string[] }
export interface Bankverbindung extends Bankangaben { id: string; version: number }
export const getBanken = (signal?: AbortSignal) => anfrage<Bankverbindung[]>('GET', `${D}/bankverbindungen`, undefined, signal)
export const sichereBank = (id: string | null, e: Bankangaben, version: number) => anfrage<Bankverbindung>(id ? 'PUT' : 'POST', `${D}/bankverbindungen${id ? `/${id}` : ''}`, { ...e, version })
export const deleteBank = (b: Bankverbindung) => anfrage<void>('DELETE', `${D}/bankverbindungen/${b.id}?version=${b.version}`)
export const getBankaenderungen = (signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${D}/bankverbindungen/aenderungen`, undefined, signal)

/** In Vierergruppen, wie sie auf dem Beleg steht. */
export const ibanLesbar = (iban: string) => iban.replace(/\s/g, '').toUpperCase().replace(/(.{4})(?=.)/g, '$1 ')

/** Alt → neu für die Rückfrage vor dem Sichern: Diese Angaben entscheiden, wohin der Kunde zahlt. */
export function bankunterschiede(alt: Bankangaben, neu: Bankangaben): string[] {
  const zeile = (name: string, a: string | null, n: string | null) => ((a ?? '') === (n ?? '') ? [] : [`${name}: ${a || 'leer'} → ${n || 'leer'}`])
  const datum = (d: string | null) => (d ? formatDate(d) : 'offen')
  return [
    ...zeile('IBAN', ibanLesbar(alt.iban), ibanLesbar(neu.iban)), ...zeile('BIC', alt.bic, neu.bic?.replace(/\s/g, '').toUpperCase() ?? null), ...zeile('Bank', alt.bank, neu.bank), ...zeile('Inhaber', alt.inhaber, neu.inhaber),
    ...zeile('Währung', alt.waehrung, neu.waehrung), ...zeile('Gültig ab', datum(alt.gueltigAb), datum(neu.gueltigAb)), ...zeile('Gültig bis', datum(alt.gueltigBis), datum(neu.gueltigBis)),
  ]
}

/** Was sich vor dem Übertragen sagen lässt; Inhalt und Bildmaße prüft der Server. */
export function logoVorpruefung(datei: Pick<File, 'name' | 'size'>, stamm: Druckstamm | null): string | null {
  if (!/\.(png|jpe?g)$/i.test(datei.name)) return 'Das Logo muss eine PNG- oder JPEG-Datei sein.'
  if (datei.size === 0) return 'Die Datei ist leer.'
  if (stamm && datei.size > stamm.logo.maxBytes) return `Das Logo darf höchstens ${Math.floor(stamm.logo.maxBytes / 1024 / 1024)} MB groß sein.`
  return null
}

/** Feldnamen im Änderungsprotokoll, wie sie auf der Seite heißen. */
export const DRUCKFELDER: Protokollnamen = {
  felder: {
    Firma: 'Firma', Absenderzeile: 'Absenderzeile', Kopfzeilen: 'Zeilen neben dem Logo',
    Zusatz: 'Zusatz im Seitenfuß', ZusatzEn: 'Zusatz im Seitenfuß, englisch', ZusatzPruefen: 'Zusatz noch zu prüfen',
    // Namen, die es bis v2026.12.21 gab; alte Zeilen bleiben im Protokoll.
    ...Object.fromEntries([1, 2, 3, 4].flatMap((i) => [[`Fuss${i}`, `Seitenfuß, Spalte ${i}`], [`FussEn${i}`, `Seitenfuß englisch, Spalte ${i}`]])),
    Rechtsform: 'Rechtsform', Strasse: 'Straße', Plz: 'Postleitzahl', Ort: 'Ort', Sitz: 'Sitz', Telefon: 'Telefon', EMail: 'E-Mail', Internet: 'Internet', Registergericht: 'Registergericht', Registernummer: 'Registernummer',
    Aufsichtsrat: 'Vorsitz des Aufsichtsrats', KomplFirma: 'Komplementärin, Firma', KomplSitz: 'Komplementärin, Sitz', KomplRegistergericht: 'Komplementärin, Registergericht', KomplRegisternummer: 'Komplementärin, Registernummer',
    KomplAufsichtsrat: 'Komplementärin, Vorsitz des Aufsichtsrats', UstIdNr: 'USt-IdNr.', Steuernummer: 'Steuernummer', WirtschaftsIdNr: 'W-IdNr.', Agb: 'Verweis auf AGB', AgbEn: 'Verweis auf AGB, englisch',
    Iban: 'IBAN', Bic: 'BIC', Bank: 'Bank', Inhaber: 'Inhaber', Waehrung: 'Währung', Standard: 'Standard', ImmerNennen: 'Immer im Seitenfuß', GueltigAb: 'Gültig ab', GueltigBis: 'Gültig bis', Belegarten: 'Vorbelegt für',
    Dateiname: 'Logo, Datei', Pruefsumme: 'Logo, Prüfsumme', Breite: 'Logo, Breite', Hoehe: 'Logo, Höhe', Png: 'Logo als PNG',
    Platz: 'Stelle im Beleg', Partner: 'Nur für Kunde', Vorgabe: 'Vorgabe', Text: 'Text',
  },
}

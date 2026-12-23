// Belegdruck (Modul druck, OVT1): Briefkopf mit Logo, Textbausteine und Muster-Beleg des Mandanten.
import { alsBase64 } from './dokumente'
import { anfrage, type Aenderung } from './api'
import type { Protokollnamen } from './protokoll'

const D = '/api/druck'

export type Textplatz = 'Kopf' | 'Fuss' | 'Position'
export type Belegsprache = 'De' | 'En'
export type Musterumfang = 'Kurz' | 'Lang' | 'Staffel'

export const PLATZ: Readonly<Record<Textplatz, string>> = { Kopf: 'Vor den Positionen', Fuss: 'Nach den Positionen', Position: 'An einer Position' }
export const SPRACHE: Readonly<Record<Belegsprache, string>> = { De: 'Deutsch', En: 'Englisch' }
export const UMFANG: Readonly<Record<Musterumfang, string>> = { Kurz: 'Eine Seite', Lang: 'Mehrere Seiten', Staffel: 'Preisstaffel' }

export interface Logoangaben { dateiname: string; breite: number; hoehe: number; pruefsumme: string; version: number }
export interface Briefkopf {
  firma: string
  absenderzeile: string | null
  kopfzeilen: string | null
  /** Immer vier Spalten; null = frei. */
  fuss: (string | null)[]
  fussEn: (string | null)[]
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
export interface Druckstamm { belegarten: { wert: string; text: string }[]; platzhalter: string[]; logo: { maxBytes: number; maxKante: number } }

/** Eingaben am Bildschirm: überall Text, auch wo nichts gepflegt ist. */
export interface Briefkopfformular { firma: string; absenderzeile: string; kopfzeilen: string; fuss: string[]; fussEn: string[] }
const vier = (werte: readonly (string | null)[] = []) => [0, 1, 2, 3].map((i) => werte[i] ?? '')
export const alsFormular = (b: Briefkopf | null): Briefkopfformular =>
  ({ firma: b?.firma ?? '', absenderzeile: b?.absenderzeile ?? '', kopfzeilen: b?.kopfzeilen ?? '', fuss: vier(b?.fuss), fussEn: vier(b?.fussEn) })

export const getDruckstamm = (signal?: AbortSignal) => anfrage<Druckstamm>('GET', `${D}/stamm`, undefined, signal)
export const getBriefkopf = (signal?: AbortSignal) => anfrage<Briefkopf>('GET', `${D}/briefkopf`, undefined, signal)
export const updateBriefkopf = (f: Briefkopfformular, version: number) => anfrage<Briefkopf>('PUT', `${D}/briefkopf`, { ...f, version })
export const getBriefkopfAenderungen = (signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${D}/briefkopf/aenderungen`, undefined, signal)
export const updateLogo = async (datei: File, version: number) => anfrage<Briefkopf>('PUT', `${D}/briefkopf/logo`, { dateiname: datei.name, inhalt: await alsBase64(datei), version })
export const deleteLogo = (version: number) => anfrage<void>('DELETE', `${D}/briefkopf/logo?version=${version}`)
/** Die Prüfsumme in der Adresse holt nach einem Tausch das neue Bild. */
export const logoUrl = (l: Logoangaben) => `${D}/briefkopf/logo?stand=${l.pruefsumme.slice(0, 12)}`

export const getTextbausteine = (signal?: AbortSignal) => anfrage<Textbaustein[]>('GET', `${D}/textbausteine`, undefined, signal)
export const sichereTextbaustein = (id: string | null, e: Omit<Textbaustein, 'id' | 'partnername'>) => anfrage<Textbaustein>(id ? 'PUT' : 'POST', `${D}/textbausteine${id ? `/${id}` : ''}`, e)
export const deleteTextbaustein = (t: Textbaustein) => anfrage<void>('DELETE', `${D}/textbausteine/${t.id}?version=${t.version}`)
export const getTextbausteinAenderungen = (id: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${D}/textbausteine/${id}/aenderungen`, undefined, signal)

export const musterUrl = (sprache: Belegsprache, umfang: Musterumfang) => `${D}/muster?${new URLSearchParams({ sprache, umfang }).toString()}`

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
    ...Object.fromEntries([1, 2, 3, 4].flatMap((i) => [[`Fuss${i}`, `Seitenfuß, Spalte ${i}`], [`FussEn${i}`, `Seitenfuß englisch, Spalte ${i}`]])),
    Dateiname: 'Logo, Datei', Pruefsumme: 'Logo, Prüfsumme', Breite: 'Logo, Breite', Hoehe: 'Logo, Höhe', Png: 'Logo als PNG',
    Platz: 'Stelle im Beleg', Partner: 'Nur für Kunde', Vorgabe: 'Vorgabe', Text: 'Text',
  },
}

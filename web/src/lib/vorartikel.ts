// Vorartikel (MM05): Teile aus Anfragen erfassen, zum Auftrag freigeben, archivieren. Doppelte erkennt der Server
// (Kunde + Zeichnungsnummer in beliebiger Schreibweise).
import { anfrage } from './api'
import type { Artikel, Werkstoffvorschlag } from './material'

const MAT = '/api/material'

export type Vorartikelansicht = 'Offen' | 'IndexOffen' | 'Archivvorschlag' | 'Archiviert'
export interface Vorartikelzeile {
  id: string
  nummer: string
  bezeichnung: string
  kunde: string | null
  zeichnungsnummer: string | null
  /** Neuester Index, in der Ansicht „Index offen“ der neueste in Arbeit. */
  index: string | null
  indexId: string | null
  /** Aktueller freigegebener Index. */
  aktuellerIndex: string | null
  indexstatus: 'InArbeit' | 'Freigegeben' | 'Gesperrt' | null
  weitereIndizes: number
  vorlage: string | null
  vorlageBezeichnung: string | null
  /** Bezeichnung des zugeordneten Werkstoffs; null = noch offen. */
  werkstoff: string | null
  werkstoffNummer: string | null
  /** Werkstoff wie auf der Zeichnung. */
  werkstoffText: string | null
  kundenSachnummer: string | null
  gesperrt: boolean
  sperrgrund: string | null
  /** Der angemeldete Benutzer darf die erfassten Angaben berichtigen. */
  berichtigbar: boolean
  /** Was zur Freigabe fehlt; leer = freigebbar. */
  fehlend: string[]
  /** Zuletzt angefragt oder geändert. */
  zuletztAm: string
  version: number
}
export interface Vorartikelliste {
  zeilen: Vorartikelzeile[]
  /** Treffer insgesamt; die Liste zeigt höchstens 200. */
  gesamt: number
  offen: number
  indexOffen: number
  archivvorschlag: number
  archiviert: number
  archivfristMonate: number
  einstellungVersion: number
}
export interface VorartikelEingabe {
  kunde: string
  zeichnungsnummer: string
  index: string
  bezeichnung: string
  vorlage: string
  werkstoff: string | null
  kundenSachnummer: string | null
}
/** Berichtigung: nur genannte Felder ändern sich. `werkstoffNummer` ordnet zu und lässt den Text der Zeichnung stehen. */
export type VorartikelBerichtigung = { version: number } & Partial<Record<Exclude<keyof VorartikelEingabe, 'index'> | 'werkstoffNummer', string>>
export type Vorartikelbefund = 'Angelegt' | 'Gefunden' | 'IndexErgaenzt' | 'Reaktiviert' | 'Berichtigt'
export type Abweichungsfeld = 'werkstoff' | 'vorlage' | 'kundenSachnummer' | 'bezeichnung'
/** Angabe der Anfrage, die vom gefundenen Artikel abweicht; am Artikel hat sich dadurch nichts geändert. */
export interface Vorartikelabweichung { feld: Abweichungsfeld; vorhanden: string | null; neu: string; wert: string; uebernehmbar: boolean }
export interface VorartikelAntwort {
  befund: Vorartikelbefund
  artikel: string
  index: string
  status: string
  hinweise: string[]
  id: string
  version: number
  gesperrt: boolean
  sperrgrund: string | null
  berichtigbar: boolean
  abweichungen: Vorartikelabweichung[]
  /** Nur solange der Werkstoff offen ist. */
  werkstoffvorschlaege: Werkstoffvorschlag[]
}
export interface Freigabestand { freigebbar: boolean; fehlend: Record<string, string>; hinweise: string[] }
export interface Archivergebnis { archiviert: string[]; uebersprungen: string[] }

export function vorartikelUrl(suche: string, ansicht: Vorartikelansicht): string {
  const p = new URLSearchParams({ ansicht })
  if (suche.trim()) p.set('suche', suche.trim())
  return `${MAT}/vorartikel?${p.toString()}`
}
export const getVorartikel = (suche: string, ansicht: Vorartikelansicht, signal?: AbortSignal) => anfrage<Vorartikelliste>('GET', vorartikelUrl(suche, ansicht), undefined, signal)
export const createVorartikel = (e: VorartikelEingabe) => anfrage<VorartikelAntwort>('POST', `${MAT}/vorartikel`, e)
export const updateVorartikel = (id: string, e: VorartikelBerichtigung) => anfrage<VorartikelAntwort>('PUT', `${MAT}/vorartikel/${id}`, e)
export const archiviereVorartikel = (zeilen: readonly Pick<Vorartikelzeile, 'id' | 'version'>[]) =>
  anfrage<Archivergebnis>('POST', `${MAT}/vorartikel/archivieren`, { artikel: zeilen.map((z) => ({ id: z.id, version: z.version })) })
export const updateArchivfrist = (archivfristMonate: number, version: number) => anfrage<void>('PUT', `${MAT}/vorartikel/einstellung`, { archivfristMonate, version })
export const getFreigabestand = (id: string, signal?: AbortSignal) => anfrage<Freigabestand>('GET', `${MAT}/artikel/${id}/freigabe`, undefined, signal)
/** Zum Auftrag freigeben; `index` gibt den genannten Zeichnungsindex im selben Schritt mit frei. */
export const gebeArtikelFrei = (id: string, version: number, index: string | null = null) =>
  anfrage<Artikel>('POST', `${MAT}/artikel/${id}/freigeben`, { version, index, indexFreigeben: index !== null })
export const nehmeArtikelWiederAuf = (id: string, version: number) => anfrage<Artikel>('POST', `${MAT}/artikel/${id}/wiederaufnehmen`, { version })

export interface VorartikelFormular { kunde: string; zeichnungsnummer: string; index: string; bezeichnung: string; vorlage: string; werkstoff: string; kundenSachnummer: string }
export const leeresVorartikelformular = (): VorartikelFormular => ({ kunde: '', zeichnungsnummer: '', index: '', bezeichnung: '', vorlage: '', werkstoff: '', kundenSachnummer: '' })

/** Nach dem Anlegen geht es mit dem nächsten Teil derselben Anfrage weiter: Kunde und Verfahren bleiben stehen. */
export const naechsterVorartikel = (f: VorartikelFormular): VorartikelFormular => ({ ...leeresVorartikelformular(), kunde: f.kunde, vorlage: f.vorlage })

export const vorartikelEingabe = (f: VorartikelFormular): VorartikelEingabe => ({
  kunde: f.kunde.trim(), zeichnungsnummer: f.zeichnungsnummer.trim(), index: f.index.trim(), bezeichnung: f.bezeichnung.trim(), vorlage: f.vorlage,
  werkstoff: f.werkstoff.trim() || null, kundenSachnummer: f.kundenSachnummer.trim() || null,
})

/** Formular zum Berichtigen, vorbelegt mit dem Stand der Zeile. */
export const vorartikelformularAus = (z: Vorartikelzeile): VorartikelFormular => ({
  kunde: z.kunde ?? '', zeichnungsnummer: z.zeichnungsnummer ?? '', index: z.index ?? '', bezeichnung: z.bezeichnung, vorlage: z.vorlage ?? '',
  werkstoff: z.werkstoffText ?? z.werkstoffNummer ?? '', kundenSachnummer: z.kundenSachnummer ?? '',
})

/** Nur was sich geändert hat; null = nichts. Der Index gehört nicht dazu, ein anderer Stand ist ein neuer Index. */
export function vorartikelBerichtigung(vorher: VorartikelFormular, f: VorartikelFormular, version: number): VorartikelBerichtigung | null {
  const felder = (['kunde', 'zeichnungsnummer', 'bezeichnung', 'vorlage', 'werkstoff', 'kundenSachnummer'] as const).filter((k) => f[k].trim() !== vorher[k].trim())
  return felder.length ? { version, ...Object.fromEntries(felder.map((k) => [k, f[k].trim()])) } : null
}

export const ABWEICHUNG: Readonly<Record<Abweichungsfeld, string>> = { werkstoff: 'Werkstoff', vorlage: 'Verfahren', kundenSachnummer: 'Kunden-Sachnummer', bezeichnung: 'Bezeichnung' }

/** Was beim Anlegen geschah, als Titel und Text einer Meldung. Ein Fund ist kein Fehler, muss aber auffallen; eine Sperre steht vorn. */
export function befundText(a: VorartikelAntwort): { tone: 'positive' | 'information' | 'warning'; title: string; text: string } {
  const b = ohneSperre(a)
  return a.gesperrt ? { tone: 'warning', title: `Artikel ${a.artikel} ist gesperrt${a.sperrgrund ? `: ${a.sperrgrund.replace(/\.$/, '')}` : ' (ohne Angabe eines Grundes)'}.`, text: `${b.title} ${b.text}` } : b
}

function ohneSperre(a: VorartikelAntwort): { tone: 'positive' | 'information'; title: string; text: string } {
  const mit = (text: string) => [text, ...a.hinweise].filter(Boolean).join(' ')
  switch (a.befund) {
    case 'Angelegt': return { tone: 'positive', title: `Vorartikel ${a.artikel} angelegt.`, text: mit(`Index ${a.index} ist in Arbeit.`) }
    case 'IndexErgaenzt': return { tone: 'information', title: `Zeichnung schon bekannt: Artikel ${a.artikel}.`, text: mit(`Index ${a.index} ist als neuer Index ergänzt, kein zweiter Artikel.${a.status === 'Freigegeben' ? ' Die Arbeitsvorbereitung findet ihn unter „Index offen“.' : ''}`) }
    case 'Reaktiviert': return { tone: 'information', title: `Artikel ${a.artikel} aus dem Archiv geholt.`, text: mit(`Er ist wieder Vorartikel, Index ${a.index}.`) }
    case 'Berichtigt': return { tone: 'positive', title: `Vorartikel ${a.artikel} berichtigt.`, text: mit('') }
    default: return { tone: 'information', title: `Schon vorhanden: Artikel ${a.artikel}.`, text: mit(`Index ${a.index}${a.status === 'Freigegeben' ? ', bereits freigegeben' : ''}. Nichts angelegt.`) }
  }
}

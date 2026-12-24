// Materialpreise, zu denen wir einkaufen (VK16): Grundlage der Kalkulation, nur mit Kostenrecht. Prüfregeln stehen am Server.
import { anfrage, type Aenderung } from './api'
import { isoDate } from './datum'
import { feldwert, parseNumber, preiswert, zahlmeldung } from './format'
import { listenUrl } from './listenseite'
import { dickeText, type Feldfehler, type Listenstand, type Preisbasis } from './preise'

const E = '/api/preise/einsatz'

export interface Einsatzpreis {
  id: string
  material: string
  bezeichnung: string | null
  artikel: string | null
  werkstoff: string | null
  sorte: string | null
  form: string | null
  dickeVon: number | null
  dickeBis: number | null
  einheit: Preisbasis
  preismenge: number
  preis: number
  gueltigAb: string
  gueltigBis: string | null
  /** Letzter Tag, an dem er wirklich gilt: der eingetragene oder der Tag vor dem nächsten Preis. */
  giltBis: string | null
  stand: Listenstand
  bemerkung: string | null
  ausUebernahme: boolean
  geaendertVon: string
  geaendertAm: string
  version: number
}
export interface EinsatzpreisEingabe {
  artikel: string | null
  werkstoff: string | null
  sorte: string | null
  form: string | null
  dickeVon: number | null
  dickeBis: number | null
  einheit: Preisbasis
  preismenge: number
  preis: number
  gueltigAb: string | null
  gueltigBis: string | null
  bemerkung: string | null
  version: number
}
export interface Uebernahmezeile { werkstoff: string; bezeichnung: string | null; preis: number; einheit: string; stand: string; bekannt: boolean }
/** `offen`: Die Altwerte gelten noch, `zeilen` ist die Vorschau. `gesperrt`: warum sich der Lauf nicht mehr zurücknehmen lässt. */
export interface Uebernahmestand {
  offen: boolean
  quelle: string | null
  zeilen: Uebernahmezeile[]
  lauf: { id: string; quelle: string; anzahl: number; erstelltVon: string; erstelltAm: string; gesperrt: string | null; version: number } | null
}

export const einsatzpreiseUrl = (f: { suche?: string; stand?: string; sortierung?: string; seite?: number }): string => listenUrl(E, { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const sichereEinsatzpreis = (id: string | null, e: EinsatzpreisEingabe) => anfrage<Einsatzpreis>(id ? 'PUT' : 'POST', id ? `${E}/${id}` : E, e)
export const loescheEinsatzpreis = (z: Pick<Einsatzpreis, 'id' | 'version'>) => anfrage<void>('DELETE', `${E}/${z.id}?version=${z.version}`)
export const getEinsatzpreisAenderungen = (id: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${E}/${id}/aenderungen`, undefined, signal)
export const getUebernahme = (signal?: AbortSignal) => anfrage<Uebernahmestand>('GET', `${E}/uebernahme`, undefined, signal)
/** Schickt die Vorschau mit; weicht ein Altwert inzwischen ab, geschieht nichts. */
export const uebernimm = (zeilen: readonly Uebernahmezeile[]) => anfrage<Uebernahmestand>('POST', `${E}/uebernahme`, { zeilen: zeilen.map(({ werkstoff, preis, stand }) => ({ werkstoff, preis, stand })) })
export const nimmZurueck = (l: { id: string; version: number }) => anfrage<Uebernahmestand>('POST', `${E}/uebernahme/${l.id}/zuruecknehmen`, { version: l.version })

/** „PE1000, Platte, 20 bis 30 mm“; die Form in Worten. */
export const materialtext = (z: Pick<Einsatzpreis, 'artikel' | 'werkstoff' | 'sorte' | 'form' | 'dickeVon' | 'dickeBis'>, formen: readonly { form: string; bezeichnung: string }[]): string =>
  z.artikel ?? [z.werkstoff, z.sorte, formen.find((f) => f.form === z.form)?.bezeichnung ?? z.form, z.dickeVon === null && z.dickeBis === null ? null : dickeText(z.dickeVon, z.dickeBis)].filter(Boolean).join(', ')

// ---------- Formular ----------

export interface EinsatzpreisFormular { fuer: 'werkstoff' | 'artikel'; artikel: string; werkstoff: string; sorte: string; form: string; dickeVon: string; dickeBis: string; einheit: Preisbasis; preismenge: string; preis: string; gueltigAb: string; gueltigBis: string; bemerkung: string }

/** Neu, mit einem Preis als Vorlage („Neuer Preis“ für dasselbe Material) oder zum Berichtigen. */
export const einsatzpreisFormular = (z: Einsatzpreis | null, berichtigen: boolean, heute = new Date()): EinsatzpreisFormular => ({
  fuer: z?.artikel ? 'artikel' : 'werkstoff',
  artikel: z?.artikel ?? '',
  werkstoff: z?.werkstoff ?? '',
  sorte: z?.sorte ?? '',
  form: z?.form ?? '',
  dickeVon: feldwert(z?.dickeVon),
  dickeBis: feldwert(z?.dickeBis),
  einheit: z?.einheit ?? 'KG',
  preismenge: feldwert(z?.preismenge ?? 1),
  preis: berichtigen ? preiswert(z?.preis) : '',
  gueltigAb: berichtigen && z ? z.gueltigAb : isoDate(heute),
  gueltigBis: berichtigen ? (z?.gueltigBis ?? '') : '',
  bemerkung: berichtigen ? (z?.bemerkung ?? '') : '',
})

export const mitDicke = (form: string): boolean => form === 'Platte' || form === 'Blech'

export function einsatzpreisEingabe(f: EinsatzpreisFormular, version: number): { eingabe: EinsatzpreisEingabe; fehler: Feldfehler } {
  const fehler: Feldfehler = {}
  const text = (t: string) => t.trim() || null
  const zahl = (feld: 'dickeVon' | 'dickeBis' | 'preismenge' | 'preis', fehlt?: string): number | null => {
    if (!f[feld].trim()) { if (fehlt) fehler[feld] = fehlt; return null }
    const n = parseNumber(f[feld])
    if (Number.isNaN(n)) fehler[feld] = zahlmeldung(f[feld], 'Bitte eine Zahl angeben.')
    return n
  }
  const stoff = f.fuer === 'werkstoff'
  if (stoff && !f.werkstoff.trim()) fehler.werkstoff = 'Den Werkstoff wählen.'
  if (!stoff && !f.artikel.trim()) fehler.artikel = 'Den Artikel angeben.'
  if (!f.gueltigAb) fehler.gueltigAb = '„Gültig ab“ fehlt.'
  const dicke = stoff && mitDicke(f.form)
  const eingabe: EinsatzpreisEingabe = {
    artikel: stoff ? null : text(f.artikel), werkstoff: stoff ? text(f.werkstoff) : null, sorte: stoff ? text(f.sorte) : null, form: stoff ? text(f.form) : null,
    dickeVon: dicke ? zahl('dickeVon') : null, dickeBis: dicke ? zahl('dickeBis') : null, einheit: f.einheit, preismenge: zahl('preismenge') ?? 1, preis: zahl('preis', 'Der Preis fehlt.') ?? 0,
    gueltigAb: text(f.gueltigAb), gueltigBis: text(f.gueltigBis), bemerkung: text(f.bemerkung), version,
  }
  return { eingabe, fehler }
}

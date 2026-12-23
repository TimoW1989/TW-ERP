// Preise für Fremdleistungen (KA12): Arten mit Suchbegriffen, Preise je Lieferant mit Staffel, Vorschlag für den Fremdarbeitsgang.
import { anfrage, type Abrechnungsbasis, type Aenderung, type Fremdbezug, type Preisstufe } from './api'
import { parseNumber, zahlmeldung } from './format'
import { feldwert, preiswert } from './kalkulationFormular'

const F = '/api/kalkulation/fremdleistungen'

export interface Fremdpreiszeile {
  id: string
  version: number
  lieferant: string | null
  lieferantennummer: string | null
  basis: Abrechnungsbasis
  staffel: Preisstufe[]
  mindestpreisEuro?: number
  transportEuro?: number
  lieferzeitAt: number | null
  stand: string
  gueltigAb: string | null
  gueltigBis: string | null
  bemerkung: string | null
  gueltig: boolean
  alt: boolean
}
export interface Fremdleistungsart { kennung: string; version: number; bezeichnung: string; suchbegriffe: string[]; gesperrt: boolean; preise: Fremdpreiszeile[] }
export interface Fremdangebot { lieferant: string | null; fremd: Fremdbezug | null; kostenJeLos?: number | null; mindestpreisGreift: boolean; alt: boolean; ausschluss: string | null }
/** `angebote`: wählbare vom günstigsten an, danach die ausgeschlossenen; `kostenweg`: Begründung mit Beträgen. */
export interface Fremdvorschlag { art: string; bezeichnung: string; angebote: Fremdangebot[]; kostenweg?: string; andereMengen: string[] }
export interface Oberflaechenvorschlag { art: string; bezeichnung: string; begriff: string; oberflaeche: string }
export interface Fremdbedarf { losgroesse: number; einstellteile?: number; ausschussProzent?: number; fertiggewichtKg?: number | null; oberflaecheM2?: number | null; staffelmengen?: number[] }

export const getFremdleistungen = (signal?: AbortSignal) => anfrage<Fremdleistungsart[]>('GET', F, undefined, signal)
export const createFremdart = (bezeichnung: string, suchbegriffe: string[]) => anfrage<Fremdleistungsart>('POST', F, { bezeichnung, suchbegriffe })
export const createUebliche = () => anfrage<Fremdleistungsart[]>('POST', `${F}/uebliche`, {})
export const updateFremdart = (a: Pick<Fremdleistungsart, 'kennung' | 'version'>, e: { bezeichnung: string; suchbegriffe: string[]; gesperrt: boolean }) => anfrage<Fremdleistungsart>('PUT', `${F}/${encodeURIComponent(a.kennung)}`, { version: a.version, ...e })
export const deleteFremdart = (a: Pick<Fremdleistungsart, 'kennung' | 'version'>) => anfrage<void>('DELETE', `${F}/${encodeURIComponent(a.kennung)}?version=${a.version}`)
export const sichereFremdpreis = (art: string, p: Pick<Fremdpreiszeile, 'id' | 'version'> | null, e: Fremdpreiseingabe) =>
  p ? anfrage<Fremdleistungsart>('PUT', `${F}/preise/${p.id}`, { version: p.version, ...e }) : anfrage<Fremdleistungsart>('POST', `${F}/${encodeURIComponent(art)}/preise`, e)
export const deleteFremdpreis = (p: Pick<Fremdpreiszeile, 'id' | 'version'>) => anfrage<void>('DELETE', `${F}/preise/${p.id}?version=${p.version}`)
export const getFremdartAenderungen = (kennung: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${F}/${encodeURIComponent(kennung)}/aenderungen`, undefined, signal)
export const getFremdpreisAenderungen = (id: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${F}/preise/${id}/aenderungen`, undefined, signal)

export const getFremdvorschlag = (art: string, b: Fremdbedarf, signal?: AbortSignal) => anfrage<Fremdvorschlag>('POST', `${F}/vorschlag`, { art, ...b }, signal)
/** Fremdleistung zur Oberfläche laut Zeichnung oder null. */
export const erkenneOberflaeche = async (text: string, signal?: AbortSignal): Promise<Oberflaechenvorschlag | null> =>
  (await anfrage<Oberflaechenvorschlag | undefined>('GET', `${F}/oberflaeche?text=${encodeURIComponent(text)}`, undefined, signal)) ?? null
export const entscheideOberflaeche = (e: { artikel: string; index: string; oberflaeche: string; art: string; angenommen: boolean }) => anfrage<void>('POST', `${F}/oberflaeche`, e)

// ---------- Preis als Formular ----------

export interface Fremdpreiseingabe {
  lieferant: string | null
  lieferantennummer: string | null
  basis: Abrechnungsbasis
  staffel: Preisstufe[]
  mindestpreisEuro: number
  transportEuro: number
  lieferzeitAt: number | null
  stand: string | null
  gueltigAb: string | null
  gueltigBis: string | null
  bemerkung: string | null
}
export interface Stufenzeile { key: number; ab: string; preis: string }
export interface Preisformular {
  lieferant: string
  lieferantennummer: string | null
  basis: Abrechnungsbasis
  staffel: Stufenzeile[]
  mindest: string
  transport: string
  lieferzeit: string
  stand: string
  gueltigAb: string
  gueltigBis: string
  bemerkung: string
}

let schluessel = 1
export const leereStufe = (ab = ''): Stufenzeile => ({ key: schluessel++, ab, preis: '' })
export const preisformular = (p: Fremdpreiszeile | null): Preisformular => p === null
  ? { lieferant: '', lieferantennummer: null, basis: 'JeStueck', staffel: [leereStufe('0')], mindest: '', transport: '', lieferzeit: '', stand: '', gueltigAb: '', gueltigBis: '', bemerkung: '' }
  : {
      lieferant: p.lieferant ?? '', lieferantennummer: p.lieferantennummer, basis: p.basis, staffel: p.staffel.map((s) => ({ key: schluessel++, ab: feldwert(s.abMenge), preis: preiswert(s.preisEuro) })),
      mindest: p.mindestpreisEuro ? preiswert(p.mindestpreisEuro) : '', transport: p.transportEuro ? preiswert(p.transportEuro) : '', lieferzeit: p.lieferzeitAt?.toString() ?? '', stand: p.stand, gueltigAb: p.gueltigAb ?? '',
      gueltigBis: p.gueltigBis ?? '', bemerkung: p.bemerkung ?? '',
    }

/** Eingabe für den Server oder Meldungen je Feld; ganz leere Stufen zählen nicht, die erste gilt immer ab 0. */
export function preiseingabe(f: Preisformular): { eingabe: Fremdpreiseingabe | null; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  const zahl = (feld: string, text: string, was: string): number => {
    if (!text.trim()) return 0
    const n = parseNumber(text)
    if (Number.isNaN(n) || n < 0) fehler[feld] = `${was}: ${zahlmeldung(text, 'keine gültige Zahl.')}`
    return n
  }
  const zeilen = f.staffel.filter((s, i) => i === 0 || s.ab.trim() || s.preis.trim()).slice(0, f.basis === 'Pauschal' ? 1 : undefined)
  const staffel = zeilen.map((s, i): Preisstufe => {
    if (!s.preis.trim() || (i > 0 && !s.ab.trim())) fehler.staffel = 'Jede Stufe braucht Menge und Preis.'
    return { abMenge: i === 0 ? 0 : zahl('staffel', s.ab, 'Staffelmenge'), preisEuro: zahl('staffel', s.preis, 'Preis') }
  })
  const lieferzeit = f.lieferzeit.trim() ? zahl('lieferzeitAt', f.lieferzeit, 'Lieferzeit') : null
  if (lieferzeit !== null && !fehler.lieferzeitAt && !Number.isInteger(lieferzeit)) fehler.lieferzeitAt = 'Ganze Arbeitstage.'
  const leer = (t: string) => t.trim() || null
  const eingabe: Fremdpreiseingabe = {
    lieferant: leer(f.lieferant), lieferantennummer: f.lieferantennummer, basis: f.basis, staffel, mindestpreisEuro: zahl('mindestpreisEuro', f.mindest, 'Mindestpreis'), transportEuro: zahl('transportEuro', f.transport, 'Transport'),
    lieferzeitAt: lieferzeit, stand: leer(f.stand), gueltigAb: leer(f.gueltigAb), gueltigBis: leer(f.gueltigBis), bemerkung: leer(f.bemerkung),
  }
  return Object.keys(fehler).length > 0 ? { eingabe: null, fehler } : { eingabe, fehler }
}

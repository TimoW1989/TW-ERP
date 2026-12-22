// Nummernkreise (SNRO): Stand je Kreis lesen, Bereich und Warnschwelle pflegen. Vergeben werden Nummern nur auf dem Server.
import { anfrage, type Aenderung } from './api'
import { formatNumber } from './format'
import { mengeText } from './material'

const SNRO = '/api/system/nummernkreise'

export interface Nummernkreis {
  kreis: string
  modul: string
  bezeichnung: string
  format: string
  /** Jahr bei Kreisen, die je Jahr zählen. */
  jahr: number | null
  von: number | null
  bis: number | null
  letzteNummer: string | null
  /** null = Kreis voll. */
  naechsteNummer: string | null
  /** null = Kreis ohne Bereich. */
  frei: number | null
  fuellgradProzent: number | null
  warnschwelleProzent: number
  warnung: boolean
  erschoepft: boolean
  /** Der Mandant hat den Bereich geändert, sonst gilt die Vorgabe des Moduls. */
  uebersteuert: boolean
  benutzt: boolean
  version: number
}
export interface KreisEingabe { von: number | null; bis: number | null; warnschwelleProzent: number; version: number }

export const getNummernkreise = (signal?: AbortSignal) => anfrage<Nummernkreis[]>('GET', SNRO, undefined, signal)
export const updateNummernkreis = (kreis: string, e: KreisEingabe) => anfrage<Nummernkreis>('PUT', `${SNRO}/${encodeURIComponent(kreis)}`, e)
export const getKreisAenderungen = (kreis: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${SNRO}/${encodeURIComponent(kreis)}/aenderungen`, undefined, signal)

export interface KreisFormular { von: string; bis: string; warnschwelle: string }
export type KreisFehler = Partial<Record<'von' | 'bis' | 'warnschwelleProzent', string>>

export const kreisformularAus = (k: Nummernkreis): KreisFormular => ({ von: k.von?.toString() ?? '', bis: k.bis?.toString() ?? '', warnschwelle: String(k.warnschwelleProzent) })

/** Nummern sind ganze Zahlen ohne Tausenderpunkte; Leerzeichen zum Gliedern („39 999 999“) sind erlaubt. */
function ganz(text: string): number | null | undefined {
  const t = text.replace(/\s/g, '')
  if (!t) return null
  return /^\d{1,15}$/.test(t) ? Number(t) : undefined
}

export function kreisformularZuEingabe(f: KreisFormular, version: number): { eingabe: KreisEingabe; fehler: KreisFehler } {
  const fehler: KreisFehler = {}
  const von = ganz(f.von)
  const bis = ganz(f.bis)
  const schwelle = ganz(f.warnschwelle)
  if (von === undefined) fehler.von = 'Von als ganze Zahl eingeben, z. B. 30000001.'
  if (bis === undefined) fehler.bis = 'Bis als ganze Zahl eingeben, z. B. 39999999.'
  if (schwelle === undefined || schwelle === null) fehler.warnschwelleProzent = 'Warnschwelle in Prozent eingeben, z. B. 90.'
  return { eingabe: { von: von ?? null, bis: bis ?? null, warnschwelleProzent: schwelle ?? 0, version }, fehler }
}

/** Füllgrad zum Lesen: „12,5 %“, sehr kleine Werte „unter 0,1 %“. */
export function fuellgradText(k: Pick<Nummernkreis, 'fuellgradProzent' | 'benutzt'>): string {
  const p = k.fuellgradProzent
  if (p === null) return '–'
  if (p === 0 || !k.benutzt) return '0 %'
  return p < 0.1 ? 'unter 0,1 %' : `${formatNumber(p, 1)} %`
}

export const freiText = (k: Pick<Nummernkreis, 'frei'>): string => (k.frei === null ? 'unbegrenzt' : mengeText(k.frei, 0))

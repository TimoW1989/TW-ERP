// Automatiken (SM36): was das System selbst tut, der Schalter je Mandant und die Vorgaben für Aufgaben (Zuständigkeit, Fristen, Eskalation).
import { anfrage, type Aenderung } from './api'

const AUTOMATIKEN = '/api/system/automatiken'
const EINSTELLUNGEN = '/api/vorgang/einstellungen'

export type Automatikstufe = 'Vorbelegen' | 'Vorschlagen' | 'Selbsttaetig'
export interface Automatik {
  kennung: string
  modul: string
  bezeichnung: string
  beschreibung: string
  stufe: Automatikstufe
  ruecknahme: string | null
  aktiv: boolean
  standardAn: boolean
  /** Nur bei der Stufe Vorschlagen. */
  vorschlaege: { offen: number; angenommen: number; geaendert: number; abgelehnt: number } | null
  version: number
}
export const STUFE_TEXT: Readonly<Record<Automatikstufe, string>> = { Vorbelegen: 'belegt vor', Vorschlagen: 'schlägt vor', Selbsttaetig: 'handelt selbst' }

export const getAutomatiken = (signal?: AbortSignal) => anfrage<Automatik[]>('GET', AUTOMATIKEN, undefined, signal)
export const schalteAutomatik = (a: Automatik, aktiv: boolean) => anfrage<Automatik>('PUT', `${AUTOMATIKEN}/${encodeURIComponent(a.kennung)}`, { aktiv, version: a.version })

export interface Typeinstellung { typ: string; bezeichnung: string; modul: string; rolle: string; fristStunden: number; eskalationStunden: number; uebersteuert: boolean; fristAmObjekt: boolean; rollen: string[] }
export interface Eskalationsglied { rolle: string; naechste: string | null }
export interface Aufgabeneinstellung {
  /** „07:00:00“ */
  arbeitsbeginn: string
  arbeitsende: string
  typen: Typeinstellung[]
  eskalation: Eskalationsglied[]
  letzterLauf: string | null
  lauffehler: string | null
  version: number
}
export const getAufgabeneinstellung = (signal?: AbortSignal) => anfrage<Aufgabeneinstellung>('GET', EINSTELLUNGEN, undefined, signal)
export const getEinstellungAenderungen = (signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${EINSTELLUNGEN}/aenderungen`, undefined, signal)
export const updateAufgabeneinstellung = (e: Einstellungseingabe) => anfrage<Aufgabeneinstellung>('PUT', EINSTELLUNGEN, e)

export interface Einstellungsformular {
  arbeitsbeginn: string
  arbeitsende: string
  typen: { typ: string; rolle: string; fristStunden: string; eskalationStunden: string }[]
  /** Leerer Text = niemand. */
  eskalation: { rolle: string; naechste: string }[]
}
export interface Einstellungseingabe {
  arbeitsbeginn: string
  arbeitsende: string
  typen: { typ: string; rolle: string; fristStunden: number; eskalationStunden: number }[]
  eskalation: Eskalationsglied[]
  version: number
}

export const einstellungsformularAus = (e: Aufgabeneinstellung): Einstellungsformular => ({
  arbeitsbeginn: e.arbeitsbeginn.slice(0, 5),
  arbeitsende: e.arbeitsende.slice(0, 5),
  typen: e.typen.map((t) => ({ typ: t.typ, rolle: t.rolle, fristStunden: String(t.fristStunden), eskalationStunden: String(t.eskalationStunden) })),
  eskalation: e.eskalation.map((g) => ({ rolle: g.rolle, naechste: g.naechste ?? '' })),
})

/** Fehlerschlüssel wie beim Server: `<typ>.fristStunden`. */
export function einstellungZuEingabe(f: Einstellungsformular, version: number): { eingabe: Einstellungseingabe; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  const ganz = (text: string, schluessel: string) => {
    if (/^\d{1,4}$/.test(text.trim())) return Number(text)
    fehler[schluessel] = 'Ganze Arbeitsstunden eingeben.'
    return 0
  }
  const zeit = (text: string, schluessel: string) => {
    const t = text.trim()
    if (!/^([01]?\d|2[0-3]):[0-5]\d$/.test(t)) fehler[schluessel] = 'Uhrzeit eingeben, z. B. 07:00.'
    return `${t.padStart(5, '0')}:00`
  }
  const eingabe = {
    arbeitsbeginn: zeit(f.arbeitsbeginn, 'arbeitsbeginn'),
    arbeitsende: zeit(f.arbeitsende, 'arbeitsende'),
    typen: f.typen.map((t) => ({ typ: t.typ, rolle: t.rolle, fristStunden: ganz(t.fristStunden, `${t.typ}.fristStunden`), eskalationStunden: ganz(t.eskalationStunden, `${t.typ}.eskalationStunden`) })),
    eskalation: f.eskalation.map((g) => ({ rolle: g.rolle, naechste: g.naechste || null })),
    version,
  }
  return { eingabe, fehler }
}

// Presszeiten (OP4P) und die Auskunft „Welche Presse kann das?“: Typen, Aufrufe, Formular ↔ Schnittstelle. Rohdicke, Zyklus, Lücken und
// Gründe rechnet der Server.
import { anfrage, type Aenderung } from './api'
import { feldwert, parseNumber, zahlmeldung } from './format'

export interface Plattenzeit { presse: string; bezeichnung: string; etagen: number | null; minuten: number | null }
export interface Presszeit {
  id: string
  werkstoff: string
  werkstoffBezeichnung: string | null
  /** Arbeitsplatznummer; null = alle Pressen. */
  presse: string | null
  presseBezeichnung: string | null
  dickeVonMm: number
  dickeBisMm: number
  vorbereitungMin: number
  heizenMin: number
  haltenMin: number
  kuehlenMin: number
  entnahmeMin: number
  zyklusMin: number
  /** Die Vorbereitung dauert länger als die Presse belegt ist und bestimmt den Zyklus. */
  vorbereitungBestimmt: boolean
  jePlatte: Plattenzeit[]
  bemerkung: string | null
  version: number
  geaendertAm: string
}
export interface Dickenbereich { vonMm: number; bisMm: number }
export interface Presszeitluecke { werkstoff: string; presse: string | null; bezeichnung: string | null; bereiche: Dickenbereich[] }
export interface Presse { nummer: string; bezeichnung: string; gesperrt: boolean; etagen: number | null; dickeVonMm: number | null; dickeBisMm: number | null }
export interface Presszeiten {
  zeilen: Presszeit[]
  luecken: Presszeitluecke[]
  werkstoffe: { nummer: string; bezeichnung: string }[]
  pressen: Presse[]
  hobelzugabeMm: number
}
export interface PresszeitEingabe {
  werkstoff: string | null; presse: string | null; dickeVonMm: number | null; dickeBisMm: number | null
  vorbereitungMin: number | null; heizenMin: number | null; haltenMin: number | null; kuehlenMin: number | null; entnahmeMin: number | null
  bemerkung: string | null; version: number
}
export interface Pressform { nummer: string; bezeichnung: string; laengeMm: number; breiteMm: number }
export interface Pressenurteil {
  presse: string; bezeichnung: string; geeignet: boolean; gruende: string[]; formen: Pressform[]; etagen: number | null
  zyklusMin: number | null; jePlatteMin: number | null; vorbereitungMin: number | null; zeitGiltFuerAlle: boolean; bemerkung: string | null
}
export interface Pressenauskunft { rohdickeMm: number; rohdickeBisMm: number | null; hobelzugabeMm: number | null; pressen: Pressenurteil[] }

const P = '/api/ressourcen/presszeiten'
export const getPresszeiten = (signal?: AbortSignal) => anfrage<Presszeiten>('GET', P, undefined, signal)
export const createPresszeit = (e: PresszeitEingabe) => anfrage<Presszeit>('POST', P, e)
export const updatePresszeit = (id: string, e: PresszeitEingabe) => anfrage<Presszeit>('PUT', `${P}/${id}`, e)
export const deletePresszeit = (id: string, version: number) => anfrage<void>('DELETE', `${P}/${id}?version=${version}`)
export const getPresszeitAenderungen = (id: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${P}/${id}/aenderungen`, undefined, signal)
export const getPressenauskunft = (frage: string, signal?: AbortSignal) => anfrage<Pressenauskunft>('GET', `${P}/auskunft?${frage}`, undefined, signal)

// ---------- Texte ----------

export const minuten = (n: number | null) => (n === null ? '–' : `${feldwert(n)}\u00A0min`)
export const bereichstext = (b: Dickenbereich) => (b.vonMm === b.bisMm ? `${feldwert(b.vonMm)} mm` : `${feldwert(b.vonMm)} bis ${feldwert(b.bisMm)} mm`)
export const presszeitname = (z: Pick<Presszeit, 'werkstoff' | 'dickeVonMm' | 'dickeBisMm' | 'presse'>) =>
  `${z.werkstoff}, ${bereichstext({ vonMm: z.dickeVonMm, bisMm: z.dickeBisMm })}, ${z.presse ? `Presse ${z.presse}` : 'alle Pressen'}`

/** „PE1000 auf Presse 5101: 10 bis 19,9 mm und 80,1 bis 100 mm“ */
export function lueckentext(l: Presszeitluecke): string {
  const bereiche = l.bereiche.map(bereichstext)
  const letzter = bereiche.pop() ?? ''
  return `${l.werkstoff}${l.presse ? ` auf ${l.presse} ${l.bezeichnung ?? ''}`.trimEnd() : ''}: ${bereiche.length > 0 ? `${bereiche.join(', ')} und ${letzter}` : letzter}`
}

/** Was gepresst werden muss, in einem Satz. */
export function rohdickentext(a: Pressenauskunft): string {
  return a.rohdickeBisMm === null
    ? `Rohdicke mindestens ${feldwert(a.rohdickeMm)} mm: Fertigdicke und ${feldwert(a.hobelzugabeMm)} mm Hobelzugabe insgesamt.`
    : `Rohdicke ${feldwert(a.rohdickeMm)} mm, pressblank: Die gelieferte Platte darf ${feldwert(a.rohdickeMm)} bis ${feldwert(a.rohdickeBisMm)} mm dick sein (Toleranz −0/+4 mm). Geprüft wird jede Presse mit ${feldwert(a.rohdickeMm)} mm.`
}

// ---------- Pflegeformular ----------

export const zeitfelder = [
  { feld: 'vorbereitungMin', label: 'Vorbereitung', hint: 'Form füllen, läuft neben der Presse' },
  { feld: 'heizenMin', label: 'Heizen' },
  { feld: 'haltenMin', label: 'Halten' },
  { feld: 'kuehlenMin', label: 'Kühlen' },
  { feld: 'entnahmeMin', label: 'Entnahme', hint: 'Platte heraus, nächste Form hinein' },
] as const satisfies readonly { feld: keyof PresszeitEingabe; label: string; hint?: string }[]
type Zeitfeld = (typeof zeitfelder)[number]['feld']
export type Presszeitformular = Record<Zeitfeld | 'werkstoff' | 'presse' | 'dickeVonMm' | 'dickeBisMm' | 'bemerkung', string>

export const leeresPresszeitformular = (werkstoff = '', presse = ''): Presszeitformular => ({
  werkstoff, presse, dickeVonMm: '', dickeBisMm: '', vorbereitungMin: '', heizenMin: '', haltenMin: '', kuehlenMin: '', entnahmeMin: '', bemerkung: '',
})

export const presszeitformularAus = (z: Presszeit): Presszeitformular => ({
  werkstoff: z.werkstoff, presse: z.presse ?? '', dickeVonMm: feldwert(z.dickeVonMm), dickeBisMm: feldwert(z.dickeBisMm),
  vorbereitungMin: feldwert(z.vorbereitungMin), heizenMin: feldwert(z.heizenMin), haltenMin: feldwert(z.haltenMin), kuehlenMin: feldwert(z.kuehlenMin),
  entnahmeMin: feldwert(z.entnahmeMin), bemerkung: z.bemerkung ?? '',
})

/** Formular → Eingabe. Im Browser nur „keine Zahl“; Pflichtfelder, Grenzen und Überlappung meldet der Server. */
export function presszeitformularZuEingabe(f: Presszeitformular, version: number): { eingabe: PresszeitEingabe; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  const zahl = (feld: keyof Presszeitformular): number | null => {
    if (!f[feld].trim()) return null
    const n = parseNumber(f[feld])
    if (Number.isFinite(n)) return n
    fehler[feld] = zahlmeldung(f[feld], 'Eine Zahl, zum Beispiel 20 oder 12,5.')
    return null
  }
  return {
    eingabe: {
      werkstoff: f.werkstoff || null, presse: f.presse || null, dickeVonMm: zahl('dickeVonMm'), dickeBisMm: zahl('dickeBisMm'),
      vorbereitungMin: zahl('vorbereitungMin'), heizenMin: zahl('heizenMin'), haltenMin: zahl('haltenMin'), kuehlenMin: zahl('kuehlenMin'), entnahmeMin: zahl('entnahmeMin'),
      bemerkung: f.bemerkung.trim() || null, version,
    },
    fehler,
  }
}

// ---------- Formular der Auskunft ----------

export interface Pressenfrage { werkstoff: string; dicke: string; gehobelt: boolean; laenge: string; breite: string }
export const leerePressenfrage = (): Pressenfrage => ({ werkstoff: '', dicke: '', gehobelt: false, laenge: '', breite: '' })

/** Formular → Abfrage für die Adresse; leere Felder fehlen, der Server nennt, was nötig ist. */
export function pressenfrageAus(f: Pressenfrage): { frage: string; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  const frage = new URLSearchParams()
  if (f.werkstoff) frage.set('werkstoff', f.werkstoff)
  for (const feld of ['dicke', 'laenge', 'breite'] as const) {
    if (!f[feld].trim()) continue
    const n = parseNumber(f[feld])
    if (Number.isFinite(n)) frage.set(feld, String(n))
    else fehler[feld] = zahlmeldung(f[feld], 'Eine Zahl, zum Beispiel 20 oder 12,5.')
  }
  frage.set('gehobelt', String(f.gehobelt))
  return { frage: frage.toString(), fehler }
}

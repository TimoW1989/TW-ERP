// Änderung nach der Bestätigung (VA02): Aufrufe und reine Formularfunktionen. Geschickt wird nur, was sich gegenüber dem bestätigten Auftrag ändert;
// Preise, Termine und den Vergleich rechnet der Server. Bis die Änderung bestätigt ist, gilt der alte Stand.
import { mitPosition, type Feldfehler } from './angebot'
import { anfrage } from './api'
import {
  aktion, formularAus, formularZuEingabe, istGeteilt, teileAus, teileEingabe, type Aenderungsmerkmal, type Aenderungswert, type Auftrag, type Auftragsaenderung, type Auftragsposition, type EinteilungEingabe, type PositionEingabe, type PositionFormular,
  type Pruefanlass, type Pruefzeile, type Satz, type Stornogrund, type Teilform, type Terminvorschlag,
} from './auftrag'
import { formatDate } from './datum'
import { feldwert, formatNumber, parseNumber, preiswert, zahlmeldung } from './format'

const A = '/api/auftrag/auftraege'

export const STORNOGRUND: Readonly<Record<Stornogrund, string>> = { BedarfEntfallen: 'Bedarf entfallen', Termin: 'Termin zu spät', Preis: 'Preis', Fehlbestellung: 'Falsch bestellt', Sonstiges: 'Anderer Grund' }
export const AENDERUNGSMERKMAL: Readonly<Record<Aenderungsmerkmal, string>> = {
  NeuePosition: 'Neue Position', Storno: 'Storniert', Artikel: 'Artikel', Index: 'Zeichnungsindex', Menge: 'Menge', Termin: 'Versand am', Preis: 'Preis', Zuschlag: 'Zuschlag', Laufzeit: 'Laufzeit bis', Netto: 'Nettosumme',
}
export const PRUEFANLASS: Readonly<Record<Pruefanlass, string>> = { Artikelsperre: 'Artikel oder Index gesperrt', Kundensperre: 'Kunde gesperrt', Vorgabe: 'Kundenvorgabe geändert' }

export interface AenderungPositionEingabe {
  id?: string
  menge?: number | null
  artikel?: string
  index?: string
  vonHand?: boolean
  preis?: number | null
  preisBleibt?: boolean
  wunschtermin?: string
  einteilungen?: EinteilungEingabe[]
  storno?: Stornogrund
  neu?: PositionEingabe
}
export interface AenderungEingabe { version: number; ausloeser: 'Kunde' | 'Wir'; grund: string | null; laufzeitBis?: string; positionen: AenderungPositionEingabe[]; rueckfrage?: string }
export interface Standtermin { position: number; einteilung: number; termin: string; grund: string | null }
export interface LieferungEingabe { datum: string; lieferschein: string; vermerk: string | null; zeilen: { position: number; menge: number | null }[] }

export const rechneAenderung = (a: Satz, e: AenderungEingabe, signal?: AbortSignal) => anfrage<Auftragsaenderung>('POST', `${A}/${a.nummer}/aenderung/rechnen`, e, signal)
export const sichereAenderung = (a: Satz, e: AenderungEingabe) => anfrage<Auftrag>('PUT', `${A}/${a.nummer}/aenderung`, e)
export const bestaetigeAenderung = (a: Satz) => aktion(a, 'aenderung/bestaetigen')
export const gibAenderungFrei = (a: Satz) => aktion(a, 'aenderung/freigeben')
export const verwirfAenderung = (a: Satz) => aktion(a, 'aenderung/verwerfen')
export const meldeStand = (a: Satz, stand: string, termine: Standtermin[]) => aktion(a, 'aenderung/stand', { stand: stand.trim() || null, termine })
export const aenderungsvorschauUrl = (a: Satz) => `${A}/${a.nummer}/aenderung/vorschau?stand=${a.version}`
export const setzeHalt = (a: Satz, halt: boolean, position: number | null, grund: string | null) => aktion(a, 'halt', { halt, position, grund })
/** Ohne den Stand des Auftrags: Die Meldung nimmt niemandem seine Eingaben weg. */
export const meldeLieferung = (nummer: string, e: LieferungEingabe) => anfrage<Auftrag>('POST', `${A}/${nummer}/lieferung`, e)
export const nimmLieferungZurueck = (nummer: string, id: string, grund: string) => anfrage<Auftrag>('POST', `${A}/${nummer}/lieferung/${id}/zurueck`, { grund })
export const getPruefliste = (signal?: AbortSignal) => anfrage<Pruefzeile[]>('GET', '/api/auftrag/pruefliste', undefined, signal)
export const entscheidePruefung = (z: Pruefzeile, entscheidung: 'Weiter' | 'Halt', vermerk: string | null) =>
  anfrage<unknown>('POST', '/api/auftrag/pruefliste', { auftrag: z.auftrag, position: z.position, anlass: z.anlass, merkmal: z.merkmal, entscheidung, vermerk })

// ---------- Formular ----------

/** Werte einer bestätigten Position; wo nichts anderes steht, bleibt der alte. */
export interface Zeilenform {
  id: string
  menge: string
  artikel: string
  index: string
  /** Eingetragener Preis; null = keiner. */
  preis: string | null
  /** Antwort auf die Preisfrage zur neuen Menge. */
  preisBleibt: boolean | null
  wunschtermin: string
  /** Tag aus einer Rückfrage: Er geht mit, auch wenn der Wunschtermin schon auf ihm stand. */
  zusage?: string
  teile: Teilform[] | null
  storno: Stornogrund | null
}
export interface AenderungFormular { ausloeser: 'Kunde' | 'Wir'; grund: string; /** Ende der Laufzeit; leer, wenn es kein Rahmen ist. */ laufzeitBis: string; zeilen: Zeilenform[]; neue: PositionFormular[]; rueckfrage?: string }

/** Bestellt und noch nicht ganz geliefert: Nur das lässt sich ändern. */
export const aenderbar = (p: Auftragsposition): boolean => (p.status === 'Bestaetigt' || p.status === 'Teilgeliefert') && p.art !== 'Text'
/** Es gibt noch nichts zu sichern. */
export const nichtsGeaendert = (e: AenderungEingabe): boolean => e.positionen.length === 0 && !e.laufzeitBis
export const auftragAenderbar = (a: Pick<Auftrag, 'status'>): boolean => a.status === 'Bestaetigt' || a.status === 'Teilgeliefert'
export const geliefertVon = (p: Auftragsposition): number => p.einteilungen.reduce((s, t) => s + t.geliefert, 0)

const zeileAus = (p: Auftragsposition, teil: Partial<Zeilenform> = {}): Zeilenform => ({
  id: p.id, menge: feldwert(p.menge), artikel: p.artikel ?? '', index: p.index ?? '', preis: null, preisBleibt: null, wunschtermin: p.einteilung?.wunschtermin ?? '', teile: teileAus(p), storno: null, ...teil,
})

/** Trägt den Termin einer Rückfrage in jede Position ein, die später zugesagt ist. Mit mehreren Teillieferungen entscheidet ein Mensch, welche er betrifft. */
const mitVorschlag = (z: Zeilenform, p: Auftragsposition, v: Terminvorschlag | null): Zeilenform =>
  v && !z.storno && p.einteilungen.length === 1 && p.einteilung?.bestaetigterTermin && p.einteilung.bestaetigterTermin > v.termin ? { ...z, wunschtermin: v.termin, zusage: v.termin } : z

/** Formular aus dem Auftrag und, wenn es einen gibt, dem offenen Antrag; mit `vorschlag` steht der zugesagte Termin schon darin. */
export function aenderungsformular(a: Auftrag, vorschlag: Terminvorschlag | null = null): AenderungFormular {
  // Ein Antrag aus einer Rückfrage nennt ihre Nummer im Vermerk; beim Bearbeiten bleibt die Zusage darin.
  const rueckfrage = vorschlag?.rueckfrage ?? /Rückfrage (RF-[\d-]+)/.exec(a.aenderung?.grund ?? '')?.[1]
  const offen = a.aenderung?.positionen ?? []
  const neue = offen.filter((x) => x.neu).map((x) => x.position)
  return {
    ausloeser: a.aenderung?.ausloeser ?? 'Kunde', grund: a.aenderung?.grund ?? '', laufzeitBis: a.rahmen ? (a.aenderung?.laufzeitBis ?? a.rahmen.bis) : '',
    zeilen: a.positionen.filter(aenderbar).map((p) => {
      const x = offen.find((o) => o.position.id === p.id)
      const z = !x ? zeileAus(p) : x.storno ? zeileAus(p, { storno: x.storno, preisBleibt: x.preisBleibt ?? null }) : zeileAus({ ...x.position, id: p.id }, { preis: x.vonHand ? preiswert(x.position.preis) : null, preisBleibt: x.preisBleibt ?? null })
      const zugesagt = x?.position.einteilung?.bestaetigterTermin
      return mitVorschlag(rueckfrage && zugesagt && zugesagt === z.wunschtermin && zugesagt !== p.einteilung?.bestaetigterTermin ? { ...z, zusage: zugesagt } : z, p, vorschlag)
    }),
    neue: neue.length === 0 ? [] : formularAus({ ...a, positionen: neue }).positionen.map((p) => ({ ...p, id: null, nummer: null })),
    ...(rueckfrage ? { rueckfrage } : {}),
  }
}

/** Platz im Formular, zu dem eine gesendete Position gehört. */
export type Aenderungsplatz = { zeile: string } | { neue: number }
export interface Aenderungsversand { eingabe: AenderungEingabe; fehler: Feldfehler; plaetze: Aenderungsplatz[] }

/** Eine Zeile gegen ihre bestätigte Position; leer = unverändert. */
function zeileZuEingabe(z: Zeilenform, p: Auftragsposition, fehler: Feldfehler): AenderungPositionEingabe {
  // Bleibt nach einer Teillieferung etwas bestellt, kann dafür ein anderer Preis gelten.
  if (z.storno) return z.preisBleibt === null ? { storno: z.storno } : { storno: z.storno, preisBleibt: z.preisBleibt }
  const zahl = (wert: string, feld: 'menge' | 'preis', leer: string): number | null => {
    const n = wert.trim() ? parseNumber(wert) : NaN
    if (!Number.isNaN(n)) return n
    fehler[`${z.id}.${feld}`] = wert.trim() ? zahlmeldung(wert, `„${wert.trim()}“ ist keine Zahl.`) : leer
    return null
  }
  const x: AenderungPositionEingabe = {}
  const menge = zahl(z.menge, 'menge', 'Bitte die Menge eintragen. Soll nichts mehr kommen, die Position stornieren.')
  if (menge !== p.menge) x.menge = menge
  if (z.artikel.trim() !== (p.artikel ?? '')) x.artikel = z.artikel.trim()
  if (z.index.trim() && z.index.trim() !== (p.index ?? '')) x.index = z.index.trim()
  const ware = Object.keys(x).length > 0
  if (z.preis !== null) { x.vonHand = true; x.preis = zahl(z.preis, 'preis', 'Bitte den Preis eintragen.') } else if (ware && z.preisBleibt !== null) x.preisBleibt = z.preisBleibt
  if (z.teile && istGeteilt(z.teile)) {
    if (x.menge === undefined && JSON.stringify(z.teile) === JSON.stringify(teileAus(p))) return x
    const teile = teileEingabe(z.menge, z.teile)
    if (teile.fehler) fehler[`${z.id}.einteilungen`] = teile.fehler
    return { ...x, menge, einteilungen: teile.einteilungen }
  }
  if (p.einteilungen.length > 1) return { ...x, menge, einteilungen: [{ nummer: z.teile?.[0]?.nummer ?? 1, menge, wunschtermin: z.wunschtermin || null }] }
  return z.wunschtermin && (z.wunschtermin !== (p.einteilung?.wunschtermin ?? '') || z.wunschtermin === z.zusage) ? { ...x, wunschtermin: z.wunschtermin } : x
}

/** Nur was sich ändert, in der Reihenfolge der Positionen, danach die neuen. */
export function aenderungZuEingabe(f: AenderungFormular, a: Auftrag, nurFertige = false): Aenderungsversand {
  const fehler: Feldfehler = {}
  const positionen: AenderungPositionEingabe[] = []
  const plaetze: Aenderungsplatz[] = []
  for (const z of f.zeilen) {
    const p = a.positionen.find((x) => x.id === z.id)
    const x = p ? zeileZuEingabe(z, p, fehler) : {}
    if (Object.keys(x).length > 0) { positionen.push({ id: z.id, ...x }); plaetze.push({ zeile: z.id }) }
  }
  const neu = formularZuEingabe({ ...formularAus({ ...a, positionen: [] }), positionen: f.neue }, a.version, a.partner, nurFertige)
  for (const [k, v] of Object.entries(neu.fehler)) if (k.startsWith('positionen')) fehler[k] = v
  neu.eingabe.positionen.forEach((p, i) => { positionen.push({ neu: p }); plaetze.push({ neue: neu.plaetze[i] ?? i }) })
  return { eingabe: { version: a.version, ausloeser: f.ausloeser, grund: f.grund.trim() || null, ...(f.laufzeitBis && f.laufzeitBis !== a.rahmen?.bis ? { laufzeitBis: f.laufzeitBis } : {}), positionen, ...(f.rueckfrage ? { rueckfrage: f.rueckfrage } : {}) }, fehler, plaetze }
}

/** Feldfehler des Servers an ihren Platz im Formular: `<id>.menge` oder, bei neuen Positionen, `positionen[0].menge`. */
export const aenderungsfehler = (felder: Readonly<Record<string, string>>, plaetze: readonly Aenderungsplatz[]): Feldfehler => Object.fromEntries(Object.entries(felder).map(([k, v]) => {
  const treffer = /^positionen\[(\d+)\](?:\.neu)?\.?(.*)$/.exec(k)
  const platz = treffer ? plaetze[Number(treffer[1])] : undefined
  return [!platz ? k : 'zeile' in platz ? `${platz.zeile}.${treffer?.[2] ?? ''}` : `positionen[${platz.neue}].${treffer?.[2] ?? ''}`, v]
}))

/** Alle Fehler in einem Satz, mit der Nummer ihrer Position. */
export function aenderungsfehlertext(fehler: Feldfehler, a: Auftrag): string {
  const alle = Object.entries(fehler).flatMap(([k, v]) => {
    const p = a.positionen.find((x) => k.startsWith(`${x.id}.`))
    return v ? [p ? mitPosition(p.nummer, v) : k.startsWith('positionen[') ? `Neue Position: ${v}` : v] : []
  })
  return alle.length > 3 ? `${alle.slice(0, 3).join(' ')} Und ${alle.length - 3} weitere.` : alle.join(' ')
}

// ---------- Vergleich ----------

/** „500 Stk“, „15,50 EUR je 10“, „200 am 01.03.2027, 300 am 15.03.2027“ */
export function vergleichswert(w: Aenderungswert | null, waehrung: string, einheit: (kennung: string) => string): string {
  if (!w) return '–'
  if (w.teile?.length) return w.teile.map((t) => `${feldwert(t.menge)} am ${t.tag ? formatDate(t.tag) : 'noch offen'}`).join(', ')
  if (w.betrag != null) return `${formatNumber(w.betrag)}\u00A0${waehrung}${(w.je ?? 1) > 1 ? ` je ${w.je}` : ''}`
  if (w.menge != null) return `${feldwert(w.menge)}${w.einheit ? `\u00A0${einheit(w.einheit)}` : ''}`
  return w.tag ? formatDate(w.tag) : w.text ?? '–'
}

// ---------- Lieferung ----------

/** Was von einer Position als Nächstes hinausgeht: der offene Rest der nächsten Teillieferung. */
export function naechsteLieferung(p: Auftragsposition): number {
  const t = p.einteilungen.filter((x) => !x.erledigt).sort((x, y) => (x.bestaetigterTermin ?? '9').localeCompare(y.bestaetigterTermin ?? '9') || x.nummer - y.nummer)[0]
  return t ? Math.round((t.menge - t.geliefert) * 1e6) / 1e6 : 0
}
export const lieferbar = (p: Auftragsposition): boolean => aenderbar(p) && p.art !== 'Einmalkosten' && !p.halt

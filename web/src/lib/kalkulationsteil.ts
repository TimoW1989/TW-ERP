// Kalkulation: Versionen, Artikel und Material aus dem Stamm, Wiederholteil, Richtpreise (KA13).
import { anfrage, type Aenderung, type GespeicherteKalkulation, type Kalkulationsauftrag, type Materialposition, type Materialpreis, type Versionsstatus, type Versionszeile, type Werkstoffhinweis } from './api'
import { formatCurrency, formatNumber } from './format'

const KA = '/api/kalkulation'

// ---------- Versionen ----------

export const VERSIONSSTATUS: Readonly<Record<Versionsstatus, string>> = { InArbeit: 'In Arbeit', Freigegeben: 'Freigegeben', Abgeloest: 'Abgelöst', Verworfen: 'Verworfen' }
export const VERSIONSTON = { InArbeit: 'information', Freigegeben: 'positive', Abgeloest: 'neutral', Verworfen: 'negative' } as const

/** `teile`: Unterteile in Arbeit mit freigeben, genau wie die Vorschau sie nannte; alles oder nichts. */
export const gibFrei = (id: string, version: number, teile?: readonly Freigabezeile[], grund?: string, bestaetigt = false) =>
  anfrage<GespeicherteKalkulation>('POST', `${KA}/${id}/freigeben`, { version, ...(grund ? { grund } : {}), ...(bestaetigt ? { bestaetigt } : {}), ...(teile ? { teile: teile.map(({ nummer, versionsnummer, version: v }) => ({ nummer, versionsnummer, version: v })) } : {}) })
export interface Freigabezeile { nummer: number; versionsnummer: number; version: number; bezeichnung: string; artikel: string | null; index: string | null; loest: number | null; hindernisse: Readonly<Record<string, string>>; warnungen: string[]; hinweise?: Werkstoffhinweis[] }
export interface Freigabevorschau { teile: Freigabezeile[]; hindernisse: Readonly<Record<string, string>>; warnungen: string[]; hinweise?: Werkstoffhinweis[] }
export const getFreigabevorschau = (id: string) => anfrage<Freigabevorschau>('GET', `${KA}/${id}/freigabevorschau`)
/** Was der gemeinsamen Freigabe entgegensteht, je Teil ein Satz; leer = alles auf einmal freigebbar. */
export const vorschauHindernisse = (v: Freigabevorschau): string[] =>
  [...v.teile.flatMap((t) => { const h = Object.values(t.hindernisse); return h.length > 0 ? [`${t.nummer}/${t.versionsnummer} ${t.bezeichnung}: ${h.join(' ')}`] : [] }), ...Object.values(v.hindernisse)]
/** Warnungen der Kalkulation und ihrer mit freigegebenen Teile; steht eine da, verlangt die Freigabe einen Grund. */
export const freigabewarnungen = (eigene: readonly string[], teile: readonly Freigabezeile[] = []): string[] =>
  [...eigene, ...teile.flatMap((t) => t.warnungen.map((w) => `${t.nummer}/${t.versionsnummer} ${t.bezeichnung}: ${w}`))]
/** Ungeprüfte Werkstoffe der Kalkulation und ihrer mit freigegebenen Teile; steht einer da, verlangt die Freigabe eine Bestätigung. */
export const freigabehinweise = (eigene: readonly Werkstoffhinweis[] = [], teile: readonly Freigabezeile[] = []): Werkstoffhinweis[] =>
  [...eigene, ...teile.flatMap((t) => (t.hinweise ?? []).map((h) => ({ ...h, text: `${t.nummer}/${t.versionsnummer} ${t.bezeichnung}: ${h.text}` })))]
export const freigabetext = (t: Freigabezeile) =>
  `${t.nummer}/${t.versionsnummer} ${t.bezeichnung}, Artikel ${t.artikel ?? '–'} Index ${t.index ?? '–'}${t.loest === null ? '' : `, löst Version ${t.loest} ab`}`
export const verwirf = (id: string, version: number, grund: string) => anfrage<GespeicherteKalkulation>('POST', `${KA}/${id}/verwerfen`, { version, grund })
/** `heute`: mit heutigen Sätzen und Materialpreisen; `anfrageposition`: für diese Position, mit den Mengen der Anfrage. */
export const neueVersion = (id: string, version: number, grund: string, mehr: { index?: string; heute?: boolean; anfrageposition?: string } = {}) =>
  anfrage<GespeicherteKalkulation>('POST', `${KA}/${id}/neue-version`, { version, grund, ...mehr })

// ---------- Teil und Material ----------

export interface Artikelmasse { mass1: number | null; mass2: number | null; mass3: number | null; laenge: number | null; breite: number | null }
/** Artikel zur Auswahl, als kalkuliertes Teil oder als Einsatzmaterial. */
export interface Teilauswahl {
  nummer: string
  bezeichnung: string
  /** Vorartikel, Freigegeben … */
  status: string
  zeichnungsteil: boolean
  zeichnungsnummer: string | null
  kunde: string | null
  /** Zuletzt angelegter zuerst. */
  indizes: { index: string; status: string }[]
  indexVorschlag: string | null
  werkstoff: string | null
  werkstoffbezeichnung: string | null
  zerspanungsgruppe: string | null
  dichteGcm3: number
  stueckgewichtKg: number | null
  form: string
  masse: Artikelmasse | null
  oberflaeche: string | null
  lagereinheit: string
  /** So viele Kalkulationen gibt es zu diesem Teil. */
  kalkulationen: number
  /** Was auf der Zeichnung steht; Vergleichswerte. */
  lautZeichnung?: { werkstoff: string | null; oberflaeche: string | null; gewichtKg: number | null } | null
  /** Vorlage des Artikels, z. B. „drehteil“. */
  verfahren?: string | null
  sorte?: string | null
  farbe?: string | null
}
export interface Werkstoffauswahl { nummer: string; bezeichnung: string; kurzname?: string | null; dichteGcm3: number; zerspanungsgruppe: string | null; /** Dafür gibt es den Verschnittplan (KA31). */ kunststoff?: boolean }
export type Massfeld = 'mass1' | 'mass2' | 'mass3' | 'laenge' | 'breite'
export interface Zuschnittform { form: string; bezeichnung: string; masse: { feld: Massfeld; bezeichnung: string }[] }
export interface Materialauswahl { werkstoffe: Werkstoffauswahl[]; formen: Zuschnittform[] }

export const getTeile = (suche: string, signal?: AbortSignal) => anfrage<Teilauswahl[]>('GET', `${KA}/teile?suche=${encodeURIComponent(suche)}`, undefined, signal)
export const findTeil = async (nummer: string, signal?: AbortSignal): Promise<Teilauswahl | null> =>
  (await anfrage<Teilauswahl[]>('GET', `${KA}/teile?nummer=${encodeURIComponent(nummer)}`, undefined, signal))[0] ?? null
/** Heutige Preise der Positionen, in ihrer Einheit oder (`eigeneEinheit`) in der, in der sie gepflegt sind. Null: beigestellt, unbekannt oder ohne Modul Preise. */
export const getMaterialpreise = (positionen: readonly Materialposition[], eigeneEinheit: boolean, signal?: AbortSignal) =>
  anfrage<(Materialpreis | null)[]>('POST', `${KA}/materialpreise`, { positionen, eigeneEinheit }, signal)
export const getMaterialauswahl = (signal?: AbortSignal) => anfrage<Materialauswahl>('GET', `${KA}/materialauswahl`, undefined, signal)

export interface Oberflaechenmasse { form: 'Quader' | 'Rund'; laenge: number | null; breite: number | null; hoehe: number | null; durchmesser: number | null; innendurchmesser: number | null }
export interface Oberflaechenergebnis { oberflaecheM2: number | null; rechenweg: string | null; fehler: string | null }
export const berechneOberflaeche = (m: Oberflaechenmasse, signal?: AbortSignal) => anfrage<Oberflaechenergebnis>('POST', `${KA}/oberflaeche`, m, signal)

// ---------- Wiederholteil ----------

export interface Wiederholteil {
  id: string
  nummer: number
  versionsnummer: number
  status: Versionsstatus
  index: string | null
  /** Freigabe bzw. letztes Sichern. */
  stand: string
  alterTage: number
  preiseinheit: number
  staffel: { losgroesse: number; preisJePreiseinheit: number; preisHeute: number | null }[]
  /** Geänderte Sätze, Preise, Index … in Klartext. */
  abweichungen: string[]
  weitere: number
  /** Eingaben der alten Kalkulation mit heutigen Sätzen und Materialpreisen. */
  auftrag: Kalkulationsauftrag
}
/** Letzte Kalkulation des Artikels oder null, wenn es noch keine gibt. */
export const getWiederholteil = async (artikel: string, index: string, signal?: AbortSignal): Promise<Wiederholteil | null> =>
  (await anfrage<Wiederholteil | undefined>('GET', `${KA}/wiederholteil?artikel=${encodeURIComponent(artikel)}&index=${encodeURIComponent(index)}`, undefined, signal)) ?? null

/** „heute“, „seit 1 Tag“, „100 Tage alt“, ab zwei Jahren in Jahren. */
export const alterText = (tage: number) => (tage <= 0 ? 'von heute' : tage === 1 ? '1 Tag alt' : tage < 730 ? `${formatNumber(tage, 0)} Tage alt` : `${formatNumber(Math.floor(tage / 365), 0)} Jahre alt`)

/**
 * Abweichung des Gewichts von dem auf der Zeichnung: das Fertiggewicht ab 5 %, oder ein Zuschnitt, der leichter ist als das fertige Teil.
 * Beides ist meist ein Zahlendreher oder die falsche Dichte; null = nichts auffällig.
 */
export function gewichtsabweichung(zeichnungKg: number | null | undefined, fertigKg: number | null, einsatzJeStueckKg: number | null): string | null {
  if (!zeichnungKg) return null
  const kg = (n: number) => `${formatNumber(n, 3)} kg`
  if (fertigKg && Math.abs(fertigKg - zeichnungKg) / zeichnungKg > 0.05) return `Fertiggewicht ${kg(fertigKg)} weicht um ${formatNumber((Math.abs(fertigKg - zeichnungKg) / zeichnungKg) * 100, 0)} % vom Gewicht laut Zeichnung (${kg(zeichnungKg)}) ab.`
  return einsatzJeStueckKg && einsatzJeStueckKg < zeichnungKg * 0.98 ? `Material je Stück ${kg(einsatzJeStueckKg)} ist leichter als das Teil laut Zeichnung (${kg(zeichnungKg)}).` : null
}

// ---------- Richtpreise (KA13) ----------

export interface Richtpreiszeile { werkstoff: string; bezeichnung: string | null; dichteGcm3: number | null; richtpreisEuro?: number | null; stand: string | null; alt: boolean; version: number; geaendertAm: string | null; gesperrt: boolean }
export const getRichtpreise = (signal?: AbortSignal) => anfrage<Richtpreiszeile[]>('GET', `${KA}/richtpreise`, undefined, signal)
export const setzeRichtpreis = (werkstoff: string, preisEuro: number | null, stand: string | null, version: number) =>
  anfrage<Richtpreiszeile>('PUT', `${KA}/richtpreise/${encodeURIComponent(werkstoff)}`, { preisEuro, stand, version })
export const getRichtpreisAenderungen = (werkstoff: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${KA}/richtpreise/${encodeURIComponent(werkstoff)}/aenderungen`, undefined, signal)

type Einmalversion = Pick<Versionszeile, 'versionsnummer' | 'separat' | 'imPreis'>

/**
 * Einmalkosten, die eine Version separat ausweist und die andere nicht (oder mit anderem Betrag): Dann sagt der Stückpreis allein nicht, was sich
 * geändert hat. Nennt den Grund und die Beträge, die der Vergleich je Menge dazurechnet; null, wenn sich nichts verschoben hat.
 */
export function einmalkostenvergleich(nummer: number, davor: Einmalversion, gezeigt: Einmalversion): { text: string; davor: number; gezeigt: number } | null {
  const summe = (v: Einmalversion) => (v.separat ?? []).reduce((s, e) => s + e.angebotswert, 0)
  const [alt, neu] = [summe(davor), summe(gezeigt)]
  if (alt === neu) return null
  const kennung = (v: Einmalversion) => `${nummer}/${v.versionsnummer}`
  const wechsel = (von: Einmalversion, nach: Einmalversion) => (nach.separat ?? []).filter((e) => von.imPreis?.includes(e.bezeichnung) && !nach.imPreis?.includes(e.bezeichnung))
    .map((e) => `„${e.bezeichnung}“ steht in ${kennung(nach)} separat (${formatCurrency(e.angebotswert)}), in ${kennung(von)} im Stückpreis.`)
  const saetze = [...wechsel(davor, gezeigt), ...wechsel(gezeigt, davor)]
  if (saetze.length === 0) saetze.push(`Separate Einmalkosten: ${kennung(davor)} ${formatCurrency(alt)}, ${kennung(gezeigt)} ${formatCurrency(neu)}.`)
  return { text: `${saetze.join(' ')} Die Änderung vergleicht die Preise einschließlich der separaten Einmalkosten.`, davor: alt, gezeigt: neu }
}

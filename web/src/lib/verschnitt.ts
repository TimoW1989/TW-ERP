// Verschnittplan (KA31): Formular ↔ Schnittstelle und die Sätze, mit denen das Ergebnis erklärt wird. Gerechnet wird nur auf dem Server.
import { anfrage } from './api'
import { feldwert, formatNumber, parseNumber, zahlmeldung } from './format'
import type { Zuschnittvorgaben } from './zuschnittvorgaben'

export type Nutzung = 'Zuschnitt' | 'Fertigteil'

/** Format einer verfügbaren Pressform; der Dickenbereich der Presse gilt für die Plattendicke und fehlt, solange er nicht gepflegt ist. */
export interface Pressformat { form: string; bezeichnung: string; laengeMm: number; breiteMm: number; presse: string; dickeVonMm: number | null; dickeBisMm: number | null; besaeumrandMm: number }
export interface Saege { nummer: string; bezeichnung: string; gepflegt: boolean; grenzen?: { klemmrandMm: number | null } }
export interface Verschnittstamm { vorgaben: Zuschnittvorgaben; werkstoffe: { nummer: string; bezeichnung: string }[]; saegen: Saege[]; pressformate: Pressformat[] }
export interface Plattenangebot { artikel: string; bezeichnung: string; sorte: string | null; farbe: string | null; oberflaeche: string | null; dickeMm: number; laengeMm: number; breiteMm: number; einordnung?: string | null }

export interface Planteil { nr: number; kennung: string; x: number; y: number; laenge: number; breite: number; gedreht: boolean; lager: boolean }
/** Ohne Besäumrand; `roh…` ist das echte Maß, größer als das nutzbare, solange der Rand noch daran ist. */
export interface Planrest { nr: number; x: number; y: number; laenge: number; breite: number; verwertbar: boolean; rohLaenge: number; rohBreite: number }
/** Zwischenstück „Streifen 3“ der Schnittfolge. */
export interface Planstreifen { nr: number; x: number; y: number; laenge: number; breite: number }
export interface Planschnitt { nr: number; stufe: number; art: 'Besaeumen' | 'Quer' | 'Laengs'; stueck: string; anschlagMm: number; laengeMm: number; ergebnis: string; x: number; y: number; haltMm: number; klemmseite: Klemmseite; hinten: string | null
  /** Maß des Stücks, wie es vor dem Schnitt aufliegt, und die Seite, an der es zuletzt geklemmt war (null = zum ersten Mal). */
  stueckLaengeMm: number; stueckBreiteMm: number; lage: Klemmseite | null }
export type Klemmseite = 'Rechts' | 'Unten' | 'Links' | 'Oben'
/** Fläche unter dem Spanner: bei Querschnitten am rechten, bei Längsschnitten am unteren Ende des Stücks. */
export interface Planklemmung { stufe: number; stueck: string; art: 'Quer' | 'Laengs'; x: number; y: number; laenge: number; breite: number }
/** mm²; Teile + Lager + Reste + Abfall = Einsatz, der Rand steckt im Abfall. */
export interface Flaechen { einsatz: number; teile: number; lager: number; reste: number; abfall: number; fugen: number; rand: number }
export interface Plattenplan {
  name: string; anzahl: number; teile: Planteil[]; reste: Planrest[]; schnitte: Planschnitt[]; flaechen: Flaechen
  schnittstufen: number; anschlagwechsel: number; luftLaengeMm: number; luftBreiteMm: number; klemmungen: Planklemmung[]; streifen: Planstreifen[]
}
export interface Verschnittergebnis {
  hindernis: string | null; plaene: Plattenplan[]; platten: number; mindestplatten: number; bestmoeglich: boolean; fehlmenge: number; schnitte: number; flaechen: Flaechen
  jePlatte: { hoechstens: number; gerade: number; gedreht: number; bewiesen: boolean; ohneSpanner: number | null } | null
}
export interface Zuschnittweg {
  name: string; vonHand: boolean; laengeMm: number; breiteMm: number; besaeumrandMm: number; anzahl: number | null; artikel: Plattenangebot[]; empfohlen: boolean
  ergebnis: Verschnittergebnis; ausbeuteProzent: number; abfallProzent: number
  /** Abfall ÷ Fläche der Zuschnitte und Lagerplatten auf zwei Stellen: jede trägt ihren Teil; verwertbare Reste zählen nicht. So geht er in die Kalkulation. */
  verschnittProzent: number
  plattenmasseKg: number | null; meldungen: string[]; pressplatte: boolean; lagerProzent: number; lager: Lagerzugang[]
}
/** Aus dem freien Platz der Pressplatten fürs Lager mitgefertigt. */
export interface Lagerzugang { artikel: string; bezeichnung: string; laengeMm: number; breiteMm: number; dickeMm: number; anzahl: number; kg: number | null }
export interface Rohzuschnitt { zeile: number; laengeMm: number; breiteMm: number; stueck: number; drehen: boolean; anordnung: string | null; ueberzaehlig: number }
export interface Zuschnittplan {
  plattendickeMm: number; dickenwahl: string; hobeln: { zugabeMm: number; jeSeiteMm: number; durchgaengeJeSeite: number; spanMm: number; spanRichtwert: boolean } | null
  fugeMm: number; fugenherkunft: 'Staffel' | 'FesteFuge' | 'VonHand'; zuschnitte: Rohzuschnitt[]; wege: Zuschnittweg[]; hinweise: string[]
  klemmrand: { mm: number; herkunft: 'Saege' | 'Vorgabe' | 'VonHand'; vorgabeMm: number }; lagerformate: Plattenangebot[]
}

export interface Zuschnittanforderung {
  nutzung: Nutzung; werkstoff: string | null; sorte: string | null; farbe: string | null; dickeMm: number | null
  zeilen: { laengeMm: number | null; breiteMm: number | null; menge: number | null; drehen: boolean; teileJeZuschnitt: number | null }[]
  hobeln: boolean; plattendickeMm: number | null; fugeMm: number | null; saege: string | null
  formate: { laengeMm: number | null; breiteMm: number | null; besaeumrandMm: number | null; anzahl: number | null; pressplatte: boolean }[]
  aufmassMm: number | null; teileabstandMm: number | null; einordnung: string | null; klemmrandMm: number | null
  auffuellen: boolean; lagergrenzen: { artikel: string; hoechstens: number | null }[]
}

const V = '/api/kalkulation/verschnitt'
export const getVerschnittstamm = (signal?: AbortSignal) => anfrage<Verschnittstamm>('GET', `${V}/stamm`, undefined, signal)
export const getPlatten = (werkstoff: string, signal?: AbortSignal) => anfrage<Plattenangebot[]>('GET', `${V}/platten?werkstoff=${encodeURIComponent(werkstoff)}`, undefined, signal)
export const berechneVerschnitt = (a: Zuschnittanforderung, signal?: AbortSignal) => anfrage<Zuschnittplan>('POST', `${V}/berechnen`, a, signal)

export interface Zeilenformular { key: number; laenge: string; breite: string; menge: string; teile: string; drehen: boolean }
export interface Formatformular { key: number; laenge: string; breite: string; rand: string; anzahl: string; pressplatte: boolean }
/** Abweichung je Lagerplatte beim Auffüllen; was hier fehlt, ist ohne Grenze dabei. */
export interface Lagerwahl { an: boolean; hoechstens: string }
export interface Verschnittformular {
  nutzung: Nutzung; werkstoff: string; sorte: string; farbe: string; dicke: string; hobeln: boolean; plattendicke: string; fuge: string; saege: string
  aufmass: string; abstand: string; zeilen: Zeilenformular[]; formate: Formatformular[]
  einordnung: string; klemmrand: string; auffuellen: boolean; lagerwahl: Readonly<Record<string, Lagerwahl>>
}

/** Schlüssel für neue Zeilen; nur innerhalb der Seite eindeutig. */
export const naechsterSchluessel = (zeilen: readonly { key: number }[]) => Math.max(0, ...zeilen.map((z) => z.key)) + 1
export const leereZeile = (key: number, drehen = true): Zeilenformular => ({ key, laenge: '', breite: '', menge: '', teile: '', drehen })
export const leeresFormat = (key: number): Formatformular => ({ key, laenge: '', breite: '', rand: '', anzahl: '', pressplatte: false })
/** Zeile „Eigene Formate“ aus einer Pressform, mit ihrem Besäumrand. */
export const formatAusPresse = (key: number, p: Pressformat): Formatformular => ({ ...leeresFormat(key), laenge: feldwert(p.laengeMm), breite: feldwert(p.breiteMm), rand: feldwert(p.besaeumrandMm), pressplatte: true })
export const pressformatText = (p: Pressformat) => `${masstext(p.laengeMm, p.breiteMm)} mm · ${p.presse}${p.dickeVonMm === null || p.dickeBisMm === null ? '' : `, ${feldwert(p.dickeVonMm)} bis ${feldwert(p.dickeBisMm)} mm dick`}`

/** Formate, die nur auf Pressen passen, die diese Plattendicke nicht können: „12250 × 2080 mm: Die Presse … geht nur von 10 bis 100 mm.“ */
export function pressformatHinweise(formate: readonly Formatformular[], pressformate: readonly Pressformat[], plattendicke: number): string[] {
  return [...new Set(formate.flatMap((f) => {
    const pressen = pressformate.filter((p) => p.laengeMm === parseNumber(f.laenge) && p.breiteMm === parseNumber(f.breite))
    const geht = (p: Pressformat) => p.dickeVonMm === null || p.dickeBisMm === null || (p.dickeVonMm <= plattendicke && plattendicke <= p.dickeBisMm)
    return pressen.some(geht) ? [] : pressen.map((p) => `${masstext(p.laengeMm, p.breiteMm)} mm: ${p.presse} presst ${feldwert(p.dickeVonMm)} bis ${feldwert(p.dickeBisMm)} mm, dieser Plan braucht ${feldwert(plattendicke)} mm.`)
  }))]
}
export const leeresFormular = (): Verschnittformular => ({
  nutzung: 'Zuschnitt', werkstoff: '', sorte: '', farbe: '', dicke: '', hobeln: false, plattendicke: '', fuge: '', saege: '', aufmass: '', abstand: '', zeilen: [leereZeile(1)], formate: [],
  einordnung: '', klemmrand: '', auffuellen: true, lagerwahl: {},
})

/**
 * Formular → Anfrage. Feldnamen der Meldungen wie beim Server („zeilen[0].laengeMm“). Ganz leere Zeilen zählen nicht, ihre Stellen bleiben in `stellen`
 * erhalten, damit eine Meldung des Servers an die richtige Zeile kommt. `anfrage` ist null, solange etwas fehlt oder keine Zahl ist.
 */
export function anforderungAus(f: Verschnittformular, vorgaben?: Pick<Zuschnittvorgaben, 'aufmassMm' | 'teileabstandMm'>): { anfrage: Zuschnittanforderung | null; fehler: Record<string, string>; stellen: { zeilen: number[]; formate: number[] } } {
  const fehler: Record<string, string> = {}
  let fehlt = false
  const zahl = (text: string, feld: string, pflicht = false, ganz = false): number | null => {
    if (!text.trim()) { if (pflicht) fehlt = true; return null }
    const n = parseNumber(text)
    if (!(n >= 0) || (ganz && !Number.isInteger(n))) { fehler[feld] = zahlmeldung(text, ganz ? 'Eine ganze Zahl.' : 'Eine Zahl, zum Beispiel 505 oder 12,5.'); return null }
    return n
  }
  const fertigteil = f.nutzung === 'Fertigteil'
  const zeilen = f.zeilen.map((z, i) => ({ z, i })).filter(({ z }) => [z.laenge, z.breite, z.menge].some((t) => t.trim()))
  const formate = f.formate.map((z, i) => ({ z, i })).filter(({ z }) => [z.laenge, z.breite, z.anzahl].some((t) => t.trim()))
  const anforderung: Zuschnittanforderung = {
    nutzung: f.nutzung,
    werkstoff: f.werkstoff || null,
    sorte: f.sorte || null,
    farbe: f.farbe || null,
    dickeMm: zahl(f.dicke, 'dickeMm', true),
    zeilen: zeilen.map(({ z, i }) => ({
      laengeMm: zahl(z.laenge, `zeilen[${i}].laengeMm`, true), breiteMm: zahl(z.breite, `zeilen[${i}].breiteMm`, true), menge: zahl(z.menge, `zeilen[${i}].menge`, true, true),
      drehen: z.drehen, teileJeZuschnitt: fertigteil ? zahl(z.teile, `zeilen[${i}].teileJeZuschnitt`, false, true) : null,
    })),
    hobeln: f.hobeln,
    plattendickeMm: zahl(f.plattendicke, 'plattendickeMm'),
    fugeMm: zahl(f.fuge, 'fugeMm'),
    saege: f.saege || null,
    formate: formate.map(({ z, i }) => ({
      laengeMm: zahl(z.laenge, `formate[${i}].laengeMm`, true), breiteMm: zahl(z.breite, `formate[${i}].breiteMm`, true),
      besaeumrandMm: zahl(z.rand, `formate[${i}].besaeumrandMm`), anzahl: zahl(z.anzahl, `formate[${i}].anzahl`, false, true), pressplatte: z.pressplatte,
    })),
    aufmassMm: fertigteil ? zahl(f.aufmass, 'aufmassMm') : null,
    teileabstandMm: fertigteil ? zahl(f.abstand, 'teileabstandMm') : null,
    einordnung: f.einordnung || null,
    klemmrandMm: zahl(f.klemmrand, 'klemmrandMm'),
    // Nur Pressplatten werden aufgefüllt; ohne sie bleibt die Anfrage gleich und wird nicht neu gerechnet.
    auffuellen: f.auffuellen && formate.some(({ z }) => z.pressplatte),
    lagergrenzen: !f.auffuellen || !formate.some(({ z }) => z.pressplatte) ? [] : Object.entries(f.lagerwahl)
      .map(([artikel, w]) => ({ artikel, hoechstens: w.an ? zahl(w.hoechstens, `lagergrenzen.${artikel}`, false, true) : 0 })).filter((g) => g.hoechstens !== null),
  }
  if (zeilen.length === 0 || (!f.werkstoff && formate.length === 0)) fehlt = true
  // Ohne Vorgabe in OMB2 fehlen diese Angaben erst, wenn sonst alles dasteht; vorher wäre die Meldung nur im Weg.
  if (fertigteil && vorgaben && !fehlt) {
    if (!f.aufmass.trim() && vorgaben.aufmassMm === null) fehler.aufmassMm = 'Das Aufmaß je Seite fehlt; eine Vorgabe lässt sich in OMB2 hinterlegen.'
    if (!f.abstand.trim() && vorgaben.teileabstandMm === null && anforderung.zeilen.some((z) => (z.teileJeZuschnitt ?? 1) > 1)) fehler.teileabstandMm = 'Der Abstand zwischen den Teilen fehlt (Fräser oder Sägeblatt).'
  }
  return { anfrage: fehlt || Object.keys(fehler).length > 0 ? null : anforderung, fehler, stellen: { zeilen: zeilen.map((x) => x.i), formate: formate.map((x) => x.i) } }
}

const AUFMASS = 'tw-erp.verschnitt.aufmass'
/** Zuletzt übernommenes Aufmaß je Seite in diesem Browser; hilft nur, solange OMB2 keine Vorgabe hat. */
export function gemerktesAufmass(): string {
  try { return window.localStorage.getItem(AUFMASS) ?? '' } catch { return '' }
}
export function merkeAufmass(aufmass: string) {
  try { if (aufmass.trim()) window.localStorage.setItem(AUFMASS, aufmass.trim()) } catch { /* ohne Speicher eben von Hand */ }
}

/** Meldung des Servers („zeilen[0].menge“) auf die Zeile im Formular umrechnen: Leere Zeilen hat er nie gesehen. */
export function meldungenZuordnen(felder: Readonly<Record<string, string>>, stellen: { zeilen: number[]; formate: number[] }): Record<string, string> {
  return Object.fromEntries(Object.entries(felder).map(([feld, text]) => [
    feld.replace(/^(zeilen|formate)\[(\d+)\]/, (_, art: 'zeilen' | 'formate', i: string) => `${art}[${stellen[art][Number(i)] ?? i}]`), text,
  ]))
}

export const masstext = (l: number, b: number) => `${feldwert(l)} × ${feldwert(b)}`
const platten = (n: number) => (n === 1 ? 'eine Platte' : `${formatNumber(n, 0)} Platten`)

/** Was sicher ist und was nicht: „bestmöglich“ steht nur da, wenn weniger Platten nachweislich nicht reichen. */
export function gueteText(e: Verschnittergebnis): string {
  if (e.fehlmenge > 0) return `Es fehlen ${formatNumber(e.fehlmenge, 0)} Zuschnitte: Mehr passen auf die vorhandenen Platten nicht.`
  if (e.bestmoeglich) return e.platten === 1 ? 'Bestmöglich: Eine Platte genügt.' : `Bestmöglich: Mit weniger als ${formatNumber(e.platten, 0)} Platten geht es nicht.`
  return `Gut, aber nicht bewiesen: Rechnerisch nötig ${e.mindestplatten === 1 ? 'ist' : 'sind'} mindestens ${platten(e.mindestplatten)}.`
}

/** „12 Stück je Platte (gerade 12, gedreht 10)“; nur bei einem einzigen Maß. */
export function jePlatteText(e: Verschnittergebnis): string | null {
  const s = e.jePlatte
  if (!s) return null
  return `${s.bewiesen ? 'Höchstens' : 'Mindestens'} ${formatNumber(s.hoechstens, 0)} Stück je Platte; alle längs ${formatNumber(s.gerade, 0)}${s.gedreht > 0 ? `, alle gedreht ${formatNumber(s.gedreht, 0)}` : ''}.`
}

export const FUGENHERKUNFT: Readonly<Record<Zuschnittplan['fugenherkunft'], string>> = { Staffel: 'nach Dicke', FesteFuge: 'feste Fuge', VonHand: 'von Hand' }
export const SCHNITTART: Readonly<Record<Planschnitt['art'], string>> = { Besaeumen: 'Besäumen', Quer: 'quer', Laengs: 'längs' }

export function hobeltext(p: Zuschnittplan): string | null {
  const h = p.hobeln
  return h && `Beide Seiten hobeln: je ${feldwert(h.jeSeiteMm)} mm, ${h.durchgaengeJeSeite === 1 ? 'ein Durchgang' : `${h.durchgaengeJeSeite} Durchgänge`} je Seite bei höchstens ${feldwert(h.spanMm)} mm Span${h.spanRichtwert ? ' (Schätzwert)' : ''}.`
}

export interface Restgruppe { mass: string; /** Nur bei einem Rest, an dem der Pressrand noch ist. */ nutzbar: string | null; anzahl: number; verwertbar: boolean }
/** Echtes Maß eines Rests, längere Seite zuerst, und bei einem nicht besäumten das nutzbare. */
export function restmass(r: Planrest): { mass: string; nutzbar: string | null } {
  const text = (l: number, b: number) => (r.rohLaenge >= r.rohBreite ? masstext(l, b) : masstext(b, l))
  return { mass: text(r.rohLaenge, r.rohBreite), nutzbar: r.rohLaenge === r.laenge && r.rohBreite === r.breite ? null : text(r.laenge, r.breite) }
}
/** Reste gleicher Größe zusammen, die verwertbaren zuerst. */
export function restgruppen(p: Plattenplan): Restgruppe[] {
  const gruppen = new Map<string, Restgruppe & { flaeche: number }>()
  for (const r of p.reste) {
    const { mass, nutzbar } = restmass(r)
    const schluessel = `${mass}|${nutzbar}|${r.verwertbar}`
    const g = gruppen.get(schluessel)
    if (g) g.anzahl++
    else gruppen.set(schluessel, { mass, nutzbar, anzahl: 1, verwertbar: r.verwertbar, flaeche: r.laenge * r.breite })
  }
  return [...gruppen.values()].sort((a, b) => Number(b.verwertbar) - Number(a.verwertbar) || b.flaeche - a.flaeche).map(({ mass, nutzbar, anzahl, verwertbar }) => ({ mass, nutzbar, anzahl, verwertbar }))
}

/** „nutzbar 6.110 × 2.050 mm (Besäumrand 15 mm je Seite)“; null ohne Besäumen. */
export const nutzbarText = (w: Pick<Zuschnittweg, 'laengeMm' | 'breiteMm' | 'besaeumrandMm'>) => (w.besaeumrandMm > 0 ? `nutzbar ${masstext(w.laengeMm - 2 * w.besaeumrandMm, w.breiteMm - 2 * w.besaeumrandMm)} mm (Besäumrand ${feldwert(w.besaeumrandMm)} mm je Seite)` : null)

export const KLEMMHERKUNFT: Readonly<Record<Zuschnittplan['klemmrand']['herkunft'], string>> = { Saege: 'von der Säge', Vorgabe: 'Vorgabe aus OMB2', VonHand: 'von Hand' }
const KLEMMSEITE: Readonly<Record<Klemmseite, string>> = { Rechts: 'rechts', Unten: 'unten', Links: 'links', Oben: 'oben' }
export const spannerText = (s: Planschnitt) => `${feldwert(s.haltMm)} ${KLEMMSEITE[s.klemmseite]}`
const quer = (k: Klemmseite) => k === 'Rechts' || k === 'Links'
/** Was vor diesem Schnitt mit diesem Stück geschieht: verglichen wird mit seiner letzten Lage, nicht mit der Zeile darüber, denn dazwischen lagen oft andere Stücke auf. */
export function vorherText(s: Pick<Planschnitt, 'lage' | 'klemmseite'>): string {
  if (s.lage === null || s.lage === s.klemmseite) return ''
  return quer(s.lage) === quer(s.klemmseite) ? 'wenden' : 'um 90° drehen'
}
/** Das Stück, das aufgelegt wird, in der Lage der Zeichnung. */
export const stueckText = (s: Planschnitt) => masstext(s.stueckLaengeMm, s.stueckBreiteMm)
export const ergibtText = (s: Planschnitt) => (s.hinten ? `${s.ergebnis}, im Spanner bleibt ${s.hinten}` : s.ergebnis)

/** Eine Regel für alle Zeilen der Schnittfolge, beim Besäumen mit Zahlen. */
export function anschlagregel(fugeMm: number, besaeumrandMm: number): string {
  const regel = `Der Anschlag misst immer das Stück, das abfällt; die Fuge von ${feldwert(fugeMm)} mm fällt zusätzlich weg.`
  if (besaeumrandMm <= 0) return regel
  return besaeumrandMm > fugeMm
    ? `${regel} Auch beim Besäumen: ${feldwert(Math.round((besaeumrandMm - fugeMm) * 10) / 10)} mm am Anschlag + ${feldwert(fugeMm)} mm Fuge = ${feldwert(besaeumrandMm)} mm Rand.`
    : `${regel} Beim Besäumen steht der Anschlag auf 0: Die Fuge nimmt den Rand von ${feldwert(besaeumrandMm)} mm ganz weg.`
}

/** Wohin die eingesetzte Fläche geht; Lagerplatten sind kein Verschnitt. */
export function flaechenzeilen(f: Flaechen): { name: string; mm2: number }[] {
  return [
    { name: 'Zuschnitte', mm2: f.teile }, { name: 'Lagerplatten', mm2: f.lager }, { name: 'Rest, verwertbar', mm2: f.reste }, { name: 'Abfall ohne Besäumrand', mm2: f.abfall - f.rand }, { name: 'Besäumrand', mm2: f.rand },
  ]
}

/** Lagerplatten je Artikel auf dieser Platte. */
export function lagergruppen(p: Plattenplan): { artikel: string; anzahl: number; mass: string }[] {
  const gruppen = new Map<string, { artikel: string; anzahl: number; mass: string }>()
  for (const t of p.teile.filter((x) => x.lager)) {
    const g = gruppen.get(t.kennung)
    if (g) g.anzahl++
    else gruppen.set(t.kennung, { artikel: t.kennung, anzahl: 1, mass: masstext(Math.max(t.laenge, t.breite), Math.min(t.laenge, t.breite)) })
  }
  return [...gruppen.values()]
}

/** Teile je Eingabezeile auf dieser Platte. */
export function teilegruppen(p: Plattenplan): { zeile: string; anzahl: number }[] {
  const zahl = new Map<string, number>()
  for (const t of p.teile.filter((x) => !x.lager)) zahl.set(t.kennung, (zahl.get(t.kennung) ?? 0) + 1)
  return [...zahl].map(([zeile, anzahl]) => ({ zeile, anzahl })).sort((a, b) => Number(a.zeile) - Number(b.zeile))
}

// ---------- Übernahme in die Kalkulation ----------

/** Was der Plan der Kalkulation eines Fertigteils sagt. */
export interface Planuebernahme {
  werkstoff: string | null
  laengeMm: number; breiteMm: number; plattendickeMm: number
  /** Nur, wenn die Platte dicker ist und gehobelt wird. */
  endstaerkeMm: number | null
  teileJeZuschnitt: number
  verschnittProzent: number
  /** Teile, für die der Plan gilt. */
  menge: number
  /** Lagerplatten dieses Formats. */
  artikel: readonly Plattenangebot[]
  nachweis: string
}
/** Übernahme aus dem gewählten Weg oder der Grund, warum es (noch) nicht geht. */
export function uebernahmeAus(a: Zuschnittanforderung, plan: Zuschnittplan, weg: Zuschnittweg, tag: string): Planuebernahme | { grund: string } {
  const [zeile, roh, ergebnis] = [a.zeilen[0], plan.zuschnitte[0], weg.ergebnis]
  if (a.nutzung !== 'Fertigteil') return { grund: 'Übernehmen geht nur mit „Fertigteile“.' }
  if (!zeile || !roh || a.zeilen.length > 1) return { grund: 'Übernehmen geht mit genau einem Fertigteil; die anderen Zeilen entfernen.' }
  if (ergebnis.hindernis !== null) return { grund: ergebnis.hindernis }
  if (ergebnis.fehlmenge > 0) return { grund: 'Die vorhandenen Platten reichen nicht für alle Zuschnitte.' }
  return {
    werkstoff: a.werkstoff, laengeMm: roh.laengeMm, breiteMm: roh.breiteMm, plattendickeMm: plan.plattendickeMm,
    endstaerkeMm: a.dickeMm !== null && a.dickeMm < plan.plattendickeMm ? a.dickeMm : null,
    teileJeZuschnitt: zeile.teileJeZuschnitt ?? 1, verschnittProzent: weg.verschnittProzent, menge: zeile.menge ?? 0, artikel: weg.artikel,
    nachweis: `Verschnittplan ${tag}: ${roh.stueck === 1 ? 'ein Zuschnitt' : `${formatNumber(roh.stueck, 0)} Zuschnitte`} aus ${ergebnis.platten === 1 ? 'einer Platte' : `${formatNumber(ergebnis.platten, 0)} Platten`} ${weg.name} mm${weg.lager.length > 0 ? `, dazu ${formatNumber(weg.lager.reduce((n, l) => n + l.anzahl, 0), 0)} Lagerplatten fürs Lager; Abfall nach Fläche geteilt` : ''}`,
  }
}

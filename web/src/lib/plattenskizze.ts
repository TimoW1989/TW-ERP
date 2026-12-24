// Beschriftung der Plattenzeichnung (KA31): was hineinpasst, wo die Streifennummern stehen und was unter der Zeichnung stehen muss.
import { masstext, type Planstreifen, type Planteil, type Plattenplan } from './verschnitt'

/** Zeichenfläche in Einheiten der Zeichnung; gedruckt ist eine Einheit knapp 0,2 mm. */
export const BREITE = 1000
export const HOEHE = 520
/** Kleiner liest an der Säge niemand mehr. */
const SCHRIFT_MIN = 9
const SCHRIFT_MAX = 20

export const massstab = (laenge: number, breite: number) => Math.min(BREITE / laenge, HOEHE / breite)

/** Schriftgröße, mit der ein Text in ein Rechteck passt, liegend oder gedreht; null = er passt nicht. */
export function schrift(text: string, breite: number, tiefe: number): { groesse: number; hoch: boolean } | null {
  const passt = (lang: number, kurz: number) => Math.min(SCHRIFT_MAX, lang / (text.length * 0.6), kurz * 0.8)
  const [liegend, gedreht] = [passt(breite, tiefe), passt(tiefe, breite)]
  const groesse = Math.max(liegend, gedreht)
  return groesse < SCHRIFT_MIN ? null : { groesse, hoch: gedreht > liegend }
}

/** Texte eines Teils, der ausführlichste zuerst; gezeichnet wird der erste, der passt. */
export const teiltexte = (t: Planteil): string[] => (t.lager ? [`Lager ${masstext(t.laenge, t.breite)}`, 'Lager', 'L'] : [`${t.kennung}: ${masstext(t.laenge, t.breite)}`, t.kennung])

type Flaeche = Pick<Planstreifen, 'x' | 'y' | 'laenge' | 'breite'>
const liegtIn = (a: Flaeche, b: Flaeche) => a.x >= b.x && a.y >= b.y && a.x + a.laenge <= b.x + b.laenge && a.y + a.breite <= b.y + b.breite
const inhalt = (f: Flaeche) => f.laenge * f.breite

/** Kleinster Streifen, in dem etwas liegt. */
const streifenUm = (plan: Pick<Plattenplan, 'streifen'>, f: Flaeche): Planstreifen | undefined =>
  plan.streifen.filter((s) => liegtIn(f, s)).sort((a, b) => inhalt(a) - inhalt(b) || b.nr - a.nr)[0]

/** „5, 11 bis 33“ */
function bereiche(nummern: readonly number[]): string {
  const b: [number, number][] = []
  for (const n of [...nummern].sort((x, y) => x - y)) {
    const letzter = b.at(-1)
    if (letzter?.[1] === n - 1) letzter[1] = n
    else b.push([n, n])
  }
  return b.map(([von, bis]) => (von === bis ? `${von}` : bis === von + 1 ? `${von}, ${bis}` : `${von} bis ${bis}`)).join(', ')
}

/**
 * Was in der Zeichnung keine Nummer hat, weil sie nicht lesbar hineinpasst: Teile je Streifen („Streifen 11 bis 33: je 2 × Zuschnitt 1 (190 × 60)“) und Streifen,
 * deren Teile alle beschriftet sind, mit ihrem Maß. Gleiche Streifen stehen zusammen.
 */
export function ohneNummer(plan: Pick<Plattenplan, 'teile' | 'streifen'>, m: number): string[] {
  const jeStreifen = new Map<number, Map<string, number>>()
  for (const t of plan.teile) {
    if (teiltexte(t).some((s) => schrift(s, t.laenge * m, t.breite * m))) continue
    const nr = streifenUm(plan, t)?.nr ?? 0
    const was = `${t.lager ? 'Lagerplatte' : 'Zuschnitt'} ${t.kennung} (${masstext(t.laenge, t.breite)})`
    const teile = jeStreifen.get(nr) ?? new Map<string, number>()
    jeStreifen.set(nr, teile.set(was, (teile.get(was) ?? 0) + 1))
  }
  const gleiche = new Map<string, number[]>()
  const lege = (inhaltstext: string, nr: number) => gleiche.set(inhaltstext, [...(gleiche.get(inhaltstext) ?? []), nr])
  for (const [nr, teile] of jeStreifen) lege([...teile].map(([was, n]) => `${n} × ${was}`).join(', '), nr)
  for (const nr of streifenmarken(plan, m).ohnePlatz) {
    const s = plan.streifen.find((x) => x.nr === nr)
    if (s && !jeStreifen.has(nr)) lege(masstext(s.laenge, s.breite), nr)
  }
  return [...gleiche].sort(([, a], [, b]) => Math.min(...a) - Math.min(...b)).map(([was, nummern]) =>
    nummern[0] === 0 ? `Platte: ${was}` : `Streifen ${bereiche(nummern)}: ${nummern.length > 1 ? 'je ' : ''}${was}`)
}

export interface Streifenmarke { nr: number; x: number; y: number }
type Innenmarke = Streifenmarke & { hoch: boolean }
/** Schrifthöhe einer Marke im Streifen. */
export const MARKE_INNEN = 11
/** So viel Platz nimmt „S12“ ein, und so hoch ist eine Reihe davon am Rand der Platte. */
const MARKE = 32
export const MARKENREIHE = 16

/**
 * Wo „S3“ steht: Streifen der ersten Teilung außen am Rand der Platte (nebeneinander oben, untereinander links), bei wenig Platz in mehreren Reihen; tiefere in
 * ihrer linken oberen Ecke. `reihen` = so viele Reihen braucht der Rand oben bzw. links.
 */
export function streifenmarken(plan: Pick<Plattenplan, 'streifen'>, m: number): { oben: (Streifenmarke & { reihe: number })[]; links: (Streifenmarke & { reihe: number })[]; innen: Innenmarke[]; ohnePlatz: number[]; reihenOben: number; reihenLinks: number } {
  const erste = plan.streifen.filter((s) => !plan.streifen.some((e) => e !== s && inhalt(e) > inhalt(s) && liegtIn(s, e)))
  // Nebeneinander liegen sie, wenn alle dieselbe Oberkante haben; ein einzelner gehört dorthin, wo er seine lange Seite nicht hat.
  const nebeneinander = erste.length > 1 ? erste.every((s) => s.y === erste[0]?.y) : (erste[0]?.breite ?? 0) >= (erste[0]?.laenge ?? 0)
  const reihen = (laenge: number, marken: Streifenmarke[], mitte: (s: Streifenmarke) => number) => {
    const ende: number[] = []
    return marken.sort((a, b) => mitte(a) - mitte(b)).map((s) => {
      const frei = ende.findIndex((e) => e + laenge <= mitte(s))
      const reihe = frei < 0 ? ende.length : frei
      ende[reihe] = mitte(s)
      return { ...s, reihe }
    })
  }
  const marken = erste.map((s) => ({ nr: s.nr, x: (s.x + s.laenge / 2) * m, y: (s.y + s.breite / 2) * m }))
  const oben = nebeneinander ? reihen(MARKE, marken, (s) => s.x) : []
  const links = nebeneinander ? [] : reihen(MARKE, marken, (s) => s.y)
  // Je Ecke wandert die nächste Marke dahinter; schmale Streifen tragen sie gedreht. Was nicht hineinpasst, steht unter der Zeichnung.
  const belegt = new Map<string, number>()
  const ohnePlatz: number[] = []
  const innen: Innenmarke[] = []
  for (const s of plan.streifen.filter((x) => !erste.includes(x)).sort((a, b) => inhalt(b) - inhalt(a))) {
    const [breite, tiefe, lang] = [s.laenge * m, s.breite * m, `S${s.nr}`.length * 8]
    const ecke = `${s.x}|${s.y}`
    const versatz = belegt.get(ecke) ?? 0
    const hoch = breite < versatz + lang
    if (Math.min(breite, tiefe) < MARKE_INNEN || (hoch ? tiefe : breite) < versatz + lang) { ohnePlatz.push(s.nr); continue }
    belegt.set(ecke, versatz + lang + 4)
    innen.push({ nr: s.nr, hoch, x: s.x * m + (hoch ? MARKE_INNEN / 2 : versatz + 2), y: s.y * m + (hoch ? versatz + lang : MARKE_INNEN / 2 + 1) })
  }
  const zahl = (l: { reihe: number }[]) => Math.max(0, ...l.map((s) => s.reihe + 1))
  return { oben, links, innen, ohnePlatz: ohnePlatz.sort((a, b) => a - b), reihenOben: zahl(oben), reihenLinks: zahl(links) }
}

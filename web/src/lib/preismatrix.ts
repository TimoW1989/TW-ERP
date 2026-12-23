// Preisblatt als Matrix: Zeilen Material, Spalten Dickenbereiche, Zelle Preis der ersten Stufe. Die Matrix ist nur eine andere Sicht auf die Zeilen des
// Formulars; gesichert wird immer die Liste der Zeilen.
import { parseNumber } from './format'
import { neueZeile, type Preisbasis, type ZeileFormular } from './preise'

export interface Matrixreihe { werkstoff: string; sorte: string; form: string; farbe: string; oberflaeche: string; basis: Preisbasis; preismenge: string }
export interface Matrixspalte { von: string; bis: string }
export interface Matrixrahmen { reihen: Matrixreihe[]; spalten: Matrixspalte[] }

const zahlSchluessel = (t: string) => { const n = parseNumber(t); return t.trim() === '' ? '' : Number.isNaN(n) ? t.trim() : String(n) }
export const reihenschluessel = (r: Matrixreihe): string => [r.werkstoff, r.sorte, r.form, r.farbe.trim(), r.oberflaeche, r.basis, zahlSchluessel(r.preismenge)].join('|')
export const spaltenschluessel = (s: Matrixspalte): string => `${zahlSchluessel(s.von)}|${zahlSchluessel(s.bis)}`
const reiheVon = (z: ZeileFormular): Matrixreihe => ({ werkstoff: z.werkstoff, sorte: z.sorte, form: z.form, farbe: z.farbe, oberflaeche: z.oberflaeche, basis: z.basis, preismenge: z.preismenge })
const spalteVon = (z: ZeileFormular): Matrixspalte => ({ von: z.dickeVon, bis: z.dickeBis })
const gehoert = (z: ZeileFormular, r: string, s: string) => z.art === 'gruppe' && reihenschluessel(reiheVon(z)) === r && spaltenschluessel(spalteVon(z)) === s

const eindeutig = <T,>(liste: readonly T[], schluessel: (t: T) => string): T[] => [...new Map(liste.map((t) => [schluessel(t), t] as const).reverse()).values()].reverse()
const grenze = (t: string, leer: number) => { const n = parseNumber(t); return t.trim() === '' || Number.isNaN(n) ? leer : n }

/** Reihen in der Folge der Liste, Spalten nach Dicke; `dazu` hält, was angelegt, aber noch leer ist. */
export function matrixrahmen(zeilen: readonly ZeileFormular[], dazu: Matrixrahmen = { reihen: [], spalten: [] }): Matrixrahmen {
  const gruppen = zeilen.filter((z) => z.art === 'gruppe' && z.werkstoff)
  return {
    reihen: eindeutig([...gruppen.map(reiheVon), ...dazu.reihen], reihenschluessel),
    spalten: eindeutig([...gruppen.map(spalteVon), ...dazu.spalten], spaltenschluessel).sort((a, b) => grenze(a.von, 0) - grenze(b.von, 0) || grenze(a.bis, Infinity) - grenze(b.bis, Infinity)),
  }
}

export const zelle = (zeilen: readonly ZeileFormular[], r: Matrixreihe, s: Matrixspalte): ZeileFormular | undefined => {
  const [rk, sk] = [reihenschluessel(r), spaltenschluessel(s)]
  return zeilen.find((z) => gehoert(z, rk, sk))
}

/** Nur der Preis: Ohne ihn bleibt von der Zeile nichts, was jemand eingegeben hat. */
const nurPreis = (z: ZeileFormular) => z.staffel.length === 1 && !z.bemerkung.trim() && !z.mindestpreis.trim()

/**
 * Preis der ersten Stufe setzen. Eine leere Zelle wird mit dem ersten Zeichen zur Zeile, hinter der letzten derselben Reihe; geleert verschwindet die Zeile wieder,
 * außer sie trägt Staffel, Mindestpreis oder Bemerkung. `vorher` ist die eben geleerte Zeile, damit sie beim Weitertippen dieselbe bleibt.
 */
export function setzeZelle(zeilen: readonly ZeileFormular[], r: Matrixreihe, s: Matrixspalte, preis: string, vorher?: ZeileFormular): ZeileFormular[] {
  const da = zelle(zeilen, r, s)
  if (da) {
    if (!preis.trim() && nurPreis(da)) return zeilen.filter((z) => z !== da)
    return zeilen.map((z) => (z === da ? { ...z, staffel: z.staffel.map((x, i) => (i === 0 ? { ...x, preis } : x)) } : z))
  }
  if (!preis.trim()) return [...zeilen]
  const basis = vorher ?? { ...neueZeile('gruppe', r.basis), ...r, dickeVon: s.von, dickeBis: s.bis }
  const neu = { ...basis, staffel: basis.staffel.map((x, i) => (i === 0 ? { ...x, preis } : x)) }
  const rk = reihenschluessel(r)
  const nach = zeilen.findLastIndex((z) => z.art === 'gruppe' && reihenschluessel(reiheVon(z)) === rk)
  return nach < 0 ? [...zeilen, neu] : [...zeilen.slice(0, nach + 1), neu, ...zeilen.slice(nach + 1)]
}

/** Kopf einer Reihe oder Spalte ändern, mit allen Zeilen darunter. */
export const aendereReihe = (zeilen: readonly ZeileFormular[], alt: Matrixreihe, neu: Matrixreihe): ZeileFormular[] => {
  const k = reihenschluessel(alt)
  return zeilen.map((z) => (z.art === 'gruppe' && reihenschluessel(reiheVon(z)) === k ? { ...z, ...neu } : z))
}
export const aendereSpalte = (zeilen: readonly ZeileFormular[], alt: Matrixspalte, neu: Matrixspalte): ZeileFormular[] => {
  const k = spaltenschluessel(alt)
  return zeilen.map((z) => (z.art === 'gruppe' && z.werkstoff && spaltenschluessel(spalteVon(z)) === k ? { ...z, dickeVon: neu.von, dickeBis: neu.bis } : z))
}

/** Zellen aus der Zwischenablage (Tabellenprogramm: Tabulator und Zeilenende); null bei einem einzelnen Wert, der wie getippt eingefügt wird. */
export function ausZwischenablage(text: string): string[][] | null {
  const zeilen = text.replace(/\r\n?/g, '\n').replace(/\n+$/, '').split('\n').map((z) => z.split('\t').map((x) => x.replace(/[€\s\u00A0]/g, '')))
  return zeilen.length === 1 && zeilen[0]?.length === 1 ? null : zeilen
}

/** Werte wie „1.250“, die aus einer englischen Tabelle 1,25 hießen: Sie zählen als Tausender und werden beim Einfügen genannt. */
export const mehrdeutige = (block: readonly (readonly string[])[]): string[] => block.flat().filter((t) => /^-?[1-9]\d{0,2}\.\d{3}$/.test(t))

/** Block ab einer Zelle einsetzen; leere Felder des Blocks lassen die Zelle, wie sie ist. `ausserhalb` zählt Werte, für die es keine Zelle gibt. */
export function setzeBlock(zeilen: readonly ZeileFormular[], rahmen: Matrixrahmen, reihe: number, spalte: number, block: readonly (readonly string[])[]): { zeilen: ZeileFormular[]; ausserhalb: number } {
  let neu = [...zeilen]
  let ausserhalb = 0
  block.forEach((z, i) => z.forEach((wert, j) => {
    if (!wert) return
    const [r, s] = [rahmen.reihen[reihe + i], rahmen.spalten[spalte + j]]
    if (r && s) neu = setzeZelle(neu, r, s, wert)
    else ausserhalb++
  }))
  return { zeilen: neu, ausserhalb }
}

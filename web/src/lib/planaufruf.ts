// Verschnittplan (KA31) aus einer anderen Seite: Zuschnitte eines Angebots oder der Preisauskunft als Blätter, je Platte eines. Der Plan ist eine Auskunft; er gibt
// nichts zurück, was einen Preis ändert.
import type { PositionEingabe, PositionFormular } from './angebot'
import { feldwert, parseNumber } from './format'
import { KANTENAUSFUEHRUNG, OBERFLAECHE } from './material'
import type { Zuschnittfrage } from './preise'
import { leereZeile, leeresFormular, type Planuebernahme, type Verschnittformular, type Zuschnittanforderung, type Zuschnittplan, type Zuschnittweg } from './verschnitt'

export interface Planblatt { name: string; formular: Verschnittformular; hinweise: readonly string[] }
export interface Planaufruf {
  /** „Angebot 26-0001/1“ unter der Überschrift. */
  herkunft: string
  /** Beschriftung des Rückwegs, z. B. „Zurück zum Angebot“. */
  zurueck: string
  blaetter: readonly Planblatt[]
  /** Nur aus der Kalkulation: Rohmaß und Verschnitt übernehmen. Fehler des Aufrufers erscheinen am Knopf. */
  uebernehmen?: (u: Planuebernahme) => Promise<void>
}
const ZEILEN_JE_BLATT = 30

interface Zuschnitt { bezug: string; werkstoff: string; sorte: string; farbe: string; rezyklat: string; oberflaeche: string; kante: string; laenge: string; breite: string; dicke: string; platte: string; menge: number }

const zahl = (t: string) => { const n = parseNumber(t); return n > 0 ? n : null }

/** Gleiche Platte, ein Blatt: Werkstoff, Sorte, Farbe, Einordnung, Oberfläche und Dicke entscheiden (Konzept Verschnittplan 2.1). */
function blaetterAus(zuschnitte: readonly Zuschnitt[]): Planblatt[] {
  const gruppen = new Map<string, Zuschnitt[]>()
  for (const z of zuschnitte) {
    const schluessel = JSON.stringify([z.werkstoff, z.sorte, z.farbe, z.rezyklat, z.oberflaeche, zahl(z.dicke), zahl(z.platte)])
    gruppen.set(schluessel, [...(gruppen.get(schluessel) ?? []), z])
  }
  return [...gruppen.values()].flatMap((alle) => {
    const teile = Array.from({ length: Math.ceil(alle.length / ZEILEN_JE_BLATT) }, (_, i) => alle.slice(i * ZEILEN_JE_BLATT, (i + 1) * ZEILEN_JE_BLATT))
    return teile.map((zeilen, i): Planblatt => {
      const z = zeilen[0] as Zuschnitt
      const kanten = [...new Set(zeilen.map((x) => x.kante).filter((k) => k && k !== 'Saegerau'))]
      return {
        name: [z.werkstoff, z.sorte, z.farbe, z.rezyklat === 'Rezyklat' ? 'Regenerat' : z.rezyklat, z.oberflaeche ? (OBERFLAECHE[z.oberflaeche] ?? z.oberflaeche) : '', `${z.dicke} mm`, z.platte ? `aus ${z.platte} mm` : '', teile.length > 1 ? `Teil ${i + 1}` : ''].filter(Boolean).join(' '),
        formular: {
          ...leeresFormular(), werkstoff: z.werkstoff, sorte: z.sorte, farbe: z.farbe, einordnung: z.rezyklat, dicke: z.dicke,
          // Pressblank bestellt heißt: nicht hobeln, also die Platte genau in dieser Dicke.
          plattendicke: z.platte || (z.oberflaeche === 'Pressblank' ? z.dicke : ''), hobeln: Boolean(z.platte),
          zeilen: zeilen.map((x, n) => ({ ...leereZeile(n + 1), laenge: x.laenge, breite: x.breite, menge: feldwert(x.menge) })),
        },
        hinweise: [
          zeilen.some((x) => x.bezug) ? `${zeilen.map((x, n) => `Zeile ${n + 1} = ${x.bezug}`).join(', ')}.` : '',
          kanten.length > 0 ? `Kanten ${kanten.map((k) => KANTENAUSFUEHRUNG[k] ?? k).join(' und ')}: Die Zugabe dafür ist nicht eingerechnet, bei Bedarf die Maße hier vergrößern.` : '',
        ].filter(Boolean),
      }
    })
  })
}

/** Platte nur nennen, wenn sie wirklich dicker ist als das bestellte Maß. */
const dicken = (staerke: string, platte: string) => {
  const [s, p] = [zahl(staerke), zahl(platte)]
  return s === null ? { dicke: platte, platte: '' } : { dicke: staerke, platte: p !== null && p > s ? platte : '' }
}

/** Vollständige Zuschnitte eines Angebots, wie sie im Formular stehen; leer = nichts zu planen. */
export function blaetterAusAngebot(positionen: readonly PositionFormular[]): Planblatt[] {
  const fertig = positionen.flatMap((p) => {
    const d = dicken(p.staerkeMm, p.ausgangsdickeMm)
    const mengen = p.mengen.filter((m) => m.einheit === 'STK').map((m) => parseNumber(m.menge)).filter((n) => n > 0 && Number.isInteger(n))
    return p.art === 'Zuschnitt' && p.werkstoff.trim() && zahl(p.laengeMm) && zahl(p.breiteMm) && zahl(d.dicke) && mengen.length > 0 ? [{ p, d, mengen }] : []
  })
  const normal = fertig.filter(({ p }) => p.zaehlweise === 'Normal')
  const zaehlend = normal.length > 0 ? normal : fertig
  const bezug = (p: PositionFormular) => (p.nummer === null ? 'neue Position' : `Position ${p.nummer}`)
  const staffel = zaehlend.filter(({ mengen }) => mengen.length > 1).map(({ p }) => bezug(p))
  const allgemein = [
    zaehlend.length < fertig.length ? 'Alternativen und Zusätze sind nicht dabei.' : '',
    staffel.length > 0 ? `Bei Staffelmengen gilt die größte (${staffel.join(', ')}).` : '',
  ].filter(Boolean)
  return blaetterAus(zaehlend.map(({ p, d, mengen }) => ({
    bezug: bezug(p), werkstoff: p.werkstoff.trim(), sorte: p.sorte, farbe: p.farbe, rezyklat: p.rezyklat, oberflaeche: p.oberflaeche, kante: p.kante, laenge: p.laengeMm.trim(), breite: p.breiteMm.trim(), dicke: d.dicke.trim(), platte: d.platte.trim(), menge: Math.max(...mengen),
  }))).map((b) => ({ ...b, hinweise: [...b.hinweise, ...allgemein] }))
}

/** Zuschnitt der Preisauskunft; bei mehreren Teilen je Zuschnitt zählen die Zuschnitte. */
export function blaetterAusPreisfrage(z: Zuschnittfrage, menge: number): Planblatt[] {
  const d = dicken(feldwert(z.staerkeMm), feldwert(z.ausgangsdickeMm))
  const zuschnitte = Math.ceil(menge / z.teileJeZuschnitt)
  return blaetterAus([{
    bezug: '', werkstoff: z.werkstoff, sorte: z.sorte ?? '', farbe: z.farbe ?? '', rezyklat: z.rezyklat ?? '', oberflaeche: z.oberflaeche ?? '', kante: z.kante ?? '', laenge: feldwert(z.laengeMm), breite: feldwert(z.breiteMm), dicke: d.dicke, platte: d.platte, menge: zuschnitte,
  }]).map((b) => (z.teileJeZuschnitt > 1 ? { ...b, hinweise: [...b.hinweise, `${feldwert(menge)} Teile, je Zuschnitt ${z.teileJeZuschnitt}: ${feldwert(zuschnitte)} Zuschnitte.`] } : b))
}

/**
 * Vorschlag für die Oberfläche der Zuschnitte: gehobelt, was der Plan hobelt oder aus einer gehobelten Platte schneiden kann (danach sucht er die Dicke aus). Sie ändert
 * den Preis; deshalb nur ein Vorschlag mit Grund, den der Anwender vor dem Anlegen sieht und ändern kann.
 */
export function oberflaechenvorschlag(plan: Zuschnittplan | null, weg: Zuschnittweg | null): { wert: string; grund: string } {
  if (plan?.hobeln) return { wert: 'Gehobelt', grund: 'Vorschlag: Der Plan hobelt beide Seiten. Die Oberfläche ändert den Preis.' }
  if (weg?.artikel.some((x) => x.oberflaeche === 'Gehobelt')) return { wert: 'Gehobelt', grund: `Vorschlag: im Format ${weg.name} mm gibt es eine gehobelte Platte. Die Oberfläche ändert den Preis.` }
  return { wert: '', grund: 'Die Oberfläche ändert den Preis; sie lässt sich auch im Angebot wählen.' }
}

/** Zuschnitte, die nur auf eine Pressplatte oder ein eigenes Format passen: Dafür gibt es keinen Preis nach Liste, das Angebot lässt sich so nicht ausgeben. null = keine. */
export function ohneLagerplatte(a: Zuschnittanforderung, plan: Zuschnittplan | null): string | null {
  const platten = plan?.wege.filter((w) => !w.vonHand) ?? []
  if (platten.length === 0) return null
  const passt = ({ laengeMm, breiteMm }: Zuschnittanforderung['zeilen'][number]) => {
    const [l, b] = [laengeMm ?? 0, breiteMm ?? 0]
    return platten.some((p) => Math.max(l, b) <= Math.max(p.laengeMm, p.breiteMm) && Math.min(l, b) <= Math.min(p.laengeMm, p.breiteMm))
  }
  const zeilen = a.zeilen.flatMap((z, i) => (passt(z) ? [] : [i + 1]))
  if (zeilen.length === 0) return null
  return `${zeilen.length === 1 ? 'Zeile' : 'Zeilen'} ${zeilen.join(', ')}: größer als jede Lagerplatte dieses Plans. Im Angebot dafür eine freie Position mit eigenem Preis anlegen.`
}

/** Zuschnitte des Plans als Positionen eines neuen Angebots. Preise nennt keine Zeile: Die Preisfindung sucht sie wie bei jeder Eingabe von Hand. */
export const positionenAusPlan = (a: Zuschnittanforderung, oberflaeche: string | null): Partial<PositionEingabe>[] => a.zeilen.map((z) => ({
  oberflaeche, art: 'Zuschnitt', werkstoff: a.werkstoff, sorte: a.sorte, farbe: a.farbe, rezyklat: a.einordnung, laengeMm: z.laengeMm, breiteMm: z.breiteMm, staerkeMm: a.dickeMm, ausgangsdickeMm: a.plattendickeMm,
  mengen: [{ id: null, menge: z.menge, einheit: 'STK', preiseinheit: null, preis: null, nachlass: null }],
}))

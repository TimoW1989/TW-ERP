// Kurzfassung langer Rechenwege im Kalkulationsschema: „4 Arbeitsgänge · 50 × 4,92 min“ statt eines Textblocks; der volle Weg klappt auf.
import { formatNumber, parseNumber } from './format'

/** Bis zu dieser Länge steht ein einzelner Rechenweg direkt unter der Position. */
const DIREKT_BIS = 80
const NAMEN_BIS = 60

/** Teilt an „; “ außerhalb von Klammern (die Fremdleistung rechnet mit „max(…; …)“). */
export function teile(weg: string): string[] {
  const liste: string[] = []
  let tiefe = 0
  let start = 0
  for (let i = 0; i < weg.length; i++) {
    if (weg[i] === '(') tiefe++
    else if (weg[i] === ')') tiefe--
    else if (weg[i] === ';' && tiefe === 0) { liste.push(weg.slice(start, i).trim()); start = i + 1 }
  }
  liste.push(weg.slice(start).trim())
  return liste.filter(Boolean)
}

/** „0010: 15 min / 60 × …“ bzw. „0010: 50 × 0,62 min / 60 × …“: Arbeitsgang, Faktor (Lose oder Stück) und Zeit. */
const ZEITTEIL = /^([^:]+): (?:([\d.,]+) × )?([\d.,]+) min \/ 60/

const zahl = (n: number) => formatNumber(n, 4).replace(/,?0+$/, '')

/** „50 × 4,92“ bei gleicher Stück- oder Loszahl, „55“ ohne Faktor, sonst die ausmultiplizierte Summe; null, wenn eine Zahl nicht lesbar ist. */
function zeitsumme(zeiten: readonly { faktor: string | null; minuten: number }[]): string | null {
  const faktoren = new Set(zeiten.map((z) => z.faktor))
  const gemeinsam = faktoren.size === 1
  const summe = zeiten.reduce((s, z) => s + (gemeinsam ? 1 : parseNumber(z.faktor ?? '1')) * z.minuten, 0)
  if (Number.isNaN(summe)) return null
  const [faktor] = faktoren
  return gemeinsam && faktor ? `${faktor} × ${zahl(summe)}` : zahl(summe)
}

/** null = kurz genug, der Rechenweg steht ganz da. */
export function kurzfassung(weg: string): string | null {
  const alle = teile(weg)
  if (alle.length === 1 && weg.length <= DIREKT_BIS) return null
  const zeiten = alle.map((t) => ZEITTEIL.exec(t))
  if (zeiten.every((z) => z !== null)) {
    // Getrennt nach Maschine und Lohn steht dieselbe Zeit mehrfach da: je Arbeitsgang und Zeit einmal zählen.
    const einmal = new Map(zeiten.map((z) => [z[0], z]))
    const ags = new Set([...einmal.values()].map((z) => z[1]))
    const anzahl = `${ags.size} ${ags.size === 1 ? 'Arbeitsgang' : 'Arbeitsgänge'}`
    const zeit = zeitsumme([...einmal.values()].map((z) => ({ faktor: z[2] ?? null, minuten: parseNumber(z[3] ?? '') })))
    return zeit === null ? anzahl : `${anzahl} · ${zeit} min`
  }
  const namen = alle.map((t) => /^([^:(]+):/.exec(t)?.[1]?.trim())
  if (namen.every((n) => n !== undefined)) {
    const text = [...new Set(namen)].join(' · ')
    if (text.length <= NAMEN_BIS) return text
  }
  return alle.length > 1 ? `${alle.length} Posten` : `${weg.slice(0, NAMEN_BIS).trimEnd()} …`
}

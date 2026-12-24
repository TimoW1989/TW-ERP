import { addDays, formatDate, formatRange } from './datum'
import type { Ablaufverhalten, Listenversion, Preisliste } from './preise'

const DANACH: Readonly<Record<Ablaufverhalten, string>> = { Standardpreis: 'gilt der Standardpreis', Weitergelten: 'gilt ihr Preis mit Warnung weiter', KeinPreis: 'gibt es für den Kunden keinen Preis' }

/** „1“, „1 und 2“, „1, 2 und 3“ */
const aufgezaehlt = (n: readonly number[]) => (n.length < 2 ? n.join() : `${n.slice(0, -1).join(', ')} und ${n[n.length - 1]}`)

/** Freigegebene Versionen, an deren Stelle dieser Entwurf tritt, älteste zuerst. Es wirkt immer die höchste begonnene Version, deshalb trifft es alle niedrigeren. */
export const abgeloesteVersionen = (l: Preisliste): Listenversion[] =>
  l.versionen.filter((v) => v.versionsnummer < l.versionsnummer && (v.stand === 'Gueltig' || v.stand === 'Kuenftig' || v.stand === 'Abgelaufen')).sort((a, b) => a.versionsnummer - b.versionsnummer)

/** Satzteil „löst dann Version 1 ab“; leer, wenn es nichts abzulösen gibt. */
export function abloesetext(l: Preisliste): string {
  const n = abgeloesteVersionen(l).map((v) => v.versionsnummer)
  return n.length === 0 ? '' : n.length === 1 ? `löst dann Version ${n[0]} ab` : `löst dann die Versionen ${aufgezaehlt(n)} ab`
}

/** Was die Freigabe für die Zeit davor und danach heißt; ein alter Preis lebt nie von selbst wieder auf. `ablauf` = null, wenn die Einstellung nicht bekannt ist. */
export function freigabefolgen(l: Preisliste, ablauf: Ablaufverhalten | null, heute: string): string[] {
  const ersatz = l.kunde === null ? 'hat diese Liste keinen Preis' : ablauf ? DANACH[ablauf] : 'gilt, was in OVK1 für abgelaufene Kundenlisten eingestellt ist'
  const alte = abgeloesteVersionen(l)
  const vortag = addDays(l.gueltigAb, -1)
  const folgen = alte.map((v) => {
    const zeit = v.gueltigBis ? formatRange(v.gueltigAb, v.gueltigBis) : `ab ${formatDate(v.gueltigAb)}`
    return `Version ${v.versionsnummer} (${zeit}) ${v.stand === 'Abgelaufen' ? 'ist schon abgelaufen'
      : v.gueltigAb >= l.gueltigAb ? 'kommt nicht mehr zur Geltung'
        : l.gueltigAb <= heute ? 'gilt ab sofort nicht mehr'
          : v.gueltigBis && v.gueltigBis < l.gueltigAb ? `endet vorher am ${formatDate(v.gueltigBis)}` : `gilt nur noch bis ${formatDate(vortag)}`}.`
  })
  // Am Tag vor dem Beginn wirkt die höchste bis dahin begonnene Version, auch wenn sie dann schon abgelaufen ist.
  const davor = l.gueltigAb > heute ? alte.filter((v) => v.gueltigAb <= vortag).at(-1) : undefined
  if (davor?.gueltigBis && davor.gueltigBis < vortag) {
    const ab = addDays(davor.gueltigBis, 1)
    folgen.push(`Lücke ${formatRange(ab < heute ? heute : ab, vortag)}: Dann ${ersatz}.`)
  }
  if (l.gueltigBis) folgen.push(`Nach dem ${formatDate(l.gueltigBis)} gilt keine ältere Version wieder: Dann ${ersatz}.`)
  return folgen
}

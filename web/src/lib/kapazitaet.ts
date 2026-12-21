// Kapazitätsübersicht (CM01): Tabellenzeilen aus Gruppen und Arbeitsplätzen, Spaltenköpfe je Kalenderwoche.
import type { Kapazitaetsuebersicht, UebersichtWoche, UebersichtZeile } from './api'
import { formatDate, formatRange } from './datum'

export type Tabellenzeile =
  | { art: 'gruppe'; nummer: string; bezeichnung: string; zeile: UebersichtZeile; anzahl: number; offen: boolean }
  | { art: 'platz'; nummer: string; bezeichnung: string; zeile: UebersichtZeile; gruppe: string }

/** Gruppenzeilen immer, Arbeitsplatzzeilen nur unter aufgeklappten Gruppen (Schlüssel: Gruppennummer). */
export function tabellenzeilen(u: Kapazitaetsuebersicht, offen: ReadonlySet<string>): Tabellenzeile[] {
  const out: Tabellenzeile[] = []
  for (const g of u.gruppen) {
    const auf = offen.has(g.nummer)
    out.push({ art: 'gruppe', nummer: g.nummer, bezeichnung: g.bezeichnung, zeile: g, anzahl: g.arbeitsplaetze.length, offen: auf })
    if (auf) for (const p of g.arbeitsplaetze) out.push({ art: 'platz', nummer: p.nummer, bezeichnung: p.bezeichnung, zeile: p, gruppe: g.nummer })
  }
  return out
}

/** Spaltenkopf „KW 52“ mit Zeitraum und Hinweis auf Tage ohne Kapazität („25.12. 1. Weihnachtstag“). */
export function wochenkopf(w: UebersichtWoche): { titel: string; zeitraum: string; frei: string } {
  return {
    titel: `KW ${w.kalenderwoche}`,
    zeitraum: formatRange(w.von, w.bis),
    frei: w.freieTage.map((t) => `${formatDate(t.datum).slice(0, 6)} ${t.bezeichnung}`).join(', '),
  }
}

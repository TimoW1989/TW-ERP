// Vertrag der Listenendpunkte ohne React, damit die Schnittstellendateien (api, material, chargen) ihn nutzen können.

/** Eine Seite; `treffer` passen zu Suche und Filtern (über alle Seiten), `gesamt` ist der Bestand ohne sie. */
export interface Listenseite<T> { zeilen: T[]; treffer: number; gesamt: number; seite: number; groesse: number }

type Parameterwert = string | number | boolean | readonly (string | number)[] | null | undefined

/** Adresse eines Listenendpunkts; leere Angaben fallen weg, Listen wiederholen den Namen. */
export function listenUrl(basis: string, parameter: Readonly<Record<string, Parameterwert>>): string {
  const p = new URLSearchParams()
  for (const [k, v] of Object.entries(parameter)) {
    if (Array.isArray(v)) for (const x of v) p.append(k, String(x))
    else if (v !== null && v !== undefined && String(v).trim() !== '') p.set(k, String(v).trim())
  }
  const q = p.toString()
  return q ? `${basis}?${q}` : basis
}

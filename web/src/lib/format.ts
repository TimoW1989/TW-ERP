// Zahlenformat nach Brand Book: deutsch (1.234,56), Beträge mit geschütztem Leerzeichen vor €.

const NBSP = '\u00A0'
const cache = new Map<string, Intl.NumberFormat>()

function nf(min: number, max: number): Intl.NumberFormat {
  const key = `${min}:${max}`
  let f = cache.get(key)
  if (!f) {
    f = new Intl.NumberFormat('de-DE', { minimumFractionDigits: min, maximumFractionDigits: max, signDisplay: 'negative' })
    cache.set(key, f)
  }
  return f
}

/** 1234.5 → "1.234,50" (Standard zwei Nachkommastellen); was auf null rundet, steht ohne Minus. */
export function formatNumber(value: number, digits = 2): string {
  return nf(digits, digits).format(value)
}

/** 25.03 → "25,03 €" (geschütztes Leerzeichen vor der Währung). */
export function formatCurrency(value: number): string {
  return `${formatNumber(value, 2)}${NBSP}€`
}

/** 12 → "12,0 %" (Sätze mit einer Nachkommastelle). */
export function formatPercent(value: number): string {
  return `${formatNumber(value, 1)}${NBSP}%`
}

/** 50 → "50 Stk" (Mengen ganzzahlig mit Einheit). */
export function formatQuantity(value: number, unit = 'Stk'): string {
  return `${formatNumber(value, 0)}${NBSP}${unit}`
}

/**
 * Liest eine Zahl im deutschen Format: "1.234,56" → 1234.56, "50" → 50, "-3,5" → -3.5. Die eine Regel für alle Zahlenfelder:
 * Ein Punkt (oder Leerzeichen) zählt nur als Tausendertrenner, also 1 bis 3 Ziffern, die erste nicht 0, dann Gruppen zu genau drei.
 * Alles andere ("0.016", "2.5") ist NaN und wird abgewiesen, nie umgedeutet; die Meldung am Feld macht `zahlmeldung`.
 */
export function parseNumber(text: string): number {
  const s = text.trim()
  if (!/^-?(?:[1-9]\d{0,2}(?:\.\d{3})+|[1-9]\d{0,2}(?:[ \u00A0\u202F]\d{3})+|\d+)(?:,\d+)?$/.test(s)) return Number.NaN
  return Number(s.replace(/[.\s]/g, '').replace(',', '.'))
}

/** Meldung zu einem Text, den `parseNumber` abweist: Bei einem Dezimalpunkt steht da, wie es richtig heißt, sonst `sonst`. */
export function zahlmeldung(text: string | null | undefined, sonst: string): string {
  const s = (text ?? '').trim()
  if (!Number.isNaN(parseNumber(s))) return sonst
  const komma = /^-?\d+\.\d+$/.test(s) ? s.replace('.', ',') : /^-?\d{1,3}(?:,\d{3})+\.\d+$/.test(s) ? gruppiert(s.replace(/,/g, '').replace('.', ',')) : null
  return komma === null ? sonst : `Bitte Komma verwenden: ${komma}.`
}

/** Dieselbe Zahl mit Tausenderpunkten („1500“ → „1.500“), Nachkommastellen wie getippt; was keine Zahl ist, bleibt stehen. */
export function gruppiert(text: string): string {
  if (Number.isNaN(parseNumber(text))) return text
  const [ganz = '', nach] = text.trim().replace(/[.\s]/g, '').split(',')
  return ganz.replace(/^(-?)0+(?=\d)/, '$1').replace(/\B(?=(?:\d{3})+$)/g, '.') + (nach === undefined ? '' : `,${nach}`)
}

/**
 * Zahl für ein Eingabefeld: ohne unnötige Nachkommastellen („15“, „0,62“), aber ohne zu runden (bis 10 Stellen),
 * damit die Live-Rechnung denselben Preis ergibt wie der gesicherte Stand.
 */
export const feldwert = (n: number | null | undefined) => (n == null ? '' : formatNumber(n, 10).replace(/,?0+$/, ''))

/** Preis für ein Eingabefeld: mindestens zwei Nachkommastellen („1,10“), weitere bleiben stehen. */
export const preiswert = (n: number | null | undefined) => {
  const t = feldwert(n)
  const [ganz = '', nach = ''] = t.split(',')
  return t && nach.length < 2 ? `${ganz},${nach.padEnd(2, '0')}` : t
}

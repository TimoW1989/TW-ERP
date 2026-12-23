// Zahlenformat nach Brand Book: deutsch (1.234,56), Beträge mit geschütztem Leerzeichen vor €.

const NBSP = '\u00A0'
const cache = new Map<string, Intl.NumberFormat>()

function nf(min: number, max: number): Intl.NumberFormat {
  const key = `${min}:${max}`
  let f = cache.get(key)
  if (!f) {
    f = new Intl.NumberFormat('de-DE', { minimumFractionDigits: min, maximumFractionDigits: max })
    cache.set(key, f)
  }
  return f
}

/** 1234.5 → "1.234,50" (Standard zwei Nachkommastellen). */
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
 * Liest eine Zahl im deutschen Format: "1.234,56" → 1234.56, "50" → 50, "-3,5" → -3.5.
 * Tausenderpunkte sind nur in Dreiergruppen erlaubt. Ungültige Eingaben liefern NaN.
 */
export function parseNumber(text: string): number {
  const s = text.replace(/[\s\u00A0\u202F]/g, '')
  if (!/^-?(?:\d{1,3}(?:\.\d{3})+|\d+)(?:,\d+)?$/.test(s)) return Number.NaN
  return Number(s.replace(/\./g, '').replace(',', '.'))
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

// Kontrastprüfung der Farb-Tokens aus design/tokens.json (WCAG 2.x), je Thema hell und dunkel.
//   node tools/contrast.mjs            → Tabelle auf stdout
//   node tools/contrast.mjs --pruefen  → zusätzlich Exit 1, wenn ein Paar unter seiner Schwelle liegt
// Schwellen: Text 4,5:1; Feldränder (control-line) und Fokus 3:1.
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { readTokens } from './tokens-css.mjs'

const TEXT = 4.5
const UI = 3

/** Alle geprüften Paare: [Vordergrund, Hintergrund, Schwelle]. */
export function pairs() {
  const p = [
    ['on-shell', 'shell', TEXT],
    ['on-shell-muted', 'shell', TEXT],
    ['on-shell', 'shell-field', TEXT],
  ]
  for (const fg of ['ink', 'ink-muted']) for (const bg of ['surface', 'page', 'surface-alt']) p.push([fg, bg, TEXT])
  p.push(
    ['control-line', 'surface', UI],
    ['focus', 'surface', UI],
    ['focus', 'page', UI],
    ['accent', 'surface', TEXT],
    ['on-accent', 'accent', TEXT],
    ['accent', 'accent-soft', TEXT],
    ['ink', 'accent-soft', TEXT],
    ['accent', 'surface-alt', TEXT], // Zusatzknopf im Feld („Anzeigen“ am Passwort)
    ['ink', 'warning-soft', TEXT], // gewählte Umgebung Entwicklung in der Umgebungswahl
  )
  for (const s of ['positive', 'warning', 'negative', 'neutral']) {
    p.push([s, 'surface', TEXT], [s, `${s}-soft`, TEXT], [`on-${s}`, s, TEXT])
  }
  return p
}

/** #rrggbb oder #rgb → [r, g, b] (0–255). */
export function parseHex(hex) {
  const m = /^#([0-9a-f]{3}|[0-9a-f]{6})$/i.exec(hex.trim())
  if (!m) throw new Error(`Keine Hex-Farbe: ${hex}`)
  const h = m[1].length === 3 ? [...m[1]].map((c) => c + c).join('') : m[1]
  return [0, 2, 4].map((i) => parseInt(h.slice(i, i + 2), 16))
}

export function luminance([r, g, b]) {
  const lin = (c) => { const s = c / 255; return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4 }
  return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b)
}

export function ratio(a, b) {
  const [l1, l2] = [luminance(parseHex(a)), luminance(parseHex(b))].sort((x, y) => y - x)
  return (l1 + 0.05) / (l2 + 0.05)
}

/** Prüft alle Paare; liefert Zeilen mit theme, fg, bg, ratio, min, ok. */
export function check(tokens) {
  const byName = new Map(tokens.color.tokens.map((t) => [t.name, t.value]))
  const rows = []
  for (const { id } of tokens.color.themes) {
    for (const [fg, bg, min] of pairs()) {
      if (!byName.has(fg) || !byName.has(bg)) {
        rows.push({ theme: id, fg, bg, ratio: 0, min, ok: false, fehlt: true })
        continue
      }
      const r = ratio(byName.get(fg)[id], byName.get(bg)[id])
      rows.push({ theme: id, fg, bg, ratio: r, min, ok: r >= min })
    }
  }
  return rows
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const rows = check(readTokens())
  const fmt = (n) => n.toFixed(2).replace('.', ',')
  for (const r of rows) {
    const status = r.ok ? 'ok' : r.fehlt ? 'FEHLT' : 'ZU GERING'
    console.log(`${r.theme.padEnd(6)} ${`${r.fg} auf ${r.bg}`.padEnd(34)} ${fmt(r.ratio).padStart(6)} : 1  (min ${fmt(r.min)})  ${status}`)
  }
  const bad = rows.filter((r) => !r.ok)
  console.log(`\ncontrast – ${rows.length} Paare geprüft, ${bad.length} Verstöße`)
  if (process.argv.includes('--pruefen') && bad.length) process.exit(1)
}

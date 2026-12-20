// Erzeugt web/src/styles/tokens.css aus design/tokens.json (Quelle der Wahrheit).
//   node tools/tokens-css.mjs   → schreibt die Datei (läuft vor dev und build)
// Farben und Schatten je Thema: :root,[data-theme="light"] und [data-theme="dark"].
// Abstände, Radien, Größen, Schriftfamilien und Schriftstile (--text-<stil>-size/-line/-weight) einmal in :root.
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

export const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
export const TOKENS_JSON = path.join(ROOT, 'design', 'tokens.json')
export const TOKENS_CSS = path.join(ROOT, 'web', 'src', 'styles', 'tokens.css')

export function readTokens(file = TOKENS_JSON) {
  return JSON.parse(fs.readFileSync(file, 'utf8'))
}

/** Liefert den CSS-Text für die Tokens. */
export function tokensCss(t) {
  const themes = t.color.themes.map((th) => th.id)
  const themed = [...t.color.tokens, ...(t.shadow?.tokens ?? [])]
  const block = (theme) => themed.map((tok) => `  --${tok.name}: ${tok.value[theme]};`).join('\n')
  const flat = [
    ...Object.entries(t.type.families).map(([name, value]) => `  --font-${name}: ${value};`),
    ...t.type.groups.flatMap((g) => g.styles.flatMap((s) => [
      `  --text-${s.name}-size: ${s.fontSize};`,
      `  --text-${s.name}-line: ${s.lineHeight};`,
      `  --text-${s.name}-weight: ${s.fontWeight};`,
    ])),
    ...t.spacing.tokens.map((s) => `  --${s.name}: ${s.value};`),
    ...t.radius.tokens.map((s) => `  --${s.name}: ${s.value};`),
    ...t.size.tokens.map((s) => `  --${s.name}: ${s.value};`),
  ].join('\n')
  const out = [
    '/* Automatisch erzeugt aus design/tokens.json durch tools/tokens-css.mjs. Nicht von Hand ändern. */',
    `:root,\n[data-theme="${themes[0]}"] {\n  color-scheme: light;\n${block(themes[0])}\n}`,
    ...themes.slice(1).map((th) => `[data-theme="${th}"] {\n  color-scheme: dark;\n${block(th)}\n}`),
    `:root {\n${flat}\n}`,
  ]
  return out.join('\n\n') + '\n'
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const css = tokensCss(readTokens())
  fs.mkdirSync(path.dirname(TOKENS_CSS), { recursive: true })
  fs.writeFileSync(TOKENS_CSS, css)
  console.log(`tokens.css geschrieben (${css.split('\n').length} Zeilen)`)
}

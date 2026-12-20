// Design-Lint für die eigene Oberfläche (siehe design/README.md und docs/TESTSTRATEGIE.md).
//   node tools/lint-design.mjs   → Exit 1 bei Verstößen
// Geprüft werden web/src/styles/*.css (außer der erzeugten tokens.css) und style-Attribute in web/src/**/*.tsx:
//  - keine festen Farben: #hex, rgb()/rgba(), hsl()/hsla(), benannte Farben (erlaubt: transparent, currentColor, inherit)
//  - Abstände (padding, margin, gap, inset), Radien und Schriftgrößen nur über var(--…) oder 0
//  - var(--x) muss ein bekanntes Token sein (design/tokens.json, UI5-Parameter --sap*, oder in den Stilen definiert)
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { ROOT, readTokens } from './tokens-css.mjs'

const NAMED = new Set(('aliceblue antiquewhite aqua aquamarine azure beige bisque black blanchedalmond blue blueviolet brown burlywood ' +
  'cadetblue chartreuse chocolate coral cornflowerblue cornsilk crimson cyan darkblue darkcyan darkgoldenrod darkgray darkgreen ' +
  'darkgrey darkkhaki darkmagenta darkolivegreen darkorange darkorchid darkred darksalmon darkseagreen darkslateblue darkslategray ' +
  'darkslategrey darkturquoise darkviolet deeppink deepskyblue dimgray dimgrey dodgerblue firebrick floralwhite forestgreen fuchsia ' +
  'gainsboro ghostwhite gold goldenrod gray green greenyellow grey honeydew hotpink indianred indigo ivory khaki lavender ' +
  'lavenderblush lawngreen lemonchiffon lightblue lightcoral lightcyan lightgoldenrodyellow lightgray lightgreen lightgrey lightpink ' +
  'lightsalmon lightseagreen lightskyblue lightslategray lightslategrey lightsteelblue lightyellow lime limegreen linen magenta maroon ' +
  'mediumaquamarine mediumblue mediumorchid mediumpurple mediumseagreen mediumslateblue mediumspringgreen mediumturquoise ' +
  'mediumvioletred midnightblue mintcream mistyrose moccasin navajowhite navy oldlace olive olivedrab orange orangered orchid ' +
  'palegoldenrod palegreen paleturquoise palevioletred papayawhip peachpuff peru pink plum powderblue purple rebeccapurple red ' +
  'rosybrown royalblue saddlebrown salmon sandybrown seagreen seashell sienna silver skyblue slateblue slategray slategrey snow ' +
  'springgreen steelblue tan teal thistle tomato turquoise violet wheat white whitesmoke yellow yellowgreen').split(' '))

const SPACING = /^(?:padding|margin|gap|row-gap|column-gap|inset)(?:-(?:top|right|bottom|left|block|inline)(?:-(?:start|end))?)?$/
const RADIUS = /^border(?:-(?:top|bottom|start|end)-(?:left|right|start|end))?-radius$/
const KEYWORDS = /^(?:0|auto|inherit|initial|unset|revert|normal)$/
const NO_COLOR_SCAN = new Set(['font-family', 'content', 'grid-template-areas', 'transition', 'transition-property', 'animation', 'animation-name', 'will-change'])

/** Teilt einen Wert an Leerzeichen außerhalb von Klammern. */
function parts(v) {
  const out = []
  let depth = 0, cur = ''
  for (const ch of v) {
    if (ch === '(') depth++
    if (ch === ')') depth--
    if (/\s/.test(ch) && depth === 0) { if (cur) out.push(cur); cur = '' } else cur += ch
  }
  if (cur) out.push(cur)
  return out
}

/** Prüft eine Deklaration; liefert Fehlertexte. */
export function checkDeclaration(prop, rawValue) {
  const value = rawValue.replace(/!important/i, '').trim()
  const errors = []
  if (!NO_COLOR_SCAN.has(prop)) {
    const scan = value.replace(/var\([^)]*\)/g, ' ').replace(/url\([^)]*\)/g, ' ').replace(/(["']).*?\1/g, ' ')
    for (const m of scan.matchAll(/#[0-9a-f]{3,8}\b|\b(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\(/gi)) {
      errors.push(`Feste Farbe „${m[0].replace(/\($/, '()')}“ in ${prop} – Token verwenden`)
    }
    for (const m of scan.matchAll(/(?<![-\w])[a-z]+(?![-\w(])/gi)) {
      if (NAMED.has(m[0].toLowerCase())) errors.push(`Benannte Farbe „${m[0]}“ in ${prop} – Token verwenden`)
    }
  }
  const tokenOnly = (what) => {
    for (const p of parts(value)) {
      if (KEYWORDS.test(p) || p.includes('var(--')) continue
      if (/^-?0(?:\.0+)?(?:px|rem|em|%)?$/.test(p)) continue
      errors.push(`${prop} „${p}“ – ${what} verwenden oder 0`)
    }
  }
  if (SPACING.test(prop)) tokenOnly('var(--space-*)')
  if (RADIUS.test(prop)) tokenOnly('var(--radius-*)')
  if (prop === 'font-size') tokenOnly('var(--text-*-size)')
  if (prop === 'font' && !/^(?:inherit|initial|unset|revert)$/.test(value) && !/var\(--/.test(value)) {
    errors.push(`font „${value}“ – Kurzschreibweise nur mit Tokens (font-size: var(--text-*-size))`)
  }
  return errors
}

const stripComments = (css) => css.replace(/\/\*[\s\S]*?\*\//g, (c) => c.replace(/[^\n]/g, ' '))
const lineAt = (src, idx) => src.slice(0, idx).split('\n').length

/** Prüft CSS-Text; liefert [{zeile, meldung}]. */
export function lintCss(cssText, known = new Set()) {
  const css = stripComments(cssText)
  const problems = []
  for (const m of css.matchAll(/([-\w]+)\s*:\s*([^;{}]+)(?=[;}])/g)) {
    const [, prop, value] = m
    if (prop.startsWith('--')) {
      for (const e of checkDeclaration('color', value)) problems.push({ zeile: lineAt(css, m.index), meldung: `${prop}: ${e}` })
      continue
    }
    for (const e of checkDeclaration(prop, value)) problems.push({ zeile: lineAt(css, m.index), meldung: e })
  }
  for (const m of css.matchAll(/var\(\s*(--[\w-]+)/g)) {
    if (known.size && !known.has(m[1]) && !m[1].startsWith('--sap') && !m[1].startsWith('--_ui5')) {
      problems.push({ zeile: lineAt(css, m.index), meldung: `Unbekanntes Token ${m[1]}` })
    }
  }
  return problems
}

const kebab = (s) => s.replace(/[A-Z]/g, (c) => '-' + c.toLowerCase())

/** Prüft style={{ … }}-Attribute in TSX; liefert [{zeile, meldung}]. */
export function lintTsx(src) {
  const problems = []
  for (const m of src.matchAll(/style=\{\{/g)) {
    let i = m.index + m[0].length, depth = 1
    for (; i < src.length && depth; i++) { if (src[i] === '{') depth++; else if (src[i] === '}') depth-- }
    const body = src.slice(m.index + m[0].length, i - 1)
    for (const d of body.matchAll(/([\w$]+|'[^']+'|"[^"]+")\s*:\s*('[^']*'|"[^"]*"|`[^`$]*`|-?\d+(?:\.\d+)?)/g)) {
      const prop = kebab(d[1].replace(/^['"]|['"]$/g, ''))
      let value = d[2]
      if (/^-?\d/.test(value)) {
        if (Number(value) === 0) continue
        // Zahlen ohne Einheit werden von React zu px – für Abstände, Radien, Schriftgrößen nicht erlaubt.
        value = `${value}px`
      } else value = value.slice(1, -1)
      for (const e of checkDeclaration(prop, value)) problems.push({ zeile: lineAt(src, m.index + m[0].length + d.index), meldung: `style: ${e}` })
    }
  }
  return problems
}

/** Bekannte Tokens: aus tokens.json plus in den Stildateien definierte Custom Properties. */
export function knownTokens(cssFiles = []) {
  const t = readTokens()
  const known = new Set([
    ...t.color.tokens.map((x) => `--${x.name}`),
    ...(t.shadow?.tokens ?? []).map((x) => `--${x.name}`),
    ...t.spacing.tokens.map((x) => `--${x.name}`),
    ...t.radius.tokens.map((x) => `--${x.name}`),
    ...t.size.tokens.map((x) => `--${x.name}`),
    ...Object.keys(t.type.families).map((n) => `--font-${n}`),
    ...t.type.groups.flatMap((g) => g.styles.flatMap((s) => ['size', 'line', 'weight'].map((k) => `--text-${s.name}-${k}`))),
  ])
  for (const f of cssFiles) for (const m of fs.readFileSync(f, 'utf8').matchAll(/(--[\w-]+)\s*:/g)) known.add(m[1])
  return known
}

function walk(dir, ext) {
  if (!fs.existsSync(dir)) return []
  return fs.readdirSync(dir, { withFileTypes: true }).flatMap((e) => {
    const p = path.join(dir, e.name)
    if (e.isDirectory()) return walk(p, ext)
    return p.endsWith(ext) ? [p] : []
  })
}

export function run(root = ROOT) {
  const stylesDir = path.join(root, 'web', 'src', 'styles')
  const cssFiles = walk(stylesDir, '.css').filter((f) => path.basename(f) !== 'tokens.css')
  const tsxFiles = walk(path.join(root, 'web', 'src'), '.tsx')
  const known = knownTokens(cssFiles)
  const rel = (f) => path.relative(root, f).replaceAll('\\', '/')
  const out = []
  for (const f of cssFiles) for (const p of lintCss(fs.readFileSync(f, 'utf8'), known)) out.push(`${rel(f)}:${p.zeile}  ${p.meldung}`)
  for (const f of tsxFiles) for (const p of lintTsx(fs.readFileSync(f, 'utf8'))) out.push(`${rel(f)}:${p.zeile}  ${p.meldung}`)
  return { problems: out, cssCount: cssFiles.length, tsxCount: tsxFiles.length }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const r = run()
  if (r.problems.length) {
    console.error(r.problems.join('\n'))
    console.error(`\nlint:design – ${r.problems.length} Verstoß/Verstöße`)
    process.exit(1)
  }
  console.log(`lint:design – sauber (${r.cssCount} CSS-Dateien, ${r.tsxCount} TSX-Dateien)`)
}

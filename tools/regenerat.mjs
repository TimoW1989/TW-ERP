// Begriff in allem Sichtbaren: „Regenerat“ statt „Rezyklat“.
//   node tools/regenerat.mjs             ersetzt (beliebig oft, der zweite Lauf ändert nichts)
//   node tools/regenerat.mjs --pruefen   ändert nichts, nennt offene Stellen; Ende mit Fehler, wenn es welche gibt
//
// Ersetzt nur Text für Menschen: Zeichenketten und JSX-Text im Code, Fließtext in docs/. Es bleiben Spalten, JSON- und Feldnamen, Ids, Klassen,
// Kommentare, Migrationen und der gespeicherte Schlüsselwert „Rezyklat“ (eine Zeichenkette, die nur aus diesem Wort besteht). Wo der Schlüsselwert auf
// den Bildschirm oder Beleg kommt, läuft er durch `Fachbegriffe.Anzeige` (C#) bzw. `einordnungText` (web/src/lib/einordnung.ts).
// Ein allein stehendes 'Rezyklat' im Produktivcode ist deshalb ein Schlüssel und steht in SCHLUESSEL; jede weitere Stelle meldet die Prüfung.
import { execFileSync } from 'node:child_process'
import { readFileSync, writeFileSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import ts from 'typescript'

const WURZEL = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')

/** Wort im Text; nicht als Teil eines Namens (KeinRezyklat, RezyklatVorgabe) und nicht als Wert in SQL, JSON oder einer Adresse ('Rezyklat', art=Rezyklat). */
const WORT = /(?:(?<=\\[nrst])|(?<![\p{L}\p{N}_.=/'"\\]))Rezyklat(?![\p{Lu}\p{N}_'"])/gu
/** Attribute und Felder, deren Wert auf dem Bildschirm steht: Dort ist auch das Wort allein Text. */
const SICHTBAR = new Set(['label', 'title', 'titel', 'text', 'sub', 'hint', 'placeholder', 'alt', 'aria-label', 'aria-description', 'aktion', 'bezeichnung', 'name'])

/** Prüfungen in Tests, die den Bildschirm oder eine Meldung lesen: `toHaveValue('Rezyklat')`, `Contains("Rezyklat"`. */
const LIEST_TEXT = /(?:Contains|toHaveValue|toHaveText|toContainText|getByText)\(["']$/

/** Produktivdateien, in denen 'Rezyklat' als gespeicherter Schlüsselwert steht, mit Anzahl. */
export const SCHLUESSEL = {
  'src/Kernel/TwErp.Kernel/Suche/Fachbegriffe.cs': 1,
  'src/Modules/Angebot/TwErp.Angebot/Persistenz/Angebotsdienst.cs': 1,
  'src/Modules/Auftrag/TwErp.Auftrag/Persistenz/Auftragsdienst.cs': 1,
  'src/Modules/Fertigung/TwErp.Fertigung/Persistenz/Eintraege.cs': 1,
  'src/Modules/Fertigung/TwErp.Fertigung/Persistenz/Fertigungsdienst.cs': 1,
  'src/Modules/Fertigung/TwErp.Fertigung/Persistenz/Materialdienst.cs': 1,
  'src/Modules/Partner/TwErp.Partner/Persistenz/VorgabenEndpunkte.cs': 2,
  'src/Modules/Preise/TwErp.Preise/Domain/Zuschnitt.cs': 1,
  'web/src/components/angebot/Zuschnittfelder.tsx': 1,
  'web/src/components/artikel/Artikelfelder.tsx': 1,
  'web/src/components/partner/Vorgabenkarte.tsx': 3,
  'web/src/lib/planaufruf.ts': 1,
  'web/src/lib/ueberfuehrung.ts': 1,
  'web/src/pages/PartnerPage.tsx': 1,
  'web/src/pages/PreisauskunftPage.tsx': 1,
}

const ersetze = (text) => text.replace(WORT, 'Regenerat')

/** Zeichenketten eines C#-Texts als [von, bis] ohne Anführungszeichen; Kommentare und der Code in {…} bleiben draußen. */
export function csZeichenketten(s) {
  const treffer = []
  /** Liest ab i eine Zeichenkette, falls dort eine beginnt; liefert das Ende. */
  const kette = (i) => {
    const m = /^(\$*)(@?)(\$*)("+)/.exec(s.slice(i, i + 40))
    if (!m) return null
    const dollar = m[1].length + m[3].length
    const roh = m[4].length >= 3
    if (!roh && m[4].length === 2) return i + m[0].length // leer
    const ende = roh ? m[4] : '"'
    const woertlich = m[2] === '@'
    let j = i + m[0].length
    let ab = j
    while (j < s.length) {
      if (dollar && s[j] === '{') {
        let n = 1
        while (s[j + n] === '{') n++
        const loch = roh ? n >= dollar : n % 2 === 1
        if (!loch) { j += n; continue }
        j += n
        treffer.push([ab, j])
        j = code(j, '}')
        ab = j
        continue
      }
      if (!roh && !woertlich && s[j] === '\\') { j += 2; continue }
      if (!roh && woertlich && s[j] === '"' && s[j + 1] === '"') { j += 2; continue }
      if (s.startsWith(ende, j)) { treffer.push([ab, j]); return j + ende.length }
      j++
    }
    return j
  }
  /** Läuft durch Code bis zur schließenden Klammer `bis` (oder zum Ende). */
  const code = (i, bis) => {
    let tiefe = 0
    while (i < s.length) {
      const c = s[i]
      if (c === '/' && s[i + 1] === '/') { const n = s.indexOf('\n', i); i = n < 0 ? s.length : n; continue }
      if (c === '/' && s[i + 1] === '*') { const n = s.indexOf('*/', i + 2); i = n < 0 ? s.length : n + 2; continue }
      if (c === "'") { const m = /^'(?:\\[^]|[^\\'])[^']*'/.exec(s.slice(i, i + 14)); i += m ? m[0].length : 1; continue }
      if (c === '"' || c === '$' || (c === '@' && /["$]/.test(s[i + 1] ?? ''))) { const n = kette(i); if (n !== null) { i = n; continue } }
      if (bis && (c === '{' || c === '(' || c === '[')) tiefe++
      if (bis && (c === '}' || c === ')' || c === ']')) { if (tiefe === 0 && c === bis) return i; tiefe-- }
      i++
    }
    return i
  }
  code(0, null)
  return treffer
}

/** Text in TypeScript und TSX: [von, bis, istText]; istText = auch ein allein stehendes Wort ist sichtbar. */
function tsTexte(datei, s) {
  const treffer = []
  const quelle = ts.createSourceFile(datei, s, ts.ScriptTarget.Latest, true, datei.endsWith('x') ? ts.ScriptKind.TSX : ts.ScriptKind.TS)
  const besuche = (k) => {
    if (ts.isJsxText(k)) treffer.push([k.getFullStart(), k.end, true])
    else if (ts.isRegularExpressionLiteral(k)) treffer.push([k.getStart() + 1, k.end, true])
    else if (ts.isStringLiteralLike(k) || ts.isTemplateHead(k) || ts.isTemplateMiddleOrTemplateTail(k)) {
      const p = k.parent
      const name = (ts.isJsxAttribute(p) || ts.isPropertyAssignment(p)) && p.initializer === k ? p.name.getText().replace(/['"]/g, '') : ''
      treffer.push([k.getStart() + 1, k.end - 1, SICHTBAR.has(name)])
    }
    ts.forEachChild(k, besuche)
  }
  besuche(quelle)
  return treffer
}

/** Neuer Inhalt einer Datei; dazu, wie oft das Wort allein als Schlüsselwert steht. */
export function umstellen(datei, s) {
  if (datei.endsWith('.md')) {
    // Quelltext in ``` und `…` nennt Spalten, Felder und Schlüssel.
    return { text: s.split(/(^```[^]*?^```|`[^`\n]+`)/m).map((t, i) => (i % 2 ? t : ersetze(t))).join(''), schluessel: 0 }
  }
  const texte = datei.endsWith('.cs') ? csZeichenketten(s).map(([a, b]) => [a, b, false]) : tsTexte(datei, s)
  let [aus, ab, schluessel] = ['', 0, 0]
  for (const [a, b, immer] of texte.sort((x, y) => x[0] - y[0])) {
    const t = s.slice(a, b)
    const allein = !immer && t === 'Rezyklat' && !LIEST_TEXT.test(s.slice(Math.max(0, a - 20), a))
    if (allein) schluessel++
    aus += s.slice(ab, a) + (allein ? t : t === 'Rezyklat' ? 'Regenerat' : ersetze(t))
    ab = b
  }
  return { text: aus + s.slice(ab), schluessel }
}

const istTest = (d) => d.startsWith('tests/') || d.startsWith('e2e/') || /\.test\.tsx?$/.test(d) || d.startsWith('web/src/testdaten/')

/** Leitplanken ändert nur der Nutzer, das Backlog die Hauptsitzung; der Test der Umbenennung braucht beide Wörter. */
const AUSGENOMMEN = ['docs/LEITPLANKEN.md', 'docs/BACKLOG.md', 'tests/TwErp.Datenbank.Tests/RegeneratDatenbankTests.cs']

/** Alle betroffenen Dateien. */
export function dateien() {
  return execFileSync('git', ['ls-files', '--cached', '--others', '--exclude-standard', '--', 'src', 'web/src', 'e2e', 'tests', 'docs'], { cwd: WURZEL, encoding: 'utf8', maxBuffer: 1 << 26 })
    .split('\n').filter((d) => /\.(cs|ts|tsx|md)$/.test(d) && !d.includes('/Migrations/') && !AUSGENOMMEN.includes(d))
}

/** Offene Stellen; mit `schreiben` werden die ersetzbaren gleich geändert. */
export function lauf({ schreiben = false } = {}) {
  const [geaendert, unklar] = [[], []]
  for (const datei of new Set(dateien())) {
    let s
    try { s = readFileSync(path.join(WURZEL, datei), 'utf8') } catch { continue } // gelöscht, aber noch im Index
    if (!s.includes('Rezyklat') && !(datei in SCHLUESSEL)) continue
    const { text, schluessel } = umstellen(datei, s)
    if (text !== s) {
      geaendert.push(datei)
      if (schreiben) writeFileSync(path.join(WURZEL, datei), text)
    }
    if (!istTest(datei) && schluessel !== (SCHLUESSEL[datei] ?? 0)) unklar.push(`${datei}: 'Rezyklat' steht ${schluessel}-mal allein, bekannt ${SCHLUESSEL[datei] ?? 0}-mal`)
  }
  return { geaendert, unklar }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const pruefen = process.argv.includes('--pruefen')
  const { geaendert, unklar } = lauf({ schreiben: !pruefen })
  for (const d of geaendert) console.log(`${pruefen ? 'offen   ' : 'ersetzt '} ${d}`)
  for (const u of unklar) console.log(`prüfen   ${u}`)
  if (unklar.length) console.log("\nSchlüsselwert: Anzahl in SCHLUESSEL (tools/regenerat.mjs) nachtragen. Sichtbarer Text: über Fachbegriffe.Anzeige bzw. einordnungText ausgeben.")
  if (!geaendert.length && !unklar.length) console.log('Kein sichtbares „Rezyklat“ mehr.')
  process.exitCode = unklar.length || (pruefen && geaendert.length) ? 1 : 0
}

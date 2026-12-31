// Nachweis, dass die .NET-Tests für genau diesen Commit schon grün waren. Damit laufen sie in test:all und freigabe.ps1 zusammen nur einmal.
//   node tools/nachweis.mjs test-all    grün in `npm run test:all` auf diesem Rechner
//   node tools/nachweis.mjs github      grün im Workflow „Prüfung“ auf GitHub
//   node tools/nachweis.mjs windows     dasselbe für Rechner ohne Windows: dazu, was sonst ein Windows-Rechner vor dem Push prüft
// Endwert 0 und eine Zeile mit der Herkunft, sonst 1 mit dem Grund. Es gilt nur ein unveränderter Arbeitsordner.
import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const wurzel = path.dirname(path.dirname(fileURLToPath(import.meta.url)))
const DATEI = path.join(wurzel, 'artifacts', 'pruefnachweis.json')

const hole = (befehl, args) => {
  const r = spawnSync(befehl, args, { cwd: wurzel, encoding: 'utf8', maxBuffer: 1e8 })
  if (r.status !== 0) throw new Error(`${befehl} ${args[0]}: ${(r.stderr || String(r.error ?? '')).trim()}`)
  return r.stdout.trim()
}

/** Commit und ob der Arbeitsordner ihm entspricht; auch neue, nicht ignorierte Dateien zählen als Änderung. */
export const stand = () => ({ commit: hole('git', ['rev-parse', 'HEAD']), sauber: hole('git', ['status', '--porcelain']) === '' })

/** Vor und nach den Tests derselbe unveränderte Commit und nichts übersprungen: nur dann gilt der Lauf als Nachweis. */
export function schreibe(vorher, zahlen, datei = DATEI, nachher = stand()) {
  fs.rmSync(datei, { force: true })
  if (!vorher.sauber || !nachher.sauber || vorher.commit !== nachher.commit || zahlen.rot || zahlen.uebersprungen || !zahlen.ok) return false
  fs.mkdirSync(path.dirname(datei), { recursive: true })
  fs.writeFileSync(datei, JSON.stringify({ commit: vorher.commit, konfiguration: 'Release', tests: zahlen.ok, ende: new Date().toISOString() }))
  return true
}

/** Text mit der Herkunft oder ein Fehler mit dem Grund. */
export function pruefe(art, jetzt = stand(), { datei = DATEI, laeufe = githubLaeufe } = {}) {
  if (!jetzt.sauber) throw new Error('Der Arbeitsordner hat Änderungen, kein Nachweis gilt.')
  if (art === 'test-all') {
    const n = fs.existsSync(datei) ? JSON.parse(fs.readFileSync(datei, 'utf8')) : null
    if (n?.commit !== jetzt.commit || n.konfiguration !== 'Release') throw new Error(`Kein grüner Lauf von test:all für ${jetzt.commit.slice(0, 7)}.`)
    return `${n.tests} Tests grün in test:all, ${new Date(n.ende).toLocaleString('de-DE')}, Commit ${jetzt.commit.slice(0, 7)}`
  }
  if (art !== 'github') throw new Error('Aufruf: node tools/nachweis.mjs test-all|github|windows')
  // Der neueste Lauf zählt: Ein älterer grüner hilft nicht, wenn derselbe Commit danach rot war oder noch läuft.
  const lauf = laeufe(jetzt.commit).filter((l) => l.headSha === jetzt.commit)[0]
  if (!lauf) throw new Error(`Der Workflow „Prüfung“ ist für ${jetzt.commit.slice(0, 7)} nicht gelaufen.`)
  if (lauf.conclusion !== 'success') throw new Error(`Der Workflow „Prüfung“ ist für ${jetzt.commit.slice(0, 7)} nicht grün (${lauf.conclusion || lauf.status}): ${lauf.url}`)
  return `grün auf GitHub, Commit ${jetzt.commit.slice(0, 7)}: ${lauf.url}`
}

/** Auftrag in .github/workflows/mac.yml: Sichern und Rückfall des Betriebswerkzeugs mit PostgreSQL 18 unter Windows. */
export const BETRIEB_WINDOWS = 'Betriebswerkzeug unter Windows mit PostgreSQL 18'

/** src/Betrieb geändert seit dem Release vor diesem Commit; ohne lesbaren Vergleich gilt es als geändert. */
export const betriebGeaendert = () => {
  const git = (...a) => spawnSync('git', a, { cwd: wurzel, encoding: 'utf8' })
  const tag = git('describe', '--tags', '--abbrev=0', '--match', 'v*', 'HEAD^')
  return tag.status !== 0 || git('diff', '--quiet', tag.stdout.trim(), 'HEAD', '--', 'src/Betrieb').status !== 0
}

/** Paket, Rauchtest, Dateirechte und Leseprozess unter Windows prüft der Workflow „Prüfung“. PostgreSQL 18 fehlt dort; nötig ist es nur nach Änderungen an src/Betrieb. */
export function pruefeWindows(jetzt = stand(), { laeufe = githubLaeufe, betrieb = betriebGeaendert, auftrag = githubAuftrag } = {}) {
  const grund = pruefe('github', jetzt, { laeufe })
  if (!betrieb()) return `Windows-Teile ${grund}`
  const ergebnis = auftrag(jetzt.commit, BETRIEB_WINDOWS)
  if (ergebnis !== 'success') throw new Error(`src/Betrieb ist seit dem letzten Release geändert, und „${BETRIEB_WINDOWS}“ ist für ${jetzt.commit.slice(0, 7)} nicht grün (${ergebnis || 'nicht gelaufen'}). Den Commit nach pruefung/mac-<name> pushen.`)
  return `Windows-Teile ${grund}, dazu „${BETRIEB_WINDOWS}“`
}

const githubAuftrag = (commit, name) => hole('gh', ['api', `repos/{owner}/{repo}/commits/${commit}/check-runs?per_page=100&check_name=${encodeURIComponent(name)}`,
  '-q', '[.check_runs[] | select(.app.slug == "github-actions")] | sort_by(.started_at) | last | .conclusion // .status // ""'])

const githubLaeufe = (commit) => JSON.parse(hole('gh', ['run', 'list', '--workflow', 'pruefung.yml', '--commit', commit, '--limit', '5', '--json', 'headSha,status,conclusion,url']))

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try { console.log(process.argv[2] === 'windows' ? pruefeWindows() : pruefe(process.argv[2])) } catch (e) { console.error(e.message); process.exitCode = 1 }
}

// Entwicklungsrechner einrichten und nachsehen, was noch fehlt (docs/ENTWICKLUNG.md „Entwicklung unter macOS“; geht auch unter Windows und Linux).
//   npm run einrichtung                  prüft alles und nennt zu jedem fehlenden Teil den Befehl; Endwert 1, solange etwas Nötiges fehlt
//   npm run einrichtung -- datenbank     legt Rolle und Datenbank twerp an und hinterlegt die Verbindung als User Secret des Hosts. Das Passwort ist zufällig und
//                                        erscheint nirgends. Ist etwas davon schon da, geschieht nichts. Braucht einen Superuser ohne Passwort (Homebrew: das eigene Konto).
import { spawnSync } from 'node:child_process'
import crypto from 'node:crypto'
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { pgOrdner, sql, verbindung } from './datenbank.mjs'

const wurzel = path.dirname(path.dirname(fileURLToPath(import.meta.url)))
const [win, mac] = [process.platform === 'win32', process.platform === 'darwin']
const HOST = 'src/Host/TwErp.Host'

const rufe = (befehl, args, angaben = {}) => {
  const r = spawnSync(befehl, args, { cwd: wurzel, encoding: 'utf8', ...angaben })
  return { gut: r.status === 0, text: (r.stdout ?? '').trim(), fehler: (r.stderr || String(r.error ?? '')).trim() }
}
const json = (datei) => JSON.parse(fs.readFileSync(path.join(wurzel, datei), 'utf8'))
const hauptversion = (text) => Number(/(\d+)\.\d+/.exec(text)?.[1] ?? 0)

/** Die Verbindung selbst kommt nie in eine Ausgabe, auch nicht über eine Fehlermeldung. */
const hatVerbindung = () => { try { return !!verbindung() } catch { return false } }

/** Bewertet die Antwort der Datenbank: „18|f|i|de-DE“ (Hauptversion, Superuser, Sortierung). */
export function bewerteDatenbank(antwort) {
  const [version, superuser, anbieter, sprache] = antwort.trim().split('|')
  const maengel = [
    ...(version === '18' ? [] : [`PostgreSQL ${version} statt 18`]),
    ...(superuser === 'f' ? [] : ['die Rolle ist Superuser; im Betrieb ist sie es nicht, fehlende Rechte fielen hier nicht auf']),
    ...(anbieter === 'i' && sprache === 'de-DE' ? [] : ['sortiert anders als im Betrieb (dort ICU de-DE), Listen stehen in anderer Reihenfolge']),
  ]
  return { stand: maengel.length ? 'hinweis' : 'gut', text: maengel.join('; ') || 'PostgreSQL 18, Rolle ohne besondere Rechte, Sortierung wie im Betrieb' }
}

const gut = (text) => ({ stand: 'gut', text })
const fehlt = (text, hilfe) => ({ stand: 'fehlt', text, hilfe })
const hinweis = (text, hilfe) => ({ stand: 'hinweis', text, hilfe })

/** Ohne Hauptversion käme die neueste, und die passt nicht zu global.json. */
export const DOTNET_MAC = `brew install --cask dotnet-sdk@${json('global.json').sdk.version.split('.')[0]}`

/** Name → Ergebnis. „fehlt“ verhindert das Entwickeln, „hinweis“ nicht. */
export const PRUEFUNGEN = {
  'Node.js': () => {
    const soll = Number(/\d+/.exec(json('package.json').engines.node)[0])
    if (mac && process.arch !== 'arm64') return fehlt(`${process.version} für ${process.arch}`, 'Node.js für Apple-Prozessoren (arm64) installieren: brew install node@24')
    return Number(process.versions.node.split('.')[0]) >= soll ? gut(process.version) : fehlt(process.version, `Node.js ${soll} oder neuer installieren`)
  },
  '.NET SDK': () => {
    // global.json entscheidet, ob ein installiertes SDK passt.
    const r = rufe('dotnet', ['--version'])
    return r.gut ? gut(r.text) : fehlt(`keines, das zu global.json (${json('global.json').sdk.version}) passt`, mac ? DOTNET_MAC : win ? 'winget install --id Microsoft.DotNet.SDK.10 --exact' : 'https://learn.microsoft.com/dotnet/core/install/linux')
  },
  'Git-Hook vor dem Push': () => (rufe('git', ['config', 'core.hooksPath']).text === '.githooks' ? gut('aktiv') : fehlt('nicht aktiv', 'git config core.hooksPath .githooks')),
  'npm-Pakete': () => {
    const soll = json('package.json').devDependencies['@playwright/test']
    const datei = 'node_modules/@playwright/test/package.json'
    return fs.existsSync(path.join(wurzel, datei)) && json(datei).version === soll ? gut('installiert') : fehlt('fehlen oder sind veraltet', 'npm ci')
  },
  'Browser für E2E-Tests': () => {
    const r = rufe(process.execPath, ['node_modules/@playwright/test/cli.js', 'install', '--dry-run', '--only-shell', 'chromium'])
    const orte = [...r.text.matchAll(/Install location:\s+(.+)/g)].map((m) => m[1].trim())
    return r.gut && orte.length && orte.every((o) => fs.existsSync(o)) ? gut('installiert') : fehlt('fehlt', 'npx playwright install chromium')
  },
  'PostgreSQL 18': () => {
    const r = rufe(`${pgOrdner()}psql`, ['--version'])
    return r.gut && hauptversion(r.text) === 18 ? gut(r.text) : fehlt(r.gut ? r.text : 'Programme nicht gefunden', mac ? 'brew install postgresql@18 && brew services start postgresql@18' : 'PostgreSQL 18 installieren')
  },
  'Verbindung (User Secret)': () => (hatVerbindung() ? gut('hinterlegt') : fehlt('ConnectionStrings:TwErp ist nicht hinterlegt', win ? 'docs/ENTWICKLUNG.md „Einrichtung (einmalig)“' : 'npm run einrichtung -- datenbank')),
  Datenbank: () => {
    if (!hatVerbindung()) return fehlt('ohne Verbindung nicht prüfbar')
    try {
      return bewerteDatenbank(sql("\\pset format unaligned\n\\pset tuples_only on\nselect current_setting('server_version_num')::int / 10000, (select rolsuper from pg_roles where rolname = current_user), datlocprovider, datlocale from pg_database where datname = current_database();"))
    } catch { return fehlt('nicht erreichbar, oder die Anmeldung schlägt fehl', mac ? 'brew services start postgresql@18' : 'Läuft der Dienst von PostgreSQL?') }
  },
  Leseprozess: () => {
    const ordner = ['Debug', 'Release'].map((k) => path.join(wurzel, HOST, 'bin', k, 'net10.0')).find((o) => fs.existsSync(path.join(o, 'twerp-auslesen.dll')))
    if (!ordner) return hinweis('noch nicht gebaut', 'dotnet build TwErp.slnx')
    const r = rufe(path.join(ordner, `twerp-auslesen${win ? '.exe' : ''}`), ['selbsttest'], { timeout: 60_000 })
    return r.gut ? gut(r.text) : fehlt(`Selbsttest schlägt fehl: ${r.text} ${r.fehler}`.trim(), 'dotnet build TwErp.slnx')
  },
  // Nur für Freigabe und Nachweis von GitHub.
  ...(win ? {} : { 'PowerShell 7': () => { const r = rufe('pwsh', ['--version']); return r.gut && hauptversion(r.text) >= 7 ? gut(r.text) : hinweis('fehlt, nötig für tools-dotnet/freigabe.ps1', mac ? 'brew install powershell' : 'https://learn.microsoft.com/powershell') } }),
  'GitHub-Anmeldung (gh)': () => (rufe('gh', ['auth', 'status']).gut ? gut('angemeldet') : hinweis('fehlt, nötig für den Nachweis von GitHub', `${mac ? 'brew install gh && ' : ''}gh auth login`)),
}

export function bericht(ergebnisse) {
  const zeichen = { gut: 'gut     ', fehlt: 'FEHLT   ', hinweis: 'Hinweis ' }
  const zeilen = ergebnisse.map(([name, e]) => `${zeichen[e.stand]} ${name}: ${e.text}${e.stand !== 'gut' && e.hilfe ? `\n           → ${e.hilfe}` : ''}`)
  const offen = ergebnisse.filter(([, e]) => e.stand === 'fehlt').length
  return { offen, text: [...zeilen, '', offen ? `Es fehlen noch ${offen} Teile.` : 'Alles Nötige ist da: npm run build, dann npm run host.'].join('\n') }
}

/** Rolle, Datenbank und User Secret, wie sie das Betriebswerkzeug anlegt; das Passwort geht nur über Standardeingaben. */
function legeDatenbankAn() {
  if (hatVerbindung()) throw new Error('Eine Verbindung ist schon hinterlegt, nichts geändert.')
  const psql = (eingabe) => rufe(`${pgOrdner()}psql`, ['-X', '-q', '-tA', '-v', 'ON_ERROR_STOP=1', '-d', 'postgres'], { input: eingabe })
  // Gleich nach dem Start des Dienstes nimmt der Server noch keine Verbindung an.
  for (let i = 0; i < 30 && !rufe(`${pgOrdner()}pg_isready`, ['-q']).gut; i++) Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 1000)
  const da = psql("select (select count(*) from pg_roles where rolname = 'twerp') + (select count(*) from pg_database where datname = 'twerp');")
  if (!da.gut) throw new Error(`PostgreSQL ist nicht als Superuser ohne Passwort erreichbar: ${da.fehler}`)
  if (da.text !== '0') throw new Error('Rolle oder Datenbank twerp gibt es schon, nichts geändert. Verbindung von Hand hinterlegen: docs/ENTWICKLUNG.md „Einrichtung (einmalig)“.')
  const passwort = crypto.randomBytes(24).toString('hex')
  const ohne = (text) => text.replaceAll(passwort, '…')
  // Auch im Protokoll des Servers soll es nicht stehen.
  const r = psql(`set log_statement = 'none'; set log_min_error_statement = 'panic'; set log_min_duration_statement = -1;
create role twerp login nosuperuser nocreatedb nocreaterole password '${passwort}';
create database twerp owner twerp template template0 encoding 'UTF8' locale_provider icu icu_locale 'de-DE' locale 'C';`)
  if (!r.gut) throw new Error(`Anlegen fehlgeschlagen: ${ohne(r.fehler)}`)
  const s = rufe('dotnet', ['user-secrets', 'set', '--project', HOST], { input: JSON.stringify({ 'ConnectionStrings:TwErp': `Host=localhost;Port=${process.env.PGPORT || 5432};Database=twerp;Username=twerp;Password=${passwort}` }) })
  if (!s.gut) throw new Error(`Rolle und Datenbank sind angelegt, das User Secret nicht: ${ohne(s.fehler || s.text)}`)
  return 'Rolle und Datenbank twerp sind angelegt, die Verbindung ist als User Secret des Hosts hinterlegt.'
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const [art, ...rest] = process.argv.slice(2)
  try {
    if (rest.length || (art && art !== 'datenbank')) throw new Error('Aufruf: npm run einrichtung [-- datenbank]')
    if (art) console.log(legeDatenbankAn())
    else {
      const { offen, text } = bericht(Object.entries(PRUEFUNGEN).map(([name, pruefe]) => [name, pruefe()]))
      console.log(text)
      process.exitCode = offen ? 1 : 0
    }
  } catch (e) {
    console.error(e.message)
    process.exitCode = 2
  }
}

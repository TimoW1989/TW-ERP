// Verstellte Uhr für den Workflow „Uhrentests“ (.github/workflows/uhr.yml, nur Linux). Host, Tests, Browser und Datenbank gehen um dieselben Sekunden
// vor; die Uhr des Rechners bleibt, sonst verlöre der Läufer die Verbindung zu GitHub. Verstellt wird mit libfaketime.
//   node tools/uhr.mjs versatz <tag>          Zeile „TW_UHR_VERSATZ=<Sekunden>“ für den Tag
//   node tools/uhr.mjs datenbank <abbild>     startet PostgreSQL mit dieser Uhr auf Port 5432 (Container „uhr-datenbank“)
//   node tools/uhr.mjs pruefen                Endwert 1, wenn Node, .NET, Datenbank oder Browser eine andere Zeit haben oder Warten in .NET zu früh endet
//   node tools/uhr.mjs laufen <befehl …>      führt den Befehl mit dieser Uhr aus
import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const TAG = 86_400_000
const utc = (jahr, monat, tag) => Date.UTC(jahr, monat - 1, tag)

const berlinStunde = new Intl.DateTimeFormat('en-GB', { timeZone: 'Europe/Berlin', hour: '2-digit', hourCycle: 'h23' })
/** Stunde (UTC) am Tag d, zu der in Deutschland der nächste Tag beginnt: im Winter 23, im Sommer 22. */
const mitternacht = (d) => [22, 23].find((h) => Number(berlinStunde.format(d.getTime() + h * 3_600_000)) === 0)

/** Welcher Tag gemeint ist und um wie viel Uhr (UTC) der Lauf dort beginnt. */
export const TAGE = {
  silvester: { trifft: (d) => d.getUTCMonth() === 11 && d.getUTCDate() === 31, stunde: 9 },
  neujahr: { trifft: (d) => d.getUTCMonth() === 0 && d.getUTCDate() === 2, stunde: 9 },
  schalttag: { trifft: (d) => d.getUTCMonth() === 1 && d.getUTCDate() === 29, stunde: 9 },
  samstag: { trifft: (d) => d.getUTCDay() === 6, stunde: 9 },
  // Letzter Sonntag im März, fünf Minuten vor der Umstellung um 2 Uhr deutscher Zeit: Sie fällt in den Lauf.
  sommerzeit: { trifft: (d) => d.getUTCMonth() === 2 && d.getUTCDay() === 0 && d.getUTCDate() > 24, stunde: 0, minute: 55 },
  // Jeder Tag, fünf Minuten nach Mitternacht deutscher Zeit: In UTC ist noch gestern, im Winter eine Stunde lang, im Sommer zwei.
  mitternacht: { trifft: () => true, stunde: mitternacht, minute: 5 },
}

/** Beginn am nächsten solchen Tag nach heute. */
export function beginn(name, jetzt = new Date()) {
  const t = TAGE[name]
  if (!t) throw new Error(`Unbekannter Tag „${name}“. Es gibt: ${Object.keys(TAGE).join(', ')}`)
  let d = new Date(utc(jetzt.getUTCFullYear(), jetzt.getUTCMonth() + 1, jetzt.getUTCDate()) + TAG)
  while (!t.trifft(d)) d = new Date(d.getTime() + TAG)
  return new Date(d.getTime() + ((typeof t.stunde === 'function' ? t.stunde(d) : t.stunde) * 60 + (t.minute ?? 0)) * 60_000)
}
export const versatz = (name, jetzt = new Date()) => Math.round((beginn(name, jetzt) - jetzt) / 1000)

const BIBLIOTHEK = '/usr/lib/x86_64-linux-gnu/faketime/libfaketimeMT.so.1'
/**
 * Die laufende Zeit (Fristen, Warten) bleibt echt, nur Datum und Uhrzeit gehen vor. Ohne gemeinsamen Speicher: Den legt libfaketime für den ersten Benutzer an,
 * und jedes Programm eines anderen bricht dann beim Start ab. Gebraucht wird er nur für Uhren, die je Aufruf weiterzählen.
 */
export const umgebung = (sekunden) => ({ LD_PRELOAD: BIBLIOTHEK, FAKETIME: `+${sekunden}`, FAKETIME_DONT_FAKE_MONOTONIC: '1', FAKETIME_DISABLE_SHM: '1' })

/** Für alles auf dem Läufer selbst: dazu die Berichtigung aus tools/uhr-warten.c, und kein Start über MSBuild (playwright.shared.ts, tools/pruefung.mjs). */
export const WARTEN = 'pruefung-uhr/libuhrwarten.so'
export const umgebungHier = (sekunden) => ({ ...umgebung(sekunden), LD_PRELOAD: `${path.resolve(WARTEN)}:${BIBLIOTHEK}`, TW_UHR_VERSATZ: String(sekunden), TW_OHNE_MSBUILD: '1' })

const eingestellt = () => {
  const s = process.env.TW_UHR_VERSATZ
  if (!/^\d+$/.test(s ?? '')) throw new Error('TW_UHR_VERSATZ fehlt: erst „versatz <tag>“ nach $GITHUB_ENV schreiben.')
  return Number(s)
}
const hole = (befehl, args, env = {}) => {
  const r = spawnSync(befehl, args, { encoding: 'utf8', timeout: 120_000, env: { ...process.env, ...env } })
  if (r.status !== 0) throw new Error(`${befehl}: ${(r.stderr || String(r.error ?? '')).trim()}`)
  return r.stdout.trim()
}

const BROWSER = "require('@playwright/test').chromium.launch().then(async (b) => { const p = await b.newPage(); console.log(await p.evaluate(() => Date.now() / 1000)); await b.close() })"

// Viele neue Threads warten zugleich mit Frist, so wie Host und Tests es tun; gezählt wird, was vor der Zeit zurückkommt.
const WARTEPROBE = "(1..400 | ForEach-Object -ThrottleLimit 16 -Parallel { $e = [Threading.ManualResetEvent]::new($false); 1..5 | ForEach-Object { $u = [Diagnostics.Stopwatch]::StartNew(); $null = $e.WaitOne(20); if ($u.ElapsedMilliseconds -lt 15) { 1 } } } | Measure-Object).Count"

function pruefen(mitBrowser) {
  const sekunden = eingestellt()
  if (!fs.existsSync(WARTEN)) throw new Error(`${WARTEN} fehlt: erst tools/uhr-warten.c übersetzen.`)
  const env = umgebungHier(sekunden)
  const verfrueht = (e) => Number(hole('pwsh', ['-NoProfile', '-Command', WARTEPROBE], e))
  const uhren = {
    Node: () => hole(process.execPath, ['-p', 'Date.now() / 1000'], env),
    '.NET': () => hole('pwsh', ['-NoProfile', '-Command', '[DateTimeOffset]::UtcNow.ToUnixTimeSeconds()'], env),
    Datenbank: () => hole('docker', ['exec', 'uhr-datenbank', 'psql', '-U', 'postgres', '-tAc', 'select extract(epoch from now())']),
    ...(mitBrowser ? { Browser: () => hole(process.execPath, ['-e', BROWSER], env) } : {}),
  }
  let falsch = 0
  for (const [name, lies] of Object.entries(uhren)) {
    const gelesen = Number(lies())
    const abstand = Math.abs(gelesen - (Date.now() / 1000 + sekunden))
    // Eine Minute, weil das Starten der Programme dauert; verstellt ist mindestens um Stunden.
    if (!(abstand < 60)) falsch++
    console.log(`${name}: ${new Date(gelesen * 1000).toISOString()}${abstand < 60 ? '' : ' FALSCH'}`)
  }
  const zuFrueh = verfrueht(env)
  // Nur zum Vergleich; ohne Berichtigung darf auch das Messen selbst scheitern.
  let ohne
  try { ohne = verfrueht(umgebung(sekunden)) } catch { ohne = 'abgebrochen' }
  console.log(`Warten in .NET: ${zuFrueh} von 2000 zu früh zu Ende (ohne Berichtigung ${ohne})`)
  return falsch || zuFrueh !== 0 ? 1 : 0
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const [art, ...rest] = process.argv.slice(2)
  try {
    if (art === 'versatz') console.log(`TW_UHR_VERSATZ=${versatz(rest[0])}`)
    else if (art === 'datenbank') {
      // Die Uhr der Datenbank läuft im Container; dieselbe Zeitzone wie der Host, wie bei einer Installation auf einem Rechner.
      const angaben = Object.entries({ ...umgebung(eingestellt()), TZ: process.env.TZ ?? 'Europe/Berlin', POSTGRES_PASSWORD: 'ci-wegwerf', POSTGRES_INITDB_ARGS: '--encoding=UTF8 --locale-provider=icu --icu-locale=de-DE --locale=C' }).flatMap(([n, w]) => ['--env', `${n}=${w}`])
      // Von Anfang an als postgres: Der Wechsel des Benutzers beim Start ließe sich mit älteren Fassungen von libfaketime nicht überstehen.
      console.log(hole('docker', ['run', '--detach', '--name', 'uhr-datenbank', '--user', 'postgres', '--publish', '127.0.0.1:5432:5432', ...angaben, rest[0]]))
    } else if (art === 'pruefen') process.exitCode = pruefen(rest[0] === '--browser')
    else if (art === 'laufen' && rest.length) process.exitCode = spawnSync(rest[0], rest.slice(1), { stdio: 'inherit', env: { ...process.env, ...umgebungHier(eingestellt()) } }).status ?? 1
    else throw new Error('Aufruf: node tools/uhr.mjs versatz <tag>|datenbank <abbild>|pruefen [--browser]|laufen <befehl …>')
  } catch (e) {
    console.error(e.message)
    process.exitCode = 2
  }
}

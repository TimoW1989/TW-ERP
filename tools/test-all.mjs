// Gesamtlauf: EINMAL bauen, dann .NET-Tests, E2E (inkl. a11y) und Visual; am Ende eine Zusammenfassung mit Testzahlen.
//   npm run test:all                → build, dotnet test, e2e, visual
//   npm run test:all -- --nobuild   → vorhandenen Stand in wwwroot testen
//   npm run test:all -- --github    → .NET-Tests und E2E nur nachweisen (Workflow „Prüfung“ grün für diesen Commit); hier laufen
//                                     die Bilder und die Testprojekte, die Windows brauchen
//                                     Unter macOS und Linux ist beides Teil des Nachweises, dann bleibt nichts zu tun.
//   npm run test:all -- --alles     → nach einer roten Stufe weitermachen
// dotnet kommt aus dem PATH. Die Stufen laufen nacheinander: Jede lastet den Rechner allein aus, nebeneinander wurden Tests rot.
import { spawn } from 'node:child_process'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { projekte } from '../tools-dotnet/testen.mjs'
import { pruefe, schreibe, stand } from './nachweis.mjs'
import { WINDOWS } from './pruefung.mjs'
import { umgestellt } from './bilder.mjs'

const win = process.platform === 'win32'
const env = { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: '1' }

/** Testzahlen aus der Ausgabe lesen (dotnet: „erfolgreich: n“/„Passed: n“, Playwright: „n passed“). */
export function zahlen(name, out) {
  // eslint-disable-next-line no-control-regex -- ANSI-Farbcodes entfernen
  const plain = out.replace(/\x1b\[[0-9;]*m/g, '')
  if (name === 'dotnet') {
    const summe = (re) => [...plain.matchAll(re)].reduce((s, m) => s + Number(m[1]), 0)
    return { ok: summe(/\b(?:erfolgreich|Passed):\s*(\d+)/g), rot: summe(/\b(?:Fehler|Failed):\s*(\d+)/g), wackler: 0, uebersprungen: summe(/(?:übersprungen|Skipped):\s*(\d+)/g) }
  }
  const n = (re) => Number(re.exec(plain)?.[1] ?? 0)
  return { ok: n(/(\d+) passed/), rot: n(/(\d+) failed/), wackler: n(/(\d+) flaky/), uebersprungen: n(/(\d+) skipped/) }
}

const uhr = () => new Date().toLocaleTimeString('de-DE')

const lauf = (name, cmd, args) => new Promise((resolve) => {
  const t = Date.now()
  console.log(`[test:all] ${uhr()} ${name} beginnt`)
  const p = spawn(cmd, args, { stdio: ['ignore', 'pipe', 'pipe'], shell: win, env })
  let out = ''
  const sammeln = (d) => { out += d; process.stdout.write(`[${name}] ${String(d).replace(/\n(?=.)/g, `\n[${name}] `)}`) }
  p.stdout.on('data', sammeln)
  p.stderr.on('data', sammeln)
  p.on('close', (code) => {
    const s = Math.round((Date.now() - t) / 1000)
    console.log(`[test:all] ${uhr()} ${name} ${code === 0 ? 'grün' : 'ROT'} nach ${s} s`)
    resolve({ name, code: code ?? 1, zeit: `${s} s`, ...zahlen(name, out) })
  })
})

async function main(angaben) {
  const fremd = angaben.find((a) => !['--nobuild', '--github', '--alles'].includes(a))
  if (fremd) { console.error(`Unbekannte Angabe ${fremd}.`); return 2 }
  const [nobuild, github, alles] = ['--nobuild', '--github', '--alles'].map((a) => angaben.includes(a))
  const t0 = Date.now()
  const npx = win ? 'npx.cmd' : 'npx'
  // Vor allem anderen: Ohne Nachweis ist der kurze Lauf nichts wert.
  if (github) {
    try { console.log(`[test:all] .NET-Tests und E2E: ${pruefe('github')}`) } catch (e) { console.error(`[test:all] ${e.message}`); return 1 }
  }
  const dotnet = async (args) => {
    const vorher = stand()
    const r = await lauf('dotnet', 'dotnet', ['test', ...args, '-c', 'Release', '-m:2'])
    if (!github && r.code === 0) console.log(schreibe(vorher, r) ? '[test:all] Nachweis für freigabe.ps1 -Nachweis test-all abgelegt.' : '[test:all] Kein Nachweis für freigabe.ps1: Änderungen im Arbeitsordner oder übersprungene Tests.')
    return r
  }
  const windows = [...projekte()].filter(([n]) => WINDOWS.includes(n)).map(([, p]) => p)
  // Die Vorlagen kommen aus dem Container; der Browser dieses Rechners zeichnet anders. Verglichen wird im Workflow „Prüfung“.
  const bilderHier = win || !umgestellt()
  if (!bilderHier) console.log(`[test:all] Bilder werden hier nicht verglichen${github ? ', der Nachweis enthält sie' : ': Das macht der Workflow „Prüfung“ (oder mit Docker node tools/bilder.mjs vergleichen)'}.`)
  if (!bilderHier && github) return 0
  const stufen = [
    ...(nobuild ? [] : [() => lauf('build', win ? 'npm.cmd' : 'npm', ['run', 'build'])]),
    ...(github ? windows.map((p) => () => dotnet([p])) : [() => dotnet(['TwErp.slnx']), () => lauf('e2e', npx, ['playwright', 'test'])]),
    ...(bilderHier ? [() => lauf('visual', npx, ['playwright', 'test', '-c', 'playwright.visual.config.ts'])] : []),
  ]
  const ergebnisse = []
  for (const stufe of stufen) {
    ergebnisse.push(await stufe())
    if (ergebnisse.at(-1).code !== 0 && !alles) break
  }
  console.log('\n[test:all] Zusammenfassung')
  for (const r of ergebnisse) {
    const extra = (r.wackler ? `, ${r.wackler} erst im Retry grün` : '') + (r.uebersprungen ? `, ${r.uebersprungen} übersprungen` : '')
    console.log(`  ${r.name.padEnd(7)} ${r.code === 0 ? 'grün' : 'ROT '}  ${r.name === 'build' ? '' : `${r.ok} bestanden, ${r.rot} fehlgeschlagen${extra}  `}(${r.zeit})`)
  }
  if (ergebnisse.length < stufen.length) console.log(`  ${stufen.length - ergebnisse.length} weitere Stufen nicht gelaufen (Abbruch bei Rot; --alles macht weiter)`)
  console.log(`  gesamt ${Math.round((Date.now() - t0) / 1000)} s`)
  return ergebnisse.some((r) => r.code !== 0) ? 1 : 0
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) process.exitCode = await main(process.argv.slice(2))

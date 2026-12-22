// Gesamtlauf: EINMAL bauen, dann .NET-Tests, E2E (inkl. a11y) und Visual; am Ende eine Zusammenfassung mit Testzahlen.
//   npm run test:all                → build, dotnet test, e2e, visual
//   npm run test:all -- --nobuild   → vorhandenen Stand in wwwroot testen
// dotnet kommt aus dem PATH.
import { spawn, spawnSync } from 'node:child_process'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const win = process.platform === 'win32'
const env = { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: '1' }

/** Testzahlen aus der Ausgabe lesen (dotnet: „erfolgreich: n“/„Passed: n“, Playwright: „n passed“). */
export function zahlen(name, out) {
  // eslint-disable-next-line no-control-regex -- ANSI-Farbcodes entfernen
  const plain = out.replace(/\x1b\[[0-9;]*m/g, '')
  if (name === 'dotnet') {
    let ok = 0, rot = 0
    for (const m of plain.matchAll(/\b(?:erfolgreich|Passed):\s*(\d+)/g)) ok += Number(m[1])
    for (const m of plain.matchAll(/\b(?:Fehler|Failed):\s*(\d+)/g)) rot += Number(m[1])
    return { ok, rot, wackler: 0 }
  }
  const n = (re) => Number(re.exec(plain)?.[1] ?? 0)
  return { ok: n(/(\d+) passed/), rot: n(/(\d+) failed/), wackler: n(/(\d+) flaky/) }
}

const lauf = (name, cmd, args) => new Promise((resolve) => {
  const t = Date.now()
  const p = spawn(cmd, args, { stdio: ['ignore', 'pipe', 'pipe'], shell: win, env })
  let out = ''
  const sammeln = (d) => { out += d; process.stdout.write(`[${name}] ${String(d).replace(/\n(?=.)/g, `\n[${name}] `)}`) }
  p.stdout.on('data', sammeln)
  p.stderr.on('data', sammeln)
  p.on('close', (code) => resolve({ name, code: code ?? 1, out, zeit: `${Math.round((Date.now() - t) / 1000)} s` }))
})

async function main() {
  const t0 = Date.now()
  if (!process.argv.includes('--nobuild')) {
    const b = spawnSync(win ? 'npm.cmd' : 'npm', ['run', 'build'], { stdio: 'inherit', shell: win, env })
    if (b.status !== 0) { console.error('Build fehlgeschlagen.'); process.exit(b.status ?? 1) }
  }
  // Nacheinander: E2E und Visual nutzen beide den Host auf demselben Port (TW_E2E_PORT).
  const npx = win ? 'npx.cmd' : 'npx'
  const ergebnisse = [
    await lauf('dotnet', 'dotnet', ['test', 'TwErp.slnx']),
    await lauf('e2e', npx, ['playwright', 'test']),
    await lauf('visual', npx, ['playwright', 'test', '-c', 'playwright.visual.config.ts']),
  ]
  console.log('\n[test:all] Zusammenfassung')
  for (const r of ergebnisse) {
    const z = zahlen(r.name, r.out)
    const extra = z.wackler ? `, ${z.wackler} erst im Retry grün` : ''
    console.log(`  ${r.name.padEnd(7)} ${r.code === 0 ? 'grün' : 'ROT '}  ${z.ok} bestanden, ${z.rot} fehlgeschlagen${extra}  (${r.zeit})`)
  }
  console.log(`  gesamt ${Math.round((Date.now() - t0) / 1000)} s`)
  process.exit(ergebnisse.some((r) => r.code !== 0) ? 1 : 0)
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) await main()

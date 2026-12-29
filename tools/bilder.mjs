// Bildvergleich in zwei Hälften nebeneinander. Die Bilder hängen an den Demodaten, die fast jede Datei zurücksetzt; deshalb hat jede Hälfte ihren
// eigenen Host mit eigenen Schemas, und innerhalb bleibt es bei einem Worker. Dateien werden nie geteilt.
//   node tools/bilder.mjs            Port und Präfix der zweiten Hälfte leiten sich aus TW_E2E_PORT und TW_E2E_SCHEMA ab
// Erwartet die gebaute Oberfläche (npm run build). Endwert 0 nur, wenn jedes Bild der Liste genau einmal grün war.
import { spawn, spawnSync } from 'node:child_process'
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { aufraeumen, pruefeArbeitskopie, pruefePraefix } from './datenbank.mjs'
import { ausPlaywright, teileE2e, vergleicheE2e } from './pruefung.mjs'

const wurzel = path.dirname(path.dirname(fileURLToPath(import.meta.url)))
const cli = ['node_modules/@playwright/test/cli.js', 'test', '-c', 'playwright.visual.config.ts']

/** Umgebung je Hälfte. 40 weiter liegt weder eine andere Arbeitskopie (ab 5080) noch eine Installation (5100, 5200): Ein laufender Host würde benutzt. */
export function haelften(env = process.env) {
  const port = Number(env.TW_E2E_PORT || 5080)
  const praefix = env.TW_E2E_SCHEMA || ''
  return [
    { TW_E2E_PORT: String(port), TW_E2E_SCHEMA: praefix },
    { TW_E2E_PORT: String(port + 40), TW_E2E_SCHEMA: pruefePraefix(`${praefix.replace(/_$/, '')}bilder_`) },
  ]
}

async function main() {
  pruefeArbeitskopie()
  const [erste, zweite] = haelften()
  const env = { ...process.env, TW_E2E_GEBAUT: '1' }
  const bau = spawnSync('dotnet', ['build', 'src/Host/TwErp.Host', '--nologo', '-v', 'q'], { cwd: wurzel, stdio: 'inherit', env })
  if (bau.status !== 0) return 1
  const l = spawnSync(process.execPath, [...cli, '--list', '--reporter=json'], { cwd: wurzel, encoding: 'utf8', maxBuffer: 1e8, env: { ...env, ...erste } })
  if (l.status !== 0) { console.error(l.stdout, l.stderr); return 1 }
  const liste = ausPlaywright(JSON.parse(l.stdout))
  const ordner = path.join(wurzel, 'test-results', 'bilder')
  fs.rmSync(ordner, { recursive: true, force: true })
  fs.mkdirSync(ordner, { recursive: true })
  try {
    const laeufe = await Promise.all(teileE2e(liste, 2).map((tests, i) => new Promise((fertig) => {
      const [auswahl, bericht] = [`auswahl-${i + 1}.txt`, `bericht-${i + 1}.json`].map((n) => path.join(ordner, n))
      fs.writeFileSync(auswahl, tests.map((t) => `${t.zeile}\n`).join(''))
      const kind = spawn(process.execPath, [...cli, '--test-list', auswahl, '--output', path.join('test-results', `visual-${i + 1}`), '--reporter=list,json'], { cwd: wurzel, stdio: 'inherit', env: { ...env, ...[erste, zweite][i], PLAYWRIGHT_JSON_OUTPUT_NAME: bericht } })
      kind.on('close', () => fertig(fs.existsSync(bericht) ? ausPlaywright(JSON.parse(fs.readFileSync(bericht, 'utf8'))) : []))
    })))
    const { fehler, gruen } = vergleicheE2e(liste, laeufe.flat())
    for (const f of fehler) console.log(`FEHLER ${f}`)
    // Dieselben Worte wie Playwright, damit test:all die Zahlen liest.
    console.log(`\n  ${fehler.length ? `${fehler.length} failed\n  ` : ''}${gruen} passed (von ${liste.length} Bildtests, zwei Hälften)`)
    return fehler.length ? 1 : 0
  } finally {
    aufraeumen(zweite.TW_E2E_SCHEMA)
  }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) process.exitCode = await main()

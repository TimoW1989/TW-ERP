// Gezielt testen: genau ein Testprojekt. Ein leerer oder unbekannter Name bricht ab, statt wie „dotnet test“ ohne Pfad alle Projekte zu starten.
//   node tools-dotnet/testen.mjs Preise [--filter "FullyQualifiedName~Staffel"] [weitere Angaben für dotnet test]
import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const wurzel = path.dirname(path.dirname(fileURLToPath(import.meta.url)))

/** Alle Testprojekte: Name → Projektdatei. */
export function projekte(ordner = path.join(wurzel, 'tests')) {
  return new Map(fs.readdirSync(ordner).flatMap((n) => { const p = path.join(ordner, n, `${n}.csproj`); return /Tests$/.test(n) && fs.existsSync(p) ? [[n, p]] : [] }))
}

/** Argumente für dotnet; wirft mit der Liste der Projekte, wenn der Aufruf nicht genau eines meint. */
export function befehl([name = '', ...rest], alle = projekte()) {
  const gesucht = path.basename(name.trim().replaceAll('\\', '/')).replace(/\.csproj$/i, '').toLowerCase()
  const treffer = [...alle].filter(([n]) => [n, n.replace(/^TwErp\./, ''), n.replace(/^TwErp\./, '').replace(/\.?Tests$/, '')].some((x) => x.toLowerCase() === gesucht))
  if (!gesucht || treffer.length !== 1) throw new Error(`Unbekanntes Testprojekt „${name}“, nichts gestartet. Es gibt: ${[...alle.keys()].map((n) => n.replace(/^TwErp\.|\.?Tests$/g, '')).join(', ')}`)
  if (rest[0] !== undefined && !rest[0].startsWith('-')) throw new Error(`„${rest[0]}“ ist keine Angabe für dotnet test. Je Aufruf ein Projekt.`)
  const f = rest.findIndex((a) => a === '--filter')
  if (rest.some((a) => /^--filter[=:]?$/.test(a.trim()) && a !== '--filter') || (f >= 0 && (!rest[f + 1]?.trim() || rest[f + 1].startsWith('-')))) throw new Error('Der Filter ist leer, nichts gestartet; ohne --filter läuft das ganze Projekt.')
  // Ein Filter, der nichts trifft, wäre sonst grün.
  return ['test', treffer[0][1], '-m:2', '--nologo', ...rest, ...(rest.includes('--') ? [] : ['--']), 'RunConfiguration.TreatNoTestsAsError=true']
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    process.exitCode = spawnSync('dotnet', befehl(process.argv.slice(2)), { stdio: 'inherit', cwd: wurzel, env: { MSBUILDDISABLENODEREUSE: '1', ...process.env } }).status ?? 1
  } catch (e) {
    console.error(e.message)
    process.exitCode = 2
  }
}

// Schwerer Lauf unter der gemeinsamen Sperre aller Arbeitskopien: holen, laufen lassen, freigeben – auch bei rotem Lauf und Strg+C.
//   node tools-dotnet/sperre.mjs <paket> <befehl> [argumente …]
//   TW_SPERRE_WARTEN=<Sekunden>: so lange auf eine belegte Sperre warten (Standard 0), danach Ende mit Code 75.
// Die Sperre ist der Ordner <Hauptkopie>-wt/.db-test mit der Datei „wer“. Wird dieser Prozess hart beendet, bleibt sie liegen; der nächste Aufruf erkennt
// das an den Prozessnummern und übernimmt sie. Eine von Hand oder von einem anderen Skript angelegte Sperre fasst er nie an, auch wenn darin eine Nummer
// steht: `$$` der Git Bash ist keine Windows-Nummer, der Lauf sähe beendet aus.
import { execFileSync, spawn, spawnSync } from 'node:child_process'
import fs from 'node:fs'
import path from 'node:path'
import { setTimeout as warte } from 'node:timers/promises'
import { fileURLToPath } from 'node:url'

export const BELEGT = 75
const TAKT_MS = 2000

/** Für alle Worktrees derselbe Ordner, gleich von wo aufgerufen. */
export function sperrort(kopie = path.dirname(path.dirname(fileURLToPath(import.meta.url)))) {
  const git = execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { cwd: kopie, encoding: 'utf8' }).trim()
  return path.join(`${path.dirname(git)}-wt`, '.db-test')
}

function lebt(pid) {
  try { process.kill(pid, 0); return true } catch (e) { return e.code !== 'ESRCH' }
}

const lies = (ort) => { try { return fs.readFileSync(path.join(ort, 'wer'), 'utf8') } catch { return '' } }

/** Prozessnummern aus „wer“; leer, wenn die Sperre nicht von diesem Skript stammt. */
const prozesse = (wer) => (/^Prozesse \(sperre\.mjs\): ([\d ]+)$/m.exec(wer)?.[1] ?? '').split(' ').filter(Boolean).map(Number)

export function verwaist(wer) {
  const p = prozesse(wer)
  return p.length > 0 && !p.some(lebt)
}

/** Holt die Sperre oder nennt, wer sie hält. Der Ordner erscheint in einem Schritt samt Inhalt, nie leer. */
export function hole(ort, paket) {
  fs.mkdirSync(path.dirname(ort), { recursive: true })
  const wer = lies(ort)
  if (verwaist(wer)) {
    // Umbenennen gelingt nur einem. War inzwischen ein anderer schneller, liegt dort seine neue Sperre: zurücklegen.
    const weg = `${ort}.verwaist-${process.pid}`
    try {
      fs.renameSync(ort, weg)
      if (lies(weg) === wer) fs.rmSync(weg, { recursive: true })
      else fs.renameSync(weg, ort)
      console.error(`[sperre] Verwaiste Sperre übernommen, ihr Lauf ist beendet:\n${wer.trim()}`)
    } catch (e) { if (!['ENOENT', 'EPERM', 'EACCES', 'EEXIST', 'ENOTEMPTY'].includes(e.code)) throw e }
  }
  const neu = `${ort}.neu-${process.pid}`
  const eigen = { ort, kopf: `Paket: ${paket}\nSeit: ${new Date().toLocaleString('sv-SE')}\n`, inhalt: '' }
  fs.rmSync(neu, { recursive: true, force: true })
  fs.mkdirSync(neu)
  try {
    schreibe({ ...eigen, ort: neu }, [process.pid])
    // Unter Linux ersetzt rename einen leeren Ordner; eine von Hand angelegte Sperre ist kurz leer.
    if (fs.existsSync(ort)) return { sperre: null, wer: lies(ort) }
    fs.renameSync(neu, ort)
    eigen.inhalt = lies(ort)
    return { sperre: eigen, wer: '' }
  } catch (e) {
    if (!['EPERM', 'EACCES', 'EEXIST', 'ENOTEMPTY'].includes(e.code)) throw e
    return { sperre: null, wer: lies(ort) }
  } finally {
    fs.rmSync(neu, { recursive: true, force: true })
  }
}

function schreibe(sperre, pids) {
  sperre.inhalt = `${sperre.kopf}Prozesse (sperre.mjs): ${pids.join(' ')}\n`
  fs.writeFileSync(path.join(sperre.ort, 'wer'), sperre.inhalt)
}

/** Nur die eigene: Steht etwas anderes darin, gehört sie inzwischen jemand anderem. */
export function gibFrei(sperre) {
  if (lies(sperre.ort) === sperre.inhalt) fs.rmSync(sperre.ort, { recursive: true })
  else console.error('[sperre] Die Sperre gehört nicht mehr diesem Lauf und bleibt liegen.')
}

/** npm und npx sind unter Windows Skripte; über node gestartet kommen Argumente mit Leerzeichen und | unverändert an. */
function aufruf([befehl, ...args]) {
  const cli = path.join(path.dirname(process.execPath), 'node_modules', 'npm', 'bin', `${befehl}-cli.js`)
  return process.platform === 'win32' && /^np[mx]$/.test(befehl) ? [process.execPath, [cli, ...args]] : [befehl, args]
}

/** Prozess und alle Nachfahren aus der Liste von `ps -A -o pid=,ppid=`, Kinder zuerst. */
export function nachfahren(pid, liste) {
  const paare = liste.split('\n').map((z) => z.trim().split(/\s+/).map(Number)).filter((z) => z.length === 2)
  const ab = (p) => [...paare.filter(([k, v]) => v === p && k !== p).flatMap(([k]) => ab(k)), p]
  return ab(pid)
}

/** Ohne die Enkel (dotnet, Browser, Testhost) liefe der Test nach dem Freigeben weiter und stieße mit dem nächsten zusammen. */
function beendeBaum(pid) {
  if (process.platform === 'win32') { spawnSync('taskkill', ['/T', '/F', '/PID', String(pid)]); return }
  for (const p of nachfahren(pid, spawnSync('ps', ['-A', '-o', 'pid=,ppid='], { encoding: 'utf8' }).stdout ?? '')) {
    try { process.kill(p, 'SIGTERM') } catch { /* schon beendet */ }
  }
}

function lauf(sperre, befehl) {
  return new Promise((fertig) => {
    const [programm, args] = aufruf(befehl)
    const kind = spawn(programm, args, { stdio: 'inherit', env: { MSBUILDDISABLENODEREUSE: '1', ...process.env } })
    kind.on('error', (e) => { console.error(`[sperre] ${befehl[0]} nicht gestartet: ${e.message}`); fertig(127) })
    kind.on('close', (code) => fertig(code ?? 1))
    if (kind.pid) schreibe(sperre, [process.pid, kind.pid])
    // Strg+C erreicht auch den Lauf; er räumt selbst auf. Beim zweiten Mal und bei anderen Signalen endet er samt Kindern.
    let strg = 0
    const beende = () => beendeBaum(kind.pid)
    process.on('SIGINT', () => { if (++strg > 1) beende() })
    for (const s of ['SIGTERM', 'SIGHUP', 'SIGBREAK']) process.on(s, beende)
  })
}

async function main([paket, ...befehl]) {
  if (!paket?.trim() || !befehl[0]?.trim()) { console.error('Aufruf: node tools-dotnet/sperre.mjs <paket> <befehl> [argumente …]'); return 2 }
  const ort = process.env.TW_SPERRE_ORT || sperrort()
  const ende = Date.now() + (Number(process.env.TW_SPERRE_WARTEN) || 0) * 1000
  let versuch = hole(ort, paket)
  if (!versuch.sperre && Date.now() < ende) {
    const hinweis = prozesse(versuch.wer).length ? '' : '\nNicht von sperre.mjs angelegt: wird nie übernommen. Ist ihr Lauf beendet, muss sie weg, wer sie angelegt hat.'
    console.error(`[sperre] Belegt, warte:\n${versuch.wer.trim() || 'ohne Angabe'}${hinweis}`)
  }
  while (!versuch.sperre && Date.now() < ende) { await warte(TAKT_MS); versuch = hole(ort, paket) }
  if (!versuch.sperre) { console.error(`[sperre] Belegt (${ort}), nichts gestartet:\n${versuch.wer.trim() || 'ohne Angabe'}`); return BELEGT }
  try { return await lauf(versuch.sperre, befehl) } finally { gibFrei(versuch.sperre) }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) process.exitCode = await main(process.argv.slice(2))

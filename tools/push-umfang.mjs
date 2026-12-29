// Was der Hook .githooks/pre-push prüft. Er reicht die Zeilen von git durch: <lokaler Ref> <Commit> <Ref am Ziel> <Commit am Ziel>.
//   bauen     nur Zweige unter pruefung/: Dort prüft der Workflow „Prüfung“ gleich danach alles.
//             Ebenso jedes Ziel, wenn genau dieser Commit im Workflow „Prüfung“ schon grün ist und der Workflow den Windows-Teil verlangt.
//   betrieb   wie eben, aber src/Betrieb ist seit dem letzten Release geändert: dazu die Tests mit PostgreSQL 18 unter Windows, die der Läufer nicht hat.
//   windows   grün, aber der Workflow dieses Commits verlangt den Windows-Teil nicht: dazu die Testprojekte, die Windows brauchen.
//   voll      alles andere, auch jeder Zweifel (nichts lesbar, gemischte Ziele, geänderter Arbeitsordner, kein Netz).
// Die erste Zeile der Ausgabe ist das Wort, die zweite der Grund.
import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { pruefe, stand } from './nachweis.mjs'

const commitVon = (name) => {
  const r = spawnSync('git', ['rev-parse', '--verify', '--quiet', `${name}^{commit}`], { encoding: 'utf8' })
  return r.status === 0 ? r.stdout.trim() : null
}

/** „Prüfung vollständig“ ist nur mit dem Windows-Teil grün. */
export const verlangtWindows = (workflow) => {
  const ende = workflow.split(/^ {2}vollstaendig:/m)[1] ?? ''
  return /^ {4}needs: \[[^\]]*\bwindows\b[^\]]*\]/m.test(ende) && /^ {2}windows:/m.test(workflow)
}

/** Geändert seit dem Release vor diesem Commit; ohne lesbaren Vergleich gilt es als geändert. */
const betriebGeaendert = () => {
  const git = (...a) => spawnSync('git', a, { encoding: 'utf8' })
  const tag = git('describe', '--tags', '--abbrev=0', '--match', 'v*', 'HEAD^')
  return tag.status !== 0 || git('diff', '--quiet', tag.stdout.trim(), 'HEAD', '--', 'src/Betrieb').status !== 0
}

const auskunft = {
  commit: commitVon,
  jetzt: stand,
  nachweis: (s) => pruefe('github', s),
  windows: () => verlangtWindows(fs.readFileSync(path.join(import.meta.dirname, '../.github/workflows/pruefung.yml'), 'utf8').replaceAll('\r\n', '\n')),
  betrieb: betriebGeaendert,
}

export function umfang(eingabe, dazu = {}) {
  const { commit, jetzt, nachweis, windows, betrieb } = { ...auskunft, ...dazu }
  const zeilen = eingabe.split('\n').map((z) => z.trim()).filter(Boolean).map((z) => z.split(/\s+/))
  if (!zeilen.length || zeilen.some((z) => z.length !== 4 || !/^[0-9a-f]{40,64}$/.test(z[1]))) return ['voll', 'Ziel des Pushs nicht lesbar']
  if (zeilen.every((z) => /^refs\/heads\/pruefung\/./.test(z[2]))) return ['bauen', 'nur Prüfzweige, die Tests laufen auf GitHub']
  try {
    const s = jetzt()
    // Ein Tag mit Beschreibung hat eine eigene Kennung, deshalb zählt der Commit dahinter. Gelöschte Refs haben keinen.
    if (zeilen.some((z) => commit(z[1]) !== s.commit)) return ['voll', 'gepusht wird nicht nur der ausgecheckte Commit']
    const grund = nachweis(s)
    if (!windows()) return ['windows', grund]
    return betrieb() ? ['betrieb', `${grund}; src/Betrieb ist seit dem letzten Release geändert`] : ['bauen', grund]
  } catch (e) {
    return ['voll', e.message]
  }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  console.log(umfang(fs.readFileSync(0, 'utf8')).join('\n'))
}

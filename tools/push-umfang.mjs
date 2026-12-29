// Was der Hook .githooks/pre-push prüft. Er reicht die Zeilen von git durch: <lokaler Ref> <Commit> <Ref am Ziel> <Commit am Ziel>.
//   bauen     nur Zweige unter pruefung/: Dort prüft der Workflow „Prüfung“ gleich danach alles.
//   windows   genau dieser Commit ist im Workflow „Prüfung“ schon grün: bauen und nur die Testprojekte, die Windows brauchen.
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

export function umfang(eingabe, { commit = commitVon, jetzt = stand, nachweis = (s) => pruefe('github', s) } = {}) {
  const zeilen = eingabe.split('\n').map((z) => z.trim()).filter(Boolean).map((z) => z.split(/\s+/))
  if (!zeilen.length || zeilen.some((z) => z.length !== 4 || !/^[0-9a-f]{40,64}$/.test(z[1]))) return ['voll', 'Ziel des Pushs nicht lesbar']
  if (zeilen.every((z) => /^refs\/heads\/pruefung\/./.test(z[2]))) return ['bauen', 'nur Prüfzweige, die Tests laufen auf GitHub']
  try {
    const s = jetzt()
    // Ein Tag mit Beschreibung hat eine eigene Kennung, deshalb zählt der Commit dahinter. Gelöschte Refs haben keinen.
    if (zeilen.some((z) => commit(z[1]) !== s.commit)) return ['voll', 'gepusht wird nicht nur der ausgecheckte Commit']
    return ['windows', nachweis(s)]
  } catch (e) {
    return ['voll', e.message]
  }
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  console.log(umfang(fs.readFileSync(0, 'utf8')).join('\n'))
}

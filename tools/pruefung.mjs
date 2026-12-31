// Aufteilung und Zählung der Prüfung auf GitHub (.github/workflows/pruefung.yml). Die Teile laufen auf verschiedenen Rechnern; damit dabei kein Test
// herausfällt, legt jeder Teil neben sein Ergebnis die Liste aller Tests, und „zaehlen“ vergleicht beides.
//   node tools/pruefung.mjs dotnet <teil> <teile> <ordner>      alle Testprojekte ohne Datenbank, nacheinander
//   node tools/pruefung.mjs datenbank <teil> <teile> <ordner>   Datenbanktests, nach Klassen geteilt
//   node tools/pruefung.mjs windows 1 1 <ordner>                die Testprojekte aus WINDOWS noch einmal, auf einem Windows-Läufer
//   node tools/pruefung.mjs e2e <teil> <teile> <ordner>         Playwright samt axe
//   node tools/pruefung.mjs bilder <teil> <teile> <ordner>      Bildvergleich mit dem Browser im Container (tools/bilder.mjs)
//   node tools/pruefung.mjs bilder-erzeugen <teil> <teile> <ordner>   dasselbe, schreibt die Bilder nach <ordner>/bilder statt zu vergleichen
//   node tools/pruefung.mjs zaehlen <ordner>                    alle Ergebnisse zusammen: fehlende, doppelte, rote, übersprungene Tests
//   node tools/pruefung.mjs macos <ordner>                      ein Teil unter macOS (mac.yml): übersprungen haben darf sich nur, was Windows oder Linux braucht
//   node tools/pruefung.mjs teile                               Endwert 1, wenn ein Auftrag nicht grün ist (TEILE: „needs“ des Workflows)
import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { projekte } from '../tools-dotnet/testen.mjs'
import { KONFIGURATION, mitBrowser, umgestellt } from './bilder.mjs'

const wurzel = path.dirname(path.dirname(fileURLToPath(import.meta.url)))
const DATENBANK = 'TwErp.Datenbank.Tests'

/** Sekunden, soweit sie auffallen; alles andere zählt 10. Nur für gleich lange Teile – ein neues Projekt läuft auch ohne Eintrag mit. */
const PROJEKTDAUER = { 'TwErp.Material.Tests': 120, 'TwErp.Kalkulation.Tests': 80, 'TwErp.Host.Tests': 60 }

/** Diese Projekte prüfen auch das Betriebssystem und laufen auf beiden. Überspringen darf sich darin ein Test nur, wenn er auf dem anderen System grün war. */
export const WINDOWS = ['TwErp.Betrieb.Tests', 'TwErp.Dms.Tests']

/**
 * Gemessene Sekunden je E2E-Datei und Datenbankklasse, nur für gleich lange Teile. Die Zusammenfassung jeder Prüfung druckt sie neu („Dauern“); übernommen
 * werden sie von Hand, wenn die Teile auseinanderlaufen. Ohne Eintrag wird nach der Zahl der Tests geschätzt.
 */
const DAUERN = JSON.parse(fs.readFileSync(path.join(wurzel, 'tools', 'pruefdauer.json'), 'utf8'))
/** Eine axe-Ansicht in beiden Farbschemata; ein anderer E2E-Test; ein Datenbanktest; der eigene Host je Datenbankklasse. */
const [AXE, E2E, DBTEST, DBKLASSE] = [5, 3, 1, 5]

/** Verteilt Einträge [name, gewicht] auf gleich schwere Teile; bei gleicher Eingabe überall gleich. */
export function verteile(eintraege, teile) {
  const koerbe = Array.from({ length: teile }, () => ({ summe: 0, namen: [] }))
  for (const [name, gewicht] of [...eintraege].sort((a, b) => b[1] - a[1] || (a[0] < b[0] ? -1 : 1))) {
    const korb = koerbe.reduce((k, x) => (x.summe < k.summe ? x : k))
    korb.summe += gewicht
    korb.namen.push(name)
  }
  return koerbe.map((k) => k.namen)
}

/** „Namensraum.Klasse.Methode“ ohne die Angaben eines Falls. Angaben können vom Tag oder Lauf abhängen, deshalb zählt je Methode die Anzahl. */
export const methode = (test) => test.split('(')[0].trim()
export const klasse = (test) => methode(test).split('.').slice(0, -1).join('.')

/** Ausgabe von `dotnet test --list-tests`: nur die eingerückten Zeilen sind Tests (die Überschrift hängt an der Sprache). */
export const ausListe = (text) => text.split(/\r?\n/).filter((z) => /^ {4}\S/.test(z)).map((z) => z.trim())

const zeichen = { lt: '<', gt: '>', quot: '"', apos: "'", amp: '&' }
/** Name und Ergebnis aus einer TRX-Datei. */
export function ausTrx(xml) {
  return [...xml.matchAll(/<UnitTestResult\b[^>]*>/g)].map(([kopf]) => ({
    name: /\btestName="([^"]*)"/.exec(kopf)[1].replace(/&(lt|gt|quot|apos|amp);/g, (_, z) => zeichen[z]),
    ergebnis: /\boutcome="([^"]*)"/.exec(kopf)?.[1] ?? 'unbekannt',
    sekunden: (/\bduration="(\d+):(\d+):([\d.]+)"/.exec(kopf) ?? []).slice(1).reduce((s, x) => s * 60 + Number(x), 0),
  }))
}

/** Tests aus dem JSON-Bericht von Playwright, auch aus `--list`. */
export function ausPlaywright(bericht) {
  const tests = []
  const suite = (s, titel) => {
    for (const kind of s.suites ?? []) suite(kind, kind.title === kind.file ? titel : [...titel, kind.title])
    for (const spec of s.specs ?? []) for (const t of spec.tests) tests.push({ id: `${t.projectName}/${spec.id}`, datei: spec.file, zeile: [`[${t.projectName}]`, spec.file, ...titel, spec.title].join(' › '), ergebnis: t.status, sekunden: (t.results ?? []).reduce((s, r) => s + r.duration / 1000, 0), schemata: (t.annotations ?? []).filter((a) => a.type === 'axe').map((a) => a.description) })
  }
  suite(bericht, [])
  return tests
}

/** Dateien bleiben ganz (ihre Tests können aufeinander aufbauen); nur axe, ein Drittel der Zeit, wird je Ansicht geteilt. */
export function teileE2e(tests, teile, dauern = DAUERN.e2e) {
  const einheit = (t) => (t.datei === 'a11y.spec.ts' ? t.id : t.datei)
  const gewichte = new Map()
  for (const t of tests) gewichte.set(einheit(t), dauern[t.datei] ?? (gewichte.get(einheit(t)) ?? 0) + (t.datei === 'a11y.spec.ts' ? AXE : E2E))
  return verteile(gewichte, teile).map((namen) => { const n = new Set(namen); return tests.filter((t) => n.has(einheit(t))) })
}

const zaehle = (namen) => { const m = new Map(); for (const n of namen) m.set(n, (m.get(n) ?? 0) + 1); return m }

/** Methoden, von denen jeder Fall grün war. */
const grueneMethoden = (ergebnisse) => {
  const gruen = new Map()
  for (const e of ergebnisse) gruen.set(methode(e.name), (gruen.get(methode(e.name)) ?? true) && e.ergebnis === 'Passed')
  return new Set([...gruen].filter(([, g]) => g).map(([m]) => m))
}

/** Vergleicht die Liste eines Testprojekts mit seinen Ergebnissen; liefert Fehler und Zahlen. `anderswo`: Ergebnisse desselben Projekts auf dem anderen System. */
export function vergleicheDotnet(projekt, liste, ergebnisse, anderswo = []) {
  const fehler = []
  const soll = zaehle(liste.map(methode))
  const ist = zaehle(ergebnisse.map((e) => methode(e.name)))
  if (!liste.length) fehler.push(`${projekt}: leere Testliste`)
  for (const [m, n] of soll) {
    const i = ist.get(m) ?? 0
    // Fälle, die sich nicht aufzählen lassen, stehen in der Liste als eine Zeile ohne Angaben.
    const offen = n === 1 && liste.includes(m)
    if (i === 0) fehler.push(`${m}: nicht gelaufen`)
    else if (offen ? i < n : i !== n) fehler.push(`${m}: ${i} Ergebnisse statt ${n}`)
  }
  for (const m of ist.keys()) if (!soll.has(m)) fehler.push(`${m}: gelaufen, steht aber nicht in der Liste`)
  const dort = grueneMethoden(anderswo)
  const nurDort = []
  let gruen = 0
  for (const e of ergebnisse) {
    if (e.ergebnis === 'Passed') gruen++
    else if (e.ergebnis === 'NotExecuted' && dort.has(methode(e.name))) nurDort.push(e.name)
    else fehler.push(`${e.name}: ${e.ergebnis === 'NotExecuted' ? 'übersprungen und nirgends sonst gelaufen' : e.ergebnis}`)
  }
  return { fehler, gruen, nurDort }
}

/** Jeder Browsertest genau einmal und grün; im zweiten Versuch grün zählt und wird genannt. */
export function vergleicheE2e(liste, ergebnisse) {
  const fehler = []
  const ist = zaehle(ergebnisse.map((t) => t.id))
  const soll = new Set(liste.map((t) => t.id))
  if (!liste.length) fehler.push('E2E: leere Testliste')
  for (const t of liste) if (ist.get(t.id) !== 1) fehler.push(`${t.zeile}: ${ist.has(t.id) ? `${ist.get(t.id)}-mal gelaufen` : 'nicht gelaufen'}`)
  for (const t of ergebnisse) {
    if (!soll.has(t.id)) fehler.push(`${t.zeile}: gelaufen, steht aber nicht in der Liste`)
    // Eine Ansicht, zwei Farbschemata: Jedes hinterlässt seinen Vermerk, sonst fiele eines unbemerkt weg.
    if (/ › axe · .* · Hell und Dunkel$/.test(t.zeile) && !['light', 'dark'].every((s) => t.schemata?.includes(s))) fehler.push(`${t.zeile}: nur geprüft in: ${t.schemata?.join(', ') || 'keinem Farbschema'}`)
    if (t.ergebnis !== 'expected' && t.ergebnis !== 'flaky') fehler.push(`${t.zeile}: ${t.ergebnis === 'skipped' ? 'übersprungen' : 'rot'}`)
  }
  return { fehler, gruen: ergebnisse.filter((t) => t.ergebnis === 'expected').length, wackler: ergebnisse.filter((t) => t.ergebnis === 'flaky').map((t) => t.zeile) }
}

/** Sekunden je Schlüssel, längste zuerst, für pruefdauer.json. */
const summiere = (eintraege) => {
  const m = new Map()
  for (const [k, s] of eintraege) m.set(k, (m.get(k) ?? 0) + s)
  return Object.fromEntries([...m].map(([k, s]) => [k, Math.round(s)]).sort((a, b) => b[1] - a[1]))
}
/** Gemessene Dauern aller Teile, in der Form von pruefdauer.json. */
export function dauern(ordner) {
  const alle = dateien(ordner), name = (d) => path.basename(d)
  return {
    e2e: summiere(alle.filter((d) => /^e2e-\d+\.json$/.test(name(d))).flatMap((d) => ausPlaywright(JSON.parse(lies(d)))).filter((t) => t.datei !== 'a11y.spec.ts').map((t) => [t.datei, t.sekunden])),
    datenbank: summiere(alle.filter((d) => name(d).startsWith(DATENBANK) && d.endsWith('.trx')).flatMap((d) => ausTrx(lies(d))).map((t) => [klasse(t.name).split('.').at(-1), t.sekunden])),
  }
}

const dateien = (ordner) => fs.readdirSync(ordner, { recursive: true }).map(String).map((d) => path.join(ordner, d)).filter((d) => fs.statSync(d).isFile())
const lies = (d) => fs.readFileSync(d, 'utf8').replace(/^\uFEFF/, '')

/** Zählt alle Teile zusammen. `namen`: alle Testprojekte des Repositorys. `mitBildern`: Es gibt Vorlagen, mit denen auf GitHub verglichen wird. */
export function zaehlen(ordner, namen, mitBildern = umgestellt()) {
  const alle = dateien(ordner)
  const fehler = [], zeilen = [], hinweise = [], wackler = []
  /** Jeder Teil hat die Liste selbst erstellt; weichen sie ab, haben die Teile Verschiedenes geteilt. */
  const liste = (muster, was) => {
    const d = alle.filter((x) => path.basename(x) === muster).map(lies)
    if (!d.length) { fehler.push(`${was}: keine Testliste, kein Teil ist gelaufen`); return null }
    return d
  }
  for (const projekt of namen) {
    const listen = liste(`liste-${projekt}.txt`, projekt)
    if (!listen) continue
    const jeMethode = listen.map((l) => JSON.stringify([...zaehle(ausListe(l).map(methode))].sort()))
    if (new Set(jeMethode).size > 1) fehler.push(`${projekt}: Die Teile haben verschiedene Testlisten`)
    const trx = (vorsatz) => alle.filter((d) => path.basename(d).startsWith(`${vorsatz}${projekt}-`) && d.endsWith('.trx')).flatMap((d) => ausTrx(lies(d)))
    const [linux, windows] = [trx(''), trx('windows-')]
    const v = vergleicheDotnet(projekt, ausListe(listen[0]), linux, windows)
    fehler.push(...v.fehler)
    zeilen.push(`${projekt}: ${v.gruen} grün`)
    if (!WINDOWS.includes(projekt)) continue
    const listeWindows = liste(`liste-windows-${projekt}.txt`, `${projekt} unter Windows`)
    if (!listeWindows) continue
    const w = vergleicheDotnet(projekt, ausListe(listeWindows[0]), windows, linux)
    fehler.push(...w.fehler.map((f) => `Windows: ${f}`))
    zeilen.push(`${projekt} unter Windows: ${w.gruen} grün`)
    // Kein Fehler, aber zu nennen: Fehlt einem System etwas, prüft nur noch das andere.
    for (const [system, nur] of [['Windows', v.nurDort], ['Linux', w.nurDort]]) for (const [k, n] of zaehle(nur.map(klasse))) hinweise.push(`Nur unter ${system} gelaufen: ${k}, ${n} Tests`)
  }
  if (!mitBildern) hinweise.push('ACHTUNG: Der Bildvergleich ist NICHT gelaufen, es gibt noch keine Vorlagen aus dem Container. Bilder vergleicht nur `npm run test:visual` unter Windows.')
  for (const [art, was] of [['e2e', 'E2E samt axe'], ...(mitBildern ? [['bilder', 'Bildvergleich']] : [])]) {
    const listen = liste(`liste-${art}.json`, was)
    if (!listen) continue
    const tests = listen.map((l) => ausPlaywright(JSON.parse(l)))
    if (new Set(tests.map((t) => JSON.stringify(t.map((x) => x.id).sort()))).size > 1) fehler.push(`${was}: Die Teile haben verschiedene Testlisten`)
    const v = vergleicheE2e(tests[0], alle.filter((d) => new RegExp(`^${art}-\\d+\\.json$`).test(path.basename(d))).flatMap((d) => ausPlaywright(JSON.parse(lies(d)))))
    fehler.push(...v.fehler)
    zeilen.push(`${was}: ${v.gruen + v.wackler.length} grün${v.wackler.length ? `, davon ${v.wackler.length} erst im zweiten Versuch` : ''}`)
    wackler.push(...v.wackler)
    const axe = tests[0].filter((t) => t.datei === 'a11y.spec.ts')
    if (axe.length) zeilen.push(`darin axe: ${axe.length} Ansichten, jede hell und dunkel, ${axe.filter((t) => t.zeile.endsWith('Hell und Dunkel')).length} davon in einem Test`)
  }
  return { fehler, zeilen, hinweise, wackler }
}

/** Tests, die sich unter macOS übersprungen haben, ohne dass ihr Grund Windows oder Linux ist; das prüfen dort die eigenen Läufer der „Prüfung“. Gelaufen und rot meldet der Lauf selbst. */
export function uebersprungenMacos(ordner) {
  const alle = dateien(ordner)
  const dotnet = alle.filter((d) => d.endsWith('.trx')).flatMap((d) => lies(d).split(/(?=<UnitTestResult\b)/).slice(1))
    .filter((t) => /^<UnitTestResult\b[^>]*outcome="NotExecuted"/.test(t) && !/nur unter (Windows|Linux)/.test(t)).map((t) => /\btestName="([^"]*)"/.exec(t)[1])
  const e2e = alle.filter((d) => /^e2e-\d+\.json$/.test(path.basename(d))).flatMap((d) => ausPlaywright(JSON.parse(lies(d)))).filter((t) => t.ergebnis === 'skipped').map((t) => t.zeile)
  if (!alle.some((d) => /\.trx$|e2e-\d+\.json$/.test(d))) throw new Error('Kein Ergebnis, nichts gelaufen.')
  return [...dotnet, ...e2e]
}

/** Das Auffällige zuerst: Fehler, dann Wackler, dann Zahlen. */
export function zusammenfassung({ fehler, zeilen, hinweise, wackler }) {
  const block = (titel, liste) => (liste.length ? `## ${titel}\n\n${liste.map((z) => `- ${z}`).join('\n')}\n\n` : '')
  return (fehler.length ? block(`${fehler.length} Fehler`, fehler) : '')
    + block(`Erst im Neuversuch grün: ${wackler.length} (Ursache suchen, Spuren liegen als „spuren-…“ am Lauf)`, wackler)
    + block(fehler.length ? 'Gezählt' : 'Jeder Test ist gelaufen, je System genau einmal', [...zeilen, ...hinweise])
}

/** Aufträge, die nicht grün sind. Übersprungen sein darf nur der Bildvergleich, und nur, solange es keine Vorlagen aus dem Container gibt. */
export const nichtGruen = (teile) => Object.entries(teile)
  .filter(([name, t]) => t.result !== 'success' && !(name === 'bilder' && t.result === 'skipped' && teile.vorlagen?.result === 'success' && teile.vorlagen.outputs.ja === 'false'))
  .map(([name, t]) => `${name}: ${t.result}`)

function starte(befehl, args, env = {}) {
  const r = spawnSync(befehl, args, { cwd: wurzel, stdio: 'inherit', env: { ...process.env, ...env } })
  if (r.error) throw r.error
  return r.status ?? 1
}
const hole = (befehl, args) => {
  const r = spawnSync(befehl, args, { cwd: wurzel, encoding: 'utf8', maxBuffer: 1e8 })
  if (r.status !== 0) throw new Error(`${befehl} ${args.join(' ')}: ${r.error ?? `${r.stdout}\n${r.stderr}`}`)
  return r.stdout
}
const playwright = ['node_modules/@playwright/test/cli.js', 'test']

/** Unter verstellter Uhr (tools/uhr.mjs) ist alles vorab gebaut, und getestet wird die fertige Bibliothek: ohne MSBuild. */
const OHNE_MSBUILD = !!process.env.TW_OHNE_MSBUILD
export function testaufruf(name, datei, ohne = OHNE_MSBUILD) {
  if (!ohne) return ['test', datei, '-c', 'Release', '--no-build', '--nologo']
  const einstellungen = path.join(path.dirname(datei), 'datenbank.runsettings')
  return ['test', path.join(path.dirname(datei), 'bin', 'Release', 'net10.0', `${name}.dll`), '--nologo', ...(name === DATENBANK ? ['--settings', einstellungen] : [])]
}

/** Testet ein gebautes Projekt (Release) und legt Liste und Ergebnis ab; `vorsatz` trennt die Dateien des Windows-Läufers. */
function testeProjekt(name, datei, ordner, teil, auswahl, vorsatz = '') {
  const text = hole('dotnet', [...testaufruf(name, datei), '--list-tests'])
  fs.writeFileSync(path.join(ordner, `liste-${vorsatz}${name}.txt`), text)
  const filter = auswahl?.(ausListe(text)) ?? []
  return starte('dotnet', [...testaufruf(name, datei), ...filter, '--logger', `trx;LogFileName=${path.join(ordner, `${vorsatz}${name}-${teil}.trx`)}`])
}

/** Klassen gleich langer Teile; sie bleiben ganz. */
export const klassenteile = (tests, teile, dauern = DAUERN.datenbank) => verteile([...zaehle(tests.map(klasse))].map(([k, n]) => [k, dauern[k.split('.').at(-1)] ?? DBKLASSE + n * DBTEST]), teile)

function lauf(art, teil, teile, ordner) {
  if (!Number.isInteger(teil) || !Number.isInteger(teile) || teil < 1 || teil > teile || !ordner) throw new Error('Aufruf: node tools/pruefung.mjs dotnet|windows|datenbank|e2e|bilder|bilder-erzeugen <teil> <teile> <ordner>')
  fs.mkdirSync(ordner, { recursive: true })
  if (art === 'dotnet' || art === 'windows') {
    const alle = projekte()
    const meine = art === 'windows' ? WINDOWS : verteile([...alle.keys()].filter((n) => n !== DATENBANK).map((n) => [n, PROJEKTDAUER[n] ?? 10]), teile)[teil - 1]
    // Alle bauen, dann nacheinander testen: Laufzeitvergleiche vertragen keine Nachbarn, und ein rotes Projekt verdeckt die übrigen nicht.
    if (!OHNE_MSBUILD) for (const n of meine) if (starte('dotnet', ['build', alle.get(n), '-c', 'Release', '--nologo', '-v', 'q']) !== 0) return 1
    return Math.max(0, ...meine.map((n) => testeProjekt(n, alle.get(n), ordner, teil, undefined, art === 'windows' ? 'windows-' : '')))
  }
  if (art === 'datenbank') {
    return testeProjekt(DATENBANK, projekte().get(DATENBANK), ordner, teil, (tests) => ['--filter', klassenteile(tests, teile)[teil - 1].map((k) => `FullyQualifiedName~${k}.`).join('|')])
  }
  const mitBild = art === 'bilder' || art === 'bilder-erzeugen'
  if (art !== 'e2e' && !mitBild) throw new Error(`Unbekannter Teil „${art}“.`)
  const name = mitBild ? 'bilder' : 'e2e'
  const aufruf = [...playwright, ...(mitBild ? ['-c', KONFIGURATION] : [])]
  const text = hole(process.execPath, [...aufruf, '--list', '--reporter=json'])
  fs.writeFileSync(path.join(ordner, `liste-${name}.json`), text)
  const meine = path.join(ordner, `auswahl-${teil}.txt`)
  fs.writeFileSync(meine, teileE2e(ausPlaywright(JSON.parse(text)), teile)[teil - 1].map((t) => `${t.zeile}\n`).join(''))
  const tests = (env) => starte(process.execPath, [...aufruf, '--test-list', meine, '--reporter=list,json', ...(art === 'bilder-erzeugen' ? ['--update-snapshots=all'] : [])], { PLAYWRIGHT_JSON_OUTPUT_NAME: path.join(ordner, `${name}-${teil}.json`), ...env })
  if (!mitBild) return tests({})
  return mitBrowser((env) => tests({ ...env, ...(art === 'bilder-erzeugen' ? { TW_BILDER_ORDNER: path.join(ordner, 'bilder') } : {}) }))
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const [art, ...rest] = process.argv.slice(2)
  try {
    if (art === 'zaehlen') {
      const ergebnis = zaehlen(path.resolve(rest[0] ?? ''), [...projekte().keys()])
      const { fehler, wackler } = ergebnis
      // Als Anmerkung steht es auch auf der Übersicht des Laufs, nicht nur im Protokoll.
      if (process.env.GITHUB_ACTIONS) for (const w of wackler) console.log(`::warning title=Erst im Neuversuch grün::${w}`)
      console.log(zusammenfassung(ergebnis))
      console.log(`Dauern in Sekunden (tools/pruefdauer.json): ${JSON.stringify(dauern(path.resolve(rest[0] ?? '')))}`)
      if (process.env.GITHUB_STEP_SUMMARY) fs.appendFileSync(process.env.GITHUB_STEP_SUMMARY, zusammenfassung(ergebnis))
      process.exitCode = fehler.length ? 1 : 0
    } else if (art === 'macos') {
      const offen = uebersprungenMacos(path.resolve(rest[0] ?? ''))
      console.log(offen.length ? `Übersprungen, ohne dass es an Windows oder Linux liegt:\n${offen.join('\n')}` : 'Übersprungen hat sich nur, was Windows oder Linux braucht.')
      process.exitCode = offen.length ? 1 : 0
    } else if (art === 'teile') {
      const rot = nichtGruen(JSON.parse(process.env.TEILE))
      console.log(rot.length ? `Nicht grün: ${rot.join(', ')}` : 'Alle Teile grün.')
      process.exitCode = rot.length ? 1 : 0
    } else process.exitCode = lauf(art, Number(rest[0]), Number(rest[1]), rest[2] && path.resolve(rest[2]))
  } catch (e) {
    console.error(e.message)
    process.exitCode = 2
  }
}

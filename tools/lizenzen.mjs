// THIRD-PARTY-NOTICES.txt: Lizenz- und Urheberhinweise zu allem, was das Paket von Dritten binär ausliefert.
//   npm run lizenzen                                   veröffentlicht beide Pakete nach artifacts/lizenzprobe und schreibt die Datei neu
//   node tools/lizenzen.mjs holen                      lädt die Texte aus tools/lizenzquellen.mjs neu (nur nach einer neuen Fassung dort)
//   node tools/lizenzen.mjs pruefen <Programmordner>   rot, wenn im fertigen Paket etwas ohne Hinweis liegt (freigabe.ps1, release.yml)
// Die Texte kommen aus den Paketen selbst (npm, .NET-Laufzeit) oder aus lizenzen/texte. Von Hand wird an der Datei nichts geändert.
import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { QUELLEN } from './lizenzquellen.mjs'

const wurzel = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const TEXTE = path.join(wurzel, 'lizenzen/texte')
export const DATEI = path.join(wurzel, 'THIRD-PARTY-NOTICES.txt')
const nuget = process.env.NUGET_PACKAGES || path.join(os.homedir(), '.nuget/packages')
const lies = (datei) => fs.readFileSync(datei, 'utf8').replace(/^\uFEFF/, '').replace(/\r\n?/g, '\n').replace(/[ \t]+$/gm, '').trim()

/** Ein ausgeliefertes Paket: Kennung und Fassung, dazu die Bestandteile mit ihren Texten. */
const eintrag = (id, fassung, name, lizenz, texte) => ({ id, fassung, name, lizenz, texte })

// ---------- Was ausgeliefert wird ----------

/** npm-Pakete, deren Dateien die gebaute Oberfläche anfasst: Module, Stile und Schriften. */
export async function npmPakete() {
  const { build } = await import('vite')
  const namen = new Set()
  await build({
    configFile: path.join(wurzel, 'vite.config.ts'), logLevel: 'silent', build: { write: false },
    plugins: [{
      name: 'lizenzen',
      generateBundle(_, buendel) {
        const dateien = [...this.getModuleIds(), ...Object.values(buendel).flatMap((x) => (x.type === 'asset' ? x.originalFileNames : Object.keys(x.modules)))]
        for (const d of dateien) {
          const teile = d.replaceAll('\\', '/').split('node_modules/')
          if (teile.length > 1) namen.add(teile.at(-1).split('/').slice(0, teile.at(-1).startsWith('@') ? 2 : 1).join('/'))
        }
      },
    }],
  })
  // Die Farben und Maße der Themen stehen als fertige Werte in den UI5-Paketen, stammen aber aus diesem.
  if (namen.has('@ui5/webcomponents-theming')) namen.add('@sap-theming/theming-base-content')
  return [...namen].sort().map((name) => ({ id: name, fassung: JSON.parse(lies(path.join(wurzel, 'node_modules', name, 'package.json'))).version }))
}

function npmEintrag({ id, fassung }) {
  const ordner = path.join(wurzel, 'node_modules', id)
  const texte = fs.readdirSync(ordner).filter((d) => /^(licen[sc]e|notice|copying)/i.test(d)).sort().map((d) => lies(path.join(ordner, d)))
  if (texte.length === 0) throw new Error(`${id} ${fassung} bringt keinen Lizenztext mit: Quelle in tools/lizenzquellen.mjs eintragen.`)
  // Datums- und Zahlenformate aus dem Unicode CLDR
  const cldr = path.join(ordner, 'dist/generated/assets/cldr/Unicode-Data-Files-LICENSE.txt')
  if (fs.existsSync(cldr)) texte.push(lies(cldr))
  const { license } = JSON.parse(lies(path.join(ordner, 'package.json')))
  return eintrag(id, fassung, id, fs.existsSync(cldr) ? `${license}, Daten Unicode-3.0` : license, texte)
}

/** Fremde Bibliotheken eines veröffentlichten Programmordners laut seinen Abhängigkeitslisten, samt den Dateien, die sie abdecken. */
export function nugetAusPaket(ordner) {
  const pakete = new Map()
  const dateien = new Set()
  for (const d of fs.readdirSync(ordner).filter((x) => x.endsWith('.deps.json'))) {
    const deps = JSON.parse(lies(path.join(ordner, d)))
    for (const [kennung, { type }] of Object.entries(deps.libraries)) if (type === 'package' || type === 'runtimepack') pakete.set(kennung.replace('runtimepack.', ''), type)
    for (const ziel of Object.values(deps.targets)) for (const p of Object.values(ziel)) for (const datei of [...Object.keys(p.runtime ?? {}), ...Object.keys(p.native ?? {}), ...Object.keys(p.resources ?? {})]) dateien.add(path.posix.basename(datei))
  }
  return { pakete: [...pakete].map(([k, art]) => ({ id: k.split('/')[0], fassung: k.split('/')[1], laufzeit: art === 'runtimepack' })), dateien }
}

const cache = (id, fassung) => path.join(nuget, id.toLowerCase(), fassung)
const texteAus = (ordner) => (fs.existsSync(ordner) ? fs.readdirSync(ordner).filter((d) => /^(license|third-party-notices)\.txt$/i.test(d)).sort().map((d) => lies(path.join(ordner, d))) : [])

function nugetEintraege({ id, fassung }) {
  const quellen = QUELLEN.filter((q) => q.paket === id && (q.fassungPaket ?? q.fassung) === fassung)
  const eigene = texteAus(cache(id, fassung))
  if (quellen.length > 0) return quellen.map((q, i) => eintrag(id, fassung, q.name === id ? id : `${q.name} ${q.fassung}`, q.lizenz, [...Object.keys(q.texte).map((d) => lies(path.join(TEXTE, d))), ...(i === 0 ? eigene : [])]))
  if (eigene.length === 0) throw new Error(`${id} ${fassung} bringt keinen Lizenztext mit: Quelle in tools/lizenzquellen.mjs eintragen.`)
  const lizenz = /<license type="expression">([^<]+)/.exec(lies(path.join(cache(id, fassung), `${id.toLowerCase()}.nuspec`)))?.[1] ?? 'siehe Text'
  return [eintrag(id, fassung, id, lizenz, eigene)]
}

/** Direkt verwiesene Pakete der ausgelieferten Projekte (src/**), ohne reine Bauwerkzeuge; mit den nativen des Leseprozesses. */
export function verwiesenePakete() {
  const zentral = lies(path.join(wurzel, 'Directory.Packages.props'))
  const eigenschaft = (name) => new RegExp(`<${name}>([^<]+)`).exec(zentral)?.[1]
  const fassung = (id) => new RegExp(`Include="${id.replaceAll('.', '\\.')}" Version="([^"]+)"`).exec(zentral)?.[1]
  const pakete = new Map()
  for (const d of fs.globSync('src/**/*.csproj', { cwd: wurzel })) {
    const text = lies(path.join(wurzel, d))
    for (const m of text.matchAll(/<PackageReference Include="([^"]+)"((?:[^>/]|\/(?!>))*)(\/>|>[\s\S]*?<\/PackageReference>)/g)) {
      // GeneratePathProperty: Dateien daraus werden einzeln mitgeliefert, auch wenn das Paket sonst nichts beiträgt.
      // Nur im Entwicklungsbuild unter macOS, den es nicht als Paket gibt (TwErp.Auslesen.csproj); käme davon doch etwas in ein Paket, fände es pruefePaket.
      if (/==\s*'osx-arm64'/.test(m[2])) continue
      if (/PrivateAssets/.test(m[0]) && !/GeneratePathProperty/.test(m[2])) continue
      pakete.set(m[1], fassung(m[1]))
    }
    for (const m of text.matchAll(/<PackageDownload Include="([^"]+)" Version="\[\$\((\w+)\)\]"/g)) pakete.set(m[1], eigenschaft(m[2]))
  }
  return [...pakete].map(([id, f]) => ({ id, fassung: f }))
}

// ---------- Datei schreiben und lesen ----------

const UNVEREINBAR = /\b(?:AGPL|GPL|LGPL|SSPL|BUSL|Elastic|CC-BY-NC)\b/

export function schreibe(eintraege) {
  const strenge = eintraege.filter((e) => UNVEREINBAR.test(e.lizenz.replace(/\([^)]*\)/g, '')))
  if (strenge.length > 0) throw new Error(`Verträgt sich nicht mit der Auslieferung: ${strenge.map((e) => `${e.name} (${e.lizenz})`).join(', ')}`)
  // Gleicher Text nur einmal; je Text steht, wofür er gilt.
  const texte = new Map()
  for (const e of eintraege) for (const t of e.texte) texte.set(t, [...(texte.get(t) ?? []), e.name === e.id ? `${e.id} ${e.fassung}` : e.name])
  const pakete = new Map()
  for (const e of eintraege) pakete.set(`${e.id} ${e.fassung}`, [...(pakete.get(`${e.id} ${e.fassung}`) ?? []), e])
  const strich = '='.repeat(100)
  return `TW-ERP: Lizenz- und Urheberhinweise zu mitgelieferten Programmen, Schriften und Daten Dritter (Third-Party Notices)

Erzeugt mit „npm run lizenzen“; nicht von Hand ändern. Teil 1 nennt jedes ausgelieferte Paket mit Fassung und Lizenz, Teil 2 die Texte im Wortlaut.

Portions of this software are copyright © The FreeType Project (www.freetype.org). All rights reserved.
This software is based in part on the work of the Independent JPEG Group.

Teil 1: Ausgelieferte Pakete

${[...pakete].map(([k, l]) => (l.length === 1 && l[0].name === l[0].id ? `* ${k} | ${l[0].lizenz}` : `* ${k} | enthält:\n${l.map((e) => `    - ${e.name} | ${e.lizenz}`).join('\n')}`)).join('\n')}

Teil 2: Texte
${[...texte].map(([t, fuer]) => `\n${strich}\nGilt für: ${[...new Set(fuer)].join('; ')}\n${strich}\n\n${t}\n`).join('')}`
}

/** Kennung und Fassung aller Pakete aus Teil 1. */
export const verzeichnis = (text) => new Set([...text.split('\nTeil 2: Texte')[0].matchAll(/^\* (\S+ \S+) \|/gm)].map((m) => m[1]))
export const fehlende = (pakete, text) => { const da = verzeichnis(text); return pakete.map((p) => `${p.id} ${p.fassung}`).filter((k) => !da.has(k)) }

/** Eigene und vom SDK erzeugte Dateien. */
const EIGEN = /^(TwErp|twerp-)/
/** Dateien des Ordners „auslesen“ und das Paket, mit dem sie kommen. */
const AUSLESEN = {
  'pdfium.dll': 'bblanchon.PDFium.Win32', 'libpdfium.so': 'bblanchon.PDFium.Linux', 'tesseract.exe': 'NAPS2.Tesseract.Binaries', tesseract: 'NAPS2.Tesseract.Binaries',
  'deu.traineddata': 'TesseractOCR.Languages.German', 'eng.traineddata': 'TesseractOCR.Languages.English', 'LICENSE-Apache-2.0.txt': 'NAPS2.Tesseract.Binaries', 'TESSERACT-AUTOREN.txt': 'NAPS2.Tesseract.Binaries',
}

/** Funde im fertigen Programmordner; leer = alles hat seinen Hinweis. */
export function pruefePaket(ordner) {
  const text = lies(path.join(ordner, 'THIRD-PARTY-NOTICES.txt'))
  const funde = []
  const { pakete, dateien } = nugetAusPaket(ordner)
  for (const p of pakete.filter((x) => fehlende([x], text).length > 0)) {
    // Ein neueres SDK bringt eine neuere Laufzeit mit; solange deren Texte wortgleich hier stehen, stimmt der Hinweis.
    const eigene = p.laufzeit ? texteAus(cache(p.id, p.fassung)) : []
    if (eigene.length === 0 || !eigene.every((t) => text.includes(t))) funde.push(`${p.id} ${p.fassung}`)
  }
  for (const d of fs.readdirSync(ordner)) if (/\.(dll|exe|so|dylib)$/i.test(d) && !EIGEN.test(d) && !dateien.has(d)) funde.push(`${d}: gehört zu keinem bekannten Paket`)
  const da = [...verzeichnis(text)].map((k) => k.split(' ')[0])
  for (const d of fs.readdirSync(path.join(ordner, 'auslesen'))) if (!da.includes(AUSLESEN[d])) funde.push(`auslesen/${d}: ohne Hinweis`)
  return funde
}

// ---------- Befehle ----------

/** Der sichtbare Text einer HTML-Seite von `von` bis `bis`; leer geht nicht durch. */
export function auszug(html, { url, von, bis }) {
  const text = html.replace(/<[^>]*>/g, ' ').replace(/\s+/g, ' ')
  const a = text.indexOf(von)
  const e = text.indexOf(bis, a)
  if (a < 0 || e < 0) throw new Error(`Lizenzvermerk nicht gefunden: ${url}`)
  return text.slice(a, e + bis.length)
}

async function holen() {
  fs.mkdirSync(TEXTE, { recursive: true })
  for (const [datei, quelle] of Object.entries(Object.assign({}, ...QUELLEN.map((q) => q.texte)))) {
    const url = quelle.url ?? quelle
    const r = await fetch(url)
    const roh = await r.text()
    const text = quelle.von ? auszug(roh, quelle) : url.endsWith('format=TEXT') ? Buffer.from(roh, 'base64').toString('utf8') : roh
    if (!r.ok || /<html/i.test(text.slice(0, 500))) throw new Error(`${datei}: ${r.status} ${url}`)
    fs.writeFileSync(path.join(TEXTE, datei), `${text.replace(/\r\n?/g, '\n').replace(/[ \t]+$/gm, '').trim()}\n`)
  }
}

async function erzeugen() {
  const probe = path.join(wurzel, 'artifacts/lizenzprobe')
  fs.rmSync(probe, { recursive: true, force: true })
  const pakete = new Map()
  for (const rid of ['win-x64', 'linux-x64']) {
    for (const projekt of ['Host/TwErp.Host/TwErp.Host', 'Betrieb/TwErp.Betrieb/TwErp.Betrieb']) {
      const r = spawnSync('dotnet', ['publish', `src/${projekt}.csproj`, '-c', 'Release', '-r', rid, '--self-contained', 'true', '-o', path.join(probe, rid), '-p:DebugType=none', '-p:SatelliteResourceLanguages=de', '--nologo', '-v', 'q'], { cwd: wurzel, stdio: 'inherit' })
      if (r.status !== 0) throw new Error(`Veröffentlichen von ${projekt} (${rid}) fehlgeschlagen.`)
    }
    for (const p of nugetAusPaket(path.join(probe, rid)).pakete) pakete.set(`${p.id} ${p.fassung}`, p)
  }
  for (const p of verwiesenePakete()) pakete.set(`${p.id} ${p.fassung}`, p)
  const nachName = (a, b) => (a.id.toLowerCase() < b.id.toLowerCase() ? -1 : 1)
  const eintraege = [...[...pakete.values()].sort(nachName).flatMap(nugetEintraege), ...(await npmPakete()).map(npmEintrag)]
  fs.writeFileSync(DATEI, `${schreibe(eintraege).trimEnd()}\n`)
  console.log(`THIRD-PARTY-NOTICES.txt: ${pakete.size} NuGet-Pakete, ${eintraege.length} Einträge, ${Math.round(fs.statSync(DATEI).size / 1024)} KB`)
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const [befehl = 'erzeugen', ordner] = process.argv.slice(2)
  if (befehl === 'holen') await holen()
  else if (befehl === 'erzeugen') await erzeugen()
  else if (befehl === 'pruefen' && ordner) {
    const funde = pruefePaket(path.resolve(ordner))
    if (funde.length > 0) { console.error(`Ohne Lizenzhinweis (npm run lizenzen):\n  ${funde.join('\n  ')}`); process.exitCode = 1 } else console.log(`Lizenzhinweise vollständig: ${ordner}`)
  } else { console.error('Aufruf: node tools/lizenzen.mjs [holen | erzeugen | pruefen <Programmordner>]'); process.exitCode = 1 }
}

// Bildvergleich mit dem Browser aus einem festen Container: Schriften und Browser sind dann überall dieselben, auf dem Läufer von GitHub wie am
// Arbeitsplatz. Im Container läuft nur der Browser; Host, Datenbank und Tests laufen wie sonst auch. Gebraucht wird ein laufendes Docker.
//   node tools/bilder.mjs vergleichen [Angaben für Playwright]   gegen die Vorlagen *-container.png
//   node tools/bilder.mjs erneuern [Angaben für Playwright]      Vorlagen neu schreiben
//   node tools/bilder.mjs gegenueber <alt> <neu> <ausgabe>       zwei Ordner mit Bildern vergleichen, mit Übersicht zum Ansehen; Endwert 1 bei sichtbaren Unterschieden
//   node tools/bilder.mjs umstellen <Ordner>                     Vorlagen von GitHub nach e2e/visual/__screenshots__ übernehmen; alte Fassungen desselben Bilds gehen weg
//   node tools/bilder.mjs umgestellt                             Zeile „ja=true“, sobald es Vorlagen aus dem Container gibt (für den Workflow „Prüfung“)
import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import { createRequire } from 'node:module'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const wurzel = path.dirname(path.dirname(fileURLToPath(import.meta.url)))
export const VORLAGEN = path.join(wurzel, 'e2e', 'visual', '__screenshots__')
export const KONFIGURATION = 'playwright.visual.config.ts'

/** Mit Prüfsumme: Ein Name kann später auf ein anderes Abbild zeigen. Die Fassung ist die von @playwright/test; beides zusammen ändern und die Vorlagen erneuern. */
export const ABBILD = 'mcr.microsoft.com/playwright:v1.66.1-noble@sha256:6e51ecafc37cbc4a35e851b5610767561f89e7f0de7d2e91032b74a24f854199'

export const umgestellt = (ordner = VORLAGEN) => fs.readdirSync(ordner).some((d) => d.endsWith('-container.png'))

const docker = (...args) => {
  const r = spawnSync('docker', args, { encoding: 'utf8' })
  if (r.status !== 0) throw new Error(`docker ${args[0]}: ${(r.stderr || String(r.error ?? '')).trim()}`)
  return r
}
const ausgabe = (r) => r.stdout.trim()

/** Startet den Browserdienst im Container, ruft `lauf` mit den Umgebungsangaben für Playwright auf und räumt ihn wieder weg. */
export function mitBrowser(lauf) {
  // Das eigene node_modules statt eines Abrufs von npm: dieselbe, festgeschriebene Fassung auf beiden Seiten. Erreichbar nur von diesem Rechner.
  // Vorab geholt, sonst mischte sich der Fortschritt des Ladens in die Ausgaben von „run“.
  docker('pull', '--quiet', ABBILD)
  const kennung = ausgabe(docker('run', '--detach', '--rm', '--init', '--ipc=host', '--publish', '127.0.0.1::3000', '--volume', `${path.join(wurzel, 'node_modules')}:/tests/node_modules:ro`,
    ABBILD, 'node', '/tests/node_modules/playwright/cli.js', 'run-server', '--port', '3000', '--host', '0.0.0.0'))
  // Der Dienst meldet sich je nach Fassung auf der einen oder anderen Ausgabe.
  const protokoll = () => { const r = docker('logs', kennung); return r.stdout + r.stderr }
  try {
    for (let i = 0; !protokoll().includes('Listening on'); i++) {
      if (i > 120) throw new Error(`Der Browserdienst im Container startet nicht: ${protokoll()}`)
      Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 500)
    }
    return lauf({ TW_BILDER_BROWSER: `ws://${ausgabe(docker('port', kennung, '3000')).split('\n')[0]}/` })
  } finally {
    // Ein Fehler beim Wegräumen darf den eigentlichen nicht verdecken; auf dem Läufer endet der Container ohnehin mit ihm.
    try { docker('stop', '--time', '5', kennung) } catch (e) { console.error(e.message) }
  }
}

// Erst beim Gebrauch laden: tools/pruefung.mjs läuft auch auf Läufern ohne npm-Pakete. Es ist derselbe Vergleich, mit dem Playwright prüft.
const paket = createRequire(import.meta.url)
const bild = (datei) => paket('playwright-core/lib/utilsBundle').PNG.sync.read(fs.readFileSync(datei))

/** Unterschied zweier Bilder: gar keiner, Bildpunkte mit irgendeiner Abweichung und die, die auch die Prüfung zählt (threshold der Konfiguration). */
export function unterschied(alt, neu) {
  const [a, b] = [bild(alt), bild(neu)]
  if (a.width !== b.width || a.height !== b.height) return { punkte: Infinity, gezaehlt: Infinity }
  let punkte = 0
  for (let i = 0; i < a.data.length; i += 4) if (a.data.readUInt32LE(i) !== b.data.readUInt32LE(i)) punkte++
  const v = punkte ? paket('playwright-core/lib/coreBundle').utils.getComparator('image/png')(fs.readFileSync(neu), fs.readFileSync(alt), { threshold: 0.2, maxDiffPixels: 0 }) : null
  return { punkte, gezaehlt: v ? Number(/(\d+) pixels/.exec(v.errorMessage)[1]) : 0, bild: v?.diff() }
}

const ohneHerkunft = (d) => d.replace(/-(win32|linux|darwin|container)\.png$/, '')
/** Name ohne Herkunft und Datei; gibt es ein Bild in beiden Fassungen, zählt die aus dem Container. */
const bilder = (ordner) => new Map(fs.readdirSync(ordner).filter((d) => d.endsWith('.png')).sort().reverse().map((d) => [ohneHerkunft(d), path.join(ordner, d)]))
/** Übernimmt einen ganzen Satz aus dem Container. Fehlt darin ein Bild, das es schon gibt, geschieht nichts: Der Vergleich dazu fiele sonst still weg. */
export function umstellen(quelle, ziel = VORLAGEN) {
  const [neu, alt] = [bilder(quelle), bilder(ziel)]
  const fremd = [...neu.values()].filter((d) => !d.endsWith('-container.png'))
  if (!neu.size || fremd.length) throw new Error(`${quelle}: erwartet werden nur Bilder aus dem Container (*-container.png).`)
  const fehlt = [...alt.keys()].filter((n) => !neu.has(n))
  if (fehlt.length) throw new Error(`Nichts geändert, im neuen Satz fehlen: ${fehlt.join(', ')}. Entweder passt der Stand nicht zum Lauf, oder das Bild gibt es nicht mehr; dann zuerst löschen.`)
  for (const d of fs.readdirSync(ziel)) if (d.endsWith('.png')) fs.rmSync(path.join(ziel, d))
  for (const d of neu.values()) fs.copyFileSync(d, path.join(ziel, path.basename(d)))
  return neu.size
}
const html = (s) => s.replace(/[&<>"]/g, (z) => `&#${z.charCodeAt(0)};`)

/** Vergleicht alle Bilder zweier Ordner und legt in `ausgabe` eine Seite ab, die sich ohne Server öffnen lässt. */
export function gegenueber(alt, neu, ausgabe) {
  const [a, b] = [bilder(alt), bilder(neu)]
  const zeilen = [...new Set([...a.keys(), ...b.keys()])].sort().map((name) => ({ name, alt: a.get(name), neu: b.get(name), ...(a.has(name) && b.has(name) ? unterschied(a.get(name), b.get(name)) : { fehlt: true }) }))
  for (const ordner of ['alt', 'neu', 'unterschied']) fs.mkdirSync(path.join(ausgabe, ordner), { recursive: true })
  const teile = zeilen.map((z) => {
    const spalte = (ordner, inhalt) => {
      if (!inhalt) return '<td>–</td>'
      const ziel = `${ordner}/${z.name}.png`
      if (typeof inhalt === 'string') fs.copyFileSync(inhalt, path.join(ausgabe, ziel))
      else fs.writeFileSync(path.join(ausgabe, ziel), inhalt)
      return `<td><a href="${html(ziel)}"><img loading="lazy" src="${html(ziel)}" alt=""></a></td>`
    }
    return `<tr><th colspan="3">${html(z.name)}: ${html(befund(z))}</th></tr><tr>${spalte('alt', z.alt)}${spalte('neu', z.neu)}${spalte('unterschied', z.bild)}</tr>`
  })
  fs.writeFileSync(path.join(ausgabe, 'uebersicht.html'), `<!doctype html><html lang="de"><meta charset="utf-8"><title>Bilder</title><style>body{font:14px sans-serif}table{width:100%;table-layout:fixed}img{width:100%}th{text-align:left;padding-top:16px}</style><table><tr><td>Vorher</td><td>Neu</td><td>Unterschied</td></tr>${teile.join('\n')}</table></html>`)
  return zeilen
}
const befund = (z) => (z.fehlt ? (z.alt ? 'fehlt neu' : 'neu hinzugekommen') : z.punkte === Infinity ? 'andere Größe' : z.punkte ? `${z.punkte} Bildpunkte anders, davon zählen ${z.gezaehlt}` : 'gleich')

const ZEILEN = 10
/** Zahlen und die größten Abweichungen; alle stehen in der Übersicht. */
export function kurzfassung(zeilen) {
  const zahl = (f) => zeilen.filter(f).length
  const anders = zeilen.filter((z) => z.fehlt || z.punkte).sort((a, b) => Number(b.fehlt ?? 0) - Number(a.fehlt ?? 0) || (b.gezaehlt ?? 0) - (a.gezaehlt ?? 0) || (b.punkte ?? 0) - (a.punkte ?? 0))
  return [
    `${zeilen.length} Bilder: ${zeilen.length - anders.length} Bildpunkt für Bildpunkt gleich, ${zahl((z) => !z.fehlt && z.punkte && !z.gezaehlt)} nur unter der Farbschwelle anders, ${zahl((z) => z.gezaehlt)} sichtbar anders, ${zahl((z) => z.fehlt)} nur auf einer Seite.`,
    ...anders.slice(0, ZEILEN).map((z) => `${z.name}: ${befund(z)}`),
    ...(anders.length > ZEILEN ? [`… und ${anders.length - ZEILEN} weitere, siehe uebersicht.html`] : []),
  ]
}

const playwright = (args, env) => spawnSync(process.execPath, ['node_modules/@playwright/test/cli.js', 'test', '-c', KONFIGURATION, ...args], { cwd: wurzel, stdio: 'inherit', env: { ...process.env, ...env } }).status ?? 1

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const [art, ...rest] = process.argv.slice(2)
  try {
    if (art === 'umgestellt') console.log(`ja=${umgestellt()}`)
    else if (art === 'gegenueber' && rest.length === 3) {
      const zeilen = gegenueber(...rest.map((o) => path.resolve(o)))
      const text = kurzfassung(zeilen)
      console.log(text.join('\n'))
      if (process.env.GITHUB_STEP_SUMMARY) fs.appendFileSync(process.env.GITHUB_STEP_SUMMARY, `${text.map((z) => `- ${z}`).join('\n')}\n`)
      // Kein einziger zählender Bildpunkt; die Toleranz des Vergleichs (200) gilt hier nicht. Kantenglättung schwankt darunter um einzelne Bildpunkte.
      process.exitCode = zeilen.some((z) => z.fehlt || z.gezaehlt) ? 1 : 0
    } else if (art === 'umstellen' && rest.length === 1) {
      console.log(`${umstellen(path.resolve(rest[0]))} Vorlagen übernommen.`)
    } else if (art === 'vergleichen' || art === 'erneuern') process.exitCode = mitBrowser((env) => playwright([...(art === 'erneuern' ? ['--update-snapshots=all'] : []), ...rest], env))
    else throw new Error('Aufruf: node tools/bilder.mjs vergleichen|erneuern|gegenueber <alt> <neu> <ausgabe>|umstellen <Ordner>|umgestellt')
  } catch (e) {
    console.error(e.message)
    process.exitCode = 2
  }
}

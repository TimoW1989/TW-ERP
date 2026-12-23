// Schriften der Belege (Modul druck): entpackt IBM Plex Sans aus dem npm-Paket, das auch die Oberfläche nutzt, verlustfrei von WOFF nach
// TrueType. Der PDF-Schreiber braucht TrueType; so gibt es keine zweite Schriftquelle. Aufruf nach einem Update des Pakets:
//   node tools/belegschriften.mjs
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'
import { inflateSync } from 'node:zlib'

const wurzel = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const quelle = path.join(wurzel, 'node_modules/@fontsource/ibm-plex-sans/files')
export const ziel = path.join(wurzel, 'src/Modules/Druck/TwErp.Druck/Schriften')

/** Zeichenbereiche in der Reihenfolge, in der der Belegdienst ein Zeichen sucht (Domain/Schrift.cs). */
export const SCHRIFTEN = ['latin', 'latin-ext', 'greek', 'cyrillic'].flatMap((bereich) => [400, 600].map((staerke) => `${bereich}-${staerke}`))

/** WOFF 1 nach TrueType: Tabellen entpacken und mit neuem Verzeichnis hintereinanderlegen; Inhalt und Prüfsummen bleiben. */
export function woffNachTtf(woff) {
  if (woff.toString('latin1', 0, 4) !== 'wOFF') throw new Error('Keine WOFF-Datei.')
  const anzahl = woff.readUInt16BE(12)
  const tabellen = Array.from({ length: anzahl }, (_, i) => {
    const o = 44 + 20 * i
    const [ab, gepackt, laenge] = [woff.readUInt32BE(o + 4), woff.readUInt32BE(o + 8), woff.readUInt32BE(o + 12)]
    const roh = woff.subarray(ab, ab + gepackt)
    const daten = gepackt < laenge ? inflateSync(roh) : roh
    if (daten.length !== laenge) throw new Error('Tabelle unvollständig.')
    return { kennung: woff.subarray(o, o + 4), pruefsumme: woff.readUInt32BE(o + 16), daten }
  })
  const stufe = Math.floor(Math.log2(anzahl))
  const kopf = Buffer.alloc(12 + 16 * anzahl)
  woff.copy(kopf, 0, 4, 8)
  kopf.writeUInt16BE(anzahl, 4)
  kopf.writeUInt16BE(16 * 2 ** stufe, 6)
  kopf.writeUInt16BE(stufe, 8)
  kopf.writeUInt16BE(16 * (anzahl - 2 ** stufe), 10)
  const teile = [kopf]
  let ab = kopf.length
  tabellen.forEach((t, i) => {
    const o = 12 + 16 * i
    t.kennung.copy(kopf, o)
    kopf.writeUInt32BE(t.pruefsumme, o + 4)
    kopf.writeUInt32BE(ab, o + 8)
    kopf.writeUInt32BE(t.daten.length, o + 12)
    const fuell = Buffer.alloc((4 - (t.daten.length % 4)) % 4)
    teile.push(t.daten, fuell)
    ab += t.daten.length + fuell.length
  })
  return Buffer.concat(teile)
}

/** TrueType-Datei zu einem Eintrag aus SCHRIFTEN, frisch aus dem npm-Paket. */
export const ausPaket = (name) => {
  const [, bereich, staerke] = /^(.+)-(\d+)$/.exec(name)
  return woffNachTtf(readFileSync(path.join(quelle, `ibm-plex-sans-${bereich}-${staerke}-normal.woff`)))
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  mkdirSync(ziel, { recursive: true })
  for (const name of SCHRIFTEN) {
    const ttf = ausPaket(name)
    writeFileSync(path.join(ziel, `${name}.ttf`), ttf)
    console.log(`${name}.ttf ${ttf.length} Byte`)
  }
}

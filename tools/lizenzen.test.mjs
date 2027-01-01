import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { beforeAll, describe, expect, it } from 'vitest'
import { DATEI, fehlende, npmPakete, pruefePaket, schreibe, verwiesenePakete, verzeichnis } from './lizenzen.mjs'
import { QUELLEN } from './lizenzquellen.mjs'

const text = fs.readFileSync(DATEI, 'utf8')
const HILFE = 'Ausgeliefertes Paket ohne Lizenzhinweis: „npm run lizenzen“ ausführen'

describe('Lizenzhinweise', () => {
  // Der Bau der Oberfläche braucht die erzeugten Stile.
  beforeAll(() => { spawnSync(process.execPath, ['tools/tokens-css.mjs']) })

  it('jedes Paket der gebauten Oberfläche steht mit seiner Fassung da', async () => {
    const pakete = await npmPakete()
    expect(pakete.map((p) => p.id)).toEqual(expect.arrayContaining(['react-dom', '@ui5/webcomponents', '@fontsource/ibm-plex-sans']))
    expect(fehlende(pakete, text), HILFE).toEqual([])
  }, 60_000)

  it('jedes verwiesene NuGet-Paket der ausgelieferten Projekte auch, samt nativen Teilen und Sprachdaten', () => {
    const pakete = verwiesenePakete()
    expect(pakete.map((p) => p.id)).toEqual(expect.arrayContaining(['bblanchon.PDFium.Win32', 'NAPS2.Tesseract.Binaries', 'TesseractOCR.Languages.German', 'Npgsql.EntityFrameworkCore.PostgreSQL']))
    expect(fehlende(pakete, text), HILFE).toEqual([])
  }, 60_000)

  it('was nur zum Entwickeln unter macOS dient, steht nicht in der Liste und fiele in einem Paket auf', () => {
    expect(fs.readFileSync('src/Auslesen/TwErp.Auslesen/TwErp.Auslesen.csproj', 'utf8')).toContain('bblanchon.PDFium.macOS')
    expect(verwiesenePakete().map((p) => p.id)).not.toContain('bblanchon.PDFium.macOS')
    const ordner = fs.mkdtempSync(path.join(os.tmpdir(), 'lizenzen-'))
    try {
      fs.mkdirSync(path.join(ordner, 'auslesen'))
      fs.copyFileSync(DATEI, path.join(ordner, 'THIRD-PARTY-NOTICES.txt'))
      for (const d of ['libneu.dylib', 'auslesen/libpdfium.dylib']) fs.writeFileSync(path.join(ordner, d), '')
      expect(pruefePaket(ordner)).toEqual(['libneu.dylib: gehört zu keinem bekannten Paket', 'auslesen/libpdfium.dylib: ohne Hinweis'])
    } finally {
      fs.rmSync(ordner, { recursive: true, force: true })
    }
  }, 60_000)

  it('ein neues Paket oder eine neue Fassung fällt auf', () => {
    expect(fehlende([{ id: 'react', fassung: '99.0.0' }, { id: 'neu', fassung: '1.0.0' }], text)).toEqual(['react 99.0.0', 'neu 1.0.0'])
  })

  it('die Texte aus lizenzen/texte stehen im Wortlaut darin, keiner liegt ungenutzt', () => {
    const genutzt = [...new Set(QUELLEN.flatMap((q) => Object.keys(q.texte)))].sort()
    expect(fs.readdirSync('lizenzen/texte').sort()).toEqual(genutzt)
    for (const d of genutzt) expect(text.includes(fs.readFileSync(path.join('lizenzen/texte', d), 'utf8').trim()), d).toBe(true)
  })

  it('eine Lizenz, die sich mit der Auslieferung nicht verträgt, bricht ab', () => {
    const e = (lizenz) => [{ id: 'x', fassung: '1', name: 'x', lizenz, texte: ['T'] }]
    for (const l of ['GPL-3.0-only', 'AGPL-3.0', 'LGPL-2.1']) expect(() => schreibe(e(l))).toThrow('Verträgt sich nicht')
    expect(verzeichnis(schreibe(e('FTL (gewählt statt GPL-2.0)')))).toEqual(new Set(['x 1']))
  })

  it('im fertigen Paket fallen Bibliotheken und Dateien ohne Hinweis auf', () => {
    const ordner = fs.mkdtempSync(path.join(os.tmpdir(), 'lizenzen-'))
    try {
      fs.mkdirSync(path.join(ordner, 'auslesen'))
      fs.copyFileSync(DATEI, path.join(ordner, 'THIRD-PARTY-NOTICES.txt'))
      const deps = (id) => JSON.stringify({ libraries: { [id]: { type: 'package' }, 'TwErp.Host/1.0.0': { type: 'project' } }, targets: { t: { [id]: { runtime: { 'lib/net10.0/Npgsql.dll': {} } } } } })
      fs.writeFileSync(path.join(ordner, 'TwErp.Host.deps.json'), deps('Npgsql/10.0.4'))
      for (const d of ['Npgsql.dll', 'TwErp.Host.dll', 'auslesen/pdfium.dll']) fs.writeFileSync(path.join(ordner, d), '')
      expect(pruefePaket(ordner)).toEqual([])
      for (const d of ['fremd.dll', 'auslesen/neu.traineddata']) fs.writeFileSync(path.join(ordner, d), '')
      fs.writeFileSync(path.join(ordner, 'TwErp.Host.deps.json'), deps('Npgsql/11.0.0'))
      expect(pruefePaket(ordner)).toEqual(['Npgsql 11.0.0', 'fremd.dll: gehört zu keinem bekannten Paket', 'auslesen/neu.traineddata: ohne Hinweis'])
    } finally {
      fs.rmSync(ordner, { recursive: true, force: true })
    }
  })
})

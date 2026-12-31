import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { afterAll, beforeEach, describe, expect, it } from 'vitest'
import { projekte } from '../tools-dotnet/testen.mjs'
import { ausListe, ausPlaywright, ausTrx, dauern, klassenteile, nichtGruen, teileE2e, testaufruf, uebersprungenMacos, vergleicheDotnet, vergleicheE2e, verteile, WINDOWS, zaehlen, zusammenfassung } from './pruefung.mjs'

const wurzel = path.dirname(path.dirname(fileURLToPath(import.meta.url)))
const ordner = fs.mkdtempSync(path.join(os.tmpdir(), 'tw-pruefung-'))
afterAll(() => fs.rmSync(ordner, { recursive: true, force: true }))

const ok = (name) => ({ name, ergebnis: 'Passed' })
const trx = (tests) => `<TestRun><Results>${tests.map((t) => `<UnitTestResult testName="${t.name}" outcome="${t.ergebnis}" />`).join('')}</Results></TestRun>`
const liste = (tests) => `Die folgenden Tests sind verfügbar:\n${tests.map((t) => `    ${t}\n`).join('')}`
const bericht = (tests) => ({ suites: Object.entries(Object.groupBy(tests, (t) => t.datei)).map(([datei, ts]) => ({ title: datei, file: datei, specs: ts.map((t) => ({ title: t.titel, id: t.titel, file: datei, tests: [{ projectName: 'chromium', status: t.status ?? 'skipped' }] })) })) })

describe('Aufteilung', () => {
  it('jeder Eintrag in genau einem Teil, überall gleich, etwa gleich schwer', () => {
    const e = Array.from({ length: 61 }, (_, i) => [`K${i}`, (i * 7) % 23 + 1])
    const teile = verteile(e, 4)
    expect(teile.flat().sort()).toEqual(e.map(([n]) => n).sort())
    expect(verteile([...e].reverse(), 4)).toEqual(teile)
    const summen = teile.map((t) => t.reduce((s, n) => s + e.find(([x]) => x === n)[1], 0))
    expect(Math.max(...summen) - Math.min(...summen)).toBeLessThanOrEqual(23)
  })

  it('nach gemessener Dauer, ohne Eintrag nach Zahl der Tests', () => {
    const tests = ausPlaywright(bericht(['lang', 'k1', 'k2', 'k3'].map((d) => ({ datei: `${d}.spec.ts`, titel: d }))))
    expect(teileE2e(tests, 2, { 'lang.spec.ts': 9 }).map((t) => t.length).sort()).toEqual([1, 3])
    expect(klassenteile(['T.Lang.a', 'T.B.a', 'T.C.a'], 2, { Lang: 30 }).map((t) => t.length).sort()).toEqual([1, 2])
  })

  it('mehr Teile als Einträge: leere Teile statt Verlust', () => expect(verteile([['a', 1]], 3)).toEqual([['a'], [], []]))

  it('Datenbanktests: Klassen bleiben ganz', () => {
    const teile = klassenteile(['T.A.eins', 'T.A.zwei(x: "a.b")', 'T.B.eins', 'T.C.eins'], 2)
    expect(teile.flat().sort()).toEqual(['T.A', 'T.B', 'T.C'])
  })

  it('E2E: Dateien bleiben ganz, nur axe wird geteilt', () => {
    const tests = ausPlaywright(bericht([...Array.from({ length: 40 }, (_, i) => ({ datei: 'a11y.spec.ts', titel: `axe ${i}` })), ...['x', 'y', 'z'].map((t) => ({ datei: 'b.spec.ts', titel: t }))]))
    const teile = teileE2e(tests, 3)
    expect(teile.flat().map((t) => t.id).sort()).toEqual(tests.map((t) => t.id).sort())
    expect(teile.filter((t) => t.some((x) => x.datei === 'b.spec.ts'))).toHaveLength(1)
    expect(teile.every((t) => t.some((x) => x.datei === 'a11y.spec.ts'))).toBe(true)
  })
})

describe('Testaufruf', () => {
  const datei = path.join('tests', 'TwErp.Datenbank.Tests', 'TwErp.Datenbank.Tests.csproj')
  it('gewöhnlich über das Projekt', () => expect(testaufruf('TwErp.Datenbank.Tests', datei, false)).toEqual(['test', datei, '-c', 'Release', '--no-build', '--nologo']))
  it('unter verstellter Uhr die fertige Bibliothek, mit den Einstellungen des Projekts', () => {
    const ordner = path.dirname(datei)
    expect(testaufruf('TwErp.Datenbank.Tests', datei, true)).toEqual(['test', path.join(ordner, 'bin', 'Release', 'net10.0', 'TwErp.Datenbank.Tests.dll'), '--nologo', '--settings', path.join(ordner, 'datenbank.runsettings')])
    // Ohne MSBuild liest niemand RunSettingsFilePath aus der Projektdatei: Wer sie sonst noch setzt, muss in testaufruf vorkommen.
    const mit = [...projekte()].filter(([, p]) => fs.readFileSync(p, 'utf8').includes('RunSettingsFilePath')).map(([n]) => n)
    expect(mit.filter((n) => !testaufruf(n, projekte().get(n), true).includes('--settings'))).toEqual([])
  })
})

describe('Zählung', () => {
  it('liest Liste und TRX', () => {
    expect(ausListe('Testlauf\r\nThe following Tests are available:\r\n    T.A.b(x: "1")\r\n')).toEqual(['T.A.b(x: "1")'])
    expect(ausTrx(trx([{ name: 'T.A.b(x: &quot;&lt;&amp;lt;&quot;)', ergebnis: 'Failed' }]))).toEqual([{ name: 'T.A.b(x: "<&lt;")', ergebnis: 'Failed', sekunden: 0 }])
    expect(ausTrx('<UnitTestResult testName="T.A.b" duration="00:01:02.5000000" outcome="Passed" />')[0].sekunden).toBe(62.5)
  })

  it('.NET: fehlend, doppelt, unbekannt, rot, übersprungen', () => {
    const soll = ['T.A.a', 'T.A.b(x: 1)', 'T.A.b(x: 2)', 'T.A.offen']
    // Tage in den Angaben dürfen abweichen, die Anzahl nicht; „offen“ steht in der Liste ohne Fälle.
    const gut = [ok('T.A.a'), ok('T.A.b(x: 1)'), ok('T.A.b(x: 3)'), ok('T.A.offen(1)'), ok('T.A.offen(2)')]
    expect(vergleicheDotnet('P', soll, gut)).toEqual({ fehler: [], gruen: 5, nurDort: [] })
    expect(vergleicheDotnet('P', soll, gut.slice(1)).fehler).toEqual(['T.A.a: nicht gelaufen'])
    expect(vergleicheDotnet('P', soll, gut.toSpliced(1, 1)).fehler).toEqual(['T.A.b: 1 Ergebnisse statt 2'])
    expect(vergleicheDotnet('P', soll, [...gut, gut[1]]).fehler).toEqual(['T.A.b: 3 Ergebnisse statt 2'])
    expect(vergleicheDotnet('P', soll, [...gut, ok('T.B.neu')]).fehler).toEqual(['T.B.neu: gelaufen, steht aber nicht in der Liste'])
    expect(vergleicheDotnet('P', soll, gut.with(0, { name: 'T.A.a', ergebnis: 'NotExecuted' })).fehler).toEqual(['T.A.a: übersprungen und nirgends sonst gelaufen'])
    expect(vergleicheDotnet('P', soll, gut.with(0, { name: 'T.A.a', ergebnis: 'Failed' })).fehler).toEqual(['T.A.a: Failed'])
    expect(vergleicheDotnet('P', [], []).fehler).toEqual(['P: leere Testliste'])
  })

  it('übersprungen nur, wenn der Test auf dem anderen System ganz grün war', () => {
    const name = 'T.A.a'
    const aus = [{ name, ergebnis: 'NotExecuted' }]
    expect(vergleicheDotnet('P', [name], aus, [ok('T.A.a(1)'), ok('T.A.a(2)')])).toEqual({ fehler: [], gruen: 0, nurDort: [name] })
    const nirgends = ['T.A.a: übersprungen und nirgends sonst gelaufen']
    for (const dort of [[], aus, [ok('T.A.b')], [ok('T.A.a(1)'), { name: 'T.A.a(2)', ergebnis: 'Failed' }]]) expect(vergleicheDotnet('P', [name], aus, dort).fehler).toEqual(nirgends)
    expect(vergleicheDotnet('P', [name], [{ name, ergebnis: 'Failed' }], [ok(name)]).fehler).toEqual(['T.A.a: Failed'])
  })

  it('kein Test endet auf dem falschen System still und zählt als grün; er überspringt sich mit Grund', () => {
    const still = [...projekte().values()].flatMap((p) => fs.readdirSync(path.dirname(p)).filter((d) => d.endsWith('.cs')).map((d) => path.join(path.dirname(p), d)))
      .filter((d) => /if \(!?OperatingSystem\.Is\w+\(\)\)\s*\{\s*return;/.test(fs.readFileSync(d, 'utf8')))
    expect(still).toEqual([])
  })

  it('E2E: fehlend, doppelt, rot, übersprungen; Wackler zählen', () => {
    const t = (id, ergebnis) => ({ id, zeile: id, ergebnis })
    const soll = [t('a'), t('b')]
    expect(vergleicheE2e(soll, [t('a', 'expected'), t('b', 'flaky')])).toEqual({ fehler: [], gruen: 1, wackler: ['b'] })
    expect(vergleicheE2e(soll, [t('a', 'expected')]).fehler).toEqual(['b: nicht gelaufen'])
    expect(vergleicheE2e(soll, [t('a', 'expected'), t('a', 'expected'), t('b', 'expected')]).fehler).toEqual(['a: 2-mal gelaufen'])
    expect(vergleicheE2e(soll, [t('a', 'unexpected'), t('b', 'skipped')]).fehler).toEqual(['a: rot', 'b: übersprungen'])
    expect(vergleicheE2e(soll, [t('a', 'expected'), t('b', 'expected'), t('c', 'expected')]).fehler).toEqual(['c: gelaufen, steht aber nicht in der Liste'])
  })

  it('axe: jede Ansicht hat beide Farbschemata geprüft', () => {
    const t = (schemata) => ({ id: 'a', zeile: '[chromium] › a11y.spec.ts › axe · Start · Hell und Dunkel', ergebnis: 'expected', schemata })
    expect(vergleicheE2e([t()], [t(['light', 'dark'])]).fehler).toEqual([])
    expect(vergleicheE2e([t()], [t(['light'])]).fehler).toEqual([expect.stringContaining('nur geprüft in: light')])
    expect(vergleicheE2e([t()], [t([])]).fehler).toEqual([expect.stringContaining('keinem Farbschema')])
  })

  it('Zusammenfassung: Fehler und Wackler stehen vor den Zahlen', () => {
    const text = zusammenfassung({ fehler: ['F'], zeilen: ['Z'], hinweise: ['H'], wackler: ['W'] })
    expect([...text.matchAll(/^- (.*)$/gm)].map((m) => m[1])).toEqual(['F', 'W', 'Z', 'H'])
    expect(text).toContain('## Erst im Neuversuch grün: 1')
    expect(zusammenfassung({ fehler: [], zeilen: ['Z'], hinweise: [], wackler: [] })).toBe('## Jeder Test ist gelaufen, je System genau einmal\n\n- Z\n\n')
  })

  describe('über alle Teile', () => {
    const schreibe = (teil, name, text) => { fs.mkdirSync(path.join(ordner, teil), { recursive: true }); fs.writeFileSync(path.join(ordner, teil, name), text) }
    const e2e = ['a', 'b'].map((titel) => ({ datei: 'x.spec.ts', titel }))
    beforeEach(() => {
      fs.rmSync(ordner, { recursive: true, force: true })
      for (const i of [1, 2]) {
        schreibe(`db-${i}`, 'liste-D.txt', liste(['T.A.a', 'T.B.b']))
        schreibe(`db-${i}`, `D-${i}.trx`, trx([ok(i === 1 ? 'T.A.a' : 'T.B.b')]))
        schreibe(`e2e-${i}`, 'liste-e2e.json', JSON.stringify(bericht(e2e)))
        schreibe(`e2e-${i}`, `e2e-${i}.json`, JSON.stringify(bericht([{ ...e2e[i - 1], status: 'expected' }])))
      }
    })
    it('alles da', () => expect(zaehlen(ordner, ['D'], false)).toEqual({ fehler: [], zeilen: ['D: 2 grün', 'E2E samt axe: 2 grün'], hinweise: [expect.stringContaining('Bildvergleich ist NICHT gelaufen')], wackler: [] }))
    it('Bildvergleich: zählt mit, sobald es Vorlagen gibt', () => {
      expect(zaehlen(ordner, ['D'], true).fehler).toEqual(['Bildvergleich: keine Testliste, kein Teil ist gelaufen'])
      schreibe('bilder-1', 'liste-bilder.json', JSON.stringify(bericht(e2e)))
      schreibe('bilder-1', 'bilder-1.json', JSON.stringify(bericht([{ ...e2e[0], status: 'expected' }])))
      expect(zaehlen(ordner, ['D'], true).fehler).toEqual(['[chromium] › x.spec.ts › b: nicht gelaufen'])
      schreibe('bilder-2', 'bilder-2.json', JSON.stringify(bericht([{ ...e2e[1], status: 'expected' }])))
      expect(zaehlen(ordner, ['D'], true)).toEqual({ fehler: [], zeilen: ['D: 2 grün', 'E2E samt axe: 2 grün', 'Bildvergleich: 2 grün'], hinweise: [], wackler: [] })
    })
    it('ein Teil ohne Ergebnis', () => { fs.rmSync(path.join(ordner, 'db-2'), { recursive: true }); expect(zaehlen(ordner, ['D'], false).fehler).toEqual(['T.B.b: nicht gelaufen']) })
    it('ein Testprojekt, das niemand startet', () => expect(zaehlen(ordner, ['D', 'Neu'], false).fehler).toEqual(['Neu: keine Testliste, kein Teil ist gelaufen']))
    it('kein E2E', () => { for (const i of [1, 2]) fs.rmSync(path.join(ordner, `e2e-${i}`), { recursive: true }); expect(zaehlen(ordner, ['D'], false).fehler).toEqual(['E2E samt axe: keine Testliste, kein Teil ist gelaufen']) })
    it('Projekte mit Windows-Teil: auf jedem System gezählt, übersprungen nur bei Grün auf dem anderen', () => {
      const [p] = WINDOWS
      const aus = (name) => ({ name, ergebnis: 'NotExecuted' })
      schreibe('dotnet-1', `liste-${p}.txt`, liste(['T.A.a', 'T.W.w']))
      schreibe('dotnet-1', `${p}-1.trx`, trx([ok('T.A.a'), aus('T.W.w')]))
      expect(zaehlen(ordner, ['D', p], false).fehler).toEqual(['T.W.w: übersprungen und nirgends sonst gelaufen', `${p} unter Windows: keine Testliste, kein Teil ist gelaufen`])
      schreibe('windows', `liste-windows-${p}.txt`, liste(['T.A.a', 'T.W.w']))
      schreibe('windows', `windows-${p}-1.trx`, trx([ok('T.A.a'), ok('T.W.w')]))
      const gut = zaehlen(ordner, ['D', p], false)
      expect(gut.fehler).toEqual([])
      expect(gut.zeilen).toContain(`${p} unter Windows: 2 grün`)
      expect(gut.hinweise[0]).toBe('Nur unter Windows gelaufen: T.W, 1 Tests')
      schreibe('windows', `windows-${p}-1.trx`, trx([ok('T.W.w')]))
      expect(zaehlen(ordner, ['D', p], false).fehler).toEqual(['Windows: T.A.a: nicht gelaufen'])
    })
    it('Dauern je Datei und Klasse', () => {
      schreibe('e2e-1', 'e2e-1.json', JSON.stringify({ suites: [{ title: 'x.spec.ts', file: 'x.spec.ts', specs: [{ title: 'a', id: 'a', file: 'x.spec.ts', tests: [{ projectName: 'c', status: 'flaky', results: [{ duration: 2000 }, { duration: 1500 }] }] }] }] }))
      schreibe('db-1', 'TwErp.Datenbank.Tests-1.trx', '<UnitTestResult testName="T.A.a" duration="00:00:03.2" outcome="Passed" /><UnitTestResult testName="T.A.b" duration="00:00:01.0" outcome="Passed" />')
      expect(dauern(ordner)).toEqual({ e2e: { 'x.spec.ts': 4 }, datenbank: { A: 4 } })
    })
    it('verschiedene Listen', () => { schreibe('db-2', 'liste-D.txt', liste(['T.A.a'])); expect(zaehlen(ordner, ['D'], false).fehler).toContain('D: Die Teile haben verschiedene Testlisten') })
  })
})

it('macOS: übersprungen haben darf sich nur, was Windows oder Linux braucht', () => {
  const o = fs.mkdtempSync(path.join(ordner, 'mac-'))
  expect(() => uebersprungenMacos(o)).toThrow(/nichts gelaufen/)
  const weg = (name, grund) => `<UnitTestResult testName="${name}" outcome="NotExecuted"><Output><ErrorInfo><Message>${grund}</Message></ErrorInfo></Output></UnitTestResult>`
  fs.writeFileSync(path.join(o, 'P-1.trx'), `<Results>${weg('A.Rechte', 'Prüft ein Verhalten, das es nur unter Windows gibt.')}${weg('A.Modus', 'Dateirechte dieser Art gibt es nur unter Linux.')}<UnitTestResult testName="A.Gut" outcome="Passed" />${weg('A.Lesen', 'Der Leseprozess läuft auf diesem System nicht')}<UnitTestResult testName="A.OhneGrund" outcome="NotExecuted" /></Results>`)
  fs.writeFileSync(path.join(o, 'e2e-1.json'), JSON.stringify(bericht([{ datei: 'x.spec.ts', titel: 'gut', status: 'expected' }, { datei: 'x.spec.ts', titel: 'weg' }])))
  expect(uebersprungenMacos(o)).toEqual(['A.Lesen', 'A.OhneGrund', '[chromium] › x.spec.ts › weg'])
})

it('Teile: übersprungen sein darf nur der Bildvergleich, und nur ohne Vorlagen', () => {
  const gut = { result: 'success', outputs: {} }, weg = { result: 'skipped', outputs: {} }
  const vorlagen = (ja) => ({ result: 'success', outputs: { ja } })
  expect(nichtGruen({ e2e: gut, vorlagen: vorlagen('false'), bilder: weg })).toEqual([])
  expect(nichtGruen({ e2e: gut, vorlagen: vorlagen('true'), bilder: gut })).toEqual([])
  expect(nichtGruen({ e2e: weg, vorlagen: vorlagen('true'), bilder: weg })).toEqual(['e2e: skipped', 'bilder: skipped'])
  expect(nichtGruen({ vorlagen: { result: 'failure', outputs: {} }, bilder: weg })).toEqual(['vorlagen: failure', 'bilder: skipped'])
  expect(nichtGruen({ vorlagen: vorlagen(''), bilder: { result: 'cancelled', outputs: {} } })).toEqual(['bilder: cancelled'])
})

describe('Workflow', () => {
  const yml = fs.readFileSync(path.join(wurzel, '.github', 'workflows', 'pruefung.yml'), 'utf8')
  it('startet genau die Teile, in die geteilt wird', () => {
    const jobs = yml.split(/\n {2}(?=\w+:\n {4}name:)/)
    for (const art of ['dotnet', 'datenbank', 'e2e', 'bilder']) {
      const job = jobs.find((j) => j.startsWith(`${art}:`))
      const teile = JSON.parse(/teil: (\[.*\])/.exec(job)[1])
      expect(teile, art).toEqual(teile.map((_, i) => i + 1))
      expect(job).toContain(`pruefung.mjs ${art} \${{ matrix.teil }} ${teile.length} pruefung`)
    }
  })
  it('auch mac.yml startet genau die Teile, in die geteilt wird', () => {
    const mac = fs.readFileSync(path.join(wurzel, '.github', 'workflows', 'mac.yml'), 'utf8').split(/\r?\n {2}(?=[\w-]+:\r?\n {4}name:)/)
    for (const art of ['datenbank', 'e2e']) {
      const job = mac.find((j) => j.startsWith(`${art}:`))
      const teile = JSON.parse(/teil: (\[.*\])/.exec(job)[1])
      expect(teile, art).toEqual(teile.map((_, i) => i + 1))
      expect(job).toContain(`pruefung.mjs ${art} \${{ matrix.teil }} ${teile.length} pruefung`)
    }
    expect(mac.find((j) => j.startsWith('dotnet:'))).toContain('pruefung.mjs dotnet 1 1 pruefung')
  })
  it('die Datenbanktests liegen im eigenen Teil, alle übrigen Projekte in „dotnet“', () => {
    expect([...projekte().keys()]).toContain('TwErp.Datenbank.Tests')
    expect(yml).toMatch(/needs: \[bau, web, dotnet, windows, datenbank, e2e, vorlagen, bilder\]/)
  })
  it('jede Datenbank sortiert wie im Betrieb', () => {
    // Sonst stehen Listen auf GitHub in anderer Reihenfolge als beim Nutzer, und kein Test sieht es.
    const quelle = fs.readFileSync(path.join(wurzel, 'src', 'Betrieb', 'TwErp.Betrieb', 'Plattform', 'Postgres.cs'), 'utf8')
    const betrieb = [...quelle.matchAll(/"(--(?:locale|icu)[^"]*)"/g)].map((m) => m[1])
    expect(betrieb).toHaveLength(3)
    const erwartet = ['--encoding=UTF8', ...betrieb].join(' ')
    for (const name of ['pruefung.yml', 'bilder.yml']) {
      const text = fs.readFileSync(path.join(wurzel, '.github', 'workflows', name), 'utf8')
      const angaben = [...text.matchAll(/POSTGRES_INITDB_ARGS: (.*?)\r?$/gm)].map((m) => m[1])
      expect(angaben, name).toEqual([...text.matchAll(/image: postgres:/g)].map(() => erwartet))
    }
    expect(fs.readFileSync(path.join(wurzel, 'tools', 'uhr.mjs'), 'utf8')).toContain(`POSTGRES_INITDB_ARGS: '${erwartet}'`)
  })
  it('jeder Auftrag außer der Zählung wird mitgezählt', () => {
    const namen = [...yml.slice(yml.indexOf('\njobs:')).matchAll(/^ {2}(\w+):$/gm)].map((m) => m[1])
    expect(/needs: \[(.*)\]/.exec(yml)[1].split(', ').concat('vollstaendig').sort()).toEqual(namen.sort())
  })
})

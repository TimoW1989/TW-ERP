import { readdirSync, readFileSync } from 'node:fs'
import path from 'node:path'
import { describe, expect, it } from 'vitest'

// Der Browser zeichnet select, datalist und confirm/prompt/alert selbst: dunkle Listen auf heller Seite, keine Spalten, fremde
// Knöpfe. Dafür gibt es Auswahlliste, Menueknopf und lib/rueckfrage. Ausnahmen nur mit Begründung: 'pages/X.tsx': 'warum'.
/** @type {Record<string, string>} */
const AUSNAHMEN = {}

const WURZEL = path.join(import.meta.dirname, '..', 'web', 'src')
/** @type {[string, RegExp][]} */
const VERBOTEN = [
  ['<select>', /<select[\s>]/],
  ['<datalist>', /<datalist[\s>]/],
  ['list= (datalist)', /<input[^>]*\slist=/],
  ['confirm/prompt/alert', /(?:window\.|globalThis\.|[^.\w])(?:confirm|prompt|alert)\(/],
]

/** Kommentare zählen nicht: dort werden die Elemente nur genannt. */
const ohneKommentare = (code) => code.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|\s)\/\/.*$/gm, '$1')

const dateien = readdirSync(WURZEL, { recursive: true, encoding: 'utf8' })
  .map((d) => d.replaceAll('\\', '/'))
  .filter((d) => /\.tsx?$/.test(d) && !/\.test\.tsx?$/.test(d))

describe('keine Bedienelemente aus dem Browser', () => {
  it('erkennt sie, Kommentare nicht', () => {
    const trifft = (code) => VERBOTEN.filter(([, re]) => re.test(ohneKommentare(code))).map(([n]) => n)
    expect(trifft('<select id="x">')).toEqual(['<select>'])
    expect(trifft('if (!window.confirm(`x`)) return')).toEqual(['confirm/prompt/alert'])
    expect(trifft('<input id="a" list="b" />')).toEqual(['list= (datalist)'])
    expect(trifft('// statt confirm() und <select>\n/* <datalist> */ alertdialog()')).toEqual([])
  })

  it.each(dateien)('%s', (datei) => {
    if (datei in AUSNAHMEN) return
    const code = ohneKommentare(readFileSync(path.join(WURZEL, datei), 'utf8'))
    expect(VERBOTEN.filter(([, re]) => re.test(code)).map(([name]) => name)).toEqual([])
  })
})

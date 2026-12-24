import { inflateSync } from 'node:zlib'

/**
 * Text je Seite einer PDF-Datei aus `page.pdf()`, ohne Leerraum (der Browser setzt Wortabstände nicht immer als Zeichen). Liest nur, was Chromium
 * schreibt: einzelne Objekte, Flate, Schriften mit ToUnicode. Kein allgemeiner PDF-Leser.
 */
export function pdfSeiten(pdf: Buffer): string[] {
  const roh = pdf.toString('latin1')
  const objekte = new Map<string, { kopf: string; daten: string }>()
  for (let von = 0; ;) {
    const anfang = /(\d+) 0 obj\s/g
    anfang.lastIndex = von
    const m = anfang.exec(roh)
    if (!m) break
    const ab = anfang.lastIndex
    const ende = roh.indexOf('endobj', ab)
    const strom = roh.indexOf('stream', ab)
    if (strom < 0 || strom > ende) {
      objekte.set(m[1] ?? '', { kopf: roh.slice(ab, ende), daten: '' })
      von = ende + 6
      continue
    }
    const kopf = roh.slice(ab, strom)
    const start = strom + (roh[strom + 6] === '\r' ? 8 : 7)
    const laenge = Number(/\/Length (\d+)/.exec(kopf)?.[1])
    const inhalt = pdf.subarray(start, start + laenge)
    objekte.set(m[1] ?? '', { kopf, daten: kopf.includes('/FlateDecode') && !kopf.includes('/Image') ? inflateSync(inhalt).toString('latin1') : '' })
    von = start + laenge
  }
  const zeichen = (hex: string) => String.fromCharCode(...(hex.match(/.{4}/g) ?? []).map((x) => parseInt(x, 16)))
  const tabellen = new Map<string, Map<number, string>>()
  const tabelle = (schrift: string) => {
    const bekannt = tabellen.get(schrift)
    if (bekannt) return bekannt
    const t = new Map<number, string>()
    const cmap = objekte.get(/\/ToUnicode (\d+)/.exec(objekte.get(schrift)?.kopf ?? '')?.[1] ?? '')?.daten ?? ''
    for (const [, block = ''] of cmap.matchAll(/beginbfchar([\s\S]*?)endbfchar/g)) for (const [, a = '', b = ''] of block.matchAll(/<(\w+)>\s*<(\w+)>/g)) t.set(parseInt(a, 16), zeichen(b))
    for (const [, block = ''] of cmap.matchAll(/beginbfrange([\s\S]*?)endbfrange/g)) {
      for (const [, a = '', b = '', c = ''] of block.matchAll(/<(\w+)>\s*<(\w+)>\s*<(\w+)>/g)) for (let i = parseInt(a, 16); i <= parseInt(b, 16); i++) t.set(i, String.fromCharCode(parseInt(c, 16) + i - parseInt(a, 16)))
    }
    tabellen.set(schrift, t)
    return t
  }
  return [...objekte.values()].filter((o) => /\/Type\s*\/Page\b/.test(o.kopf)).map((seite) => {
    const schriften = new Map([...(/\/Font\s*<<([\s\S]*?)>>/.exec(seite.kopf)?.[1] ?? '').matchAll(/\/(\w+) (\d+) 0 R/g)].map((f) => [f[1], f[2] ?? '']))
    const inhalt = objekte.get(/\/Contents (\d+)/.exec(seite.kopf)?.[1] ?? '')?.daten ?? ''
    let schrift = new Map<number, string>()
    let text = ''
    for (const [, name, hex] of inhalt.matchAll(/\/(\w+) [\d.]+ Tf|<([0-9A-Fa-f]+)>/g)) {
      if (name) schrift = tabelle(schriften.get(name) ?? '')
      else for (const g of hex?.match(/.{4}/g) ?? []) text += schrift.get(parseInt(g, 16)) ?? ''
    }
    return text.replace(/\s/g, '')
  })
}

import { describe, expect, it } from 'vitest'
import { csZeichenketten, lauf, umstellen } from './regenerat.mjs'

const neu = (datei, s) => umstellen(datei, s).text

describe('Regenerat statt Rezyklat', () => {
  // Wächter: Schlägt er an, „node tools/regenerat.mjs“ laufen lassen und Schlüsselwerte in SCHLUESSEL eintragen.
  it('im Repo steht kein sichtbares „Rezyklat“', () => {
    expect(lauf()).toEqual({ geaendert: [], unklar: [] })
  }, 60_000)

  it('C#: ändert Text, nicht Code, Schlüssel und Kommentare', () => {
    expect(neu('a.cs', '$"{a.Rezyklat} kein Rezyklat ({x("Rezyklat hier")})"')).toBe('$"{a.Rezyklat} kein Regenerat ({x("Regenerat hier")})"')
    for (const s of ['p.Rezyklat = "Rezyklat";', '// kein Rezyklat', '/* kein "Rezyklat x" */', '"RezyklatVorgabe KeinRezyklat"', '"update a set rezyklat = \'Rezyklat\'"', "'\"' + Rezyklat + '\"'", '"material.rezyklat.pruefen"']) expect(neu('a.cs', s)).toBe(s)
    expect(neu('a.cs', '"""\n{ "art": "Rezyklat" } ohne Rezyklatanteil\n"""')).toBe('"""\n{ "art": "Rezyklat" } ohne Regeneratanteil\n"""')
    expect(neu('a.cs', 'x.Contains("Rezyklat", y)')).toBe('x.Contains("Regenerat", y)')
    expect(csZeichenketten('$$"""a {b} {{c}} d"""').length).toBe(2)
  })

  it('TSX: JSX-Text und Beschriftungen, nicht Schlüssel und Ids', () => {
    expect(neu('a.tsx', '<Field id="mm-rezyklat" label="Rezyklat" wert="Rezyklat">Rezyklat {p.Rezyklat}</Field>')).toBe('<Field id="mm-rezyklat" label="Regenerat" wert="Rezyklat">Regenerat {p.Rezyklat}</Field>')
    expect(neu('a.ts', "const a = { wert: 'Rezyklat', text: 'Rezyklat' } // Rezyklat")).toBe("const a = { wert: 'Rezyklat', text: 'Regenerat' } // Rezyklat")
    expect(neu('a.ts', '/20\\s%\\sRezyklat aus/')).toBe('/20\\s%\\sRegenerat aus/')
    expect(umstellen('a.ts', "if (art === 'Rezyklat') x()").schluessel).toBe(1)
  })

  it('Doku: Fließtext, nicht Quelltext', () => {
    expect(neu('a.md', 'Des Rezyklats `Rezyklat`, „kein Rezyklat“')).toBe('Des Regenerats `Rezyklat`, „kein Regenerat“')
  })

  it('ein zweiter Lauf ändert nichts', () => {
    const einmal = neu('a.tsx', '<b title="Rezyklat">Rezyklat</b>')
    expect(neu('a.tsx', einmal)).toBe(einmal)
  })
})

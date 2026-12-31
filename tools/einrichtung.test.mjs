import fs from 'node:fs'
import { describe, expect, it } from 'vitest'
import { bericht, bewerteDatenbank, DOTNET_MAC } from './einrichtung.mjs'

describe('Einrichtung eines Entwicklungsrechners', () => {
  it('nennt zu allem, was fehlt, den Befehl und zählt nur Nötiges', () => {
    const { offen, text } = bericht([['A', { stand: 'gut', text: 'da', hilfe: 'nicht zeigen' }], ['B', { stand: 'fehlt', text: 'weg', hilfe: 'hole B' }], ['C', { stand: 'hinweis', text: 'weg', hilfe: 'hole C' }]])
    expect(offen).toBe(1)
    expect(text).toMatch(/gut +A: da\nFEHLT +B: weg\n +→ hole B\nHinweis +C: weg\n +→ hole C/)
    expect(text).not.toContain('nicht zeigen')
    expect(bericht([['C', { stand: 'hinweis', text: 'weg' }]]).offen).toBe(0)
  })
  it('meldet, worin die Datenbank vom Betrieb abweicht', () => {
    expect(bewerteDatenbank('18|f|i|de-DE\n').stand).toBe('gut')
    expect(bewerteDatenbank('17|f|i|de-DE').text).toMatch(/17 statt 18/)
    expect(bewerteDatenbank('18|t|i|de-DE').text).toMatch(/Superuser/)
    expect(bewerteDatenbank('18|f|c|').text).toMatch(/sortiert anders/)
  })
  it('Anleitung nennt das .NET SDK mit der Hauptversion aus global.json; ohne sie installiert Homebrew die neueste', () => {
    expect(DOTNET_MAC).toBe(`brew install --cask dotnet-sdk@${JSON.parse(fs.readFileSync('global.json', 'utf8')).sdk.version.split('.')[0]}`)
    expect(fs.readFileSync('docs/ENTWICKLUNG.md', 'utf8')).toContain(`\`${DOTNET_MAC}\``)
  })
  it('legt die Datenbank an wie das Betriebswerkzeug: gleiche Sortierung, Rolle ohne Rechte', () => {
    const [hier, dort] = ['tools/einrichtung.mjs', 'src/Betrieb/TwErp.Betrieb/Plattform/Postgres.cs'].map((d) => fs.readFileSync(d, 'utf8'))
    for (const wort of ['--locale-provider=icu', '--icu-locale=de-DE', '--locale=C', 'NOSUPERUSER NOCREATEDB NOCREATEROLE']) expect(dort).toContain(wort)
    expect(hier).toContain("locale_provider icu icu_locale 'de-DE' locale 'C'")
    expect(hier).toContain('nosuperuser nocreatedb nocreaterole')
  })
})

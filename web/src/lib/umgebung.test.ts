import { describe, expect, it } from 'vitest'
import { DEV_FAVICON, umgebungsanzeige, umgebungsbezeichnung, umgebungswahl } from './umgebung'

describe('umgebungsbezeichnung', () => {
  it('nennt Prod und Dev im Klartext, ohne Umgebung nichts', () => {
    expect(umgebungsbezeichnung({ umgebung: 'prod', umgebungName: 'PROD' })).toEqual({ kennung: 'prod', text: 'Produktiv' })
    expect(umgebungsbezeichnung({ umgebung: 'dev', umgebungName: 'DEV' })).toEqual({ kennung: 'dev', text: 'Entwicklung' })
    expect(umgebungsbezeichnung({ umgebung: 'dev', umgebungName: null })).toEqual({ kennung: 'dev', text: 'Entwicklung' })
    expect(umgebungsbezeichnung({ umgebung: null, umgebungName: null })).toBeNull()
    expect(umgebungsbezeichnung(null)).toBeNull()
  })

  it('übernimmt einen eigenen Dev-Umgebungsnamen', () => {
    expect(umgebungsbezeichnung({ umgebung: 'dev', umgebungName: 'SCHULUNG' })).toEqual({ kennung: 'dev', text: 'SCHULUNG' })
  })
})

describe('umgebungsanzeige', () => {
  it('zeigt in Dev einen kleinen Hinweis, Titelpräfix und eigenes Favicon', () => {
    const a = umgebungsanzeige({ umgebung: 'dev', umgebungName: 'DEV', version: '2026.12.1' })
    expect(a).toEqual({ titel: '[DEV] TW-ERP', chip: null, hinweis: 'Entwicklung · Version 2026.12.1', favicon: DEV_FAVICON })
  })

  it('zeigt in Prod nur den Chip', () => {
    expect(umgebungsanzeige({ umgebung: 'prod', umgebungName: 'PROD', version: '2026.12.1' })).toEqual({ titel: 'TW-ERP', chip: 'PROD', hinweis: null, favicon: null })
  })

  it('zeigt in der Entwicklung und vor dem Laden nichts', () => {
    const leer = { titel: 'TW-ERP', chip: null, hinweis: null, favicon: null }
    expect(umgebungsanzeige({ umgebung: null, umgebungName: null, version: '2026.12.1' })).toEqual(leer)
    expect(umgebungsanzeige(null)).toEqual(leer)
  })

  it('übernimmt einen eigenen Umgebungsnamen', () => {
    const a = umgebungsanzeige({ umgebung: 'dev', umgebungName: 'SCHULUNG', version: '1' })
    expect(a.titel).toBe('[SCHULUNG] TW-ERP')
    expect(a.hinweis).toBe('SCHULUNG · Version 1')
  })
})

describe('umgebungswahl', () => {
  const dev = { kennung: 'dev' as const, name: 'DEV', adresse: 'http://dev.twerp.localhost:5200/' }
  const prod = { kennung: 'prod' as const, name: 'PROD', adresse: 'http://twerp.localhost:5100/' }

  it('bietet in Prod Produktiv (aktuell) und Entwicklung mit der Partneradresse', () => {
    expect(umgebungswahl({ umgebung: 'prod', partner: dev })).toEqual([
      { kennung: 'prod', text: 'Produktiv', aktuell: true, adresse: null },
      { kennung: 'dev', text: 'Entwicklung', aktuell: false, adresse: 'http://dev.twerp.localhost:5200/' },
    ])
  })

  it('bietet in Dev die Produktivumgebung an, Reihenfolge bleibt Produktiv | Entwicklung', () => {
    const wahl = umgebungswahl({ umgebung: 'dev', partner: prod })
    expect(wahl?.map((o) => [o.text, o.aktuell, o.adresse])).toEqual([['Produktiv', false, 'http://twerp.localhost:5100/'], ['Entwicklung', true, null]])
  })

  it('gibt es ohne Partner, ohne Umgebung oder mit sich selbst als Partner nicht', () => {
    expect(umgebungswahl({ umgebung: 'prod', partner: null })).toBeNull()
    expect(umgebungswahl({ umgebung: 'prod' })).toBeNull()
    expect(umgebungswahl({ umgebung: null, partner: dev })).toBeNull()
    expect(umgebungswahl({ umgebung: 'dev', partner: dev })).toBeNull()
    expect(umgebungswahl(null)).toBeNull()
  })

  it('übernimmt nur http/https ohne Anmeldedaten, Abfrage und Anker', () => {
    const mit = (adresse: string) => umgebungswahl({ umgebung: 'prod', partner: { ...dev, adresse } })?.[1]?.adresse ?? null
    expect(mit('https://admin:geheim@erp-dev.example.test/tw/?benutzer=demo#/t/SU01')).toBe('https://erp-dev.example.test/tw/')
    expect(mit('javascript:alert(1)')).toBeNull()
    expect(mit('kein url')).toBeNull()
  })
})

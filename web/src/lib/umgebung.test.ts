import { describe, expect, it } from 'vitest'
import { DEV_FAVICON, umgebungsanzeige } from './umgebung'

describe('umgebungsanzeige', () => {
  it('zeigt in Dev Band, Titelpräfix und eigenes Favicon', () => {
    const a = umgebungsanzeige({ umgebung: 'dev', umgebungName: 'DEV', version: '2026.12.1' })
    expect(a).toEqual({ titel: '[DEV] TW-ERP', chip: null, band: 'DEV · Version 2026.12.1 · Prüfumgebung, keine echten Daten', favicon: DEV_FAVICON })
  })

  it('zeigt in Prod nur den Chip', () => {
    expect(umgebungsanzeige({ umgebung: 'prod', umgebungName: 'PROD', version: '2026.12.1' })).toEqual({ titel: 'TW-ERP', chip: 'PROD', band: null, favicon: null })
  })

  it('zeigt in der Entwicklung und vor dem Laden nichts', () => {
    const leer = { titel: 'TW-ERP', chip: null, band: null, favicon: null }
    expect(umgebungsanzeige({ umgebung: null, umgebungName: null, version: '2026.12.1' })).toEqual(leer)
    expect(umgebungsanzeige(null)).toEqual(leer)
  })

  it('übernimmt einen eigenen Umgebungsnamen', () => {
    expect(umgebungsanzeige({ umgebung: 'dev', umgebungName: 'SCHULUNG', version: '1' }).titel).toBe('[SCHULUNG] TW-ERP')
  })
})

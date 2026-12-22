import { describe, expect, it } from 'vitest'
import { befundText, leeresVorartikelformular, naechsterVorartikel, vorartikelEingabe, vorartikelUrl, type VorartikelAntwort } from './vorartikel'

const antwort = (x: Partial<VorartikelAntwort>): VorartikelAntwort => ({ befund: 'Angelegt', artikel: '50000007', index: 'A', status: 'Vorartikel', hinweise: [], ...x })

describe('Vorartikel (MM05)', () => {
  it('Eingabe ohne Leerzeichen am Rand, leere Kann-Felder als null', () => {
    const f = { ...leeresVorartikelformular(), kunde: ' Kunde A ', zeichnungsnummer: ' FL-1 ', index: 'A', bezeichnung: 'Flansch ', vorlage: 'drehteil', werkstoff: ' ' }
    expect(vorartikelEingabe(f)).toEqual({ kunde: 'Kunde A', zeichnungsnummer: 'FL-1', index: 'A', bezeichnung: 'Flansch', vorlage: 'drehteil', werkstoff: null, kundenSachnummer: null })
  })
  it('nach dem Anlegen bleiben Kunde und Verfahren für das nächste Teil der Anfrage', () => {
    const f = { kunde: 'Kunde A', zeichnungsnummer: 'FL-1', index: 'A', bezeichnung: 'Flansch', vorlage: 'drehteil', werkstoff: 'C45', kundenSachnummer: '1' }
    expect(naechsterVorartikel(f)).toEqual({ ...leeresVorartikelformular(), kunde: 'Kunde A', vorlage: 'drehteil' })
  })
  it('jeder Befund fällt auf: angelegt grün, gefunden als Hinweis mit Nummer', () => {
    expect(befundText(antwort({}))).toMatchObject({ tone: 'positive', title: 'Vorartikel 50000007 angelegt.' })
    expect(befundText(antwort({ befund: 'IndexErgaenzt', index: 'B', hinweise: ['Der Artikel heißt „X“.'] }))).toEqual({
      tone: 'information', title: 'Zeichnung schon bekannt: Artikel 50000007.', text: 'Index B ist als neuer Index ergänzt, kein zweiter Artikel. Der Artikel heißt „X“.',
    })
    expect(befundText(antwort({ befund: 'Gefunden', status: 'Freigegeben' })).text).toContain('bereits freigegeben')
    expect(befundText(antwort({ befund: 'Reaktiviert' })).title).toContain('aus dem Archiv')
  })
  it('Adresse der Liste', () => {
    expect(vorartikelUrl(' FL 1 ', 'Offen')).toBe('/api/material/vorartikel?ansicht=Offen&suche=FL+1')
    expect(vorartikelUrl('', 'Archivvorschlag')).toBe('/api/material/vorartikel?ansicht=Archivvorschlag')
  })
})

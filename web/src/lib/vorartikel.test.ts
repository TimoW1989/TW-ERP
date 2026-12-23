import { describe, expect, it } from 'vitest'
import { befundText, gewichtAus, leeresVorartikelformular, naechsterVorartikel, vorartikelBerichtigung, vorartikelEingabe, vorartikelformularAus, vorartikelUrl, type VorartikelAntwort, type Vorartikelzeile } from './vorartikel'

const antwort = (x: Partial<VorartikelAntwort>): VorartikelAntwort => ({ befund: 'Angelegt', artikel: '50000007', index: 'A', status: 'Vorartikel', hinweise: [], id: 'x', version: 1, gesperrt: false, sperrgrund: null, berichtigbar: true, abweichungen: [], werkstoffvorschlaege: [], ...x })

describe('Vorartikel (MM05)', () => {
  it('Eingabe ohne Leerzeichen am Rand, leere Kann-Felder als null', () => {
    const f = { ...leeresVorartikelformular(), kunde: ' Kunde A ', zeichnungsnummer: ' FL-1 ', index: 'A', bezeichnung: 'Flansch ', vorlage: 'drehteil', werkstoff: ' ' }
    expect(vorartikelEingabe(f)).toEqual({ kunde: 'Kunde A', zeichnungsnummer: 'FL-1', index: 'A', bezeichnung: 'Flansch', vorlage: 'drehteil', werkstoff: null, kundenSachnummer: null, oberflaeche: null, gewichtKg: null })
    expect(vorartikelEingabe({ ...f, oberflaeche: ' brüniert ', gewichtKg: '1.234,5 kg' })).toMatchObject({ oberflaeche: 'brüniert', gewichtKg: 1234.5 })
    expect([gewichtAus('0,15'), gewichtAus(''), gewichtAus('schwer'), gewichtAus('1,2,3')]).toEqual([0.15, null, undefined, undefined])
  })
  it('nach dem Anlegen bleiben Kunde und Verfahren für das nächste Teil der Anfrage', () => {
    const f = { kunde: 'Kunde A', zeichnungsnummer: 'FL-1', index: 'A', bezeichnung: 'Flansch', vorlage: 'drehteil', werkstoff: 'C45', kundenSachnummer: '1', oberflaeche: 'blank', gewichtKg: '1' }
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
  it('eine Sperre steht mit Grund vorn, egal was gefunden wurde', () => {
    expect(befundText(antwort({ befund: 'Gefunden', gesperrt: true, sperrgrund: 'Zeichnung falsch.' }))).toMatchObject({ tone: 'warning', title: 'Artikel 50000007 ist gesperrt: Zeichnung falsch.' })
    expect(befundText(antwort({ befund: 'Reaktiviert', gesperrt: true })).title).toBe('Artikel 50000007 ist gesperrt (ohne Angabe eines Grundes).')
    expect(befundText(antwort({ befund: 'Reaktiviert', gesperrt: true })).text).toContain('aus dem Archiv geholt')
  })
  it('neuer Index am freigegebenen Artikel nennt, wo die Arbeitsvorbereitung ihn findet', () => {
    expect(befundText(antwort({ befund: 'IndexErgaenzt', status: 'Freigegeben' })).text).toContain('„Index offen“')
    expect(befundText(antwort({ befund: 'IndexErgaenzt' })).text).not.toContain('„Index offen“')
  })
  it('Berichtigung schickt nur, was sich geändert hat; Text der Zeichnung geht vor der Nummer', () => {
    const z = { kunde: 'Kunde A', zeichnungsnummer: 'FL-1', index: 'A', bezeichnung: 'Flansch', vorlage: 'drehteil', werkstoffText: '42CrMo4+QT', werkstoffNummer: '1.7225', kundenSachnummer: null, oberflaecheText: null, gewichtZeichnungKg: null } as Vorartikelzeile
    const vorher = vorartikelformularAus(z)
    expect(vorher).toEqual({ kunde: 'Kunde A', zeichnungsnummer: 'FL-1', index: 'A', bezeichnung: 'Flansch', vorlage: 'drehteil', werkstoff: '42CrMo4+QT', kundenSachnummer: '', oberflaeche: '', gewichtKg: '' })
    expect(vorartikelBerichtigung(vorher, { ...vorher, oberflaeche: 'brüniert', gewichtKg: '0,15' }, 3)).toEqual({ version: 3, oberflaeche: 'brüniert', gewichtKg: 0.15 })
    expect(vorartikelBerichtigung(vorher, { ...vorher, bezeichnung: 'Flansch ' }, 3)).toBeNull()
    expect(vorartikelBerichtigung(vorher, { ...vorher, bezeichnung: ' Flansche', werkstoff: '' }, 3)).toEqual({ version: 3, bezeichnung: 'Flansche', werkstoff: '' })
    expect(vorartikelformularAus({ ...z, werkstoffText: null }).werkstoff).toBe('1.7225')
  })
  it('Adresse der Liste', () => {
    expect(vorartikelUrl(' FL 1 ', 'Offen')).toBe('/api/material/vorartikel?ansicht=Offen&suche=FL+1')
    expect(vorartikelUrl('', 'Archivvorschlag')).toBe('/api/material/vorartikel?ansicht=Archivvorschlag')
  })
})

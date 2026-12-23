import { describe, expect, it } from 'vitest'
import type { Aenderung } from './api'
import { pfad, seitencode } from './pfad'
import { adresszeile, leereRolle, leeresPartnerformular, mitTeil, partnerformularZuEingabe, partnerUrl, rollenText, sperrzeile, wirkungstexte, type Adresse, type Partnerstamm, type Sperre } from './partner'
import { berechtigungFuer, hrefFor, parseHash, routeForTcode, tcodeFuer } from './router'

describe('Partner: Texte', () => {
  it('ein Interessent heißt nicht Kunde, aktiv ist der Regelfall ohne Zusatz', () => {
    expect(rollenText([{ rolle: 'Kunde', status: 'Interessent' }, { rolle: 'Lieferant', status: 'Aktiv' }])).toBe('Interessent · Lieferant')
    expect(rollenText([{ rolle: 'Kunde', status: 'Aktiv' }, { rolle: 'Spediteur', status: 'Angefragt' }])).toBe('Kunde · Spediteur (angefragt)')
  })

  it('Adresse in einer Zeile, Land nur im Ausland', () => {
    const a = { strasse: 'Musterweg 1', zusatz: null, plz: '00001', ort: 'Musterstadt', land: 'DE' } as Adresse
    expect(adresszeile(a)).toBe('Musterweg 1, 00001 Musterstadt')
    expect(adresszeile({ ...a, strasse: null, land: 'DK', plz: '0000' })).toBe('DK-0000 Musterstadt')
  })

  it('gleiche Wirkung steht nur einmal da, freie Vorhaben gar nicht', () => {
    expect(wirkungstexte([
      { vorhaben: 'Angebot', zulaessigkeit: 'Gesperrt', meldung: 'Stammsatz gesperrt' }, { vorhaben: 'Auftrag', zulaessigkeit: 'Gesperrt', meldung: 'Stammsatz gesperrt' }, { vorhaben: 'Wareneingang', zulaessigkeit: 'Frei', meldung: null },
    ])).toEqual(['Stammsatz gesperrt'])
  })

  it('Sperre ohne Feldrecht nennt keinen Grund, nur die Frist', () => {
    const stamm = { sperrgruende: [{ wert: 'Qualitaet', text: 'Qualität' }] } as Partnerstamm
    const s = { bis: '2026-12-31' } as Sperre
    expect(sperrzeile({ ...s, sperrgrund: 'Qualitaet', sperrtext: 'Audit offen' }, stamm)).toBe('Qualität · Audit offen · bis 31.12.2026')
    expect(sperrzeile(s, stamm)).toBe('bis 31.12.2026')
  })

  it('Protokoll nennt den Teil', () => {
    const a = { objektart: 'Ansprechpartner', objektschluessel: '100001/2', aktion: 'Geändert' } as Aenderung
    expect(mitTeil(a).teil).toBe('Ansprechpartner 2')
    expect(mitTeil({ ...a, objektart: 'Partner', objektschluessel: '100001' }).teil).toBeUndefined()
  })
})

describe('Partner: Formular', () => {
  it('Zahlen deutsch, Leeres als null, Fehler an der Rolle', () => {
    const f = { ...leeresPartnerformular(), name: 'Muster', rollen: [{ ...leereRolle('Lieferant'), mindestbestellwertEuro: '1.250,50', regelLieferzeitTage: '5' }] }
    const { eingabe, fehler } = partnerformularZuEingabe(f, 3)
    expect(fehler).toEqual({})
    expect(eingabe).toMatchObject({ version: 3, sprache: null, steuerfall: null, betreuerId: null, rollen: [{ mindestbestellwertEuro: 1250.5, regelLieferzeitTage: 5 }] })

    const falsch = partnerformularZuEingabe({ ...f, name: ' ', rollen: [leereRolle('Kunde'), { ...leereRolle('Lieferant'), mindestbestellwertEuro: 'viel', regelLieferzeitTage: '2,5' }] }, 0).fehler
    expect(Object.keys(falsch).sort()).toEqual(['name', 'rollen[1].mindestbestellwertEuro', 'rollen[1].regelLieferzeitTage'])
  })

  it('Mindestauftragswert nur am Kunden; leer folgt dem Standard, 0 ist ein eigener Wert', () => {
    const wert = (rolle: 'Kunde' | 'Lieferant', text: string) => {
      const { eingabe, fehler } = partnerformularZuEingabe({ ...leeresPartnerformular(), name: 'Muster', rollen: [{ ...leereRolle(rolle), mindestauftragswertEuro: text }] }, 1)
      return [(eingabe.rollen as { mindestauftragswertEuro: number | null }[])[0]?.mindestauftragswertEuro, Object.keys(fehler)]
    }
    expect(wert('Kunde', '')).toEqual([null, []])
    expect(wert('Kunde', '0')).toEqual([0, []])
    expect(wert('Kunde', '1.250,50')).toEqual([1250.5, []])
    expect(wert('Kunde', 'viel')).toEqual([NaN, ['rollen[0].mindestauftragswertEuro']])
    expect(wert('Lieferant', '99')).toEqual([null, []])
  })

  it('Adresse der Liste ohne leere Filter', () => {
    expect(partnerUrl({ suche: ' mü ', rolle: 'Kunde', status: '', gesperrte: false, seite: 1 })).toBe('/api/partner?suche=m%C3%BC&rolle=Kunde')
    expect(partnerUrl({ nummern: ['100001', '100002'], gesperrte: true })).toBe('/api/partner?nummern=100001&nummern=100002&gesperrte=true')
  })
})

describe('Partner: Routen', () => {
  it('Transaktionscodes, Adresse und Recht gehören zusammen', () => {
    for (const [code, hash, recht] of [['BP01', '#/partner-anlegen', 'partner.stamm.anlegen'], ['BP02', '#/partner', 'partner.stamm.sehen'], ['BP03', '#/partner-anzeigen', 'partner.stamm.sehen'], ['BP08', '#/partner-einlesen', 'partner.import.ausfuehren'], ['BP09', '#/kunden-zuordnen', 'partner.zuordnung.ausfuehren'], ['OBB8', '#/bedingungen', 'partner.konditionen.sehen']] as const) {
      const r = routeForTcode(`/n${code}`)
      expect(r).not.toBeNull()
      if (!r) continue
      expect(hrefFor(r)).toBe(hash)
      expect(parseHash(hash)).toEqual(r)
      expect(tcodeFuer(r)).toBe(code)
      expect(berechtigungFuer(r)).toBe(recht)
    }
    expect(routeForTcode('BP02 100001')).toEqual({ page: 'partner', nummer: '100001' })
    expect(parseHash('#/t/BP03/100001')).toEqual({ page: 'partner', nummer: '100001', nurAnzeigen: true })
    expect(parseHash(hrefFor({ page: 'partner', nummer: '100001' }))).toEqual({ page: 'partner', nummer: '100001' })
  })

  it('Pfad mit Nummer; ohne Änderungsrecht der Anzeige-Code', () => {
    const t = [{ code: 'BP02', bezeichnung: 'Partner ändern', bereich: 'Partner' }]
    expect(pfad({ page: 'partner', nummer: '100001' }, t, () => true).map((x) => x.text)).toEqual(['Startseite', 'Partner', 'Partner ändern', '100001'])
    expect(seitencode({ page: 'partner', nummer: '100001' }, () => false)).toBe('BP03')
  })
})

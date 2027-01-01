import { describe, expect, it } from 'vitest'
import { berechtigungFuer, hrefFor, parseHash, routeForTcode, startRoute, tcodeFuer, TCODES } from './router'

describe('parseHash', () => {
  it.each([
    ['', 'launchpad'],
    ['#', 'launchpad'],
    ['#/', 'launchpad'],
    ['#/kalkulation', 'kalkulation'],
    ['#/kalkulation/', 'kalkulation'],
    ['#/Kalkulation', 'kalkulation'],
    ['#/unbekannt', 'unbekannt'],
    ['#/kalkulationenx', 'unbekannt'],
    ['#inhalt', 'launchpad'],
  ])('%s → %s', (hash, page) => {
    expect(parseHash(hash).page).toBe(page)
  })
})

describe('hrefFor', () => {
  it('ist die Umkehrung von parseHash', () => {
    for (const page of ['launchpad', 'kalkulation'] as const) expect(parseHash(hrefFor({ page })).page).toBe(page)
    expect(hrefFor({ page: 'kalkulation' })).toBe('#/kalkulation')
    expect(hrefFor({ page: 'launchpad' })).toBe('#/')
  })
})

describe('routeForTcode', () => {
  it.each(['/nKA01', '/NKA01', '/nka01', '  /nKA01  ', 'KA01', 'ka01'])('%s öffnet die Kalkulation', (code) => {
    expect(routeForTcode(code)).toEqual({ page: 'kalkulation' })
  })
  it('erkennt den Code auch mit Leerzeichen nach /n', () => {
    for (const code of ['/n ka31', ' /N  KA31 ', '/nKA31', 'ka31']) expect(routeForTcode(code)).toEqual(routeForTcode('KA31'))
    expect(routeForTcode('KA31')).not.toBeNull()
    expect(routeForTcode('/n CR02 3101')).toEqual({ page: 'arbeitsplatz', nummer: '3101' })
    expect(routeForTcode('/n xyz')).toBeNull()
  })
  it('/n allein führt zum Launchpad', () => {
    expect(routeForTcode('/n')).toEqual({ page: 'launchpad' })
    expect(routeForTcode(' /N ')).toEqual({ page: 'launchpad' })
  })
  it('öffnet KA01 mit Artikel und KA02 mit Version', () => {
    expect(routeForTcode('/nKA01 50000007')).toEqual({ page: 'kalkulation', artikel: '50000007' })
    expect(routeForTcode('KA02 12/3')).toEqual({ page: 'kalkulation-bearbeiten', nummer: 12, version: 3 })
    expect(hrefFor({ page: 'kalkulation-bearbeiten', nummer: 12, version: 3 })).toBe('#/kalkulationen/12/3')
  })

  it.each(['', '/nKA99', 'KA0', '/nKA01X', 'nKA01'])('%s ist unbekannt', (code) => {
    expect(routeForTcode(code)).toBeNull()
  })
})

describe('Anfragen', () => {
  it.each([
    ['#/anfragen', { page: 'anfragen' }, 'KA22'],
    ['#/anfragen-anzeigen', { page: 'anfragen', nurAnzeigen: true }, 'KA23'],
    ['#/anfragen/1000001', { page: 'anfrage', nummer: 1000001 }, 'KA22'],
    ['#/anfragen-anzeigen/1000001', { page: 'anfrage', nummer: 1000001, nurAnzeigen: true }, 'KA23'],
    ['#/anfragen/1000001/3', { page: 'anfrage-position', nummer: 1000001, position: 3 }, 'KA22'],
    ['#/anfragen/1000001/staffel', { page: 'anfrage-staffel', nummer: 1000001 }, 'KA23'],
    ['#/anfrage-anlegen', { page: 'anfrage-anlegen' }, 'KA21'],
  ] as const)('%s', (hash, route, tcode) => {
    expect(parseHash(hash)).toEqual(route)
    expect(hrefFor(route)).toBe(hash)
    expect(tcodeFuer(route)).toBe(tcode)
  })
  it('T-Codes mit Nummer und Position; die Position verlangt das Kalkulieren', () => {
    expect(routeForTcode('/nKA22 1000001')).toEqual({ page: 'anfrage', nummer: 1000001 })
    expect(routeForTcode('ka22 1000001/3')).toEqual({ page: 'anfrage-position', nummer: 1000001, position: 3 })
    expect(routeForTcode('KA23 1000001')).toEqual({ page: 'anfrage', nummer: 1000001, nurAnzeigen: true })
    expect(routeForTcode('KA21')).toEqual({ page: 'anfrage-anlegen' })
    expect(berechtigungFuer({ page: 'anfrage', nummer: 1 })).toBe('kalkulation.anfrage.sehen')
    expect(berechtigungFuer({ page: 'anfrage-position', nummer: 1, position: 1 })).toBe('kalkulation.kalkulation.aendern')
  })
})

describe('Arbeitsplätze', () => {
  it.each([
    ['#/arbeitsplaetze', { page: 'arbeitsplaetze' }],
    ['#/arbeitsplaetze/3101', { page: 'arbeitsplatz', nummer: '3101' }],
    ['#/arbeitsplaetze/AB%2F1', { page: 'arbeitsplatz', nummer: 'AB/1' }],
    ['#/arbeitsplatz-anlegen', { page: 'arbeitsplatz-anlegen' }],
    ['#/arbeitsplatz-anlegen/3201', { page: 'arbeitsplatz-anlegen', vorlage: '3201' }],
    ['#/arbeitsplatz-aendern', { page: 'arbeitsplatz-einstieg' }],
    ['#/betriebskalender', { page: 'betriebskalender' }],
    ['#/schichtmodelle', { page: 'schichtmodelle' }],
  ] as const)('%s', (hash, route) => {
    expect(parseHash(hash)).toEqual(route)
    expect(parseHash(hrefFor(route))).toEqual(route)
  })
  it.each([
    ['/nCR01', { page: 'arbeitsplaetze' }],
    ['cr01', { page: 'arbeitsplaetze' }],
    ['/nCR02', { page: 'arbeitsplatz-einstieg' }],
    ['/nCR02 3101', { page: 'arbeitsplatz', nummer: '3101' }],
    ['/ncr02  abc-1', { page: 'arbeitsplatz', nummer: 'abc-1' }],
    ['/nSCAL', { page: 'betriebskalender' }],
    ['/nOP4A', { page: 'schichtmodelle' }],
  ] as const)('Transaktion %s', (code, route) => {
    expect(routeForTcode(code)).toEqual(route)
  })
  it('CR01 mit Nummer gibt es nicht', () => {
    expect(routeForTcode('/nCR01 3101')).toBeNull()
  })
})

describe('Kalkulation: Routen, Transaktionscodes und Links', () => {
  it.each([
    ['#/kalkulationen', { page: 'kalkulationen' }],
    ['#/kalkulationen/12', { page: 'kalkulation-bearbeiten', nummer: 12 }],
    ['#/kalkulation/vorlage/12', { page: 'kalkulation', vorlage: '12' }],
    ['#/kalkulation/beispiel', { page: 'kalkulation', vorlage: 'beispiel' }],
    ['#/kalkulation/artikel/50000007', { page: 'kalkulation', artikel: '50000007' }],
    ['#/kalkulationen/12/3', { page: 'kalkulation-bearbeiten', nummer: 12, version: 3 }],
    ['#/richtpreise', { page: 'richtpreise' }],
    ['#/materialpreise', { page: 'materialpreise' }],
    ['#/t/KA03', { page: 'kalkulationen' }],
    ['#/t/ka02/7', { page: 'kalkulation-bearbeiten', nummer: 7 }],
    ['#/t/CR02%203101', { page: 'arbeitsplatz', nummer: '3101' }],
    ['#/t/XX99', { page: 'unbekannt', adresse: '/t/XX99' }],
  ] as const)('%s', (hash, route) => {
    expect(parseHash(hash)).toEqual(route)
  })
  it('hrefFor ist die Umkehrung von parseHash', () => {
    for (const r of [{ page: 'kalkulationen' }, { page: 'kalkulation-bearbeiten', nummer: 12 }, { page: 'kalkulation', vorlage: '3' }, { page: 'kalkulation', vorlage: 'beispiel' }, { page: 'kalkulation' }] as const) {
      expect(parseHash(hrefFor(r))).toEqual(r)
    }
  })
  it('/nKA02 12, KA02 ohne Nummer und KA03', () => {
    expect(routeForTcode('/nKA02 12')).toEqual({ page: 'kalkulation-bearbeiten', nummer: 12 })
    expect(routeForTcode('/nka02')).toEqual({ page: 'kalkulationen' })
    expect(routeForTcode('KA03')).toEqual({ page: 'kalkulationen' })
  })
  it('?t=KA03 hat Vorrang vor dem Hash und wird umgeschrieben', () => {
    expect(startRoute('?t=KA03', '#/arbeitsplaetze')).toEqual({ route: { page: 'kalkulationen' }, umschreiben: true })
    expect(startRoute('?t=KA02%2012', '')).toEqual({ route: { page: 'kalkulation-bearbeiten', nummer: 12 }, umschreiben: true })
    expect(startRoute('?t=XX', '#/arbeitsplaetze')).toEqual({ route: { page: 'arbeitsplaetze' }, umschreiben: false })
    expect(startRoute('', '#/kalkulationen')).toEqual({ route: { page: 'kalkulationen' }, umschreiben: false })
  })
})

describe('Schnittwerte (KA11)', () => {
  it('öffnet die Pflege über Hash und Transaktionscode', () => {
    expect(parseHash('#/schnittwerte')).toEqual({ page: 'schnittwerte' })
    expect(routeForTcode('/nka11')).toEqual({ page: 'schnittwerte' })
    expect(hrefFor({ page: 'schnittwerte' })).toBe('#/schnittwerte')
  })
})

describe('Kalkulationsschemata (KS01–KS03)', () => {
  it('Transaktionscodes öffnen Anlegen, Ändern und Anzeigen', () => {
    expect(routeForTcode('/nKS01')).toEqual({ page: 'schema-anlegen' })
    expect(routeForTcode('ks02')).toEqual({ page: 'schemata' })
    expect(routeForTcode('/nks03')).toEqual({ page: 'schemata', nurAnzeigen: true })
  })
  it.each([
    [{ page: 'schemata' } as const, '#/schemata'],
    [{ page: 'schemata', nurAnzeigen: true } as const, '#/schemata-anzeigen'],
    [{ page: 'schema', id: 'a1' } as const, '#/schemata/a1'],
    [{ page: 'schema', id: 'a1', nurAnzeigen: true } as const, '#/schemata-anzeigen/a1'],
    [{ page: 'schema-anlegen' } as const, '#/schema-anlegen'],
    [{ page: 'schema-anlegen', vorlage: 'a1' } as const, '#/schema-anlegen/a1'],
  ])('%o ↔ %s', (route, hash) => {
    expect(hrefFor(route)).toBe(hash)
    expect(parseHash(hash)).toEqual(route)
  })
  it('Rechte und Transaktionscode je Seite', () => {
    expect(berechtigungFuer({ page: 'schemata' })).toBe('kalkulation.schema.sehen')
    expect(berechtigungFuer({ page: 'schema', id: 'x' })).toBe('kalkulation.schema.sehen')
    expect(berechtigungFuer({ page: 'schema-anlegen' })).toBe('kalkulation.schema.aendern')
    expect(tcodeFuer({ page: 'schema', id: 'x', nurAnzeigen: true })).toBe('KS03')
    expect(tcodeFuer({ page: 'schemata' })).toBe('KS02')
    expect(tcodeFuer({ page: 'schema-anlegen' })).toBe('KS01')
  })
})

describe('Kapazitätsübersicht CM01', () => {
  it.each(['/nCM01', 'cm01', '/NCM01'])('%s öffnet die Kapazitätsübersicht', (code) => {
    expect(routeForTcode(code)).toEqual({ page: 'kapazitaet' })
  })
  it('#/kapazitaet und #/t/CM01, Rundreise über hrefFor', () => {
    expect(parseHash('#/kapazitaet')).toEqual({ page: 'kapazitaet' })
    expect(parseHash('#/t/CM01')).toEqual({ page: 'kapazitaet' })
    expect(hrefFor({ page: 'kapazitaet' })).toBe('#/kapazitaet')
    expect(startRoute('?t=CM01', '')).toEqual({ route: { page: 'kapazitaet' }, umschreiben: true })
  })
})

describe('Benutzerverwaltung', () => {
  it.each([
    [{ page: 'benutzer' }, '#/benutzer'],
    [{ page: 'benutzer-detail', id: 'neu' }, '#/benutzer/neu'],
    [{ page: 'rollen' }, '#/rollen'],
    [{ page: 'rolle', id: 'a1' }, '#/rollen/a1'],
    [{ page: 'rolle', id: 'neu', vorlage: 'a1' }, '#/rollen/neu/a1'],
    [{ page: 'passwort' }, '#/passwort'],
  ] as const)('%o ↔ %s', (route, hash) => {
    expect(hrefFor(route)).toBe(hash)
    expect(parseHash(hash)).toEqual(route)
  })
  it('SU01, SU3, PFCG und EX', () => {
    expect(routeForTcode('/nSU01')).toEqual({ page: 'benutzer' })
    expect(routeForTcode('su3')).toEqual({ page: 'passwort' })
    expect(routeForTcode('/nPFCG')).toEqual({ page: 'rollen' })
    expect(routeForTcode('/nEX')).toEqual({ page: 'abmelden' })
  })
})

describe('Update (SPAM)', () => {
  it('Transaktionscode, Direktlink und Recht', () => {
    expect(routeForTcode('/nSPAM')).toEqual({ page: 'update' })
    expect(parseHash('#/t/spam')).toEqual({ page: 'update' })
    expect(parseHash(hrefFor({ page: 'update' }))).toEqual({ page: 'update' })
    expect(tcodeFuer({ page: 'update' })).toBe('SPAM')
    expect(berechtigungFuer({ page: 'update' })).toBe('system.update.ausfuehren')
  })
})

describe('berechtigungFuer und tcodeFuer', () => {
  it('jede Seite außer Launchpad, Profil und Abmelden braucht einen Schlüssel', () => {
    expect(berechtigungFuer({ page: 'launchpad' })).toBeNull()
    expect(berechtigungFuer({ page: 'passwort' })).toBeNull()
    expect(berechtigungFuer({ page: 'kalkulation' })).toBe('kalkulation.kalkulation.anlegen')
    expect(berechtigungFuer({ page: 'kalkulation-bearbeiten', nummer: 1 })).toBe('kalkulation.kalkulation.sehen')
    expect(berechtigungFuer({ page: 'schnittwerte' })).toBe('kalkulation.schnittwerte.sehen')
    expect(berechtigungFuer({ page: 'arbeitsplatz-anlegen' })).toBe('ressourcen.arbeitsplatz.anlegen')
    expect(berechtigungFuer({ page: 'betriebskalender' })).toBe('ressourcen.kalender.sehen')
    expect(berechtigungFuer({ page: 'rollen' })).toBe('system.rollen.sehen')
    expect(berechtigungFuer({ page: 'mandanten' })).toBe('systemverwalter')
  })

  it('jeder Transaktionscode hat eine Seite mit Schlüssel oder ist frei', () => {
    for (const [code, route] of Object.entries(TCODES)) {
      const noetig = berechtigungFuer(route)
      if (!['SU3', 'SM01', 'EX'].includes(code)) expect(noetig, code).toMatch(/^(systemverwalter|[a-z]+\.[a-z]+\.[a-z]+)$/)
    }
  })

  it('nennt den T-Code der Seite', () => {
    expect(tcodeFuer({ page: 'kalkulation' })).toBe('KA01')
    expect(tcodeFuer({ page: 'kalkulation-bearbeiten', nummer: 3 })).toBe('KA02')
    expect(tcodeFuer({ page: 'arbeitsplatz', nummer: '3101' })).toBe('CR02')
    expect(tcodeFuer({ page: 'mandanten' })).toBe('SCC4')
    expect(tcodeFuer({ page: 'launchpad' })).toBeNull()
  })
})

describe('Material (CUNI, MW01/MW02, MM01–MM05) und Nummernkreise (SNRO)', () => {
  it.each([
    ['MM05', { page: 'vorartikel' }],
    ['MM07', { page: 'dubletten' }],
    ['OMB1', { page: 'belegangaben' }],
    ['OMB2', { page: 'zuschnittvorgaben' }],
    ['KA31', { page: 'verschnittplan' }],
    ['/nSNRO', { page: 'nummernkreise' }],
    ['CUNI', { page: 'einheiten' }],
    ['/nMW01', { page: 'werkstoff-anlegen' }],
    ['MW02', { page: 'werkstoffe' }],
    ['/nMW02 EN AW-6082', { page: 'werkstoff', nummer: 'EN AW-6082' }],
    ['MW01 1.0503', { page: 'werkstoff-anlegen', vorlage: '1.0503' }],
    ['MM01', { page: 'artikel-anlegen' }],
    ['/nmm02 30000001', { page: 'artikel', nummer: '30000001' }],
    ['MM03 30000001', { page: 'artikel', nummer: '30000001', nurAnzeigen: true }],
    ['MM01 30000001', { page: 'artikel-anlegen', vorlage: '30000001' }],
    ['/nMM01 pressplatte', { page: 'artikel-anlegen', vorlage: 'pressplatte' }],
    ['MM05 50000004', { page: 'vorartikel-freigeben', nummer: '50000004' }],
  ])('%s', (code, route) => {
    expect(routeForTcode(code)).toEqual(route)
  })

  it.each([
    { page: 'einheiten' },
    { page: 'werkstoffe' },
    { page: 'werkstoff', nummer: 'EN AW-6082' },
    { page: 'werkstoff-anlegen', vorlage: '1.0503' },
    { page: 'artikelliste' },
    { page: 'artikel', nummer: '30000001' },
    { page: 'artikel', nummer: '30000001', nurAnzeigen: true },
    { page: 'artikel-anlegen' },
    { page: 'vorartikel' },
    { page: 'vorartikel-freigeben', nummer: '50000004' },
    { page: 'artikel-anlegen', vorlage: 'pressplatte' },
    { page: 'chargen', nurAnzeigen: false, artikel: '30000001' },
    { page: 'chargen', nurAnzeigen: true, artikel: '30000001' },
    { page: 'nummernkreise' },
  ] as const)('hrefFor und parseHash: $page', (route) => {
    expect(parseHash(hrefFor(route))).toEqual(route)
  })

  it('Rechte und Transaktionscodes je Seite', () => {
    expect(berechtigungFuer({ page: 'einheiten' })).toBe('system.mengeneinheit.sehen')
    expect(berechtigungFuer({ page: 'werkstoff-anlegen' })).toBe('material.werkstoff.anlegen')
    expect(berechtigungFuer({ page: 'artikel', nummer: '1', nurAnzeigen: true })).toBe('material.artikel.sehen')
    expect(berechtigungFuer({ page: 'artikel-anlegen' })).toBe('material.artikel.anlegen')
    expect(berechtigungFuer({ page: 'vorartikel' })).toBe('material.vorartikel.anlegen')
    expect(berechtigungFuer({ page: 'vorartikel-freigeben', nummer: '1' })).toBe('material.artikel.freigeben')
    expect(tcodeFuer({ page: 'vorartikel-freigeben', nummer: '1' })).toBe('MM05')
    expect(berechtigungFuer({ page: 'nummernkreise' })).toBe('system.nummernkreis.sehen')
    expect([tcodeFuer({ page: 'vorartikel' }), tcodeFuer({ page: 'nummernkreise' })]).toEqual(['MM05', 'SNRO'])
    expect(tcodeFuer({ page: 'artikel', nummer: '1' })).toBe('MM02')
    expect(tcodeFuer({ page: 'artikel', nummer: '1', nurAnzeigen: true })).toBe('MM03')
    expect(tcodeFuer({ page: 'werkstoff', nummer: '1' })).toBe('MW02')
    expect(tcodeFuer({ page: 'einheiten' })).toBe('CUNI')
  })
})

describe('Chargen (MSC1–MSC3, MB56)', () => {
  it.each([
    ['MSC1', { page: 'charge-anlegen' }],
    ['/nMSC1 26-000003', { page: 'charge-anlegen', eltern: '26-000003' }],
    ['MSC2', { page: 'chargen' }],
    ['msc2 26-000006', { page: 'charge', nummer: '26-000006' }],
    ['/nMSC3', { page: 'chargen', nurAnzeigen: true }],
    ['MSC3 26-000006', { page: 'charge', nummer: '26-000006', nurAnzeigen: true }],
    ['MB56', { page: 'verwendung' }],
    ['/nMB56 26-000001', { page: 'verwendung', nummer: '26-000001' }],
  ])('%s', (code, route) => {
    expect(routeForTcode(code)).toEqual(route)
  })

  it.each([
    { page: 'chargen' },
    { page: 'chargen', nurAnzeigen: true },
    { page: 'charge', nummer: '26-000006' },
    { page: 'charge', nummer: '26-000006', nurAnzeigen: true },
    { page: 'charge-anlegen' },
    { page: 'charge-anlegen', eltern: '26-000003' },
    { page: 'verwendung' },
    { page: 'verwendung', nummer: '26-000001' },
  ] as const)('hrefFor und parseHash: $page', (route) => {
    expect(parseHash(hrefFor(route))).toEqual(route)
  })

  it('Rechte und Transaktionscodes je Seite', () => {
    expect(berechtigungFuer({ page: 'charge', nummer: '1', nurAnzeigen: true })).toBe('material.charge.sehen')
    expect(berechtigungFuer({ page: 'verwendung' })).toBe('material.charge.sehen')
    expect(berechtigungFuer({ page: 'charge-anlegen' })).toBe('material.charge.anlegen')
    expect(tcodeFuer({ page: 'charge', nummer: '1' })).toBe('MSC2')
    expect(tcodeFuer({ page: 'charge', nummer: '1', nurAnzeigen: true })).toBe('MSC3')
    expect(tcodeFuer({ page: 'chargen', nurAnzeigen: true })).toBe('MSC3')
    expect(tcodeFuer({ page: 'charge-anlegen', eltern: '1' })).toBe('MSC1')
    expect(tcodeFuer({ page: 'verwendung', nummer: '1' })).toBe('MB56')
  })
})

describe('Betriebsmittel (CF01–CF03) und Energiepreise (OP4E)', () => {
  it.each([
    ['CF01', { page: 'betriebsmittel-anlegen' }],
    ['/nCF01 BM-00003', { page: 'betriebsmittel-anlegen', vorlage: 'BM-00003' }],
    ['CF02', { page: 'betriebsmittelliste' }],
    ['cf02 BM-00006', { page: 'betriebsmittel', nummer: 'BM-00006' }],
    ['/nCF03', { page: 'betriebsmittelliste', nurAnzeigen: true }],
    ['CF03 BM-00006', { page: 'betriebsmittel', nummer: 'BM-00006', nurAnzeigen: true }],
    ['/nOP4E', { page: 'energiepreise' }],
    ['OP4P', { page: 'presszeiten' }],
  ])('%s', (code, route) => {
    expect(routeForTcode(code)).toEqual(route)
  })

  it.each([
    { page: 'betriebsmittelliste' },
    { page: 'betriebsmittelliste', nurAnzeigen: true },
    { page: 'betriebsmittel', nummer: 'BM-00006' },
    { page: 'betriebsmittel', nummer: 'BM-00006', nurAnzeigen: true },
    { page: 'betriebsmittel-anlegen' },
    { page: 'betriebsmittel-anlegen', vorlage: 'BM-00001' },
    { page: 'energiepreise' },
    { page: 'presszeiten' },
  ] as const)('hrefFor und parseHash: $page', (route) => {
    expect(parseHash(hrefFor(route))).toEqual(route)
  })

  it('Rechte und Transaktionscodes je Seite', () => {
    expect(berechtigungFuer({ page: 'betriebsmittel', nummer: '1', nurAnzeigen: true })).toBe('ressourcen.betriebsmittel.sehen')
    expect(berechtigungFuer({ page: 'betriebsmittelliste' })).toBe('ressourcen.betriebsmittel.sehen')
    expect(berechtigungFuer({ page: 'betriebsmittel-anlegen' })).toBe('ressourcen.betriebsmittel.anlegen')
    expect(berechtigungFuer({ page: 'energiepreise' })).toBe('ressourcen.stammdaten.sehen')
    expect(tcodeFuer({ page: 'betriebsmittel', nummer: '1' })).toBe('CF02')
    expect(tcodeFuer({ page: 'betriebsmittelliste', nurAnzeigen: true })).toBe('CF03')
    expect(tcodeFuer({ page: 'betriebsmittel-anlegen', vorlage: '1' })).toBe('CF01')
    expect(tcodeFuer({ page: 'energiepreise' })).toBe('OP4E')
    expect(berechtigungFuer({ page: 'presszeiten' })).toBe('ressourcen.arbeitsplatz.sehen')
    expect(tcodeFuer({ page: 'presszeiten' })).toBe('OP4P')
    expect(parseHash('#/t/CF03/BM-00006')).toEqual({ page: 'betriebsmittel', nummer: 'BM-00006', nurAnzeigen: true })
  })
})

describe('Fertigung', () => {
  it.each([
    ['CO01', { page: 'fertigungsauftrag-anlegen' }, 'fertigung.auftrag.anlegen'], ['CO02', { page: 'fertigungsauftraege' }, 'fertigung.auftrag.sehen'], ['CO05', { page: 'fertigungsauftraege' }, 'fertigung.auftrag.sehen'],
    ['CO03', { page: 'fertigungsauftraege', nurAnzeigen: true }, 'fertigung.auftrag.sehen'], ['CO11', { page: 'rueckmelden' }, 'fertigung.rueckmeldung.melden'], ['OCO1', { page: 'fertigung-einstellen' }, 'fertigung.auftrag.sehen'],
    ['/nCO02 4000001', { page: 'fertigungsauftrag', nummer: '4000001' }, 'fertigung.auftrag.sehen'], ['co03 4000001', { page: 'fertigungsauftrag', nummer: '4000001', nurAnzeigen: true }, 'fertigung.auftrag.sehen'],
  ] as const)('%s führt zur Seite, und ihre Adresse zurück', (code, route, recht) => {
    expect(routeForTcode(code)).toEqual(route)
    expect(parseHash(hrefFor(route))).toEqual(route)
    expect(berechtigungFuer(route)).toBe(recht)
  })
})

describe('Prüfmittel', () => {
  it.each([
    ['PM01', { page: 'pruefmittel-anlegen' }, 'pruefmittel.pruefmittel.anlegen'], ['PM02', { page: 'pruefmittelliste' }, 'pruefmittel.pruefmittel.sehen'], ['PM05', { page: 'pruefmittelliste' }, 'pruefmittel.pruefmittel.sehen'],
    ['PM03', { page: 'pruefmittelliste', nurAnzeigen: true }, 'pruefmittel.pruefmittel.sehen'], ['PM13', { page: 'kalibrierung' }, 'pruefmittel.pruefmittel.sehen'], ['OPM1', { page: 'pruefmittel-einstellen' }, 'pruefmittel.pruefmittel.sehen'],
    ['PM21', { page: 'pruefmittelausgabe' }, 'pruefmittel.ausgabe.buchen'], ['PM31', { page: 'sendungen' }, 'pruefmittel.sendung.bearbeiten'], ['pm31 PS-2027-00001', { page: 'sendung', nummer: 'PS-2027-00001' }, 'pruefmittel.sendung.bearbeiten'],
    ['PM11', { page: 'messprotokoll' }, 'pruefmittel.kalibrierung.erfassen'], ['pm11 PM-00002', { page: 'messprotokoll', nummer: 'PM-00002' }, 'pruefmittel.kalibrierung.erfassen'],
    ['PM01 PM-00001', { page: 'pruefmittel-anlegen', vorlage: 'PM-00001' }, 'pruefmittel.pruefmittel.anlegen'], ['/nPM02 PM-00001', { page: 'pruefmittel', nummer: 'PM-00001' }, 'pruefmittel.pruefmittel.sehen'],
    ['pm03 BM-00007', { page: 'pruefmittel', nummer: 'BM-00007', nurAnzeigen: true }, 'pruefmittel.pruefmittel.sehen'], ['PM13 KV-2027-00001', { page: 'kalibrierung', nummer: 'KV-2027-00001' }, 'pruefmittel.pruefmittel.sehen'],
  ] as const)('%s führt zur Seite, und ihre Adresse zurück', (code, route, recht) => {
    expect(routeForTcode(code)).toEqual(route)
    expect(parseHash(hrefFor(route))).toEqual(route)
    expect(berechtigungFuer(route)).toBe(recht)
  })
})

describe('Qualität', () => {
  it.each([
    ['QM01', { page: 'befund-anlegen' }, 'qualitaet.befund.melden'], ['QM02', { page: 'qualitaetsliste' }, 'qualitaet.befund.sehen'], ['QM03', { page: 'qualitaetsliste', nurAnzeigen: true }, 'qualitaet.befund.sehen'],
    ['QM05', { page: 'qualitaetsliste' }, 'qualitaet.befund.sehen'], ['OQM1', { page: 'qualitaet-einstellen' }, 'qualitaet.befund.sehen'], ['QM01 4000001', { page: 'befund-anlegen', auftrag: '4000001' }, 'qualitaet.befund.melden'],
    ['/nQM02 qb-2027-00001', { page: 'befund', nummer: 'QB-2027-00001' }, 'qualitaet.befund.sehen'], ['qm03 QR-2027-00001', { page: 'reklamation', nummer: 'QR-2027-00001', nurAnzeigen: true }, 'qualitaet.befund.sehen'],
  ] as const)('%s führt zur Seite, und ihre Adresse zurück', (code, route, recht) => {
    expect(routeForTcode(code)).toEqual(route)
    expect(parseHash(hrefFor(route))).toEqual(route)
    expect(berechtigungFuer(route)).toBe(recht)
  })

  it('die drei Listen haben je eine Adresse zum Bearbeiten und zum Anzeigen', () => {
    for (const [adresse, route] of [
      ['#/reklamationen', { page: 'qualitaetsliste', bereich: 'reklamationen' }], ['#/massnahmen-anzeigen', { page: 'qualitaetsliste', bereich: 'massnahmen', nurAnzeigen: true }], ['#/reklamationen-anzeigen', { page: 'qualitaetsliste', bereich: 'reklamationen', nurAnzeigen: true }],
    ] as const) {
      expect(parseHash(adresse)).toEqual(route)
      expect(hrefFor(route)).toBe(adresse)
    }
  })
})

describe('Werkzeuge', () => {
  it.each([
    ['WZ01', { page: 'werkzeugkomponente-anlegen' }, 'werkzeuge.stamm.aendern'], ['WZ02', { page: 'werkzeugbestand' }, 'werkzeuge.stamm.sehen'], ['WZ05', { page: 'werkzeugbestand' }, 'werkzeuge.stamm.sehen'],
    ['WZ03', { page: 'werkzeugbestand', nurAnzeigen: true }, 'werkzeuge.stamm.sehen'], ['WZ11', { page: 'komplettwerkzeug-anlegen' }, 'werkzeuge.stamm.aendern'], ['WZ12', { page: 'komplettwerkzeuge' }, 'werkzeuge.stamm.sehen'],
    ['WZ13', { page: 'komplettwerkzeuge', nurAnzeigen: true }, 'werkzeuge.stamm.sehen'], ['WZ21', { page: 'werkzeugliste-anlegen' }, 'werkzeuge.liste.aendern'], ['WZ22', { page: 'werkzeuglisten' }, 'werkzeuge.stamm.sehen'],
    ['WZ23', { page: 'werkzeuglisten', nurAnzeigen: true }, 'werkzeuge.stamm.sehen'], ['WZ51', { page: 'werkzeuge-bestellen' }, 'werkzeuge.bestellung.vorschlagen'], ['OWZ1', { page: 'werkzeuge-einstellen' }, 'werkzeuge.stamm.sehen'],
    ['WZ01 WK-000001', { page: 'werkzeugkomponente-anlegen', vorlage: 'WK-000001' }, 'werkzeuge.stamm.aendern'], ['/nWZ02 WK-000001', { page: 'werkzeugkomponente', nummer: 'WK-000001' }, 'werkzeuge.stamm.sehen'],
    ['wz03 WK-000001', { page: 'werkzeugkomponente', nummer: 'WK-000001', nurAnzeigen: true }, 'werkzeuge.stamm.sehen'], ['WZ12 T-10001', { page: 'komplettwerkzeug', nummer: 'T-10001' }, 'werkzeuge.stamm.sehen'],
    ['WZ23 WL-00001', { page: 'werkzeugliste', nummer: 'WL-00001', nurAnzeigen: true }, 'werkzeuge.stamm.sehen'],
    ['WZ25', { page: 'ruesten' }, 'werkzeuge.ruesten.buchen'], ['WZ27', { page: 'werkzeugmagazin' }, 'werkzeuge.stamm.sehen'], ['WZ31', { page: 'werkzeugausgabe' }, 'werkzeuge.ruesten.buchen'],
    ['WZ25 4000003/0010', { page: 'ruesten', code: '4000003/0010' }, 'werkzeuge.ruesten.buchen'], ['/nWZ27 2101', { page: 'werkzeugmagazin', arbeitsplatz: '2101' }, 'werkzeuge.stamm.sehen'], ['wz31 h-00003', { page: 'werkzeugausgabe', code: 'H-00003' }, 'werkzeuge.ruesten.buchen'],
  ] as const)('%s führt zur Seite, und ihre Adresse zurück', (code, route, recht) => {
    expect(routeForTcode(code)).toEqual(route)
    expect(parseHash(hrefFor(route))).toEqual(route)
    expect(berechtigungFuer(route)).toBe(recht)
  })

  it('eine bestimmte Version und die Tabelle haben eine eigene Adresse', () => {
    for (const route of [{ page: 'werkzeugliste', nummer: 'WL-00001', version: 2 }, { page: 'werkzeugliste', nummer: 'WL-00001', version: 2, nurAnzeigen: true }, { page: 'werkzeugkomponenten-einlesen' }] as const) expect(parseHash(hrefFor(route))).toEqual(route)
  })
})

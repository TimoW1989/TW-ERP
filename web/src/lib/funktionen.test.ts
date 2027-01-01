import { afterEach, describe, expect, it, vi } from 'vitest'
import { ANLEGERECHTE, erwarteteCodes, FUNKTIONSRECHTE } from '../testdaten/funktionsrechte'
import { testIch } from '../testdaten/ich'
import { aufSpalten, erlaubteFunktionen, FUNKTIONEN, haeufigeFunktionen, merkeOffeneGruppen, offeneGruppen, verzeichnis, vorschlaege, type Gruppenteil, type GruppenId, type Verzeichnisgruppe } from './funktionen'
import { berechtigungFuer, hrefFor, TCODES } from './router'

const codes = (rechte: string[], systemverwalter = false) => erlaubteFunktionen(testIch(rechte, systemverwalter)).map((f) => f.tcode).sort()
const plus = (rechte: string[]) => erlaubteFunktionen(testIch(rechte)).flatMap((f) => f.anlegen?.tcode ?? []).sort()
const haeufig = (rechte: string[]) => { const ich = testIch(rechte); return haeufigeFunktionen(ich, erlaubteFunktionen(ich)).map((f) => f.tcode) }

afterEach(() => vi.unstubAllGlobals())

describe('Funktionskatalog', () => {
  it('Qualität zählt beantragte Freigaben nicht doppelt und jedem nur, was er tun kann', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ zeilen: [], zahlen: { Offen: 3, Beantragt: 1, Gesperrt: 0 } }), { status: 200, headers: { 'Content-Type': 'application/json' } })))
    const zahl = async (rechte: string[]) => FUNKTIONEN.find((f) => f.tcode === 'QM05')!.zaehler!(new AbortController().signal, testIch(rechte))
    const [entscheiden, erteilen] = ['qualitaet.befund.entscheiden', 'qualitaet.sonderfreigabe.erteilen']
    expect(await zahl([entscheiden, erteilen])).toMatchObject({ zahl: 3, text: '2 zu entscheiden, 1 freizugeben' })
    expect(await zahl([entscheiden])).toMatchObject({ zahl: 2, text: '2 zu entscheiden' })
    expect(await zahl([])).toBeNull()
  })

  it('jede Seite mit Transaktionscode, die ohne Nummer aufgeht, steht im Katalog', () => {
    // Abmelden ist keine Seite; CR02 fragt nur nach der Nummer und steht als „Arbeitsplätze“ (CR01) im Katalog.
    const ausnahmen = ['abmelden', 'arbeitsplatz-einstieg']
    const drin = new Set(FUNKTIONEN.flatMap((f) => [f.route.page, ...(f.anlegen ? [f.anlegen.route.page] : [])]))
    expect(Object.entries(TCODES).filter(([, r]) => !drin.has(r.page) && !ausnahmen.includes(r.page)).map(([c]) => c)).toEqual([])
  })

  it('Kürzel und Seite passen zusammen, jede Funktion steht einmal, und die Tabelle der Rechte ist vollständig', () => {
    for (const f of FUNKTIONEN) {
      expect(TCODES[f.tcode]?.page, f.tcode).toBe(f.route.page)
      if (f.anlegen) expect(TCODES[f.anlegen.tcode]?.page, f.anlegen.tcode).toBe(f.anlegen.route.page)
    }
    // Rahmen (VA42) sind dieselbe Seite wie Aufträge, mit anderem Inhalt.
    expect(new Set(FUNKTIONEN.map((f) => hrefFor(f.route))).size).toBe(FUNKTIONEN.length)
    expect(new Set(FUNKTIONEN.map((f) => f.titel)).size).toBe(FUNKTIONEN.length)
    expect(FUNKTIONEN.map((f) => f.tcode).sort()).toEqual(Object.keys(FUNKTIONSRECHTE).sort())
    expect(FUNKTIONEN.flatMap((f) => f.anlegen?.tcode ?? []).sort()).toEqual(Object.keys(ANLEGERECHTE).sort())
  })

  it('jedes Recht für sich zeigt genau seine Funktionen', () => {
    for (const recht of new Set(Object.values(FUNKTIONSRECHTE).filter((r) => r !== '' && r !== 'systemverwalter')))
      for (const sv of [false, true]) expect(codes([recht], sv), `${recht} ${sv}`).toEqual(erwarteteCodes(FUNKTIONSRECHTE, [recht], sv))
    for (const recht of new Set(Object.values(ANLEGERECHTE)))
      expect(plus([recht, ...Object.values(FUNKTIONSRECHTE)]), recht).toEqual(erwarteteCodes(ANLEGERECHTE, [recht, ...Object.values(FUNKTIONSRECHTE)], false))
  })

  it('nichts fehlt mehr aus Platzgründen: die fünf früheren Ausnahmen', () => {
    expect(codes(['pruefmittel.pruefmittel.sehen', 'werkzeuge.stamm.sehen', 'ressourcen.betriebsmittel.aendern'])).toEqual(expect.arrayContaining(['PM05', 'WZ05']))
    expect(codes(['fertigung.rueckmeldung.melden', 'fertigung.auftrag.aendern'])).toContain('CO11')
    expect(codes(['kalkulation.kalkulation.sehen'])).toContain('KA14')
    expect(codes(['system.update.ausfuehren', 'system.benutzer.sehen'], true)).toEqual(expect.arrayContaining(['SU3', 'SM01', 'SPAM']))
  })

  it('ohne Datenbank gibt es kein Passwort zu ändern', () => {
    expect(erlaubteFunktionen({ ...testIch([]), art: 'gast' }).map((f) => f.tcode)).toEqual([])
    expect(erlaubteFunktionen(null)).not.toContainEqual(expect.objectContaining({ tcode: 'SU3' }))
  })

  it('„Module“ steht nur bei dem, der Benutzer verwaltet; öffnen kann sie jeder mit dem Kürzel', () => {
    expect(codes(['fertigung.rueckmeldung.melden'])).toEqual(['CO11', 'SU3'])
    expect(codes(['system.benutzer.sehen'])).toEqual(['SM01', 'SU01', 'SU3'])
    expect(berechtigungFuer({ page: 'module' })).toBeNull()
  })

  it('wer nur ansehen darf, liest nichts vom Ändern', () => {
    const texte = (rechte: string[]) => new Map(erlaubteFunktionen(testIch(rechte)).map((f) => [f.tcode, f.text]))
    const sehen = ['kalkulation.kalkulation.sehen', 'material.artikel.sehen', 'fertigung.auftrag.sehen', 'pruefmittel.pruefmittel.sehen', 'werkzeuge.stamm.sehen', 'auftrag.auftrag.sehen', 'angebot.angebot.sehen']
    for (const c of ['KA03', 'MM03', 'CO05', 'PM05', 'WZ05', 'VA05', 'VA22']) expect(texte(sehen).get(c), c).not.toMatch(/ändern|freigeben|sperren|buchen|annehmen|anlegen/i)
    expect(texte([...sehen, 'material.artikel.aendern']).get('MM03')).toBe('Suchen, ändern, Umrechnung prüfen')
  })
})

describe('Häufig', () => {
  const alle = Object.values(FUNKTIONSRECHTE).filter(Boolean)
  it('höchstens acht, nur Erlaubtes, nichts zum Einrichten', () => {
    expect(haeufig(alle)).toHaveLength(8)
    expect(haeufig(['material.artikel.sehen', 'material.werkstoff.sehen'])).toEqual(['MM03'])
    expect(haeufig([])).toEqual([])
  })

  it('je nach Aufgabe: Vertrieb, Arbeitsvorbereitung, Kalkulation, Qualität, Prüfmittel', () => {
    const lesen = alle.filter((r) => r.endsWith('.sehen') && !r.startsWith('system.'))
    expect(haeufig([...lesen, 'angebot.angebot.anlegen']).slice(0, 3)).toEqual(['KA22', 'VA22', 'VA25'])
    expect(haeufig([...lesen, 'fertigung.auftrag.aendern', 'fertigung.rueckmeldung.melden']).slice(0, 3)).toEqual(['VA05', 'CO05', 'CM01'])
    expect(haeufig([...lesen, 'kalkulation.kalkulation.freigeben']).slice(0, 3)).toEqual(['KA22', 'KA03', 'VK33'])
    expect(haeufig([...lesen, 'qualitaet.befund.melden', 'qualitaet.sonderfreigabe.erteilen']).slice(0, 3)).toEqual(['QM05', 'QM01', 'PM05'])
    expect(haeufig([...lesen.filter((r) => !r.startsWith('qualitaet.')), 'pruefmittel.kalibrierung.abschliessen']).slice(0, 2)).toEqual(['PM05', 'PM13'])
    expect(haeufig([...lesen, 'pruefmittel.ausgabe.buchen', 'pruefmittel.sendung.bearbeiten', 'pruefmittel.kalibrierung.abschliessen']).slice(0, 3)).toEqual(['PM05', 'PM21', 'PM31'])
  })

  it('Werkstatt: kurz, mit „Rückmelden“ zuerst', () => {
    expect(haeufig(['fertigung.rueckmeldung.melden', 'fertigung.auftrag.sehen', 'werkzeuge.stamm.sehen', 'material.artikel.sehen'])).toEqual(['CO11', 'CO05', 'WZ05'])
    // Der Werker meldet einen Befund, entscheiden tut ihn der Meister.
    expect(haeufig(['fertigung.rueckmeldung.melden', 'qualitaet.befund.melden'])).toEqual(['CO11', 'QM01'])
    expect(haeufig(['fertigung.rueckmeldung.melden', 'qualitaet.befund.melden', 'qualitaet.befund.sehen'])).toEqual(['CO11', 'QM05', 'QM01'])
  })
})

describe('Verzeichnis', () => {
  const gruppe = (id: string, zeilen: number): Verzeichnisgruppe => ({ id: id as Verzeichnisgruppe['id'], titel: id, funktionen: FUNKTIONEN.slice(0, zeilen), einrichten: [] })
  const ids = (satz: Verzeichnisgruppe[][]) => satz.map((s) => s.map((g) => g.id).join(''))

  it('leere Gruppen entfallen, Einrichten steht getrennt', () => {
    const v = verzeichnis(erlaubteFunktionen(testIch(['material.artikel.sehen'])))
    expect(v.map((g) => [g.titel, g.funktionen.map((f) => f.tcode), g.einrichten.map((f) => f.tcode)])).toEqual([['Material und Partner', ['MM03'], ['OMB1']], ['System', [], ['SU3']]])
  })

  it('Spalten: Reihenfolge bleibt, die längste ist so kurz wie möglich', () => {
    const g = [gruppe('a', 4), gruppe('b', 4), gruppe('c', 8), gruppe('d', 1)]
    expect(ids(aufSpalten(g, 1))).toEqual(['abcd'])
    expect(ids(aufSpalten(g, 2))).toEqual(['ab', 'cd'])
    expect(ids(aufSpalten([gruppe('a', 4), gruppe('b', 4), gruppe('c', 7), gruppe('d', 7)], 3))).toEqual(['ab', 'c', 'd'])
    expect(ids(aufSpalten(g, 9))).toHaveLength(4)
    expect(aufSpalten([], 3)).toEqual([])
  })

  // Zeile 28 px mit der Maus, 44 px mit dem Finger.
  const teile = (satz: Gruppenteil[][]) => satz.map((s) => s.map((g) => `${g.id}${g.weiter ? '+' : ''}${g.funktionen.length + Math.min(1, g.einrichten.length)}`).join(' '))
  const hoehe = (satz: Gruppenteil[][], zeile: number) => Math.max(...satz.map((s) => s.reduce((h, g) => h + 32 + zeile * (g.funktionen.length + Math.min(1, g.einrichten.length)), 0)))

  it('eine lange Gruppe wird erst geteilt, wenn sonst keine Zeile Reserve bleibt', () => {
    const g = [gruppe('a', 2), gruppe('b', 10), gruppe('c', 2)]
    // Ganz: 36 + 10 × 28 = 316, mit einer Zeile Reserve 344.
    expect(teile(aufSpalten(g, 4, { platz: 344, zeile: 28, kopf: 36 }))).toEqual(['a2', 'b10', 'c2'])
    // Vier Spalten: a, b5, b+5, c; die längste hat 36 + 5 × 28 = 176.
    expect(teile(aufSpalten(g, 4, { platz: 343, zeile: 28, kopf: 36 }))).toEqual(['a2', 'b5', 'b+5', 'c2'])
    expect(aufSpalten(g, 4, { platz: 343, zeile: 28, kopf: 36 }).flatMap((s) => s.flatMap((x) => x.funktionen))).toEqual(g.flatMap((x) => x.funktionen))
    // Passt es auch geteilt nicht (Telefon, kleines Tablet), bleibt jede Gruppe beisammen.
    expect(teile(aufSpalten(g, 4, { platz: 175, zeile: 28, kopf: 36 }))).toEqual(['a2', 'b10', 'c2'])
    expect(teile(aufSpalten(g, 1, { platz: 343, zeile: 28, kopf: 36 }))).toEqual(['a2 b10 c2'])
    // Unter sechs Zeilen nie, und nie steht eine Zeile allein.
    expect(teile(aufSpalten([gruppe('a', 5)], 2, { platz: 180, zeile: 28, kopf: 36 }))).toEqual(['a5'])
    expect(teile(aufSpalten([gruppe('a', 6)], 2, { platz: 220, zeile: 28, kopf: 36 }))).toEqual(['a3', 'a+3'])
  })

  it('„Einrichten“ bleibt beim Teilen am Ende der Gruppe', () => {
    const g: Verzeichnisgruppe = { ...gruppe('a', 7), einrichten: FUNKTIONEN.slice(20, 22) }
    expect(aufSpalten([g], 2, { platz: 250, zeile: 28, kopf: 36 }).flat().map((x) => [x.weiter ?? false, x.funktionen.length, x.einrichten.length])).toEqual([[false, 4, 0], [true, 3, 2]])
  })

  // Die Maße gegenüber der echten Seite prüft e2e/startseite.spec.ts.
  it.each([['1707×960 mit dem Finger', 6, { platz: 519, zeile: 44, kopf: 32 }], ['1366×768 mit der Maus', 5, { platz: 375, zeile: 28, kopf: 32 }]] as const)('alle Funktionen und eine weitere in jeder Gruppe (als Nächstes VA41) passen auf %s', (_, spalten, mass) => {
    const mit = (mehr: Partial<Record<GruppenId, number>>) => verzeichnis(FUNKTIONEN).map((g) => ({ ...g, funktionen: [...g.funktionen, ...FUNKTIONEN.slice(0, mehr[g.id] ?? 0)] }))
    const hoch = (mehr: Partial<Record<GruppenId, number>>) => hoehe(aufSpalten(mit(mehr), spalten, mass), mass.zeile)
    expect(hoch({}) + mass.zeile, 'heute').toBeLessThanOrEqual(mass.platz)
    for (const { id } of verzeichnis(FUNKTIONEN)) expect(hoch({ [id]: 1 }), id).toBeLessThanOrEqual(mass.platz)
  })

  it('aufgeklapptes Einrichten merkt sich der Browser je Benutzer und Mandant; Kaputtes stört nicht', () => {
    const m = new Map<string, string>()
    const s = { getItem: (k: string) => m.get(k) ?? null, setItem: (k: string, v: string) => void m.set(k, v) }
    const ich = testIch([])
    merkeOffeneGruppen(s, ich, ['material', 'preise'])
    expect(offeneGruppen(s, ich)).toEqual(['preise', 'material'])
    expect(offeneGruppen(s, { ...ich, benutzer: { ...ich.benutzer, id: 'u2' } })).toEqual([])
    expect(offeneGruppen(s, { ...ich, mandant: { ...ich.mandant, nummer: '100' } })).toEqual([])
    expect(offeneGruppen({ getItem: () => '{kaputt', setItem: () => undefined }, ich)).toEqual([])
    expect(() => merkeOffeneGruppen({ getItem: () => null, setItem: () => { throw new Error('voll') } }, ich, ['preise'])).not.toThrow()
  })
})

describe('Vorschläge im Befehlsfeld', () => {
  const alles = testIch([...Object.values(FUNKTIONSRECHTE), ...Object.values(ANLEGERECHTE)].filter(Boolean))
  const finde = (eingabe: string, ich = alles) => vorschlaege(eingabe, erlaubteFunktionen(ich)).map((v) => v.tcode)

  it('nach Namen, Wortanfang zuerst', () => {
    expect(finde('schn').slice(0, 3)).toEqual(['KA11', 'KA31', 'OMB2'])
    expect(finde('ANGEBOT').slice(0, 2).sort()).toEqual(['VA21', 'VA22'])
    expect(finde('dublette')).toEqual(['MM07'])
    expect(finde('preise ändern')[0]).toBe('VK15')
  })

  it('gemeinsame Suchregel: Umschrift und mehrere Wörter in jeder Reihenfolge', () => {
    expect(finde('pruefmittel')).toEqual(expect.arrayContaining(['PM05', 'PM01', 'OPM1']))
    expect(finde('anlegen partner')).toEqual(['BP01'])
  })

  it('Kürzel und ein Wort aus der Beschreibung', () => {
    expect(finde('ks0')).toEqual(['KS02', 'KS01'])
    expect(finde('feiertag')).toEqual(['SCAL'])
  })

  it('nur Erlaubtes, höchstens acht, nichts zu Nummern, Etiketten und Befehlen', () => {
    expect(finde('schn', testIch(['kalkulation.verschnitt.rechnen']))).toEqual(['KA31'])
    expect(finde('en')).toHaveLength(8)
    for (const e of ['', 's', '50000005', '26-000010', '/nKA22', '/n', '?', 'PM-00001', 'BM-00002', 'WK-00001', 'T-10001', 'VA05 Halteplatte', '1.0503']) expect(finde(e), e).toEqual([])
  })
})

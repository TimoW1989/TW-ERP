import { describe, expect, it } from 'vitest'
import { folgeAusZeilen, folgeZu, zeilenAusFolge, zeilenAusKopie, type Arbeitsgangfolge, type Folgenzeile } from './arbeitsgangfolgen'
import { formularZuAuftrag, leereAgZeile, leererFremdarbeitsgang, leeresKalkulationsFormular, waehleArbeitsplatz, type AgZeile, type Stamm } from './kalkulationFormular'

const STAMM: Stamm = {
  2101: { bezeichnung: 'Drehen CNC', ms: 50, ls: 38, energieGetrennt: false, eb: 0, es: 0, gesperrt: false, saetze: true },
  2201: { bezeichnung: 'Fräsen', ms: 72, ls: 38, energieGetrennt: true, eb: 4, es: 1, gesperrt: false, saetze: true },
}
const z = (nummer: string, teil: Partial<Folgenzeile> = {}): Folgenzeile => ({ nummer, bezeichnung: 'Drehen', arbeitsplatz: '2101', ruestzeitMin: 40, stueckzeitMin: 3, bedienanteil: 1, zeitbezug: 'JeTeil', teileJeAufspannung: null, fremdArt: null, ...teil })
const FOLGE: Arbeitsgangfolge = { id: 'f1', version: 1, bezeichnung: 'Drehteil', verfahren: 'drehteil', hinweise: [], zeilen: [z('0010'), z('0020', { arbeitsplatz: '2201', bezeichnung: 'Fläche', bedienanteil: 0.5, zeitbezug: 'JeAufspannung', teileJeAufspannung: 4 }), z('0030', { arbeitsplatz: null, bezeichnung: 'Verzinken', ruestzeitMin: 0, stueckzeitMin: null, fremdArt: 'VERZINKEN' })] }
const ohneKey = (l: readonly AgZeile[]) => l.map(({ key: _, ...rest }) => rest)
const auftrag = (arbeitsgaenge: AgZeile[]) => formularZuAuftrag({ ...leeresKalkulationsFormular(), bezeichnung: 'x', losgroesse: '10', arbeitsgaenge }).auftrag?.arbeitsgaenge

describe('Arbeitsgangfolge', () => {
  it('ergibt denselben Auftrag wie die Handeingabe, mit den Sätzen von heute', () => {
    const [a, b] = zeilenAusFolge(FOLGE, STAMM)
    const vonHand = { ...waehleArbeitsplatz(leereAgZeile('0010'), '2101', STAMM), bezeichnung: 'Drehen', tr: '40', te: '3' }
    const zweite = { ...waehleArbeitsplatz(leereAgZeile('0020'), '2201', STAMM), bezeichnung: 'Fläche', tr: '40', te: '3', bed: '0,5', zeitbezug: 'JeAufspannung' as const, jeAufspannung: '4' }
    expect(a && b && auftrag([a, b])).toEqual(auftrag([vonHand, zweite]))
    expect(auftrag([vonHand])?.[0]).toMatchObject({ maschinensatzEuro: 50, lohnsatzEuro: 38 })
  })
  it('eine Fremdleistung kommt ohne Preis, ihn holt danach KA12', () => {
    expect(zeilenAusFolge(FOLGE, STAMM)[2]).toMatchObject({ nummer: '0030', bezeichnung: 'Verzinken', arbeitsplatz: '', fremd: { art: 'VERZINKEN', preis: '', quelle: null } })
  })
  it('Rundreise Folge → Zeilen → Folge; leere Zeilen fallen weg', () => {
    expect(folgeAusZeilen([...zeilenAusFolge(FOLGE, STAMM), leereAgZeile('0040')])).toEqual({ zeilen: FOLGE.zeilen, fehler: {} })
  })
  it('Sätze, Preise und Detail bleiben draußen; ein freier Fremdarbeitsgang wird gemeldet', () => {
    const fremd = { ...leererFremdarbeitsgang('0020'), bezeichnung: 'Irgendwas', fremd: { ...leererFremdarbeitsgang('x').fremd!, preis: '3' } }
    const { fehler, zeilen } = folgeAusZeilen([{ ...leereAgZeile('0010'), te: 'x', ms: '99' }, fremd])
    expect(Object.values(fehler)).toEqual(['Arbeitsgang 0010: Bezeichnung fehlt.', 'Arbeitsgang 0010: Stückzeit ist keine Zahl.', 'Arbeitsgang 0020: Für die Folge eine Fremdleistung aus KA12 wählen.'])
    expect(JSON.stringify(zeilen)).not.toContain('99')
  })
  it('Vorschlag nach dem Verfahren, ohne Verfahren keiner', () => {
    expect(folgeZu([{ ...FOLGE, id: 'x', verfahren: null }, FOLGE], 'drehteil')).toBe(FOLGE)
    expect(folgeZu([FOLGE], 'fraesteil')).toBeNull()
    expect(folgeZu([{ ...FOLGE, verfahren: null }], null)).toBeNull()
  })
})

describe('Kopie eines Ähnlichteils', () => {
  it('Zeiten aus dem Detail des anderen Teils zählen als geschätzt, das Detail kommt zum Anpassen mit', () => {
    const detail = { technologie: 'drehen' } as never
    const kopie = { nummer: 7, versionsnummer: 1, bezeichnung: 'x', abweichungen: [], pruefen: [], auftrag: { bezeichnung: 'x', losgroesse: 1, materialHinweis: null, einmalkosten: [], arbeitsgaenge: [{ nummer: '0010', bezeichnung: 'Drehen', ruestzeitMin: 1, stueckzeitMin: 2, detail }, { nummer: '0020', bezeichnung: 'Entgraten', ruestzeitMin: 0, stueckzeitMin: 1 }] } }
    expect(ohneKey(zeilenAusKopie(kopie)).map((x) => [x.te, x.detail !== null, x.zeitenUebersteuert])).toEqual([['2', true, true], ['1', false, false]])
  })
})

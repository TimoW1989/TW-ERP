import type { Fertigungsauftrag, Gang, Grund, Scan } from '../lib/fertigung'

export const gang = (teil: Partial<Gang> = {}): Gang => ({
  id: 'g1', nummer: '0010', version: 3, bezeichnung: 'Drehen', arbeitsplatz: '2101', platz: 'CNC-Drehmaschine', gruppe: '2100', fremd: false, lieferzeitAt: null, mannlos: false, bedienanteil: 1,
  status: 'Offen', phase: null, laeuftSeit: null, eingang: 100, offen: 100, mengen: { gut: 0, ausschuss: 0, nacharbeit: 0, klaerung: 0 }, ausschussquote: null, ruestzeitMin: 45, stueckzeitMin: 1.5, teileJeEinheit: 1,
  sollMin: 195, sollGemeldetMin: null, istRuestenMin: 0, istFertigenMin: 0, istUngetrenntMin: 0, istMin: 0, abweichungMin: null, abweichungProzent: null, programm: 'O1001', werkzeugliste: null, werkzeuglistenversion: null,
  werkzeuge: null, pruefmitteltyp: null, personErfassen: false, nurFertig: false, mitRuesten: true, kalkulationszeile: null, ...teil,
})
export const fertigungsauftrag = (teil: Partial<Fertigungsauftrag> = {}): Fertigungsauftrag => ({
  nummer: '4000001', version: 5, art: 'Lager', status: 'Freigegeben', artikel: '50000001', index: 'B', zeichnungsnummer: 'Z-1', bezeichnung: 'Lagerbuchse', werkstoff: 'POM-C', masse: 'Ø 40 × 30', oberflaeche: null,
  menge: 100, einstellteile: 0, ausschussProzent: 0, fertigungsmenge: 100, endtermin: '2027-03-15', kalkulation: null, kalkulationsversion: null, beistellung: false, erstmuster: false, zeugnis: null, forderungen: [], wunsch: null,
  bemerkung: null, freigegebenVon: 'Demo AV', freigegebenAm: '2027-03-01T08:00:00Z', abbruchgrund: null, begonnen: false, arbeitsgaenge: [gang()], material: [], halte: [],
  karten: [{ nummer: 1, behaelter: 1, von: 1, stand: 1, gedrucktAm: '2027-03-01T08:00:00Z', gueltig: true }], pruefung: [], zeichnung: null, sollGesamtMin: 195, istGesamtMin: 0, fertigungslos: null, neuerIndex: null, indexGesperrt: false, schonGemeldet: 0, materialhinweis: null, abgleichhindernis: null, fehlmenge: 0, planquellen: [], ...teil,
})
export const scan = (a: Fertigungsauftrag, teil: Partial<Scan> = {}): Scan => ({ fertigungsauftrag: a, karte: 1, kartenfehler: null, naechster: a.arbeitsgaenge[0]?.id ?? null, hinweis: null, ...teil })
export const GRUENDE: Grund[] = [
  { schluessel: 'AUS_MASS', art: 'Ausschuss', bezeichnung: 'Maß nicht erreicht', gesperrt: false, version: 1 },
  { schluessel: 'AUS_ALT', art: 'Ausschuss', bezeichnung: 'Alter Grund', gesperrt: true, version: 1 },
  { schluessel: 'STOER_WERKZEUG', art: 'Stoerung', bezeichnung: 'Werkzeugbruch', gesperrt: false, version: 1 },
  { schluessel: 'UNT_SCHICHT', art: 'Unterbrechung', bezeichnung: 'Schichtende', gesperrt: false, version: 1 },
]

// Beschreibungen von Technologien für Oberflächentests: Drehen verkürzt, Pressen erfunden (andere Kopffelder, Gliederung und
// Tabelle, trennt Personenzeit) und Fräsen ohne Baustein.
import type { Detailergebnis, Detailkopf, Parameterdefinition, Technologiebeschreibung, Zeitvorgabefeld } from '../lib/api'

export const leererKopf: Detailkopf = { werte: {}, auswahl: {}, verteilzeitProzent: null, grundruestzeitMin: null, ruestzeitJeWerkzeugMin: null, nebenzeitJeSchnittS: null }

export const feld = (teil: Partial<Parameterdefinition> & Pick<Parameterdefinition, 'name' | 'bezeichnung'>): Parameterdefinition => ({
  einheit: null, typ: 'Zahl', standard: null, min: null, max: null, optional: false, hinweis: null, gruppe: 'Geometrie', auswahlwerte: null, ...teil,
})

const zeiten: Zeitvorgabefeld[] = [
  { name: 'verteilzeitProzent', bezeichnung: 'Verteilzeit zv', einheit: '%', standard: 10 },
  { name: 'grundruestzeitMin', bezeichnung: 'Grundrüsten', einheit: 'min', standard: 30 },
]

export const drehen: Technologiebeschreibung = {
  kennung: 'drehen', bezeichnung: 'Drehen', baustein: true, regelwerk: 2, trenntPersonenzeit: false,
  gliederung: { bezeichnung: 'Aufspannung', mehrzahl: 'Aufspannungen', weitere: 'umspannen', wechsel: 'Werkstückwechsel je Stück', wechselhinweis: 'Spannen', weitererWechsel: 'Umspannen je Stück', weitererWechselhinweis: 'wenden', ruesthinweis: 'Spannmittel' },
  kopffelder: [
    feld({ name: 'werkstoffgruppe', bezeichnung: 'Werkstoffgruppe', typ: 'Auswahl', auswahlwerte: [{ wert: 'P1', bezeichnung: 'Baustahl', zusatz: 'S235JR' }, { wert: 'P2', bezeichnung: 'C-Stahl', zusatz: 'C45' }] }),
    feld({ name: 'schneidstoff', bezeichnung: 'Schneidstoff', typ: 'Auswahl', auswahlwerte: [{ wert: 'HM', bezeichnung: 'Hartmetall', zusatz: null }] }),
    feld({ name: 'ausgangsdurchmesserMm', bezeichnung: 'Ausgangs-Ø', einheit: 'mm', optional: true }),
  ],
  zeitvorgaben: zeiten,
  elementtypen: [{ typ: 'laengsdrehen', kuerzel: 'LD', bezeichnung: 'Längsdrehen/Absatz', gruppe: 'Drehen', parameter: [feld({ name: 'dBis', bezeichnung: 'Ø bis', einheit: 'mm', min: 0.01, max: 5000 })] }],
  tabellen: [],
}

export const pressen: Technologiebeschreibung = {
  kennung: 'plattenpressen', bezeichnung: 'Plattenpressen', baustein: true, regelwerk: 1, trenntPersonenzeit: true,
  gliederung: { bezeichnung: 'Pressung', mehrzahl: 'Pressungen', weitere: 'weitere', wechsel: 'Füllen und Entformen', wechselhinweis: 'je Platte', weitererWechsel: 'Füllen und Entformen', weitererWechselhinweis: 'je Platte', ruesthinweis: 'Form einrichten' },
  kopffelder: [feld({ name: 'dickeMm', bezeichnung: 'Dicke', einheit: 'mm' })],
  zeitvorgaben: zeiten.slice(0, 1),
  elementtypen: [{ typ: 'halten', kuerzel: 'HA', bezeichnung: 'Halten unter Druck', gruppe: 'Pressen', parameter: [] }],
  tabellen: [{
    kennung: 'zeiten', bezeichnung: 'Presszeiten', schluessel: ['Werkstoff', 'Verfahren'], hinweis: 'Zeiten je mm Dicke.',
    spalten: [{ name: 'halten', bezeichnung: 'Halten', einheit: 'min/mm', min: 0.1, max: 20, stellen: 2 }, { name: 'faktor', bezeichnung: 'Faktor', einheit: null, min: 1, max: 9, stellen: 0 }],
  }],
}

const ohneBaustein = (kennung: string, bezeichnung: string): Technologiebeschreibung =>
  ({ kennung, bezeichnung, baustein: false, regelwerk: 0, trenntPersonenzeit: false, gliederung: null, kopffelder: [], zeitvorgaben: [], elementtypen: [], tabellen: [] })
export const fraesen = ohneBaustein('fraesen', 'Fräsen')
export const lasern = ohneBaustein('lasern', 'Lasern')

export const ergebnis = (teil: Partial<Detailergebnis>): Detailergebnis => ({
  aufspannungen: [], elemente: [], thMin: 0, tnMin: 0, werkzeugwechsel: 0, werkzeugwechselMin: 0, werkstueckwechselMin: 0, werkzeuge: 0, teMin: 1.5, trMin: 30, rechenbar: true,
  rechenweg: [], meldungen: [], maschine: { drehzahlMax: null, leistungKw: null, werkzeugwechselS: null, herkunft: null, vorgaben: null }, regelwerk: 2, vorgaben: [],
  verwendeteSchnittwerte: [], geaenderteSchnittwerte: [], technologie: 'drehen', maschinenzeitMin: 1.5, personenzeitMin: 1.5, bedienanteil: null, verwendeteRichtwerte: [], geaenderteRichtwerte: [], ...teil,
})

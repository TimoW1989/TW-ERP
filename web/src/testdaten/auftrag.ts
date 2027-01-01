import type { Abrufangaben, Auftrag, Auftragsposition, Einteilung, Rahmenangaben, Rahmenzeile } from '../lib/auftrag'

export const einteilung = (teil: Partial<Einteilung> = {}): Einteilung => ({
  nummer: 1, menge: 60, wunschtermin: null, bestaetigterTermin: null, fruehester: '2099-03-26', vorschlag: '2099-03-26', hinweis: null, selbst: false, vermerk: null, hinfaellig: null, zugesagtVon: null, zugesagtAm: null, version: 3, geliefert: 0, erledigt: false, ...teil,
})
/** Eine Teillieferung wie der Server: `einteilungen` enthält auch die erste. */
export const auftragsposition = (teil: Partial<Auftragsposition> = {}): Auftragsposition => ({
  einteilungen: teil.einteilung === null ? [] : [teil.einteilung ?? einteilung()], status: 'Offen', halt: false, haltgrund: null, stornogrund: null,
  id: 'p10', nummer: 10, art: 'Fertigteil', angebotsposition: null, artikel: '50000001', index: 'A', zeichnungsnummer: 'Z-2041-07', kundenSachnummer: null, bestellposition: null, bezeichnung: 'Lagerbuchse', bezeichnungEn: null, text: null,
  mindestabruf: null, menge: 60, einheit: 'STK', einheitText: 'Stk', preis: 18.32, preiseinheit: 1, wert: 1099.2, fundpreis: 18.32, abweichungProzent: null, vonHand: false, preisgrund: null, herkunft: 'Angebot 2000001/1', keinPreis: null, preishinweise: [],
  kalkulation: null, kalkulationsversion: null, werkstoff: null, oberflaeche: null, gewichtKg: null, lieferzeitAt: 20, lieferzeitVorgabe: null, beistellung: false, materialeingang: null, zeugnis: null, zuPosition: null, eigentumKunde: null,
  angaben: [], einteilung: einteilung(), ohneArtikel: false, artikelgrund: null, artikelunterschiede: [], nachfolger: null, klaerung: [], sorte: null, farbe: null, rezyklat: null, kante: null, laengeMm: null, breiteMm: null, staerkeMm: null, ausgangsdickeMm: null, dickentoleranzMm: null, masstoleranzMm: null, ...teil,
} as Auftragsposition)
export const auftrag = (teil: Partial<Auftrag> = {}): Auftrag => ({
  nummer: '3000001', art: 'Auftrag', rahmen: null, abruf: null, status: 'Erfasst', wartetAuf: 'Arbeitsvorbereitung', partner: '100001', kunde: 'Demokunde', angebot: null, angebotsversion: null, bestellart: 'Schriftlich', bestellnummer: 'B-1', doppelgrund: null, bestelldatum: '2027-01-04',
  eingang: '2027-01-05', besteller: null, bestellung: null, betreuer: 'Demo Vertrieb', sprache: 'de', waehrung: 'EUR', rechnungsanschrift: 'Demokunde', lieferanschrift: null, ansprechpartner: null, ansprechpartnerEMail: null, zahlungsbedingung: '30 Tage',
  zahlungsvorgabe: '30 Tage', lieferbedingung: null, kopftext: null, kopftextEigen: false, fusstext: null, fusstextEigen: false, positionen: [auftragsposition()], zuschlaege: [], zuschlaegeVerdeckt: false, warenwert: 1099.2, netto: 1099.2, steuersatz: null,
  steuer: null, endbetrag: null, freigabepflichtig: false, freigabegruende: [], darfFreigeben: false, freigabeVon: null, freigabeAm: null, rueckgabeVon: null, rueckgabeAm: null, rueckgabegrund: null, abweichungen: [], abgleichVon: null, abgleichAm: null, offen: [{ bei: 'Arbeitsvorbereitung', text: 'Position 10: Termin zusagen', position: 10, feld: 'termin', sprungziel: null }],
  hinweise: [], bestaetigungen: [], belegfaehig: true, halt: false, haltgrund: null, aenderung: null, lieferungen: [], terminhistorie: [], pruefung: [], keineTeillieferung: false, erstelltVon: 'demo', geaendertAm: '2027-01-05T08:00:00Z', version: 3, ...teil,
})
/** Referenzbeispiel 13: 1.200 vereinbart, 850 abgerufen, 350 übrig. */
export const rahmenangaben = (teil: Partial<Rahmenangaben> = {}): Rahmenangaben => ({
  status: 'Bestaetigt', von: '2099-01-05', bis: '2100-01-05', verlaengern: '2101-01-05', laeuftAus: false, mindermengeJeAbruf: false, sperre: null,
  positionen: [{ position: 10, artikel: '50000001', index: 'A', zeichnungsnummer: 'Z-2041-07', bezeichnung: 'Lagerbuchse', menge: 1200, abgerufen: 850, geliefert: 850, rest: 350, einheitText: 'Stk', mindestabruf: 100, storniert: false }],
  abrufe: [{ auftrag: '3000005', position: 10, abrufnummer: '1', eingang: '2099-02-05', status: 'Geliefert', menge: 850, geliefert: 850, einheitText: 'Stk', wunschtermin: null, termin: '2099-03-05', abrufgrund: null }], ...teil,
})
export const abrufangaben = (teil: Partial<Abrufangaben> = {}): Abrufangaben => ({ rahmen: '3000004', position: 10, abrufnummer: null, abrufgrund: null, menge: 1200, andere: 850, rest: 350, einheitText: 'Stk', mindestabruf: 100, von: '2099-01-05', bis: '2100-01-05', fragen: [], ...teil })
export const rahmenzeile = (teil: Partial<Rahmenzeile> = {}): Rahmenzeile => ({ rahmen: '3000004', position: 10, partner: '100001', kunde: 'Demokunde', bestellnummer: 'R-77', artikel: '50000001', index: 'A', zeichnungsnummer: 'Z-2041-07', bezeichnung: 'Lagerbuchse', menge: 1200, rest: 350, einheitText: 'Stk', laufzeitBis: '2100-01-05', status: 'Bestaetigt', halt: false, ...teil })

// Befunde und Reklamationen für Unit-Tests; erfunden, Nummern fest.
import type { Befund, Entscheid, Massnahme, Reklamation } from '../lib/qualitaet'

const WAHL = [
  { schluessel: 'MASS', art: 'Ausschuss', bezeichnung: 'Maß nicht eingehalten' }, { schluessel: 'OBERFLAECHE', art: 'Ausschuss', bezeichnung: 'Oberfläche beschädigt' },
  { schluessel: 'N_ENTGRATEN', art: 'Nacharbeit', bezeichnung: 'Entgraten' }, { schluessel: 'K_PRUEFEN', art: 'Klaerung', bezeichnung: 'Prüfung offen' },
] as const
export const FEHLERWAHL = [...WAHL]

export const entscheid = (teil: Partial<Entscheid> = {}): Entscheid => ({
  id: 'e1', nr: 1, art: 'Sonderfreigabe', stand: 'Beantragt', menge: 4, grund: null, auflage: 'Nur für Ersatzteile', ohneBuchung: false, beantragtVon: 'demo.meister', beantragtAm: '2027-01-12T09:00:00Z', entschiedenVon: null, entschiedenAm: null,
  allein: false, bemerkung: null, darfErteilen: true, ...teil,
})
export const befund = (teil: Partial<Befund> = {}): Befund => ({
  nummer: 'QB-2027-00001', version: 3, herkunft: 'Rueckmeldung', status: 'Offen', fehlerart: 'OBERFLAECHE', fehler: 'Oberfläche beschädigt', menge: 6, offen: 6, verursacher: 'Eigen', beschreibung: null, fertigungsauftrag: '4000001', arbeitsgang: '0010', arbeitsplatz: '2101',
  artikel: '50000001', index: 'A', bezeichnung: 'Lagerbuchse', charge: null, reklamation: null, auftragGesperrt: false, chargeGesperrt: false, gemeldetAm: '2027-01-12T08:00:00Z', gemeldetVon: 'demo.werker', entscheide: [], gruende: [...WAHL], arbeitsgaenge: [], alleinFreigeben: false,
  hinweis: null, ...teil,
})
export const massnahme = (teil: Partial<Massnahme> = {}): Massnahme => ({
  nr: 1, art: 'Sofort', status: 'Offen', text: 'Bestand prüfen', personId: 'p1', person: 'Demo Qualität', frist: '2027-01-20', ueberfaellig: false, erledigtAm: null, erledigtVon: null, pruefenAm: null, wirksam: null, pruefergebnis: null, geprueftAm: null, geprueftVon: null, mir: false, ...teil,
})
export const reklamation = (teil: Partial<Reklamation> = {}): Reklamation => ({
  nummer: 'QR-2027-00001', version: 5, richtung: 'Kunde', status: 'Offen', partner: '100001', partnername: 'Demokunde', auftrag: null, fremdreferenz: 'Demo-Reklamation 88', eingang: '2027-01-12', frist: '2027-01-26', ueberfaellig: false, team: null, ursache: null, abschluss: null,
  berechtigt: null, kostenEuro: 86.4, erstelltVon: 'demo.qualitaet', abgeschlossenAm: null, abgeschlossenVon: null, dokument: null, dokumentversion: null, berichtversion: 0, berichtAm: null,
  befunde: [{ nummer: 'QB-2027-00004', status: 'Offen', fehler: 'Maß nicht eingehalten', menge: 12, artikel: '50000001', index: 'A', bezeichnung: 'Lagerbuchse', charge: null, fertigungsauftrag: null, beschreibung: 'Bohrung zu groß' }],
  massnahmen: [massnahme()], hindernisse: ['Maßnahme 1 ist noch offen.', 'Die Ursache fehlt.'], wirksamkeitTage: 30, ...teil,
})

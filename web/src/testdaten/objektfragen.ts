import type { Frageblatt, Fragetyp, Objektfrage } from '../lib/objektfragen'

const NICHTS = { uebernehmen: false, antworten: false, nachfragen: false, ergaenzen: false, zurueckziehen: false }
export const objektfrage = (teil: Partial<Omit<Objektfrage, 'darf'>> & { darf?: Partial<Objektfrage['darf']> } = {}): Objektfrage => ({
  id: 'r1', nummer: 'RF-2027-0001', typ: 'auftrag.termin.vorziehen', typBezeichnung: 'Termin vorziehen', schluessel: '3000001', objekt: '3000001 Muster GmbH', transaktion: 'VA02 3000001',
  text: 'Kunde braucht es früher.', datumsfeld: 'Wunschtermin', datum: '2099-03-10', absender: 'Demo Vertrieb', meine: false, erstelltAm: '2027-01-05T08:00:00Z', status: 'Offen', rolle: 'Arbeitsvorbereitung',
  zustaendig: null, uebernommen: false, frist: '2099-01-05T12:00:00Z', ueberfaellig: false, entscheidung: null, entscheidungsdatum: null, antwort: null, beantwortetVon: null, beantwortetAm: null, neu: false,
  kenntnis: false, folge: null, belege: [], verlauf: [{ id: 'b1', zeit: '2027-01-05T08:00:00Z', art: 'Gestellt', wer: 'Demo Vertrieb', text: null, entscheidung: null, datum: null }], version: 1,
  optionen: [
    { kennung: 'zugesagt', bezeichnung: 'Zugesagt', mitDatum: true, brauchtText: false, folge: 'Termin übernehmen' },
    { kennung: 'gegenvorschlag', bezeichnung: 'Gegenvorschlag', mitDatum: true, brauchtText: false, folge: 'Termin übernehmen' },
    { kennung: 'abgelehnt', bezeichnung: 'Abgelehnt', mitDatum: false, brauchtText: true, folge: null },
  ],
  ...teil, darf: { ...NICHTS, ...teil.darf },
})
export const fragetyp = (teil: Partial<Fragetyp> = {}): Fragetyp => ({ typ: 'auftrag.termin.vorziehen', bezeichnung: 'Termin vorziehen', rolle: 'Arbeitsvorbereitung', frist: '2099-01-05T12:00:00Z', datumsfeld: 'Wunschtermin', amTerminal: false, stichworte: [], ...teil })
export const WERKSTATTFRAGE = fragetyp({ typ: 'fertigung.werkstatt.frage', bezeichnung: 'Frage aus der Werkstatt', datumsfeld: null, amTerminal: true, stichworte: ['Zeichnung unklar', 'Maß fehlt'] })
export const frageblatt = (teil: Partial<Frageblatt> = {}): Frageblatt => ({ typen: [fragetyp()], geschlossen: null, belege: [], rueckfragen: [], ...teil })

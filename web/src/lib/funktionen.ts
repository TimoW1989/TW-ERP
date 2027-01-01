// Funktionskatalog: einzige Quelle für die Kacheln unter „Häufig“, das Verzeichnis „Alle Funktionen“ und die Vorschläge im Befehlsfeld.
// Jede Seite mit Transaktionscode, die man ohne Nummer öffnen kann, steht hier; funktionen.test.ts meldet Fehlendes. Wer sie sieht, entscheidet
// `berechtigungFuer(route)`, bei „Module“ dazu `nur`: Aus Platzgründen fehlt nichts (Leitplanke B13).
import { getAnfragen } from './anfragen'
import { getKalkulationen, type Ich } from './api'
import { getAuftraege, sagtNurZu } from './auftrag'
import { getTermine } from './auftragTermine'
import { darf } from './benutzer'
import { getFertigungsauftraege, getOhneAuftrag } from './fertigung'
import { formatNumber } from './format'
import { getPruefmittelliste } from './pruefmittel'
import { getBefunde } from './qualitaet'
import { berechtigungFuer, type Route } from './router'
import { normalisiere, sucher, suchformen, suchwoerter } from './suche'
import { getVorschlaege } from './werkzeuge'

/** Gruppen des Verzeichnisses in der Reihenfolge des Betriebsablaufs. */
export const GRUPPEN = [
  { id: 'kalkulation', titel: 'Anfrage und Kalkulation' },
  { id: 'vertrieb', titel: 'Angebot und Auftrag' },
  { id: 'preise', titel: 'Preise' },
  { id: 'fertigung', titel: 'Fertigung und Kapazität' },
  { id: 'werkzeuge', titel: 'Werkzeuge und Prüfmittel' },
  { id: 'material', titel: 'Material und Partner' },
  { id: 'system', titel: 'System' },
] as const
export type GruppenId = (typeof GRUPPEN)[number]['id']

/** Zahl an einer Funktion: „3 offen“; `dringend` steht rot. */
export interface Zaehler { zahl: number; text: string; dringend: boolean }
/** null = nichts zu zeigen. */
export type Zaehlerabfrage = (signal: AbortSignal, ich: Ich) => Promise<Zaehler | null>

export interface Funktion {
  gruppe: GruppenId
  tcode: string
  titel: string
  /** Ein Satz auf der Kachel und als Hinweis im Verzeichnis. */
  text: string
  route: Route
  /** Stammdaten und Einstellungen: im Verzeichnis unter „Einrichten“, zugeklappt. */
  einrichten?: true
  /** „+“ neben der Funktion. */
  anlegen?: { tcode: string; titel: string; route: Route }
  /** Wer keines dieser Rechte hat, sieht dort nur an: dann steht `text`. */
  anzeige?: { ohne: readonly string[]; text: string }
  zaehler?: Zaehlerabfrage
  /** Steht nur hier, wenn der Benutzer dieses Recht hat, obwohl er die Seite öffnen dürfte: anderen nützt sie nichts. Nie wegen des Platzes. */
  nur?: string
}

const zaehle = (...teile: readonly [zahl: number, wort: string][]): Zaehler | null => {
  const da = teile.filter(([n]) => n > 0)
  return da.length === 0 ? null : { zahl: da.reduce((s, [n]) => s + n, 0), text: da.map(([n, wort]) => `${formatNumber(n, 0)} ${wort}`).join(', '), dringend: da.some(([, wort]) => wort === 'überfällig') }
}

export const FUNKTIONEN: readonly Funktion[] = [
  // ---------- Anfrage und Kalkulation ----------
  { gruppe: 'kalkulation', tcode: 'KA22', titel: 'Anfragen', text: 'Positionen kalkulieren, Rückfragen, Staffelübersicht', route: { page: 'anfragen' },
    anzeige: { ohne: ['kalkulation.anfrage.aendern', 'kalkulation.kalkulation.aendern'], text: 'Stand und Positionen je Anfrage' },
    anlegen: { tcode: 'KA21', titel: 'Anfrage anlegen', route: { page: 'anfrage-anlegen' } },
    zaehler: async (s) => zaehle([(await getAnfragen({ groesse: 1 }, s)).offen, 'offen']) },
  { gruppe: 'kalkulation', tcode: 'KA03', titel: 'Kalkulationen', text: 'Gespeicherte Kalkulationen öffnen, ändern, kopieren', route: { page: 'kalkulationen' },
    anzeige: { ohne: ['kalkulation.kalkulation.aendern'], text: 'Gespeicherte Kalkulationen öffnen' },
    anlegen: { tcode: 'KA01', titel: 'Kalkulation anlegen', route: { page: 'kalkulation' } },
    zaehler: async (s) => zaehle([(await getKalkulationen({ groesse: 1 }, s)).inArbeit, 'in Arbeit']) },
  { gruppe: 'kalkulation', tcode: 'KA31', titel: 'Verschnittplan', text: 'Welche Platte passt und wie sie gesägt wird', route: { page: 'verschnittplan' } },
  { gruppe: 'kalkulation', tcode: 'KA11', titel: 'Schnittwerte', text: 'vc, f, ap je Werkstoffgruppe für die Detailkalkulation', route: { page: 'schnittwerte' }, einrichten: true },
  { gruppe: 'kalkulation', tcode: 'KA12', titel: 'Preise Fremdleistungen', text: 'Verzinken, Eloxieren, Härten je Lieferant mit Staffel', route: { page: 'fremdleistungen' }, einrichten: true },
  { gruppe: 'kalkulation', tcode: 'KA13', titel: 'Richtpreise Material', text: '€/kg je Werkstoff für die Vorkalkulation', route: { page: 'richtpreise' }, einrichten: true },
  { gruppe: 'kalkulation', tcode: 'VK16', titel: 'Materialpreise', text: 'Einkaufspreise, mit denen die Kalkulation das Material rechnet', route: { page: 'materialpreise' }, einrichten: true },
  { gruppe: 'kalkulation', tcode: 'KA14', titel: 'Arbeitsgangfolgen', text: 'Wiederkehrende Abläufe zum Einsetzen beim Kalkulieren', route: { page: 'arbeitsgangfolgen' }, einrichten: true },
  { gruppe: 'kalkulation', tcode: 'KS02', titel: 'Kalkulationsschemata', text: 'Zeilen, Zuschläge und Rechenreihenfolge', route: { page: 'schemata' }, einrichten: true,
    anlegen: { tcode: 'KS01', titel: 'Kalkulationsschema anlegen', route: { page: 'schema-anlegen' } } },

  // ---------- Angebot und Auftrag ----------
  { gruppe: 'vertrieb', tcode: 'VA22', titel: 'Angebote', text: 'Aus Anfragen anlegen, Staffel und Nachlass, PDF', route: { page: 'angebote' },
    anzeige: { ohne: ['angebot.angebot.aendern'], text: 'Stand und Preise je Angebot' },
    anlegen: { tcode: 'VA21', titel: 'Angebot anlegen', route: { page: 'angebot-anlegen' } } },
  { gruppe: 'vertrieb', tcode: 'VA25', titel: 'Angebote nachfassen', text: 'Offene Angebote, die eine Antwort brauchen', route: { page: 'angebote-nachfassen' } },
  { gruppe: 'vertrieb', tcode: 'VA05', titel: 'Aufträge', text: 'Bestellungen annehmen, Termine zusagen, bestätigen', route: { page: 'auftraege' },
    anzeige: { ohne: ['auftrag.auftrag.aendern', 'auftrag.termin.zusagen'], text: 'Stand, Termine und Lieferungen je Auftrag' },
    anlegen: { tcode: 'VA01', titel: 'Auftrag anlegen', route: { page: 'auftrag-anlegen' } },
    zaehler: async (s, ich) => (sagtNurZu((r) => darf(ich, r)) ? zaehle([(await getAuftraege({ wartetAuf: 'Arbeitsvorbereitung', groesse: 1 }, s)).treffer, 'ohne Termin']) : null) },
  { gruppe: 'vertrieb', tcode: 'VA42', titel: 'Rahmen', text: 'Vereinbarte Gesamtmengen, Rest und Abrufe', route: { page: 'auftraege', rahmen: true },
    anlegen: { tcode: 'VA41', titel: 'Rahmen anlegen', route: { page: 'auftrag-anlegen', rahmen: true } } },
  { gruppe: 'vertrieb', tcode: 'VA06', titel: 'Versandtermine', text: 'Offene Lieferungen, Rückstand je Kunde', route: { page: 'termine' },
    zaehler: async (s) => zaehle([(await getTermine({ zeitraum: 'Ueberfaellig', groesse: 1 }, s)).treffer, 'überfällig']) },
  { gruppe: 'vertrieb', tcode: 'OVA2', titel: 'Angebote einstellen', text: 'Freigabe, Nachfassen und Gültigkeit für den ganzen Betrieb', route: { page: 'angebote-einstellen' }, einrichten: true },
  { gruppe: 'vertrieb', tcode: 'OVA1', titel: 'Aufträge einstellen', text: 'Lieferzeiten, Terminzusage, Freigabe und Auftragsbestätigung', route: { page: 'auftraege-einstellen' }, einrichten: true },

  // ---------- Preise ----------
  { gruppe: 'preise', tcode: 'VK33', titel: 'Preisauskunft', text: 'Verkaufspreis je Kunde, mit Herkunft', route: { page: 'preisauskunft' } },
  { gruppe: 'preise', tcode: 'VK12', titel: 'Preislisten', text: 'Standardpreise und Preisblätter der Kunden', route: { page: 'preislisten' },
    anlegen: { tcode: 'VK11', titel: 'Preisliste anlegen', route: { page: 'preisliste-anlegen' } } },
  { gruppe: 'preise', tcode: 'VK19', titel: 'Vereinbarte Preise', text: 'Preise je Kunde und Artikel aus Angebot oder Bestellung', route: { page: 'vereinbarungen' } },
  { gruppe: 'preise', tcode: 'VK15', titel: 'Preise ändern', text: 'Viele Listen um Prozent oder Betrag, mit Vorschau', route: { page: 'preise-aendern' } },
  { gruppe: 'preise', tcode: 'OVK1', titel: 'Preisregeln', text: 'Regeln und Zuschläge für Preisauskunft und Belege', route: { page: 'preisregeln' }, einrichten: true },

  // ---------- Fertigung und Kapazität ----------
  { gruppe: 'fertigung', tcode: 'CO05', titel: 'Fertigungsaufträge', text: 'Prüfen, freigeben, Karten drucken', route: { page: 'fertigungsauftraege' },
    anzeige: { ohne: ['fertigung.auftrag.freigeben'], text: 'Stand und Mengen je Auftrag' },
    anlegen: { tcode: 'CO01', titel: 'Fertigungsauftrag anlegen', route: { page: 'fertigungsauftrag-anlegen' } },
    zaehler: async (s, ich) => {
      if (!darf(ich, 'fertigung.auftrag.freigeben')) return null
      const [frei, ohne] = await Promise.all([getFertigungsauftraege({ wartetAuf: 'Freigabe', groesse: 1 }, s), darf(ich, 'fertigung.auftrag.anlegen') ? getOhneAuftrag({ groesse: 1 }, s) : null])
      return zaehle([frei.zahlen.Ueberfaellig ?? 0, 'überfällig'], [frei.treffer, 'freizugeben'], [ohne?.offen ?? 0, 'fehlen'])
    } },
  { gruppe: 'fertigung', tcode: 'CO11', titel: 'Rückmelden', text: 'Karte scannen, starten, fertig melden', route: { page: 'rueckmelden' } },
  { gruppe: 'fertigung', tcode: 'QM05', titel: 'Qualität', text: 'Befunde und Reklamationen', route: { page: 'qualitaetsliste' },
    anzeige: { ohne: ['qualitaet.befund.entscheiden', 'qualitaet.reklamation.bearbeiten'], text: 'Stand der Befunde, Reklamationen und Maßnahmen' },
    zaehler: async (s, ich) => {
      const [offen, antrag] = [darf(ich, 'qualitaet.befund.entscheiden'), darf(ich, 'qualitaet.sonderfreigabe.erteilen')]
      if (!offen && !antrag) return null
      const { zahlen } = await getBefunde({ groesse: 1 }, s)
      // „Offen“ zählt die beantragten mit; hier stünden sie sonst doppelt.
      const beantragt = zahlen.Beantragt ?? 0
      return zaehle([offen ? (zahlen.Offen ?? 0) - beantragt : 0, 'zu entscheiden'], [antrag ? beantragt : 0, 'freizugeben'])
    } },
  { gruppe: 'fertigung', tcode: 'QM01', titel: 'Befund melden', text: 'Teil nicht in Ordnung: scannen, antippen, melden', route: { page: 'befund-anlegen' } },
  { gruppe: 'fertigung', tcode: 'CM01', titel: 'Kapazitätsübersicht', text: 'Stunden je Gruppe und Kalenderwoche', route: { page: 'kapazitaet' } },
  { gruppe: 'fertigung', tcode: 'CR01', titel: 'Arbeitsplätze', text: 'Maschinen, Stundensätze und Kapazität', route: { page: 'arbeitsplaetze' },
    anzeige: { ohne: ['ressourcen.saetze.sehen'], text: 'Maschinen und Kapazität' } },
  { gruppe: 'fertigung', tcode: 'SCAL', titel: 'Betriebskalender', text: 'Feiertage und Betriebsurlaub', route: { page: 'betriebskalender' }, einrichten: true },
  { gruppe: 'fertigung', tcode: 'OP4A', titel: 'Schichtmodelle', text: 'Gruppen und Schichtmodelle: Grundlage der Kapazität', route: { page: 'schichtmodelle' }, einrichten: true },
  { gruppe: 'fertigung', tcode: 'OP4E', titel: 'Energiepreise', text: 'Strom, Gas und andere Energie für die Stundensätze', route: { page: 'energiepreise' }, einrichten: true },
  { gruppe: 'fertigung', tcode: 'OP4P', titel: 'Presszeiten', text: 'Presszeit je Werkstoff und Dicke', route: { page: 'presszeiten' }, einrichten: true },
  { gruppe: 'fertigung', tcode: 'OCO1', titel: 'Fertigung einstellen', text: 'Wie an den Arbeitsplätzen gemeldet wird', route: { page: 'fertigung-einstellen' }, einrichten: true },
  { gruppe: 'fertigung', tcode: 'OQM1', titel: 'Qualität einstellen', text: 'Fehlerkatalog, Fristen und Sonderfreigabe', route: { page: 'qualitaet-einstellen' }, einrichten: true },

  // ---------- Werkzeuge und Prüfmittel ----------
  { gruppe: 'werkzeuge', tcode: 'WZ05', titel: 'Werkzeuge', text: 'Fräser, Bohrer, Platten: wo sie liegen, buchen', route: { page: 'werkzeugbestand' },
    anzeige: { ohne: ['werkzeuge.bestand.buchen'], text: 'Was da ist und wo es liegt' },
    anlegen: { tcode: 'WZ01', titel: 'Werkzeugkomponente anlegen', route: { page: 'werkzeugkomponente-anlegen' } } },
  { gruppe: 'werkzeuge', tcode: 'WZ12', titel: 'Komplettwerkzeuge', text: 'Montierte Werkzeuge mit Stückliste und Sollmaßen', route: { page: 'komplettwerkzeuge' },
    anlegen: { tcode: 'WZ11', titel: 'Komplettwerkzeug anlegen', route: { page: 'komplettwerkzeug-anlegen' } } },
  { gruppe: 'werkzeuge', tcode: 'WZ22', titel: 'Werkzeuglisten', text: 'Werkzeuge je Teil und Programm', route: { page: 'werkzeuglisten' },
    anlegen: { tcode: 'WZ21', titel: 'Werkzeugliste anlegen', route: { page: 'werkzeugliste-anlegen' } } },
  { gruppe: 'werkzeuge', tcode: 'WZ25', titel: 'Rüsten', text: 'Welche Werkzeuge im Magazin noch fehlen', route: { page: 'ruesten' } },
  { gruppe: 'werkzeuge', tcode: 'WZ31', titel: 'Werkzeugausgabe', text: 'Entnehmen, zurückgeben, Bruch melden per Scan', route: { page: 'werkzeugausgabe' } },
  { gruppe: 'werkzeuge', tcode: 'WZ27', titel: 'Werkzeugmagazin', text: 'Was in welcher Maschine steckt', route: { page: 'werkzeugmagazin' } },
  { gruppe: 'werkzeuge', tcode: 'WZ51', titel: 'Werkzeuge bestellen', text: 'Was nachbestellt werden muss, je Lieferant', route: { page: 'werkzeuge-bestellen' },
    zaehler: async (s) => zaehle([(await getVorschlaege({ groesse: 1 }, s)).treffer, 'offen']) },
  { gruppe: 'werkzeuge', tcode: 'PM05', titel: 'Prüfmittel', text: 'Sperren, kalibrieren, Etiketten drucken', route: { page: 'pruefmittelliste' },
    anzeige: { ohne: ['pruefmittel.pruefmittel.sperren'], text: 'Was benutzt werden darf und was fällig ist' },
    anlegen: { tcode: 'PM01', titel: 'Prüfmittel anlegen', route: { page: 'pruefmittel-anlegen' } },
    zaehler: async (s, ich) => (darf(ich, 'pruefmittel.kalibrierung.erfassen') ? zaehle([(await getPruefmittelliste({ zustand: 'Ueberfaellig', groesse: 1 }, s)).treffer, 'überfällig']) : null) },
  { gruppe: 'werkzeuge', tcode: 'PM11', titel: 'Kalibrieren', text: 'Prüfmittel im Haus messen und beurteilen', route: { page: 'messprotokoll' } },
  { gruppe: 'werkzeuge', tcode: 'PM13', titel: 'Kalibrierungen', text: 'Nachweis einer Kalibrierung öffnen', route: { page: 'kalibrierung' } },
  { gruppe: 'werkzeuge', tcode: 'PM21', titel: 'Prüfmittel ausgeben', text: 'Wer hat was: ausgeben und zurücknehmen per Scan', route: { page: 'pruefmittelausgabe' } },
  { gruppe: 'werkzeuge', tcode: 'PM31', titel: 'Prüfmittel ans Labor', text: 'Sendung mit Begleitschein, Rücklauf und Kosten', route: { page: 'sendungen' } },
  { gruppe: 'werkzeuge', tcode: 'CF03', titel: 'Betriebsmittel', text: 'Formen, Vorrichtungen, Kundenwerkzeuge und Fristen', route: { page: 'betriebsmittelliste', nurAnzeigen: true },
    anlegen: { tcode: 'CF01', titel: 'Betriebsmittel anlegen', route: { page: 'betriebsmittel-anlegen' } } },
  { gruppe: 'werkzeuge', tcode: 'OWZ1', titel: 'Werkzeuge einstellen', text: 'Schränke und Fächer, Klassen, Meldebestand', route: { page: 'werkzeuge-einstellen' }, einrichten: true },
  { gruppe: 'werkzeuge', tcode: 'OPM1', titel: 'Prüfmittel einstellen', text: 'Fristen und Vorgaben je Typ', route: { page: 'pruefmittel-einstellen' }, einrichten: true },

  // ---------- Material und Partner ----------
  { gruppe: 'material', tcode: 'MM03', titel: 'Artikel', text: 'Suchen, ändern, Umrechnung prüfen', route: { page: 'artikelliste' },
    anzeige: { ohne: ['material.artikel.aendern'], text: 'Suchen, ansehen, Umrechnung prüfen' },
    anlegen: { tcode: 'MM01', titel: 'Artikel anlegen', route: { page: 'artikel-anlegen' } } },
  { gruppe: 'material', tcode: 'MM05', titel: 'Vorartikel', text: 'Teile aus Anfragen erfassen und freigeben', route: { page: 'vorartikel' } },
  { gruppe: 'material', tcode: 'MM07', titel: 'Mögliche Dubletten', text: 'Gleiche Artikel ersetzen oder unterscheiden', route: { page: 'dubletten' } },
  { gruppe: 'material', tcode: 'MSC3', titel: 'Chargen', text: 'Regeneratanteil, Zeugnisse, Verwendungsnachweis', route: { page: 'chargen', nurAnzeigen: true },
    anlegen: { tcode: 'MSC1', titel: 'Charge anlegen', route: { page: 'charge-anlegen' } } },
  { gruppe: 'material', tcode: 'MB56', titel: 'Verwendungsnachweis', text: 'Woraus eine Charge entstand und worin sie steckt', route: { page: 'verwendung' } },
  { gruppe: 'material', tcode: 'MW02', titel: 'Werkstoffe', text: 'Dichte und Zerspanungsgruppe', route: { page: 'werkstoffe' }, einrichten: true,
    anlegen: { tcode: 'MW01', titel: 'Werkstoff anlegen', route: { page: 'werkstoff-anlegen' } } },
  { gruppe: 'material', tcode: 'CUNI', titel: 'Mengeneinheiten', text: 'Feste Einheiten und eigene Zähleinheiten', route: { page: 'einheiten' }, einrichten: true },
  { gruppe: 'material', tcode: 'OMB1', titel: 'Belegangaben', text: 'Was ein Beleg zu einem Artikel nennt', route: { page: 'belegangaben' }, einrichten: true },
  { gruppe: 'material', tcode: 'OMB2', titel: 'Zuschnittvorgaben', text: 'Schnittfuge, Klemmrand und Besäumrand', route: { page: 'zuschnittvorgaben' }, einrichten: true },
  { gruppe: 'material', tcode: 'BP03', titel: 'Partner', text: 'Kunden und Lieferanten finden, Vorgaben und Sperren', route: { page: 'partnerliste', nurAnzeigen: true },
    anlegen: { tcode: 'BP01', titel: 'Partner anlegen', route: { page: 'partner-anlegen' } } },
  { gruppe: 'material', tcode: 'OBB8', titel: 'Zahlung und Lieferung', text: 'Zahlungs- und Lieferbedingungen für Kunden und Lieferanten', route: { page: 'bedingungen' }, einrichten: true },
  { gruppe: 'material', tcode: 'BP08', titel: 'Partner einlesen', text: 'Kunden und Lieferanten aus einer Datei übernehmen', route: { page: 'partner-einlesen' }, einrichten: true },
  { gruppe: 'material', tcode: 'BP09', titel: 'Partner zuordnen', text: 'Kundennamen in Belegen einem Partner zuordnen', route: { page: 'kunden-zuordnen' }, einrichten: true },

  // ---------- System ----------
  { gruppe: 'system', tcode: 'SBWP', titel: 'Meine Aufgaben', text: 'Was zu tun ist, mit Frist und direktem Weg', route: { page: 'aufgaben' } },
  { gruppe: 'system', tcode: 'SU01', titel: 'Benutzer', text: 'Anmeldung, Mandanten und Rollen', route: { page: 'benutzer' } },
  { gruppe: 'system', tcode: 'PFCG', titel: 'Rollen', text: 'Berechtigungen bündeln', route: { page: 'rollen' } },
  { gruppe: 'system', tcode: 'SM36', titel: 'Automatiken', text: 'Was das System selbst tut; Fristen und Eskalation', route: { page: 'automatiken' } },
  { gruppe: 'system', tcode: 'SPAM', titel: 'Update', text: 'Neue Version prüfen und einspielen', route: { page: 'update' } },
  { gruppe: 'system', tcode: 'SCC4', titel: 'Mandanten', text: 'Mandanten anlegen, umbenennen, sperren', route: { page: 'mandanten' }, einrichten: true },
  { gruppe: 'system', tcode: 'SNRO', titel: 'Nummernkreise', text: 'Bereiche und freie Nummern', route: { page: 'nummernkreise' }, einrichten: true },
  { gruppe: 'system', tcode: 'OX02', titel: 'Firmendaten', text: 'Pflichtangaben und Bankverbindungen der Belege', route: { page: 'firmendaten' }, einrichten: true },
  { gruppe: 'system', tcode: 'OVT1', titel: 'Belegvorlagen', text: 'Briefkopf, Logo und Textbausteine', route: { page: 'belegvorlagen' }, einrichten: true },
  { gruppe: 'system', tcode: 'SM01', titel: 'Module', text: 'Installierte Module und Versionen', route: { page: 'module' }, einrichten: true, nur: 'system.benutzer.sehen' },
  { gruppe: 'system', tcode: 'SU3', titel: 'Eigenes Profil', text: 'Passwort ändern', route: { page: 'passwort' }, einrichten: true },
]

/** Darf der Benutzer die Seite öffnen? Ohne Datenbank (Gast) gibt es kein Passwort zu ändern. */
export function kannOeffnen(ich: Ich | null, route: Route): boolean {
  if (route.page === 'passwort') return ich !== null && ich.art !== 'gast'
  const noetig = berechtigungFuer(route)
  return noetig === null || darf(ich, noetig)
}

/** Alles, was der Benutzer öffnen darf (bis auf `nur`), in der Reihenfolge des Katalogs; „+“ nur mit dem Recht zum Anlegen. */
export const erlaubteFunktionen = (ich: Ich | null): Funktion[] => FUNKTIONEN.filter((f) => kannOeffnen(ich, f.route) && (!f.nur || darf(ich, f.nur))).map((f) => ({
  ...f,
  text: f.anzeige && !f.anzeige.ohne.some((r) => darf(ich, r)) ? f.anzeige.text : f.text,
  anlegen: f.anlegen && kannOeffnen(ich, f.anlegen.route) ? f.anlegen : undefined,
}))

export const HOECHSTENS_HAEUFIG = 8

/** Meldet in der Werkstatt, plant aber nicht: „Rückmelden“ steht groß ganz oben. */
export const istWerkstatt = (ich: Ich | null): boolean => darf(ich, 'fertigung.rueckmeldung.melden') && !darf(ich, 'fertigung.auftrag.aendern')

/** Womit eine Rolle täglich arbeitet, erkannt an einem Recht, das nur sie hat; das erste passende gilt. */
const TAEGLICH: readonly { passt: (ich: Ich) => boolean; codes: readonly string[] }[] = [
  { passt: (ich) => darf(ich, 'system.benutzer.sehen'), codes: ['KA22', 'KA03', 'VA22', 'VA05', 'CO05', 'MM03', 'BP03', 'VK33'] },
  { passt: (ich) => darf(ich, 'fertigung.auftrag.aendern'), codes: ['VA05', 'CO05', 'CM01', 'KA22', 'KA03', 'MM05', 'CF03', 'WZ05'] },
  { passt: (ich) => darf(ich, 'kalkulation.kalkulation.freigeben'), codes: ['KA22', 'KA03', 'VK33', 'VA22', 'VA05', 'MM03', 'BP03', 'KA31'] },
  { passt: (ich) => darf(ich, 'angebot.angebot.anlegen'), codes: ['KA22', 'VA22', 'VA25', 'VA05', 'VA06', 'VK33', 'BP03', 'VK19'] },
  { passt: (ich) => darf(ich, 'werkzeuge.bestellung.vorschlagen'), codes: ['WZ31', 'WZ51', 'WZ05', 'WZ25', 'WZ12', 'WZ22', 'CF03'] },
  // Im kleinen Betrieb oft dieselbe Person wie der Prüfmittelbeauftragte: Was sie nicht öffnen darf, fällt weg.
  { passt: (ich) => darf(ich, 'qualitaet.sonderfreigabe.erteilen'), codes: ['QM05', 'QM01', 'PM05', 'PM11', 'PM13', 'CO05', 'MSC3', 'MM03', 'BP03'] },
  { passt: (ich) => darf(ich, 'pruefmittel.kalibrierung.abschliessen'), codes: ['PM05', 'PM21', 'PM31', 'PM11', 'PM13', 'CF03'] },
]
const WERKSTATT = ['CO11', 'WZ25', 'WZ31', 'CO05', 'QM05', 'QM01', 'WZ05', 'PM05', 'CF03']
/** Womit aufgefüllt wird, auch bei selbst gebauten Rollen. */
const ALLGEMEIN = ['KA22', 'KA03', 'VA22', 'VA05', 'CO05', 'MM03', 'BP03', 'VK33', 'CM01', 'WZ05', 'PM05', 'QM05', 'CF03', 'CR01', 'VA06', 'VK12', 'MSC3', 'SU01', 'PFCG', 'SM36', 'SPAM']

/** Kacheln unter „Häufig“: höchstens acht, nur Erlaubtes, nichts zum Einrichten. Die Werkstatt behält ihre kurze Seite. */
export function haeufigeFunktionen(ich: Ich, erlaubt: readonly Funktion[]): Funktion[] {
  const codes = istWerkstatt(ich) && !darf(ich, 'system.benutzer.sehen') ? WERKSTATT : [...(TAEGLICH.find((t) => t.passt(ich))?.codes ?? []), ...ALLGEMEIN]
  return [...new Set(codes)].flatMap((c) => erlaubt.find((f) => f.tcode === c) ?? []).slice(0, HOECHSTENS_HAEUFIG)
}

export interface Verzeichnisgruppe { id: GruppenId; titel: string; funktionen: Funktion[]; einrichten: Funktion[] }

/** Gruppen des Verzeichnisses; ohne erlaubte Funktion entfällt die Gruppe. */
export const verzeichnis = (erlaubt: readonly Funktion[]): Verzeichnisgruppe[] => GRUPPEN.map((g) => {
  const drin = erlaubt.filter((f) => f.gruppe === g.id)
  return { ...g, funktionen: drin.filter((f) => !f.einrichten), einrichten: drin.filter((f) => f.einrichten) }
}).filter((g) => g.funktionen.length + g.einrichten.length > 0)

/** Eine Gruppe in ihrer Spalte; geteilt steht der zweite Teil mit `weiter` am Anfang der nächsten. */
export interface Gruppenteil extends Verzeichnisgruppe { weiter?: boolean }
/** Platz für das Verzeichnis und Höhe einer Zeile und eines Gruppenkopfs samt Abstand, in px gemessen. */
export interface Verzeichnismass { platz: number; zeile: number; kopf: number }

/** Ab so vielen Zeilen darf eine Gruppe auf zwei Spalten stehen, und so viele stehen mindestens beisammen. */
const TEILBAR_AB = 6
const TEIL_MINDESTENS = 2
const HOECHSTENS_GETEILT = 3

const zeilen = (g: Verzeichnisgruppe) => g.funktionen.length + (g.einrichten.length > 0 ? 1 : 0)

/**
 * Verteilt Gruppen der Reihe nach auf höchstens `spalten` Spalten, die längste so kurz wie möglich. Gerechnet wird mit zugeklapptem „Einrichten“:
 * Beim Aufklappen wächst nur die eigene Spalte, keine Gruppe springt in eine andere.
 * Bleibt so keine Zeile Reserve bis zum unteren Rand, werden möglichst wenige lange Gruppen geteilt. Passt es auch dann nicht ganz auf den Bildschirm, bleibt jede beisammen.
 */
export function aufSpalten(gruppen: readonly Verzeichnisgruppe[], spalten: number, mass?: Verzeichnismass): Gruppenteil[][] {
  // Überschrift und Zeilen, dazu gut eine halbe Zeile Abstand.
  const ganz = verteile(gruppen, spalten, (g) => 1.6 + zeilen(g))
  if (!mass) return ganz
  const hoch = (g: Verzeichnisgruppe) => mass.kopf + mass.zeile * zeilen(g)
  const hoehe = (satz: readonly Gruppenteil[][]) => Math.max(0, ...satz.map((s) => s.reduce((h, g) => h + hoch(g), 0)))
  if (hoehe(ganz) + mass.zeile <= mass.platz || gruppen.reduce((h, g) => h + hoch(g), 0) > mass.platz * spalten) return ganz
  let bester = ganz
  for (let n = 1; n <= HOECHSTENS_GETEILT && hoehe(bester) + mass.zeile > mass.platz; n++) {
    for (const teile of geteilt(gruppen, n)) {
      const satz = verteile(teile, spalten, hoch)
      if (hoehe(satz) < hoehe(bester)) bester = satz
    }
  }
  return hoehe(bester) <= mass.platz ? bester : ganz
}

/** Alle Möglichkeiten, genau `n` der langen Gruppen in zwei Teile zu trennen; „Einrichten“ bleibt am Ende. */
function geteilt(gruppen: readonly Verzeichnisgruppe[], n: number): Gruppenteil[][] {
  const [g, ...rest] = gruppen
  if (!g) return n === 0 ? [[]] : []
  const ohne = geteilt(rest, n).map((r) => [g, ...r])
  if (n === 0 || zeilen(g) < TEILBAR_AB) return ohne
  const danach = geteilt(rest, n - 1)
  const mit = Array.from({ length: zeilen(g) - 2 * TEIL_MINDESTENS + 1 }, (_, i) => i + TEIL_MINDESTENS)
    .flatMap((k) => danach.map((r): Gruppenteil[] => [{ ...g, funktionen: g.funktionen.slice(0, k), einrichten: [] }, { ...g, funktionen: g.funktionen.slice(k), weiter: true }, ...r]))
  return [...ohne, ...mit]
}

function verteile(gruppen: readonly Gruppenteil[], spalten: number, hoch: (g: Verzeichnisgruppe) => number): Gruppenteil[][] {
  const fuelle = (grenze: number) => {
    const satz: Gruppenteil[][] = []
    let belegt = Infinity
    for (const g of gruppen) {
      if (belegt + hoch(g) > grenze + 1e-6) { satz.push([]); belegt = 0 }
      satz.at(-1)?.push(g)
      belegt += hoch(g)
    }
    return satz
  }
  const grenzen = gruppen.flatMap((_, von) => gruppen.slice(von).map((_g, n) => gruppen.slice(von, von + n + 1).reduce((s, g) => s + hoch(g), 0))).sort((a, b) => a - b)
  for (const g of grenzen) if (g >= Math.max(...gruppen.map(hoch)) - 1e-6 && fuelle(g).length <= Math.max(1, spalten)) return fuelle(g)
  return gruppen.length > 0 ? [[...gruppen]] : []
}

// ---------- „Einrichten“ auf- oder zugeklappt, je Benutzer und Mandant ----------

type Speicher = Pick<Storage, 'getItem' | 'setItem'>
const schluessel = (ich: Ich) => `tw-erp.einrichten.${ich.benutzer.id}.${ich.mandant.nummer}`

export function offeneGruppen(speicher: Speicher, ich: Ich): GruppenId[] {
  try {
    const roh = JSON.parse(speicher.getItem(schluessel(ich)) ?? '[]') as unknown
    return Array.isArray(roh) ? GRUPPEN.map((g) => g.id).filter((id) => roh.includes(id)) : []
  } catch {
    return []
  }
}

export function merkeOffeneGruppen(speicher: Speicher, ich: Ich, offen: readonly GruppenId[]): void {
  try {
    speicher.setItem(schluessel(ich), JSON.stringify(offen))
  } catch {
    // Speicher gesperrt oder voll: dann bleibt „Einrichten“ beim nächsten Mal zu.
  }
}

// ---------- Befehlsfeld: Funktionen nach Namen ----------

export interface Vorschlag { tcode: string; titel: string; route: Route }
const HOECHSTENS_VORSCHLAEGE = 8

/**
 * Funktionen zu einer Eingabe im Befehlsfeld: „schn“ findet Schnittwerte und Verschnittplan. Zuerst, was so anfängt, dann was es im Namen trägt, dann
 * Kürzel, dann der Text dazu. Nummern und Befehle („/n…“) bekommen keine Vorschläge.
 */
export function vorschlaege(eingabe: string, erlaubt: readonly Funktion[]): Vorschlag[] {
  const wort = eingabe.trim()
  if (wort.length < 2 || /^[/?\d]/.test(wort)) return []
  const trifft = sucher(wort)
  const formen = suchformen(suchwoerter(wort)[0] ?? '')
  const beginnt = (text: string) => formen.some((w) => normalisiere(text).startsWith(w))
  const rang = (titel: string, tcode: string, text: string): number | null => {
    if (trifft(titel)) return beginnt(titel) ? 0 : titel.split(/\s+/).some(beginnt) ? 1 : 2
    return beginnt(tcode) && trifft(tcode, titel) ? 3 : trifft(titel, text) ? 4 : null
  }
  return erlaubt
    .flatMap((f) => [{ ...f, rang: rang(f.titel, f.tcode, f.text) }, ...(f.anlegen ? [{ ...f.anlegen, rang: rang(f.anlegen.titel, f.anlegen.tcode, '') }] : [])])
    .flatMap((v) => (v.rang === null ? [] : [{ rang: v.rang, vorschlag: { tcode: v.tcode, titel: v.titel, route: v.route } }]))
    .sort((a, b) => a.rang - b.rang)
    .slice(0, HOECHSTENS_VORSCHLAEGE)
    .map((v) => v.vorschlag)
}

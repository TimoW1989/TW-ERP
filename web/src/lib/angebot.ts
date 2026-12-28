// Angebote (VA21–VA23): Typen, Aufrufe und reine Formularfunktionen. Preise, Nachlass und Summe rechnet nur der Server; die Seite schickt den
// Stand des Formulars an „rechnen“ und zeigt die Antwort. So kann keine zweite Rechnung abweichen.
import { anfrage, type Aenderung } from './api'
import { feldwert, formatNumber, parseNumber, preiswert, zahlmeldung } from './format'
import { listenUrl, type Listenseite } from './listenseite'
import { geldText, type Plattenvorschlag } from './preise'
import { alsFelder, ausFeldern, liesToleranz, TOLERANZ_HINWEIS, toleranzText, type Dickentoleranz } from './toleranz'

const A = '/api/angebot/angebote'
const get = <T,>(url: string, signal?: AbortSignal) => anfrage<T>('GET', url, undefined, signal)

export type Angebotsstatus = 'Entwurf' | 'Freigegeben' | 'Versendet' | 'Abgeloest' | 'Verworfen' | 'Angenommen' | 'TeilweiseAngenommen' | 'Abgesagt'
export const ANGEBOTSSTATUS: Readonly<Record<Angebotsstatus, { text: string; tone: 'neutral' | 'information' | 'positive' | 'warning' | 'negative' }>> = {
  Entwurf: { text: 'Entwurf', tone: 'information' },
  Freigegeben: { text: 'ausgegeben', tone: 'positive' },
  Versendet: { text: 'versendet', tone: 'positive' },
  Abgeloest: { text: 'abgelöst', tone: 'neutral' },
  Verworfen: { text: 'verworfen', tone: 'neutral' },
  Angenommen: { text: 'bestellt', tone: 'positive' },
  TeilweiseAngenommen: { text: 'teilweise bestellt', tone: 'positive' },
  Abgesagt: { text: 'abgesagt', tone: 'neutral' },
}
export type Positionsart = 'Kalkulation' | 'Einmalkosten' | 'Frei' | 'Text' | 'Zuschnitt' | 'Artikel'
/** Nur „Normal“ zählt in die Summe. */
export type Zaehlweise = 'Normal' | 'Alternative' | 'Optional'
export const ZAEHLWEISE: Readonly<Record<Zaehlweise, string>> = { Normal: 'in die Summe', Alternative: 'Alternative, nicht in der Summe', Optional: 'auf Wunsch, nicht in der Summe' }
export type Versandweg = 'EMail' | 'Post' | 'Portal' | 'Persoenlich'
export const VERSANDWEG: Readonly<Record<Versandweg, string>> = { EMail: 'E-Mail', Post: 'Post', Portal: 'Portal des Kunden', Persoenlich: 'persönlich' }

export interface AngebotZeile {
  id: string
  nummer: string
  versionsnummer: number
  kunde: string
  partner: string | null
  anfrage: number | null
  kundenreferenz: string | null
  status: Angebotsstatus
  angebotsdatum: string
  gueltigBis: string
  netto: number | null
  angebotswert: number
  waehrung: string
  betreuer: string | null
  geaendertAm: string
  versendetAm: string | null
  /** Nächster Termin, sonst der Tag vor dem Ablauf, an dem erinnert wird. */
  nachfassenAm: string | null
  abgelaufen: boolean
  faellig: boolean
  freigabe: Freigabestatus
  letzteNotiz: string | null
  letzteNotizAm: string | null
  /** Nach einer Teilabsage: was noch zu bestellen ist, ohne Zuschläge; sonst null. */
  offenerWert: number | null
  /** Teilweise bestellt, der Rest lässt sich noch bestellen. */
  restOffen?: boolean
}
/** `andereStaende`: Treffer der Suche, die der Status gerade verbirgt. */
export type Angebotsseite = Listenseite<AngebotZeile> & { andereStaende?: number; aehnlich?: boolean }
export type Freigabestatus = 'Keine' | 'Angefordert' | 'Erteilt' | 'Abgelehnt'
export interface Freigabestand {
  /** Ohne Recht auf die Preisgrenze steht dazu höchstens „Preisabweichung“ da, beim Rechnen nichts. */
  gruende: string[]
  sperrt: boolean
  status: Freigabestatus
  /** Was seit der Freigabe schlechter geworden ist. */
  geaendert: string[]
  angefordertVon: string | null
  angefordertAm: string | null
  bitte: string | null
  entschiedenVon: string | null
  entschiedenAm: string | null
  text: string | null
  darfEntscheiden: boolean
  hindernis: string | null
  /** Beim Rechnen: Ob ein Preis unter dem kalkulierten eine Freigabe braucht, zeigt sich erst beim Sichern. */
  erstBeimSichern: boolean
}
export type Nachfassansicht = 'Offen' | 'Faellig' | 'NichtVersendet' | 'Abgelaufen' | 'Freigabe'
export const NACHFASSANSICHT: Readonly<Record<Nachfassansicht, string>> = { Offen: 'alle offenen', Faellig: 'jetzt fällig', NichtVersendet: 'nicht als versendet gemeldet', Abgelaufen: 'abgelaufen', Freigabe: 'warten auf Freigabe' }
export interface Absagegrund { schluessel: string; text: string; textPflicht: boolean }
/** `schluessel` geht mit der Annahme zurück: So weiß der Server, was der Benutzer gesehen hat. */
/** `nurBestaetigen`: ein anderer Preis, den der Kunde kennen muss; eine Begründung braucht er nicht. */
export interface Annahmewarnung { schluessel: string; text: string; position: number | null; nurBestaetigen?: boolean }
export interface Bestellzeile { position: number; menge: number; einheitText: string; preis: number; preiseinheit: number; wert: number; hinweis: string | null; /** Eine größere angebotene Menge kostet insgesamt weniger; nur intern. */ vorschlag?: { menge: number; text: string } | null }
/** Was die eingegebene Bestellung kostet; `mindermenge` ist der Satz zum Mindestauftragswert, wenn er greift. */
export interface Annahmevorschau { positionen: Bestellzeile[]; wert: number; zuschlaege: { text: string; betrag: number | null }[]; mindermenge: string | null; warnungen: Annahmewarnung[]; /** Je Positionsnummer, 0 = zur ganzen Bestellung. */ fehler?: Readonly<Record<string, string>> }
export interface Positionsabschluss { antwort: 'Bestellt' | 'Abgesagt'; menge: number | null; preis: number | null; preiseinheit: number | null; wert: number | null; grund: string | null; text: string | null; /** Nummer der Bestellung, 1 = die erste. */ bestellung?: number | null }
/** Bestellung zum Angebot; bleibt der Rest offen, folgt eine weitere. */
export interface Bestellung { nummer: number; bestellart: 'Schriftlich' | 'Telefonisch'; bestellnummer: string | null; bestelldatum: string; besteller?: string | null; dokument: { dokument: string; version: number } | null; positionen: number[]; wert: number; entscheidung: string | null; von: string | null; am: string | null }
export interface Abschluss {
  bestellart: 'Schriftlich' | 'Telefonisch' | null
  bestellnummer: string | null
  bestelldatum: string | null
  besteller?: string | null
  bestellung: { dokument: string; version: number } | null
  wert: number | null
  absagegrund: string | null
  absagetext: string | null
  entscheidung: string | null
  von: string | null
  am: string | null
  interessent: boolean
}
export interface Annahme {
  bestellnummer: string | null
  bestelldatum: string | null
  telefonisch: boolean
  besteller: string | null
  positionen: { position: number; menge: number | null }[]
  /** Der Kunde bestellt den Rest vielleicht später; dann braucht es keinen Grund. */
  restOffen: boolean
  restgrund: string | null
  resttext: string | null
  entscheidung: string | null
  geseheneWarnungen: string[]
}
export interface Vereinbarungsvorschlag {
  gueltigAb: string | null
  gueltigBis: string | null
  zeilen: { position: number; artikel: string; index: string | null; bezeichnung: string; stufen: { abMenge: number; preis: number }[]; einheit: string; preismenge: number; befund: 'Moeglich' | 'Angelegt' | 'Vorhanden' | 'Ungueltig' | 'KeinRecht'; vereinbarung: string | null; fehler: string[]; hinweise: string[]; bestehend?: BestehendeVereinbarung[]; freigabehinweis?: string | null; wartetAufFreigabe?: boolean }[]
}
/** Vereinbarung, vor der die neue gälte. `stufen` leer und `vergleichbar` false: andere Einheit oder Währung. */
export interface BestehendeVereinbarung { nummer: string; aus: string; gueltigAb: string; gueltigBis: string | null; stufen: { abMenge: number; bisher: number; neu: number }[]; teurer: boolean; vergleichbar: boolean }
export interface Angebotseinstellung {
  gueltigkeitTage: number
  endbetragAusweisen: boolean
  steuersatz: number
  freigabeAbWert: number
  freigabeAbNachlass: number
  /** null = nicht prüfen. */
  freigabeAbFreiemPreis: number | null
  freigabeAbTagen: number
  vierAugen: boolean
  nachfassenNachVersand: number
  nachfassenVorAblauf: number
  version: number
}
export interface Mengenzeile {
  id: string
  menge: number
  einheit: string
  einheitText: string
  preiseinheit: number
  /** Kalkulierter Preis je Preiseinheit; null ohne Kalkulation zu dieser Menge. */
  ausgangspreis: number | null
  nachlass: number | null
  preis: number | null
  stueckpreis: number | null
  wert: number | null
  /** In %, positiv = Nachlass. */
  abweichung: number | null
  hinweis: string | null
  /** Liste, Zeile und Staffelstufe des Preises; fehlt ohne Recht auf Preislisten. */
  herkunft?: string | null
  /** Größere Menge, die insgesamt weniger kostet: nur für den Vertrieb, nie im Beleg. */
  vorschlag?: { menge: number; text: string } | null
  /** Preis im Angebot, aus dem die Zeile kopiert ist; `aenderung` in %, positiv = teurer. */
  altpreis?: { preis: number; preiseinheit: number; waehrung: string; aenderung: number | null } | null
}
export type Kopierart = 'Alles' | 'Offene'
/** Angebot, aus dem dieses kopiert ist, oder eines, das daraus entstanden ist. */
export interface Angebotsverweis { nummer: string; versionsnummer: number; art: Kopierart; status: Angebotsstatus | null; kunde: string | null }
/** Zuschnitt nach Maß; `werkstoff` ist dann die Werkstoffnummer und `oberflaeche` ein Schlüssel aus OBERFLAECHE. */
export interface Zuschnittmasse {
  sorte: string | null
  farbe: string | null
  rezyklat: string | null
  laengeMm: number | null
  breiteMm: number | null
  staerkeMm: number | null
  ausgangsdickeMm: number | null
  dickentoleranzMm: number | null
  masstoleranzMm: number | null
  kante: string | null
}
/** Abweichung der Dicke nach unten, wenn sie anders ist als die nach oben; im Formular steht beides in einem Feld. */
interface Untertoleranz { dickentoleranzMinusMm?: number | null }
export interface Angebotsposition extends Zuschnittmasse, Untertoleranz {
  /** Andere Dickentoleranz als die Vorgabe: infrage kommende Platten mit ihrem Grundpreis; `offen` hält das Ausgeben an. */
  dickenwahl?: { offen: boolean; dicken: { dickeMm: number; preis: number | null; preiseinheit: number; gewaehlt: boolean }[] } | null
  /** Dickentoleranz, die ohne eigene gilt; fehlt, wenn die Ware keine hat. */
  dickenvorgabe?: Dickentoleranz | null
  id: string
  nummer: number
  art: Positionsart
  anfrageposition: number | null
  artikel: string | null
  index: string | null
  zeichnungsnummer: string | null
  kundenSachnummer: string | null
  bezeichnung: string
  text: string | null
  lieferzeitAt: number | null
  kalkulation: number | null
  kalkulationsversion: number | null
  preisgrund: string | null
  mengen: Mengenzeile[]
  neuer: { version: number; text: string } | null
  hinweise: string[]
  /** Angaben laut Anfrage oder von Hand; leer gilt der Artikel. */
  werkstoff: string | null
  oberflaeche: string | null
  gewichtKg: number | null
  bezeichnungEn: string | null
  /** Der Kunde stellt Material bei; die Lieferzeit zählt dann ab dessen Eingang. */
  beistellung: boolean
  eigentum: Werkzeugeigentum | null
  zaehlweise: Zaehlweise
  /** Ob sie in die Summe zählt; Einmalkosten zählen wie ihre Position. */
  zaehlt: boolean
  /** Geänderte Mengen der Anfrage oder eine laufende Nachkalkulation. */
  nachkalkulation: string | null
  /** Einmalkosten, Alternative, auf Wunsch: Id der Hauptposition. */
  bezug: string | null
  /** Zeilen unter der Bezeichnung, wie sie im Beleg stehen, ohne den eigenen Text. */
  belegzeilen: string[]
  abweichungen: Angabenabweichung[]
  /** Platte, die „Neuware“ oder „Regenerat“ erfüllt, wenn Sorte oder Platte dem widersprechen. */
  plattenvorschlag?: Plattenvorschlag | null
  /** Was der Kunde dazu gesagt hat. */
  antwort?: Positionsabschluss | null
}
export type Werkzeugeigentum = 'Kunde' | 'Lieferant'
export const EIGENTUM: Readonly<Record<Werkzeugeigentum, string>> = { Kunde: 'gehört dem Kunden', Lieferant: 'bleibt bei uns' }
/** Angabe an der Position, die vom Artikel abweicht; das Leeren des Felds übernimmt den Artikel. */
export interface Angabenabweichung { feld: 'werkstoff' | 'oberflaeche' | 'gewichtKg'; angebot: string; stamm: string }
export type Belegsprache = 'de' | 'en'
export interface Angebotshinweis { art: 'Fehlt' | 'Warnung' | 'Information'; text: string; anfrageposition: number | null; sprungziel?: string | null; preiseNeu?: boolean }
export interface Angebotszuschlag { ort: 'Summe' | 'Position' | 'Text'; text: string; betrag: number | null; position: number | null }
export interface Angebotsversion {
  id: string
  versionsnummer: number
  status: Angebotsstatus
  angebotsdatum: string
  netto: number | null
  angebotswert: number
  ausgegebenVon: string | null
  ausgegebenAm: string | null
  versendetAm: string | null
  aenderungsgrund: string | null
}
export interface Angebot {
  id: string
  nummer: string
  versionsnummer: number
  status: Angebotsstatus
  partner: string | null
  kunde: string
  anfrage: number | null
  kundenreferenz: string | null
  betreuer: string | null
  angebotsdatum: string
  gueltigBis: string
  sprache: Belegsprache
  anfragedatum: string | null
  betreuerTelefon: string | null
  betreuerEMail: string | null
  waehrung: string
  anschrift: string
  /** Fehlt ohne partner.ansprechpartner.sehen. */
  ansprechpartner?: string | null
  ansprechpartnerEMail?: string | null
  /** Fehlt ohne partner.konditionen.sehen. */
  zahlungsbedingung?: string | null
  lieferbedingung?: string | null
  kopftext: string | null
  kopftextEigen: boolean
  fusstext: string | null
  fusstextEigen: boolean
  positionen: Angebotsposition[]
  positionssumme: number | null
  /** Zuschläge und Auffüllen auf den Mindestauftragswert, in Belegreihenfolge. */
  zuschlaege: Angebotszuschlag[]
  /** Es gibt Zuschläge, die ohne partner.konditionen.sehen fehlen. */
  zuschlagVerdeckt: boolean
  summe: { netto: number | null; staffel: boolean; angebotswert: number; steuer: number | null; endbetrag: number | null }
  steuersatz: number | null
  abweichung: { nachlaesse: number; groesste: number | null; aufschlaege: number; ohneKalkulation: number }
  freigabe: Freigabestand
  abgelaufen: boolean
  nachfassenAm: string | null
  nachfassungen: { zeit: string; von: string; text: string }[]
  abschluss: Abschluss | null
  /** Nach einer Teilabsage: was noch zu bestellen ist, ohne Zuschläge; sonst null. Die Summe bleibt, wie sie im Beleg steht. */
  offenerWert: number | null
  hinweise: Angebotshinweis[]
  beleg: { dokument: string; version: number; pruefsumme: string | null; demobeleg: boolean } | null
  belegfaehig: boolean
  ausgegebenVon: string | null
  ausgegebenAm: string | null
  versandweg: Versandweg | null
  versandempfaenger?: string | null
  versendetVon: string | null
  versendetAm: string | null
  aenderungsgrund: string | null
  verwerfungsgrund: string | null
  versionen: Angebotsversion[]
  herkunft?: Angebotsverweis | null
  kopien?: Angebotsverweis[]
  /** Nach einer Teilabsage oder Teilbestellung ist noch etwas offen. */
  restpositionen?: boolean
  /** Teilweise bestellt; der Rest lässt sich noch zu diesen Bedingungen bestellen. */
  restOffen?: boolean
  /** Der Rest war offen, das Angebot gilt nicht mehr. */
  restAbgelaufen?: boolean
  bestellungen?: Bestellung[]
  erstelltVon: string
  geaendertAm: string
  version: number
}
export interface Angebotsstamm { einheiten: { wert: string; text: string; nachkommastellen: number }[]; preiseinheiten: number[] }

export interface Angebotsfilter { suche?: string; /** Auch bestellte, abgesagte, abgelöste und verworfene. */ alleStaende?: boolean; status?: string; anfrage?: number; faellig?: string; bei?: string; nachfassen?: string; sortierung?: string; seite?: number; groesse?: number; nummern?: readonly string[] }
export const angeboteUrl = (f: Angebotsfilter): string => listenUrl(A, { ...f, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getAngebote = (f: Angebotsfilter, signal?: AbortSignal) => get<Angebotsseite>(angeboteUrl(f), signal)
export const getAngebotsstamm = (signal?: AbortSignal) => get<Angebotsstamm>('/api/angebot/stamm', signal)
export const getAngebot = (nummer: string, version?: number, signal?: AbortSignal) => get<Angebot>(`${A}/nummer/${encodeURIComponent(nummer)}${version ? `?version=${version}` : ''}`, signal)
export const createAngebot = (anfragenummer: number, trotzdem = false) => anfrage<Angebot>('POST', A, { anfrage: anfragenummer, trotzdem })
/** Ohne Anfrage: Kunde aus dem Stamm oder nur sein Name, dazu die ersten Positionen. */
export interface OhneAnfrage { partner: string | null; kunde: string | null; positionen: Partial<PositionEingabe>[]; /** Freigegebene Kalkulation als Position; ohne Kunden gilt ihrer. */ kalkulation?: number; trotzdem?: boolean }
/** Wohin eine freigegebene Kalkulation kann; `grund` sagt, warum sie sich nicht anbieten lässt. */
export interface Kalkulationsziel { grund: string | null; partner: string | null; kunde: string | null; entwuerfe: { id: string; nummer: string; versionsnummer: number; version: number; positionen: number; kundenreferenz: string | null }[] }
export const getKalkulationsziele = (kalkulation: number, partner?: string, signal?: AbortSignal) => get<Kalkulationsziel>(`/api/angebot/kalkulationen/${kalkulation}/ziele${partner ? `?partner=${encodeURIComponent(partner)}` : ''}`, signal)
export const createOhneAnfrage = (e: OhneAnfrage) => anfrage<Angebot>('POST', A, e)

type Satz = Pick<Angebot, 'id' | 'version'>
const aktion = (a: Satz, name: string, mehr: object = {}) => anfrage<Angebot>('POST', `${A}/${a.id}/${name}`, { version: a.version, ...mehr })
export const updateAngebot = (a: Satz, e: AngebotEingabe) => anfrage<Angebot>('PUT', `${A}/${a.id}`, e)
export const rechne = (a: Satz, e: AngebotEingabe, signal?: AbortSignal) => anfrage<Angebot>('POST', `${A}/${a.id}/rechnen`, e, signal)
export const holeKundendaten = (a: Satz, partner?: string) => aktion(a, 'kundendaten', partner ? { partner } : {})
/** Listenpreise, Zuschläge und Mindestauftragswert von heute; Nachlässe gelten weiter. */
export const holePreise = (a: Satz) => aktion(a, 'preise')
/** Was die Kopie übernimmt; ohne `art` und `positionen` gilt der Vorschlag des Servers. */
export interface Kopierwunsch { art: Kopierart | null; positionen: readonly number[] | null; partner: string | null; kunde: string | null; handpreise: boolean }
export interface Kopiemenge { menge: number; einheitText: string; altpreis: number | null; altpreiseinheit: number; preis: number | null; preiseinheit: number; aenderung: number | null; handpreis: string | null; hinweis: string | null }
/** `teil`: Nummer der Position, ohne die Einmalkosten nicht mitkommen. */
export interface Kopieposition { nummer: number; art: Positionsart; bezeichnung: string; artikel: string | null; index: string | null; zeichnungsnummer: string | null; uebernehmen: boolean; grund: string | null; teil: number | null; hinweise: string[]; mengen: Kopiemenge[] }
/** `schluessel` geht mit dem Anlegen zurück: Zweimal geklickt ist trotzdem nur ein Angebot. */
export interface Kopievorschau {
  version: number
  schluessel: string
  art: Kopierart
  offeneMoeglich: boolean
  partner: string | null
  kunde: string
  gleicherKunde: boolean
  sprache: Belegsprache
  waehrung: string
  altwaehrung: string
  gueltigBis: string
  handpreise: number
  darfHandpreise: boolean
  sperre: string | null
  hinweise: string[]
  positionen: Kopieposition[]
}
export const getKopievorschau = (id: string, w: Kopierwunsch, signal?: AbortSignal) => anfrage<Kopievorschau>('POST', `${A}/${id}/kopie/vorschau`, w, signal)
export const kopiere = (id: string, w: Kopierwunsch, version: number, schluessel: string) => anfrage<Angebot>('POST', `${A}/${id}/kopie`, { ...w, version, schluessel })
export const holeAnfrageposition = (a: Satz, position: number) => aktion(a, 'anfrageposition', { position })
export const holeKalkulation = (a: Satz, kalkulation: number) => aktion(a, 'kalkulation', { kalkulation })
export const holeNeueKalkulation = (a: Satz, position: string) => aktion(a, `positionen/${position}/neue-kalkulation`)
export const neueAngebotsversion = (a: Satz, grund: string, neueKalkulation = false) => aktion(a, 'version', { grund, neueKalkulation })
export const verwirfAngebot = (a: Satz, grund: string) => aktion(a, 'verwerfen', { grund })
export const gibAus = (a: Satz) => aktion(a, 'ausgeben')
export const meldeVersand = (a: Satz, weg: Versandweg, empfaenger: string) => aktion(a, 'versendet', { weg, empfaenger })
/** Freigabe durch eine zweite Person. */
export const fordereFreigabe = (a: Satz, bitte: string) => aktion(a, 'freigabe/anfordern', { grund: bitte })
export const entscheideFreigabe = (a: Satz, freigeben: boolean, grund: string | null) => aktion(a, 'freigabe/entscheiden', { freigeben, grund })
export const meldeNachgefasst = (a: Satz, text: string, wieder: string | null) => aktion(a, 'nachfassen', { text, wieder })
export const getAbsagegruende = (signal?: AbortSignal) => get<Absagegrund[]>('/api/angebot/absagegruende', signal)
/** `sperre`: warum es gar nicht geht, z. B. weil eine andere Version bestellt ist. `hinweise` brauchen weder Haken noch Grund. */
export const getAnnahmewarnungen = (a: Satz, bestelldatum: string, signal?: AbortSignal) => get<{ warnungen: Annahmewarnung[]; hinweise?: string[]; sperre?: string | null }>(`${A}/${a.id}/annahme?bestelldatum=${bestelldatum}`, signal)
export const pruefeAnnahme = (a: Satz, positionen: Annahme['positionen'], signal?: AbortSignal) => anfrage<Annahmevorschau>('POST', `${A}/${a.id}/annahme/pruefen`, { positionen }, signal)
export const nimmAn = (a: Satz, e: Annahme) => aktion(a, 'annahme', e)
/** `positionen` null = das ganze Angebot. */
export const sagAb = (a: Satz, grund: string, text: string, positionen: readonly number[] | null) => aktion(a, 'absage', { grund: grund || null, text, positionen })
/** Eine einzelne Absage war ein Irrtum; das Angebot muss noch offen sein. */
export const nimmAbsageZurueck = (a: Satz, position: number) => aktion(a, 'absage/zuruecknehmen', { position })
export const oeffneWieder = (a: Satz, grund: string) => aktion(a, 'oeffnen', { grund })
export const getVereinbarungsvorschlag = (a: Satz, signal?: AbortSignal) => get<Vereinbarungsvorschlag>(`${A}/${a.id}/vereinbarung`, signal)
export const legeVereinbarungenAn = (a: Satz, positionen: readonly number[], gueltigBis: string | null, verdraengt: readonly string[]) => anfrage<Vereinbarungsvorschlag>('POST', `${A}/${a.id}/vereinbarung`, { positionen, gueltigBis, verdraengt })
/** Ob sich etwas vereinbaren lässt: bestellte Teile mit Artikel für einen Kunden im Stamm. Zuschnitte kommen aus der Preisliste (wie `Wuensche` am Server). */
export const vereinbar = (a: Pick<Angebot, 'partner' | 'positionen'>): boolean => a.partner !== null && a.positionen.some((p) => p.antwort?.antwort === 'Bestellt' && p.artikel && (p.art === 'Kalkulation' || p.art === 'Artikel'))
export const getAngebotseinstellung = (signal?: AbortSignal) => get<Angebotseinstellung>('/api/angebot/einstellung', signal)
export const updateAngebotseinstellung = (e: Angebotseinstellung) => anfrage<Angebotseinstellung>('PUT', '/api/angebot/einstellung', e)
/** Einmalkosten eines Teils: Sie werden mit ihm bestellt oder abgesagt, nie allein. */
export const folgtTeil = (a: Pick<Angebot, 'positionen'>, p: Angebotsposition): boolean => p.art === 'Einmalkosten' && p.bezug !== null && a.positionen.some((x) => x.id === p.bezug)
/** Hauptposition mit ihren Alternativen: davon geht nur eine. */
const gruppe = (p: Angebotsposition) => (p.zaehlweise === 'Alternative' ? p.bezug : p.id)
/** Positionen, die der Kunde einzeln bestellen kann; ohne die schon bestellten und ihre Alternativen. */
export const bestellbar = (a: Pick<Angebot, 'positionen'>): Angebotsposition[] => {
  const vergeben = new Set(a.positionen.filter((p) => p.antwort?.antwort === 'Bestellt').map(gruppe))
  return a.positionen.filter((p) => p.mengen.some((m) => m.preis !== null) && !folgtTeil(a, p) && !vergeben.has(gruppe(p)))
}
/** „300 × 200 × 20 mm, PE1000 REIN schwarz“: Zuschnitte heißen alle gleich, erst die Maße sagen, welcher gemeint ist. */
export const massUndMaterial = (p: Angebotsposition): string => [
  p.laengeMm && p.breiteMm ? `${[p.laengeMm, p.breiteMm, p.staerkeMm ?? p.ausgangsdickeMm].filter((x) => x != null).map((x) => feldwert(x)).join(' × ')} mm` : '',
  [p.werkstoff, p.sorte, p.farbe].filter(Boolean).join(' '),
].filter(Boolean).join(', ')
export const vorschauUrl = (a: Satz) => `${A}/${a.id}/vorschau?stand=${a.version}`
export const getAngebotAenderungen = (id: string, signal?: AbortSignal) => get<Aenderung[]>(`${A}/${id}/aenderungen`, signal)
export const angebotsbezug = (nummer: string) => ({ modul: 'angebot', objektart: 'Angebot', schluessel: nummer })

// ---------- Anzeige ----------

const NBSP = '\u00A0'
export const angebotskennung = (a: Pick<Angebot, 'nummer' | 'versionsnummer'>) => `${a.nummer}/${a.versionsnummer}`
/** „3,1 % Nachlass“, „2 % Aufschlag“; ohne Abweichung leer. */
export function abweichungText(prozent: number | null): string {
  if (prozent === null || prozent === 0) return ''
  return `${formatNumber(Math.abs(prozent), 2).replace(/,?0+$/, '')}${NBSP}% ${prozent > 0 ? 'Nachlass' : 'Aufschlag'}`
}
/** Neuer gegen alten Preis: „+19,7 %“, „−3,1 %“ oder „gleich“; leer, wenn sich nichts vergleichen lässt. */
export const aenderungText = (prozent: number | null): string => prozent === null ? '' : prozent === 0 ? 'gleich' : `${prozent > 0 ? '+' : '−'}${formatNumber(Math.abs(prozent), 1)}${NBSP}%`
/** „10 Stk 66,77 € (+19,7 %)“: was die Zeile im alten Angebot gekostet hat. */
export function altpreisText(z: Pick<Mengenzeile, 'menge' | 'einheitText' | 'preiseinheit' | 'altpreis'>): string {
  const alt = z.altpreis
  if (!alt) return ''
  const aenderung = aenderungText(alt.aenderung)
  return `${feldwert(z.menge)}${NBSP}${z.einheitText} ${geldText(alt.preis, alt.waehrung)}${alt.preiseinheit === 1 && z.preiseinheit === 1 ? '' : ` je ${feldwert(alt.preiseinheit)}`}${aenderung ? ` (${aenderung})` : ''}`
}
export function abweichungen(a: Pick<Angebot, 'abweichung'>): string {
  const { nachlaesse, groesste, aufschlaege, ohneKalkulation } = a.abweichung
  const zeilen = (n: number) => (n === 1 ? '1 Zeile' : `${n} Zeilen`)
  return [
    nachlaesse > 0 ? `${zeilen(nachlaesse)} mit Nachlass, größter ${abweichungText(groesste).replace(' Nachlass', '')}` : null,
    aufschlaege > 0 ? `${zeilen(aufschlaege)} mit Aufschlag` : null,
    ohneKalkulation > 0 ? `${zeilen(ohneKalkulation)} mit Preis ohne Kalkulation` : null,
  ].filter(Boolean).join('; ')
}

// ---------- Formular ----------

export interface ZeileFormular {
  key: number
  id: string | null
  menge: string
  einheit: string
  /** Leer = der Server schlägt vor. */
  preiseinheit: string
  nachlass: string
  /** Preis von Hand; null = der gerechnete. */
  preis: string | null
}
/** Maße und Material des Zuschnitts als Text; bei anderen Positionen leer. */
export type Zuschnittformular = Record<keyof Zuschnittmasse, string>
/** Was `Zuschnittfelder` braucht; im Angebot und im Auftrag gleich. */
export type Zuschnittangaben = Zuschnittformular & { werkstoff: string; oberflaeche: string }
export interface PositionFormular extends Zuschnittformular {
  key: number
  id: string | null
  art: Positionsart
  nummer: number | null
  bezeichnung: string
  zeichnungsnummer: string
  index: string
  kundenSachnummer: string
  text: string
  lieferzeitAt: string
  preisgrund: string
  werkstoff: string
  oberflaeche: string
  gewichtKg: string
  bezeichnungEn: string
  beistellung: boolean
  eigentum: Werkzeugeigentum | ''
  /** Neuer Lagerartikel; gesicherte Positionen behalten ihren. */
  artikel: string
  zaehlweise: Zaehlweise
  /** Schlüssel der Hauptposition im Formular. */
  haupt: number | null
  mengen: ZeileFormular[]
  /** Neue Position: Fingerabdruck beim Anlegen, damit jede Eingabe auffällt; sonst leer. */
  ausgang: string
}
export interface AngebotFormular {
  sprache: Belegsprache
  anfragedatum: string
  kundenreferenz: string
  angebotsdatum: string
  gueltigBis: string
  anschrift: string
  ansprechpartner: string
  ansprechpartnerEMail: string
  zahlungsbedingung: string
  lieferbedingung: string
  /** null = Vorgabetext des Textbausteins. */
  kopftext: string | null
  fusstext: string | null
  positionen: PositionFormular[]
}
export interface PositionEingabe extends Zuschnittmasse, Untertoleranz {
  id: string | null
  art: Positionsart
  nummer: number | null
  bezeichnung: string
  zeichnungsnummer: string | null
  index: string | null
  kundenSachnummer: string | null
  text: string | null
  lieferzeitAt: number | null
  preisgrund: string | null
  werkstoff: string | null
  oberflaeche: string | null
  gewichtKg: number | null
  bezeichnungEn: string | null
  beistellung: boolean
  eigentum: Werkzeugeigentum | null
  artikel: string | null
  zaehlweise: Zaehlweise
  /** Stelle der Hauptposition in der Eingabe. */
  zu: number | null
  mengen: { id: string | null; menge: number | null; einheit: string; preiseinheit: number | null; preis: number | null; nachlass: number | null }[]
}
export interface AngebotEingabe {
  version: number
  sprache: Belegsprache
  anfragedatum: string | null
  kundenreferenz: string | null
  angebotsdatum: string | null
  gueltigBis: string | null
  anschrift: string
  ansprechpartner: string | null
  ansprechpartnerEMail: string | null
  zahlungsbedingung: string | null
  lieferbedingung: string | null
  kopftext: string | null
  fusstext: string | null
  positionen: PositionEingabe[]
}
export type Feldfehler = Partial<Record<string, string>>

export const MENGENZEILEN_MAX = 10
let naechster = 1
export const neueMenge = (einheit = 'STK', menge = '', nachlass = ''): ZeileFormular => ({ key: naechster++, id: null, menge, einheit, preiseinheit: '', nachlass, preis: null })
const MASSE = ['laengeMm', 'breiteMm', 'staerkeMm', 'ausgangsdickeMm', 'masstoleranzMm'] as const
const MATERIAL = ['sorte', 'farbe', 'rezyklat', 'kante'] as const
const OHNE_MASSE: Zuschnittformular = { sorte: '', farbe: '', rezyklat: '', kante: '', laengeMm: '', breiteMm: '', staerkeMm: '', ausgangsdickeMm: '', dickentoleranzMm: '', masstoleranzMm: '' }
export type NeueArt = 'Frei' | 'Text' | 'Zuschnitt' | 'Artikel'
/** Inhalt ohne die Schlüssel des Programms. Neue Felder zählen von selbst mit. */
const abdruck = (p: PositionFormular): string => JSON.stringify(p, (feld, wert: unknown) => (['key', 'id', 'nummer', 'ausgang'].includes(feld) ? undefined : typeof wert === 'string' ? wert.trim() : wert))
const alsNeu = (p: PositionFormular): PositionFormular => ({ ...p, ausgang: abdruck(p) })
export const neuePosition = (art: NeueArt): PositionFormular => alsNeu({
  ausgang: '', ...OHNE_MASSE, artikel: '', zaehlweise: 'Normal', haupt: null,
  key: naechster++, id: null, art, nummer: null, bezeichnung: '', zeichnungsnummer: '', index: '', kundenSachnummer: '', text: '', lieferzeitAt: '', preisgrund: '', werkstoff: '', oberflaeche: '', gewichtKg: '', bezeichnungEn: '', beistellung: false, eigentum: '', mengen: art === 'Text' ? [] : [neueMenge('STK', '1')],
})
/** Neuer Zuschnitt aus derselben Platte wie der vorige: Am Telefon folgen meist weitere Maße. Toleranzen, Kanten und andere Sonderwünsche gelten nur dort, wo der Kunde sie genannt hat. */
export function neuerZuschnitt(voriger: PositionFormular | undefined): PositionFormular {
  const neu = neuePosition('Zuschnitt')
  if (!voriger) return neu
  const { werkstoff, sorte, farbe, staerkeMm, oberflaeche } = voriger
  return alsNeu({ ...neu, werkstoff, sorte, farbe, staerkeMm, oberflaeche })
}
/** Andere Oberfläche: Eine vereinbarte Dickentoleranz galt für die alte und fällt weg. Ohne Angabe ist ein Zuschnitt gehobelt. */
export function mitOberflaeche(p: Zuschnittangaben, oberflaeche: string): { teil: Partial<Zuschnittangaben>; verworfen: string | null } {
  const gewechselt = (p.oberflaeche || 'Gehobelt') !== (oberflaeche || 'Gehobelt')
  return gewechselt && p.dickentoleranzMm.trim() ? { teil: { oberflaeche, dickentoleranzMm: '' }, verworfen: p.dickentoleranzMm.trim() } : { teil: { oberflaeche }, verworfen: null }
}
/** Dieselbe Ware noch einmal als Alternative zu `p`; geändert wird, was anders sein soll. Preise holt der Server neu. */
export const alternativeZu = (p: PositionFormular): PositionFormular => ({
  ...p, key: naechster++, id: null, nummer: null, zaehlweise: 'Alternative', haupt: p.key, mengen: p.mengen.map((z) => ({ ...z, key: naechster++, id: null, preis: null })),
})

const traegtPreis = (p: PositionFormular) => p.art !== 'Text' && p.art !== 'Einmalkosten'
/** Positionen, zu denen `p` Alternative oder Zusatz sein kann: mit Preis und in der Summe. */
export const hauptpositionen = (p: PositionFormular, alle: readonly PositionFormular[]): PositionFormular[] => alle.filter((x) => x.key !== p.key && traegtPreis(x) && x.zaehlweise === 'Normal')
export function mitZaehlweise(p: PositionFormular, zaehlweise: Zaehlweise, alle: readonly PositionFormular[]): PositionFormular {
  const davor = hauptpositionen(p, alle.slice(0, alle.findIndex((x) => x.key === p.key))).at(-1) ?? hauptpositionen(p, alle)[0]
  return { ...p, zaehlweise, haupt: zaehlweise === 'Normal' ? null : (p.haupt ?? (zaehlweise === 'Alternative' ? (davor?.key ?? null) : null)) }
}

/** Nachlass, der für alle Mengen der Position gilt; null = verschieden oder ein Preis von Hand. */
export const gemeinsamerNachlass = (p: PositionFormular): string | null => {
  const erster = p.mengen[0]?.nachlass ?? ''
  return p.mengen.every((z) => z.preis === null && z.nachlass.trim() === erster.trim()) ? erster : null
}
/** Ein Nachlass für alle Mengen; Zeilen ohne Ausgangspreis bleiben, weil der Nachlass dort keinen hätte. */
export const mitNachlass = (p: PositionFormular, nachlass: string, hatAusgang: (z: ZeileFormular) => boolean): PositionFormular =>
  ({ ...p, mengen: p.mengen.map((z) => (hatAusgang(z) ? { ...z, nachlass, preis: null } : z)) })
/** Weitere Menge; sie bekommt Einheit und Nachlass der Position. */
export const weitereMenge = (p: PositionFormular): ZeileFormular => neueMenge(p.mengen[0]?.einheit, '', gemeinsamerNachlass(p) ?? '')

/**
 * Andere Preiseinheit für die ganze Position. Ein getippter Preis bleibt derselbe je Stück (5,35 je 1 → 53,50 je 10); `alt` ist die Preiseinheit,
 * zu der er gehört.
 */
export function mitPreiseinheit(p: PositionFormular, neu: string, alt: (z: ZeileFormular) => number): PositionFormular {
  return {
    ...p, mengen: p.mengen.map((z) => {
      const preis = parseNumber(z.preis ?? '')
      return { ...z, preiseinheit: neu, preis: z.preis === null || Number.isNaN(preis) ? z.preis : preiswert(Math.round((Math.round(preis * 100) * Number(neu)) / alt(z)) / 100) }
    }),
  }
}

/** Von Hand ist ein Preis, der weder der kalkulierte ist noch aus einem Nachlass folgt. */
const vonHand = (z: Mengenzeile) => z.nachlass === null && z.preis !== null && z.preis !== z.ausgangspreis

export function formularAus(a: Angebot): AngebotFormular {
  const schluessel = new Map(a.positionen.map((p) => [p.id, naechster++]))
  return {
  sprache: a.sprache, anfragedatum: a.anfragedatum ?? '',
  kundenreferenz: a.kundenreferenz ?? '', angebotsdatum: a.angebotsdatum, gueltigBis: a.gueltigBis, anschrift: a.anschrift, ansprechpartner: a.ansprechpartner ?? '', ansprechpartnerEMail: a.ansprechpartnerEMail ?? '',
  zahlungsbedingung: a.zahlungsbedingung ?? '', lieferbedingung: a.lieferbedingung ?? '', kopftext: a.kopftextEigen ? (a.kopftext ?? '') : null, fusstext: a.fusstextEigen ? (a.fusstext ?? '') : null,
  positionen: a.positionen.map((p) => ({
    ausgang: '', key: schluessel.get(p.id) ?? 0, artikel: '', zaehlweise: p.zaehlweise, haupt: p.zaehlweise === 'Normal' ? null : (schluessel.get(p.bezug ?? '') ?? null),
    ...OHNE_MASSE, ...Object.fromEntries([...MASSE.map((m) => [m, feldwert(p[m])]), ...MATERIAL.map((m) => [m, p[m] ?? ''])]), dickentoleranzMm: ((t) => (t ? toleranzText(t) : ''))(ausFeldern(p.dickentoleranzMm, p.dickentoleranzMinusMm)),
    id: p.id, art: p.art, nummer: p.nummer, bezeichnung: p.bezeichnung, zeichnungsnummer: p.zeichnungsnummer ?? '', index: p.index ?? '', kundenSachnummer: p.kundenSachnummer ?? '', text: p.text ?? '',
    lieferzeitAt: feldwert(p.lieferzeitAt), preisgrund: p.preisgrund ?? '', werkstoff: p.werkstoff ?? '', oberflaeche: p.oberflaeche ?? '', gewichtKg: feldwert(p.gewichtKg),
    bezeichnungEn: p.bezeichnungEn ?? '', beistellung: p.beistellung, eigentum: p.eigentum ?? '',
    mengen: p.mengen.map((z) => ({ key: naechster++, id: z.id, menge: feldwert(z.menge), einheit: z.einheit, preiseinheit: String(z.preiseinheit), nachlass: feldwert(z.nachlass), preis: vonHand(z) ? preiswert(z.preis) : null })),
  })),
  }
}

const text = (t: string) => t.trim() || null
/** Neue Position ohne jede Eingabe: Sie steht noch da, wie sie angelegt wurde; vom vorigen Zuschnitt übernommenes Material zählt nicht als Eingabe. */
const unberuehrt = (p: PositionFormular) => p.id === null && abdruck(p) === p.ausgang
/** Neuer Zuschnitt oder Artikel, dem noch eine Pflichtangabe fehlt: Beim Tippen wird er nicht gerechnet und nicht bemängelt. */
export const unfertig = (p: PositionFormular): boolean =>
  p.id === null && ((p.art === 'Zuschnitt' && ![p.werkstoff, p.laengeMm, p.breiteMm, p.staerkeMm || p.ausgangsdickeMm].every((t) => t.trim())) || (p.art === 'Artikel' && !p.artikel.trim()) || ((p.art === 'Zuschnitt' || p.art === 'Artikel') && p.mengen.some((z) => !z.menge.trim())))

/** Eingabe für den Server; hier fällt nur auf, was keine Zahl ist. `plaetze` ordnet die gesendeten Positionen denen des Formulars zu (unberührte neue fehlen, beim Rechnen auch unfertige). */
export function formularZuEingabe(f: AngebotFormular, version: number, nurFertige = false): { eingabe: AngebotEingabe; fehler: Feldfehler; plaetze: number[] } {
  const fehler: Feldfehler = {}
  const zahl = (wert: string | null, feld: string): number | null => {
    if (!wert?.trim()) return null
    const n = parseNumber(wert)
    if (Number.isNaN(n)) fehler[feld] = zahlmeldung(wert, `„${wert.trim()}“ ist keine Zahl.`)
    return Number.isNaN(n) ? null : n
  }
  const toleranz = (wert: string, feld: string) => {
    const t = liesToleranz(wert)
    if (wert.trim() && !t) fehler[feld] = zahlmeldung(wert, TOLERANZ_HINWEIS)
    return alsFelder(t)
  }
  const plaetze = f.positionen.flatMap((p, i) => (unberuehrt(p) || (nurFertige && unfertig(p)) ? [] : [i]))
  const positionen = plaetze.map((i) => {
    const p = f.positionen[i] as PositionFormular
    const o = `positionen[${i}]`
    return {
      id: p.id, art: p.art, nummer: p.nummer, bezeichnung: p.bezeichnung.trim(), zeichnungsnummer: text(p.zeichnungsnummer), index: text(p.index), kundenSachnummer: text(p.kundenSachnummer), text: text(p.text),
      lieferzeitAt: zahl(p.lieferzeitAt, `${o}.lieferzeitAt`), preisgrund: text(p.preisgrund), werkstoff: text(p.werkstoff), oberflaeche: text(p.oberflaeche), gewichtKg: zahl(p.gewichtKg, `${o}.gewichtKg`),
      bezeichnungEn: text(p.bezeichnungEn), beistellung: p.beistellung, eigentum: p.eigentum || null,
      artikel: text(p.artikel), zaehlweise: p.zaehlweise, zu: p.haupt === null ? null : (((stelle) => (stelle < 0 ? null : stelle))(plaetze.findIndex((k) => f.positionen[k]?.key === p.haupt))),
      sorte: text(p.sorte), farbe: text(p.farbe), rezyklat: text(p.rezyklat), kante: text(p.kante),
      laengeMm: zahl(p.laengeMm, `${o}.laengeMm`), breiteMm: zahl(p.breiteMm, `${o}.breiteMm`), staerkeMm: zahl(p.staerkeMm, `${o}.staerkeMm`), ausgangsdickeMm: zahl(p.ausgangsdickeMm, `${o}.ausgangsdickeMm`),
      ...toleranz(p.dickentoleranzMm, `${o}.dickentoleranzMm`), masstoleranzMm: zahl(p.masstoleranzMm, `${o}.masstoleranzMm`),
      mengen: p.mengen.map((z, j) => ({
        id: z.id, menge: zahl(z.menge, `${o}.mengen[${j}].menge`), einheit: z.einheit, preiseinheit: z.preiseinheit ? Number(z.preiseinheit) : null,
        preis: zahl(z.preis, `${o}.mengen[${j}].preis`), nachlass: zahl(z.nachlass, `${o}.mengen[${j}].nachlass`),
      })),
    }
  })
  return {
    eingabe: {
      version, sprache: f.sprache, anfragedatum: text(f.anfragedatum), kundenreferenz: text(f.kundenreferenz), angebotsdatum: text(f.angebotsdatum), gueltigBis: text(f.gueltigBis), anschrift: f.anschrift, ansprechpartner: text(f.ansprechpartner), ansprechpartnerEMail: text(f.ansprechpartnerEMail),
      zahlungsbedingung: text(f.zahlungsbedingung), lieferbedingung: text(f.lieferbedingung), kopftext: f.kopftext, fusstext: f.fusstext, positionen,
    },
    fehler, plaetze,
  }
}

/** Feldfehler des Servers auf die Positionen des Formulars übertragen. */
export const fehlerImFormular = (fields: Readonly<Record<string, string>>, plaetze: readonly number[]): Feldfehler =>
  Object.fromEntries(Object.entries(fields).map(([k, v]) => [k.replace(/^positionen\[(\d+)\]/, (_, i: string) => `positionen[${plaetze[Number(i)] ?? i}]`), v]))

/** Fehlertexte für die Meldung oben, höchstens drei; die Position steht mit ihrer Nummer im Angebot dabei. */
/** „Position 20: …“; nennt der Text seine Position schon, bleibt er, wie er ist. */
export const mitPosition = (position: number | string, text: string): string => (text.startsWith(`Position ${position} `) || text.startsWith(`Position ${position}:`) ? text : `Position ${position}: ${text}`)
export function fehlerzusammenfassung(fehler: Feldfehler, positionen: readonly PositionFormular[]): string {
  const alle = Object.entries(fehler).flatMap(([k, v]) => {
    if (!v) return []
    const i = /^positionen\[(\d+)\]/.exec(k)?.[1]
    const p = i === undefined ? undefined : positionen[Number(i)]
    return [p ? mitPosition(p.nummer ?? (p.bezeichnung.trim() || 'neu'), v) : v]
  })
  return alle.length > 3 ? `${alle.slice(0, 3).join(' ')} Und ${alle.length - 3} weitere.` : alle.join(' ')
}

/**
 * Gerechnete Zeile zu einer Zeile des Formulars. Gesicherte Positionen kennt die Antwort mit ihrer Id, neue stehen darin an der Stelle, an der sie
 * geschickt wurden (`gesendet`); die Menge ist je Position eindeutig. Ohne Treffer null: lieber kein Preis als der einer anderen Zeile.
 */
export const gerechnetePosition = (antwort: Angebot, gesendet: readonly number[], position: PositionFormular): Angebotsposition | undefined =>
  position.id ? antwort.positionen.find((x) => x.id === position.id) : gesendet.includes(position.key) ? antwort.positionen[gesendet.indexOf(position.key)] : undefined
export function gerechneteZeile(antwort: Angebot, gesendet: readonly number[], position: PositionFormular, menge: string): Mengenzeile | null {
  const wert = parseNumber(menge)
  return gerechnetePosition(antwort, gesendet, position)?.mengen.find((m) => m.menge === wert) ?? null
}

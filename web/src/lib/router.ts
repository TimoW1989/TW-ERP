// Einfacher Hash-Router:
//   #/ → Launchpad, #/kalkulation → Kalkulation anlegen (KA01),
//   #/arbeitsplaetze → Arbeitsplätze (CR01), #/arbeitsplaetze/3101 → Arbeitsplatz 3101 ändern (CR02),
//   #/arbeitsplatz-anlegen[/3201] → neuer Arbeitsplatz [mit 3201 als Vorlage], #/arbeitsplatz-aendern → Einstieg CR02 (Nummer eingeben),
//   #/betriebskalender → Feiertage und Betriebsurlaub (SCAL), #/schichtmodelle → Gruppen und Schichtmodelle (OP4A),
//   #/kapazitaet → Kapazitätsübersicht je Gruppe und Woche (CM01),
//   #/kalkulationen → Kalkulationsliste (KA03), #/kalkulationen/12 → Kalkulation 12 bearbeiten (KA02),
//   #/kalkulation/vorlage/12 → neue Kalkulation mit 12 als Vorlage, #/kalkulation/beispiel → mit dem Beispielteil,
//   #/kalkulationen/12/1 → Version 1 der Kalkulation 12, #/kalkulation/artikel/50000007 → neue Kalkulation dieses Teils (KA01 50000007),
//   #/anfragen[/<nr>[/<position>|/staffel]] → Anfragen, Anfrage, Kalkulation einer Position, Staffelübersicht (KA22), #/anfragen-anzeigen[/<nr>] (KA23),
//   #/anfrage-anlegen (KA21),
//   #/schnittwerte → Schnittwerte der Detailkalkulation (KA11), #/richtpreise → Richtpreise je Werkstoff (KA13),
//   #/fremdleistungen → Preise für Fremdleistungen (KA12), #/arbeitsgangfolgen → Arbeitsgangfolgen (KA14),
//   #/schemata → Kalkulationsschemata (KS02), #/schemata-anzeigen (KS03), #/schemata/<id> → Schema, #/schema-anlegen[/<id>] (KS01),
//   #/benutzer[/<id>|/neu] → Benutzer (SU01), #/rollen[/<id>|/neu[/<vorlage>]] → Rollen (PFCG), #/passwort → eigenes Passwort (SU3),
//   #/mandanten → Mandantenverwaltung (SCC4, nur Systemverwalter), #/module → installierte Module und Version (SM01),
//   #/update → Update der Installation (SPAM, nur Systemverwalter),
//   #/einheiten → Mengeneinheiten (CUNI), #/werkstoffe[/<nr>] → Werkstoffe (MW02), #/werkstoff-anlegen[/<vorlage>] (MW01),
//   #/artikel[/<nr>] → Artikel (MM02), #/artikel-anzeigen/<nr> (MM03), #/artikel-anlegen[/<vorlage|art|ziffer|nr>] (MM01),
//   #/vorartikel[/<nr>] → Arbeitsliste der Vorartikel bzw. einen geführt freigeben (MM05), #/dubletten → mögliche Dubletten (MM07), #/belegangaben → was Belege je Artikelvorlage nennen (OMB1), #/zuschnittvorgaben → Schnittfuge, Mindestrest und Zugaben (OMB2), #/verschnittplan → Verschnittplan (KA31), #/nummernkreise → Bereiche der Nummernkreise (SNRO),
//   #/chargen[/<nr>|/artikel/<nr>] → Chargen (MSC2), auch zu einem Artikel, #/charge-anzeigen/<nr> (MSC3), #/charge-anlegen[/<eltern>] (MSC1),
//   #/verwendung[/<nr>] → Verwendungsnachweis rückwärts und vorwärts (MB56),
//   #/betriebsmittel[/<nr>] → Betriebsmittel (CF02), #/betriebsmittel-anzeigen[/<nr>] (CF03), #/betriebsmittel-anlegen[/<vorlage>] (CF01),
//   #/energiepreise → Energiepreise je Energieart (OP4E), #/presszeiten → Presszeiten und „Welche Presse kann das?“ (OP4P),
//   #/preislisten[/<nr>[/<version>]] → Preislisten (VK12), #/preislisten-anzeigen[/<nr>[/<version>]] (VK13), #/preisliste-anlegen (VK11), #/preisauskunft (VK33), #/preisregeln (OVK1),
//   #/preisliste-einlesen[/<nr>] → aus CSV, neu oder als neue Version, #/preislisten-druck/<nr>/<version> → Druckansicht, #/preise-aendern → Sammeländerung (VK15),
//   #/vereinbarungen[/<nr>] → vereinbarte Preise (VK19), #/materialpreise → Einkaufspreise des Materials (VK16),
//   #/angebote[/<nr>[/<version>]] → Angebote (VA22), #/angebote-anzeigen[/<nr>[/<version>]] (VA23), #/angebot-anlegen → aus einer Anfrage (VA21),
//   #/pruefmittel[/<nr>] → Prüfmittel (PM05, PM02), #/pruefmittel-anzeigen[/<nr>] (PM03), #/pruefmittel-anlegen[/<vorlage>] (PM01), #/messprotokoll[/<Prüfmittel>] (PM11), #/kalibrierung[/<nr>] (PM13), #/pruefmittel-ausgabe (PM21), #/sendungen[/<nr>] und #/pruefmittel-kosten (PM31), #/pruefmittel-einstellen (OPM1),
//   #/qualitaet → Befunde (QM05, QM02), #/reklamationen, #/massnahmen, je auch -anzeigen (QM03), #/befunde[-anzeigen]/<nr>, #/reklamationen[-anzeigen]/<nr>, #/befund-melden[/<Fertigungsauftrag>] (QM01), #/qualitaet-einstellen (OQM1),
//   #/werkzeugbestand[/<nr>] → Werkzeugkomponenten (WZ05, WZ02), #/werkzeugbestand-anzeigen[/<nr>] (WZ03), #/werkzeugkomponente-anlegen[/<vorlage>] (WZ01), #/werkzeugkomponenten-einlesen, #/komplettwerkzeuge[/<nr>] (WZ12), -anzeigen (WZ13), #/komplettwerkzeug-anlegen (WZ11),
//   #/werkzeuglisten[/<nr>[/<version>]] (WZ22), -anzeigen (WZ23), #/werkzeugliste-anlegen (WZ21), #/ruesten[/<code>] (WZ25), #/werkzeugmagazin[/<arbeitsplatz>] (WZ27), #/werkzeugausgabe[/<code>] (WZ31), #/werkzeuge-bestellen (WZ51), #/werkzeuge-einstellen (OWZ1),
//   #/fertigungsauftraege[/<nr>] → Fertigungsaufträge (CO05, CO02), #/fertigungsauftraege-anzeigen[/<nr>] (CO03), #/fertigungsauftrag-anlegen (CO01), #/rueckmelden[/<code>] (CO11), #/fertigung-einstellen (OCO1),
//   #/auftraege[/<nr>] → Aufträge (VA05, VA02), #/auftraege-anzeigen[/<nr>] (VA03), #/lieferung-melden/<nr> (VA02), #/versandtermine (VA06), #/auftrag-anlegen[/<kunde>], #/auftrag-wiederholen/<nr>, #/abruf-anlegen/<rahmen>[/<position>] (VA01), #/rahmen[/<nr>] (VA42), #/rahmen-anzeigen[/<nr>] (VA43), #/rahmen-anlegen[/<kunde>] (VA41), #/auftraege-einstellen (OVA1),
//   #/angebote-nachfassen → offene Angebote (VA25), #/angebote-einstellen → Freigabegrenzen und Fristen (OVA2),
//   #/partner[/<nr>] → Geschäftspartner (BP02), #/partner-anzeigen[/<nr>] (BP03), #/partner-anlegen (BP01), #/partner-einlesen (BP08), #/kunden-zuordnen (BP09), #/bedingungen → Zahlungs- und Lieferbedingungen (OBB8),
//   #/aufgaben → eigener Arbeitsvorrat (SBWP), #/automatiken → Automatiken, Fristen und Eskalation (SM36), #/belegvorlagen → Briefkopf und Textbausteine (OVT1),
//   #/firmendaten → Firmendaten, Bankverbindungen und Prüfliste der Belege (OX02); ?feld=<Feld> setzt den Fokus.
// Listen tragen Suche, Filter, Sortierung und Seite dahinter: #/artikel?suche=rund&seite=2 (lib/listen).
// /nEX meldet ab.
// Direktaufruf per Link: #/t/KA03, #/t/KA02/12 oder ?t=KA03 bzw. ?t=KA02%2012 (wie im Transaktionscode-Feld).

export type Route =
  | { page: 'launchpad' }
  /** Adresse, zu der es keine Seite gibt (Tippfehler, altes Lesezeichen). */
  | { page: 'unbekannt'; adresse: string }
  /** `artikel`: das Teil ist schon gewählt (aus dem Artikel, „KA01 50000007“). */
  | { page: 'kalkulation'; vorlage?: string; artikel?: string }
  | { page: 'kalkulationen' }
  /** Ohne `version` die neueste. */
  | { page: 'kalkulation-bearbeiten'; nummer: number; version?: number }
  | { page: 'anfragen'; nurAnzeigen?: boolean }
  | { page: 'anfrage'; nummer: number; nurAnzeigen?: boolean }
  | { page: 'anfrage-anlegen' }
  /** Kalkulation zu einer Position der Anfrage. */
  | { page: 'anfrage-position'; nummer: number; position: number }
  | { page: 'anfrage-staffel'; nummer: number }
  | { page: 'arbeitsplaetze' }
  | { page: 'arbeitsplatz'; nummer: string }
  | { page: 'arbeitsplatz-anlegen'; vorlage?: string }
  | { page: 'arbeitsplatz-einstieg' }
  | { page: 'betriebskalender' }
  | { page: 'schichtmodelle' }
  | { page: 'schnittwerte' }
  | { page: 'schemata'; nurAnzeigen?: boolean }
  | { page: 'schema'; id: string; nurAnzeigen?: boolean }
  | { page: 'schema-anlegen'; vorlage?: string }
  | { page: 'kapazitaet' }
  | { page: 'richtpreise' }
  | { page: 'materialpreise' }
  | { page: 'fremdleistungen' }
  | { page: 'arbeitsgangfolgen' }
  | { page: 'benutzer' }
  | { page: 'benutzer-detail'; id: string }
  | { page: 'rollen' }
  | { page: 'rolle'; id: string; vorlage?: string }
  | { page: 'passwort' }
  | { page: 'mandanten' }
  | { page: 'module' }
  | { page: 'update' }
  | { page: 'einheiten' }
  | { page: 'werkstoffe' }
  | { page: 'werkstoff'; nummer: string }
  | { page: 'werkstoff-anlegen'; vorlage?: string }
  | { page: 'artikelliste' }
  | { page: 'artikel'; nummer: string; nurAnzeigen?: boolean }
  /** `vorlage`: Kennung einer Vorlage, Artikelart, Ziffer 1–9 oder Nummer des Artikels, der kopiert wird (lib/artikelanlage). */
  | { page: 'artikel-anlegen'; vorlage?: string }
  | { page: 'vorartikel' }
  | { page: 'dubletten' }
  | { page: 'belegangaben' }
  | { page: 'zuschnittvorgaben' }
  | { page: 'verschnittplan' }
  | { page: 'vorartikel-freigeben'; nummer: string }
  | { page: 'nummernkreise' }
  /** `artikel`: nur die Chargen dieses Artikels (Suche vorbelegt). */
  | { page: 'chargen'; nurAnzeigen?: boolean; artikel?: string }
  | { page: 'charge'; nummer: string; nurAnzeigen?: boolean }
  | { page: 'charge-anlegen'; eltern?: string }
  | { page: 'verwendung'; nummer?: string }
  | { page: 'betriebsmittelliste'; nurAnzeigen?: boolean }
  | { page: 'betriebsmittel'; nummer: string; nurAnzeigen?: boolean }
  | { page: 'betriebsmittel-anlegen'; vorlage?: string }
  | { page: 'energiepreise' }
  | { page: 'presszeiten' }
  | { page: 'preislisten'; nurAnzeigen?: boolean }
  /** Ohne Version die neueste, die nicht zurückgezogen ist. */
  | { page: 'preisliste'; nummer: string; version?: number; nurAnzeigen?: boolean }
  | { page: 'preisliste-anlegen' }
  /** Mit `nummer` wird die Datei zur neuen Version dieser Liste. */
  | { page: 'preisliste-einlesen'; nummer?: string }
  | { page: 'preisliste-druck'; nummer: string; version: number }
  | { page: 'preise-aendern' }
  | { page: 'vereinbarungen' }
  | { page: 'vereinbarung'; nummer: string }
  | { page: 'preisauskunft' }
  | { page: 'preisregeln' }
  | { page: 'angebote'; nurAnzeigen?: boolean }
  /** Ohne Version die neueste, die nicht verworfen ist. */
  | { page: 'angebot'; nummer: string; version?: number; nurAnzeigen?: boolean }
  | { page: 'angebot-anlegen' }
  | { page: 'angebote-nachfassen' }
  | { page: 'angebote-einstellen' }
  /** `rahmen`: nur Rahmen (VA42, VA43). */
  | { page: 'auftraege'; nurAnzeigen?: boolean; rahmen?: boolean }
  /** `liefern` öffnet gleich „Lieferung melden“ (aus VA06). */
  | { page: 'auftrag'; nummer: string; nurAnzeigen?: boolean; liefern?: boolean; rahmen?: boolean }
  | { page: 'termine' }
  /** Mit Kunde beginnt gleich das Formular, mit `vorlage` stehen die Positionen dieses Auftrags darin. `rahmen`: ein Rahmen statt eines Auftrags (VA41); `abruf`: aus diesem Rahmen abrufen, bei mehreren Waren mit `position`. */
  | { page: 'auftrag-anlegen'; partner?: string; vorlage?: string; rahmen?: boolean; abruf?: string; position?: number }
  | { page: 'auftraege-einstellen' }
  | { page: 'fertigungsauftraege'; nurAnzeigen?: boolean }
  | { page: 'fertigungsauftrag'; nummer: string; nurAnzeigen?: boolean }
  | { page: 'fertigungsauftrag-anlegen' }
  /** `code`: gescannte Karte oder Nummer des Fertigungsauftrags. */
  | { page: 'rueckmelden'; code?: string }
  | { page: 'fertigung-einstellen' }
  | { page: 'pruefmittelliste'; nurAnzeigen?: boolean }
  | { page: 'pruefmittel'; nummer: string; nurAnzeigen?: boolean }
  | { page: 'pruefmittel-anlegen'; vorlage?: string }
  | { page: 'messprotokoll'; /** Prüfmittel. */ nummer?: string }
  | { page: 'kalibrierung'; nummer?: string }
  | { page: 'pruefmittelausgabe' }
  | { page: 'sendungen' }
  | { page: 'sendung'; nummer: string }
  | { page: 'pruefmittelkosten' }
  | { page: 'pruefmittel-einstellen' }
  /** Ohne `bereich` die Befunde. */
  | { page: 'qualitaetsliste'; bereich?: 'reklamationen' | 'massnahmen'; nurAnzeigen?: boolean }
  | { page: 'befund'; nummer: string; nurAnzeigen?: boolean }
  | { page: 'reklamation'; nummer: string; nurAnzeigen?: boolean }
  /** `auftrag`: Fertigungsauftrag, um den es geht. */
  | { page: 'befund-anlegen'; auftrag?: string }
  | { page: 'qualitaet-einstellen' }
  | { page: 'werkzeugbestand'; nurAnzeigen?: boolean }
  | { page: 'werkzeugkomponente'; nummer: string; nurAnzeigen?: boolean }
  | { page: 'werkzeugkomponente-anlegen'; vorlage?: string }
  | { page: 'werkzeugkomponenten-einlesen' }
  | { page: 'komplettwerkzeuge'; nurAnzeigen?: boolean }
  | { page: 'komplettwerkzeug'; nummer: string; nurAnzeigen?: boolean }
  | { page: 'komplettwerkzeug-anlegen'; vorlage?: string }
  | { page: 'werkzeuglisten'; nurAnzeigen?: boolean }
  | { page: 'werkzeugliste'; nummer: string; version?: number; nurAnzeigen?: boolean }
  | { page: 'werkzeugliste-anlegen' }
  | { page: 'ruesten'; code?: string }
  | { page: 'werkzeugmagazin'; arbeitsplatz?: string }
  | { page: 'werkzeugausgabe'; code?: string }
  | { page: 'werkzeuge-bestellen' }
  | { page: 'werkzeuge-einstellen' }
  | { page: 'partnerliste'; nurAnzeigen?: boolean }
  | { page: 'partner'; nummer: string; nurAnzeigen?: boolean }
  | { page: 'partner-anlegen' }
  | { page: 'partner-einlesen' }
  | { page: 'kunden-zuordnen' }
  | { page: 'bedingungen' }
  | { page: 'belegvorlagen' }
  | { page: 'firmendaten' }
  | { page: 'aufgaben' }
  | { page: 'automatiken' }
  | { page: 'abmelden' }

const FEST: Record<string, Route> = {
  '': { page: 'launchpad' },
  '/kalkulation': { page: 'kalkulation' },
  '/kalkulation/beispiel': { page: 'kalkulation', vorlage: 'beispiel' },
  '/kalkulationen': { page: 'kalkulationen' },
  '/anfragen': { page: 'anfragen' },
  '/anfragen-anzeigen': { page: 'anfragen', nurAnzeigen: true },
  '/anfrage-anlegen': { page: 'anfrage-anlegen' },
  '/arbeitsplaetze': { page: 'arbeitsplaetze' },
  '/arbeitsplatz-anlegen': { page: 'arbeitsplatz-anlegen' },
  '/arbeitsplatz-aendern': { page: 'arbeitsplatz-einstieg' },
  '/betriebskalender': { page: 'betriebskalender' },
  '/schichtmodelle': { page: 'schichtmodelle' },
  '/schnittwerte': { page: 'schnittwerte' },
  '/richtpreise': { page: 'richtpreise' },
  '/materialpreise': { page: 'materialpreise' },
  '/fremdleistungen': { page: 'fremdleistungen' },
  '/arbeitsgangfolgen': { page: 'arbeitsgangfolgen' },
  '/schemata': { page: 'schemata' },
  '/schemata-anzeigen': { page: 'schemata', nurAnzeigen: true },
  '/schema-anlegen': { page: 'schema-anlegen' },
  '/kapazitaet': { page: 'kapazitaet' },
  '/benutzer': { page: 'benutzer' },
  '/rollen': { page: 'rollen' },
  '/passwort': { page: 'passwort' },
  '/mandanten': { page: 'mandanten' },
  '/module': { page: 'module' },
  '/update': { page: 'update' },
  '/einheiten': { page: 'einheiten' },
  '/werkstoffe': { page: 'werkstoffe' },
  '/werkstoff-anlegen': { page: 'werkstoff-anlegen' },
  '/artikel': { page: 'artikelliste' },
  '/artikel-anlegen': { page: 'artikel-anlegen' },
  '/vorartikel': { page: 'vorartikel' },
  '/dubletten': { page: 'dubletten' },
  '/belegangaben': { page: 'belegangaben' },
  '/zuschnittvorgaben': { page: 'zuschnittvorgaben' },
  '/verschnittplan': { page: 'verschnittplan' },
  '/nummernkreise': { page: 'nummernkreise' },
  '/chargen': { page: 'chargen' },
  '/charge-anzeigen': { page: 'chargen', nurAnzeigen: true },
  '/charge-anlegen': { page: 'charge-anlegen' },
  '/verwendung': { page: 'verwendung' },
  '/betriebsmittel': { page: 'betriebsmittelliste' },
  '/betriebsmittel-anzeigen': { page: 'betriebsmittelliste', nurAnzeigen: true },
  '/betriebsmittel-anlegen': { page: 'betriebsmittel-anlegen' },
  '/energiepreise': { page: 'energiepreise' },
  '/presszeiten': { page: 'presszeiten' },
  '/preislisten': { page: 'preislisten' },
  '/preislisten-anzeigen': { page: 'preislisten', nurAnzeigen: true },
  '/preisliste-anlegen': { page: 'preisliste-anlegen' },
  '/preisliste-einlesen': { page: 'preisliste-einlesen' },
  '/preise-aendern': { page: 'preise-aendern' },
  '/vereinbarungen': { page: 'vereinbarungen' },
  '/preisauskunft': { page: 'preisauskunft' },
  '/preisregeln': { page: 'preisregeln' },
  '/angebote': { page: 'angebote' },
  '/angebote-anzeigen': { page: 'angebote', nurAnzeigen: true },
  '/angebot-anlegen': { page: 'angebot-anlegen' },
  '/angebote-nachfassen': { page: 'angebote-nachfassen' },
  '/angebote-einstellen': { page: 'angebote-einstellen' },
  '/auftraege': { page: 'auftraege' },
  '/auftraege-anzeigen': { page: 'auftraege', nurAnzeigen: true },
  '/auftrag-anlegen': { page: 'auftrag-anlegen' },
  '/rahmen': { page: 'auftraege', rahmen: true },
  '/rahmen-anzeigen': { page: 'auftraege', nurAnzeigen: true, rahmen: true },
  '/rahmen-anlegen': { page: 'auftrag-anlegen', rahmen: true },
  '/versandtermine': { page: 'termine' },
  '/auftraege-einstellen': { page: 'auftraege-einstellen' },
  '/fertigungsauftraege': { page: 'fertigungsauftraege' },
  '/fertigungsauftraege-anzeigen': { page: 'fertigungsauftraege', nurAnzeigen: true },
  '/fertigungsauftrag-anlegen': { page: 'fertigungsauftrag-anlegen' },
  '/rueckmelden': { page: 'rueckmelden' },
  '/fertigung-einstellen': { page: 'fertigung-einstellen' },
  '/pruefmittel': { page: 'pruefmittelliste' },
  '/pruefmittel-anzeigen': { page: 'pruefmittelliste', nurAnzeigen: true },
  '/pruefmittel-anlegen': { page: 'pruefmittel-anlegen' },
  '/messprotokoll': { page: 'messprotokoll' },
  '/kalibrierung': { page: 'kalibrierung' },
  '/pruefmittel-ausgabe': { page: 'pruefmittelausgabe' },
  '/sendungen': { page: 'sendungen' },
  '/pruefmittel-kosten': { page: 'pruefmittelkosten' },
  '/pruefmittel-einstellen': { page: 'pruefmittel-einstellen' },
  '/qualitaet': { page: 'qualitaetsliste' },
  '/qualitaet-anzeigen': { page: 'qualitaetsliste', nurAnzeigen: true },
  '/reklamationen': { page: 'qualitaetsliste', bereich: 'reklamationen' },
  '/reklamationen-anzeigen': { page: 'qualitaetsliste', bereich: 'reklamationen', nurAnzeigen: true },
  '/massnahmen': { page: 'qualitaetsliste', bereich: 'massnahmen' },
  '/massnahmen-anzeigen': { page: 'qualitaetsliste', bereich: 'massnahmen', nurAnzeigen: true },
  '/befund-melden': { page: 'befund-anlegen' },
  '/qualitaet-einstellen': { page: 'qualitaet-einstellen' },
  '/werkzeugbestand': { page: 'werkzeugbestand' },
  '/werkzeugbestand-anzeigen': { page: 'werkzeugbestand', nurAnzeigen: true },
  '/werkzeugkomponente-anlegen': { page: 'werkzeugkomponente-anlegen' },
  '/werkzeugkomponenten-einlesen': { page: 'werkzeugkomponenten-einlesen' },
  '/komplettwerkzeuge': { page: 'komplettwerkzeuge' },
  '/komplettwerkzeuge-anzeigen': { page: 'komplettwerkzeuge', nurAnzeigen: true },
  '/komplettwerkzeug-anlegen': { page: 'komplettwerkzeug-anlegen' },
  '/werkzeuglisten': { page: 'werkzeuglisten' },
  '/werkzeuglisten-anzeigen': { page: 'werkzeuglisten', nurAnzeigen: true },
  '/werkzeugliste-anlegen': { page: 'werkzeugliste-anlegen' },
  '/ruesten': { page: 'ruesten' },
  '/werkzeugmagazin': { page: 'werkzeugmagazin' },
  '/werkzeugausgabe': { page: 'werkzeugausgabe' },
  '/werkzeuge-bestellen': { page: 'werkzeuge-bestellen' },
  '/werkzeuge-einstellen': { page: 'werkzeuge-einstellen' },
  '/partner': { page: 'partnerliste' },
  '/partner-anzeigen': { page: 'partnerliste', nurAnzeigen: true },
  '/partner-anlegen': { page: 'partner-anlegen' },
  '/partner-einlesen': { page: 'partner-einlesen' },
  '/kunden-zuordnen': { page: 'kunden-zuordnen' },
  '/bedingungen': { page: 'bedingungen' },
  '/belegvorlagen': { page: 'belegvorlagen' },
  '/firmendaten': { page: 'firmendaten' },
  '/aufgaben': { page: 'aufgaben' },
  '/automatiken': { page: 'automatiken' },
}

/** Transaktionscodes → Route (Groß-/Kleinschreibung egal). CR02 mit Nummer: „/nCR02 3101“. */
export const TCODES: Readonly<Record<string, Route>> = {
  KA01: { page: 'kalkulation' },
  KA02: { page: 'kalkulationen' },
  KA03: { page: 'kalkulationen' },
  KA11: { page: 'schnittwerte' },
  KA12: { page: 'fremdleistungen' },
  KA13: { page: 'richtpreise' },
  KA14: { page: 'arbeitsgangfolgen' },
  KA21: { page: 'anfrage-anlegen' },
  KA22: { page: 'anfragen' },
  KA23: { page: 'anfragen', nurAnzeigen: true },
  KA31: { page: 'verschnittplan' },
  KS01: { page: 'schema-anlegen' },
  KS02: { page: 'schemata' },
  KS03: { page: 'schemata', nurAnzeigen: true },
  CR01: { page: 'arbeitsplaetze' },
  CR02: { page: 'arbeitsplatz-einstieg' },
  SCAL: { page: 'betriebskalender' },
  OP4A: { page: 'schichtmodelle' },
  CM01: { page: 'kapazitaet' },
  SU01: { page: 'benutzer' },
  SU3: { page: 'passwort' },
  PFCG: { page: 'rollen' },
  SCC4: { page: 'mandanten' },
  SM01: { page: 'module' },
  SPAM: { page: 'update' },
  CUNI: { page: 'einheiten' },
  SNRO: { page: 'nummernkreise' },
  MW01: { page: 'werkstoff-anlegen' },
  MW02: { page: 'werkstoffe' },
  MM01: { page: 'artikel-anlegen' },
  MM02: { page: 'artikelliste' },
  MM03: { page: 'artikelliste' },
  MM05: { page: 'vorartikel' },
  MM07: { page: 'dubletten' },
  OMB1: { page: 'belegangaben' },
  OMB2: { page: 'zuschnittvorgaben' },
  MSC1: { page: 'charge-anlegen' },
  MSC2: { page: 'chargen' },
  MSC3: { page: 'chargen', nurAnzeigen: true },
  MB56: { page: 'verwendung' },
  CF01: { page: 'betriebsmittel-anlegen' },
  CF02: { page: 'betriebsmittelliste' },
  CF03: { page: 'betriebsmittelliste', nurAnzeigen: true },
  OP4E: { page: 'energiepreise' },
  OP4P: { page: 'presszeiten' },
  VK11: { page: 'preisliste-anlegen' },
  VK12: { page: 'preislisten' },
  VK13: { page: 'preislisten', nurAnzeigen: true },
  VK15: { page: 'preise-aendern' },
  VK16: { page: 'materialpreise' },
  VK19: { page: 'vereinbarungen' },
  VK33: { page: 'preisauskunft' },
  OVK1: { page: 'preisregeln' },
  VA21: { page: 'angebot-anlegen' },
  VA22: { page: 'angebote' },
  VA23: { page: 'angebote', nurAnzeigen: true },
  VA25: { page: 'angebote-nachfassen' },
  OVA2: { page: 'angebote-einstellen' },
  VA01: { page: 'auftrag-anlegen' },
  VA02: { page: 'auftraege' },
  VA03: { page: 'auftraege', nurAnzeigen: true },
  VA05: { page: 'auftraege' },
  VA06: { page: 'termine' },
  VA41: { page: 'auftrag-anlegen', rahmen: true },
  VA42: { page: 'auftraege', rahmen: true },
  VA43: { page: 'auftraege', nurAnzeigen: true, rahmen: true },
  OVA1: { page: 'auftraege-einstellen' },
  CO01: { page: 'fertigungsauftrag-anlegen' },
  CO02: { page: 'fertigungsauftraege' },
  CO03: { page: 'fertigungsauftraege', nurAnzeigen: true },
  CO05: { page: 'fertigungsauftraege' },
  CO11: { page: 'rueckmelden' },
  OCO1: { page: 'fertigung-einstellen' },
  PM01: { page: 'pruefmittel-anlegen' },
  PM02: { page: 'pruefmittelliste' },
  PM03: { page: 'pruefmittelliste', nurAnzeigen: true },
  PM05: { page: 'pruefmittelliste' },
  PM11: { page: 'messprotokoll' },
  PM13: { page: 'kalibrierung' },
  PM21: { page: 'pruefmittelausgabe' },
  PM31: { page: 'sendungen' },
  OPM1: { page: 'pruefmittel-einstellen' },
  QM01: { page: 'befund-anlegen' },
  QM02: { page: 'qualitaetsliste' },
  QM03: { page: 'qualitaetsliste', nurAnzeigen: true },
  QM05: { page: 'qualitaetsliste' },
  OQM1: { page: 'qualitaet-einstellen' },
  WZ01: { page: 'werkzeugkomponente-anlegen' },
  WZ02: { page: 'werkzeugbestand' },
  WZ03: { page: 'werkzeugbestand', nurAnzeigen: true },
  WZ05: { page: 'werkzeugbestand' },
  WZ11: { page: 'komplettwerkzeug-anlegen' },
  WZ12: { page: 'komplettwerkzeuge' },
  WZ13: { page: 'komplettwerkzeuge', nurAnzeigen: true },
  WZ21: { page: 'werkzeugliste-anlegen' },
  WZ22: { page: 'werkzeuglisten' },
  WZ23: { page: 'werkzeuglisten', nurAnzeigen: true },
  WZ25: { page: 'ruesten' },
  WZ27: { page: 'werkzeugmagazin' },
  WZ31: { page: 'werkzeugausgabe' },
  WZ51: { page: 'werkzeuge-bestellen' },
  OWZ1: { page: 'werkzeuge-einstellen' },
  BP01: { page: 'partner-anlegen' },
  BP02: { page: 'partnerliste' },
  BP03: { page: 'partnerliste', nurAnzeigen: true },
  BP08: { page: 'partner-einlesen' },
  BP09: { page: 'kunden-zuordnen' },
  OBB8: { page: 'bedingungen' },
  OVT1: { page: 'belegvorlagen' },
  OX02: { page: 'firmendaten' },
  SBWP: { page: 'aufgaben' },
  SM36: { page: 'automatiken' },
  EX: { page: 'abmelden' },
}

const unbekannt = (adresse: string): Route => ({ page: 'unbekannt', adresse })
/** Rüsten, Magazin und Ausgabe mit dem, was dahinter steht: Scancode, Halter, Komponente, Arbeitsgang oder Maschine. */
const werkstattseite = (seite: string, was: string): Route =>
  seite === 'werkzeugmagazin' || seite === 'WZ27' ? { page: 'werkzeugmagazin', arbeitsplatz: was } : { page: seite === 'ruesten' || seite === 'WZ25' ? 'ruesten' : 'werkzeugausgabe', code: was }


export function parseHash(hash: string): Route {
  // Hinter „?“ stehen Suche, Filter und Seite einer Liste (lib/listen); die Seite selbst bestimmt nur der Pfad.
  const path = hash.replace(/^#/, '').replace(/\?.*$/, '').replace(/\/+$/, '')
  const fest = FEST[path.toLowerCase()]
  if (fest) return fest
  const t = /^\/t\/([^/]+)(?:\/([^/]+))?$/i.exec(path)
  // „?artikel=“ nennt den Satz in Sprungzielen vom Server, neben „feld“.
  if (t?.[1]) return routeForTcode([t[1], t[2] ?? new URLSearchParams(hash.split('?')[1] ?? '').get('artikel') ?? undefined].filter(Boolean).map((x) => decodeURIComponent(x ?? '')).join(' ')) ?? unbekannt(path)
  const k = /^\/kalkulationen\/(\d+)(?:\/(\d+))?$/.exec(path)
  if (k?.[1]) return { page: 'kalkulation-bearbeiten', nummer: Number(k[1]), ...(k[2] ? { version: Number(k[2]) } : {}) }
  const an = /^\/(anfragen|anfragen-anzeigen)\/(\d+)(?:\/(\d+|staffel))?$/i.exec(path)
  if (an?.[1] && an[2]) {
    const nummer = Number(an[2])
    if (an[3]?.toLowerCase() === 'staffel') return { page: 'anfrage-staffel', nummer }
    if (an[3]) return { page: 'anfrage-position', nummer, position: Number(an[3]) }
    return { page: 'anfrage', nummer, ...(an[1].toLowerCase() === 'anfragen-anzeigen' ? { nurAnzeigen: true } : {}) }
  }
  const ka = /^\/kalkulation\/artikel\/([^/]+)$/.exec(path)
  if (ka?.[1]) return { page: 'kalkulation', artikel: decodeURIComponent(ka[1]) }
  const kv = /^\/kalkulation\/vorlage\/(\d+)$/.exec(path)
  if (kv?.[1]) return { page: 'kalkulation', vorlage: kv[1] }
  const ks = /^\/(schemata|schemata-anzeigen|schema-anlegen)\/([^/]+)$/i.exec(path)
  if (ks?.[1] && ks[2]) {
    const id = decodeURIComponent(ks[2])
    switch (ks[1].toLowerCase()) {
      case 'schemata': return { page: 'schema', id }
      case 'schemata-anzeigen': return { page: 'schema', id, nurAnzeigen: true }
      default: return { page: 'schema-anlegen', vorlage: id }
    }
  }
  const m = /^\/arbeitsplaetze\/([^/]+)$/i.exec(path)
  if (m?.[1]) return { page: 'arbeitsplatz', nummer: decodeURIComponent(m[1]) }
  const v = /^\/arbeitsplatz-anlegen\/([^/]+)$/i.exec(path)
  if (v?.[1]) return { page: 'arbeitsplatz-anlegen', vorlage: decodeURIComponent(v[1]) }
  const b = /^\/benutzer\/([^/]+)$/i.exec(path)
  if (b?.[1]) return { page: 'benutzer-detail', id: decodeURIComponent(b[1]) }
  const rk = /^\/rollen\/neu\/([^/]+)$/i.exec(path)
  if (rk?.[1]) return { page: 'rolle', id: 'neu', vorlage: decodeURIComponent(rk[1]) }
  const r = /^\/rollen\/([^/]+)$/i.exec(path)
  if (r?.[1]) return { page: 'rolle', id: decodeURIComponent(r[1]) }
  const mat = /^\/(werkstoffe|werkstoff-anlegen|artikel|artikel-anzeigen|artikel-anlegen|vorartikel)\/([^/]+)$/i.exec(path)
  if (mat?.[1] && mat[2]) {
    const nr = decodeURIComponent(mat[2])
    switch (mat[1].toLowerCase()) {
      case 'werkstoffe': return { page: 'werkstoff', nummer: nr }
      case 'werkstoff-anlegen': return { page: 'werkstoff-anlegen', vorlage: nr }
      case 'artikel': return { page: 'artikel', nummer: nr }
      case 'artikel-anzeigen': return { page: 'artikel', nummer: nr, nurAnzeigen: true }
      case 'vorartikel': return { page: 'vorartikel-freigeben', nummer: nr }
      default: return { page: 'artikel-anlegen', vorlage: nr }
    }
  }
  const zuArtikel = /^\/(chargen|charge-anzeigen)\/artikel\/([^/]+)$/i.exec(path)
  if (zuArtikel?.[1] && zuArtikel[2]) return { page: 'chargen', nurAnzeigen: zuArtikel[1].toLowerCase() === 'charge-anzeigen', artikel: decodeURIComponent(zuArtikel[2]) }
  const ch = /^\/(chargen|charge-anzeigen|charge-anlegen|verwendung)\/([^/]+)$/i.exec(path)
  if (ch?.[1] && ch[2]) {
    const nr = decodeURIComponent(ch[2])
    switch (ch[1].toLowerCase()) {
      case 'chargen': return { page: 'charge', nummer: nr }
      case 'charge-anzeigen': return { page: 'charge', nummer: nr, nurAnzeigen: true }
      case 'charge-anlegen': return { page: 'charge-anlegen', eltern: nr }
      default: return { page: 'verwendung', nummer: nr }
    }
  }
  const bm = /^\/(betriebsmittel|betriebsmittel-anzeigen|betriebsmittel-anlegen)\/([^/]+)$/i.exec(path)
  if (bm?.[1] && bm[2]) {
    const nr = decodeURIComponent(bm[2])
    switch (bm[1].toLowerCase()) {
      case 'betriebsmittel': return { page: 'betriebsmittel', nummer: nr }
      case 'betriebsmittel-anzeigen': return { page: 'betriebsmittel', nummer: nr, nurAnzeigen: true }
      default: return { page: 'betriebsmittel-anlegen', vorlage: nr }
    }
  }
  const vk = /^\/(preislisten|preislisten-anzeigen)\/([^/]+)(?:\/([1-9]\d{0,5}))?$/i.exec(path)
  if (vk?.[1] && vk[2]) return { page: 'preisliste', nummer: decodeURIComponent(vk[2]), ...(vk[3] ? { version: Number(vk[3]) } : {}), ...(vk[1].toLowerCase() === 'preislisten-anzeigen' ? { nurAnzeigen: true } : {}) }
  const vp = /^\/(vereinbarungen|preisliste-einlesen)\/([^/]+)$/i.exec(path)
  if (vp?.[1] && vp[2]) return { page: vp[1].toLowerCase() === 'vereinbarungen' ? 'vereinbarung' : 'preisliste-einlesen', nummer: decodeURIComponent(vp[2]) }
  const vd = /^\/preislisten-druck\/([^/]+)\/([1-9]\d{0,5})$/i.exec(path)
  if (vd?.[1]) return { page: 'preisliste-druck', nummer: decodeURIComponent(vd[1]), version: Number(vd[2]) }
  const va = /^\/(angebote|angebote-anzeigen)\/([^/]+)(?:\/([1-9]\d{0,5}))?$/i.exec(path)
  if (va?.[1] && va[2]) return { page: 'angebot', nummer: decodeURIComponent(va[2]), ...(va[3] ? { version: Number(va[3]) } : {}), ...(va[1].toLowerCase() === 'angebote-anzeigen' ? { nurAnzeigen: true } : {}) }
  const pm = /^\/(pruefmittel|pruefmittel-anzeigen|pruefmittel-anlegen|messprotokoll|kalibrierung|sendungen)\/([^/]+)$/i.exec(path)
  if (pm?.[1] && pm[2]) {
    const wert = decodeURIComponent(pm[2])
    switch (pm[1].toLowerCase()) {
      case 'pruefmittel': return { page: 'pruefmittel', nummer: wert }
      case 'pruefmittel-anzeigen': return { page: 'pruefmittel', nummer: wert, nurAnzeigen: true }
      case 'messprotokoll': return { page: 'messprotokoll', nummer: wert }
      case 'kalibrierung': return { page: 'kalibrierung', nummer: wert }
      case 'sendungen': return { page: 'sendung', nummer: wert }
      default: return { page: 'pruefmittel-anlegen', vorlage: wert }
    }
  }
  const qm = /^\/(befunde|reklamationen|befund-melden)(-anzeigen)?\/([^/]+)$/i.exec(path)
  if (qm?.[1] && qm[3]) {
    const wert = decodeURIComponent(qm[3])
    if (qm[1].toLowerCase() === 'befund-melden') return { page: 'befund-anlegen', auftrag: wert }
    return { page: qm[1].toLowerCase() === 'befunde' ? 'befund' : 'reklamation', nummer: wert, ...(qm[2] ? { nurAnzeigen: true } : {}) }
  }
  const wl = /^\/werkzeuglisten(-anzeigen)?\/([^/]+)(?:\/([1-9]\d{0,5}))?$/i.exec(path)
  if (wl?.[2]) return { page: 'werkzeugliste', nummer: decodeURIComponent(wl[2]), ...(wl[3] ? { version: Number(wl[3]) } : {}), ...(wl[1] ? { nurAnzeigen: true } : {}) }
  const rz = /^\/(ruesten|werkzeugmagazin|werkzeugausgabe)\/([^/]+)$/i.exec(path)
  if (rz?.[1] && rz[2]) return werkstattseite(rz[1].toLowerCase(), decodeURIComponent(rz[2]))
  const wz = /^\/(werkzeugbestand|komplettwerkzeuge|werkzeugkomponente|komplettwerkzeug)(-anzeigen|-anlegen)?\/([^/]+)$/i.exec(path)
  if (wz?.[1] && wz[3]) {
    const wert = decodeURIComponent(wz[3])
    const komponente = /^werkzeug/i.test(wz[1])
    if (wz[2]?.toLowerCase() === '-anlegen') return { page: komponente ? 'werkzeugkomponente-anlegen' : 'komplettwerkzeug-anlegen', vorlage: wert }
    return { page: komponente ? 'werkzeugkomponente' : 'komplettwerkzeug', nummer: wert, ...(wz[2] ? { nurAnzeigen: true } : {}) }
  }
  const fa = /^\/(fertigungsauftraege|fertigungsauftraege-anzeigen|rueckmelden)\/([^/]+)$/i.exec(path)
  if (fa?.[1] && fa[2]) {
    const wert = decodeURIComponent(fa[2])
    return fa[1].toLowerCase() === 'rueckmelden' ? { page: 'rueckmelden', code: wert } : { page: 'fertigungsauftrag', nummer: wert, ...(fa[1].toLowerCase() === 'fertigungsauftraege-anzeigen' ? { nurAnzeigen: true } : {}) }
  }
  const vo = /^\/(auftraege|auftraege-anzeigen|auftrag-anlegen)\/([^/]+)$/i.exec(path)
  if (vo?.[1] && vo[2]) return vo[1].toLowerCase() === 'auftrag-anlegen' ? { page: 'auftrag-anlegen', partner: decodeURIComponent(vo[2]) } : { page: 'auftrag', nummer: decodeURIComponent(vo[2]), ...(vo[1].toLowerCase() === 'auftraege-anzeigen' ? { nurAnzeigen: true } : {}) }
  const ra = /^\/(rahmen|rahmen-anzeigen|rahmen-anlegen)\/([^/]+)$/i.exec(path)
  if (ra?.[1] && ra[2]) return ra[1].toLowerCase() === 'rahmen-anlegen' ? { page: 'auftrag-anlegen', partner: decodeURIComponent(ra[2]), rahmen: true } : { page: 'auftrag', nummer: decodeURIComponent(ra[2]), ...(ra[1].toLowerCase() === 'rahmen-anzeigen' ? { nurAnzeigen: true } : {}), rahmen: true }
  const ab = /^\/abruf-anlegen\/([^/]+)(?:\/(\d{1,6}))?$/i.exec(path)
  if (ab?.[1]) return { page: 'auftrag-anlegen', abruf: decodeURIComponent(ab[1]), ...(ab[2] ? { position: Number(ab[2]) } : {}) }
  const vw = /^\/(auftrag-wiederholen|lieferung-melden)\/([^/]+)$/i.exec(path)
  if (vw?.[1] && vw[2]) return vw[1].toLowerCase() === 'auftrag-wiederholen' ? { page: 'auftrag-anlegen', vorlage: decodeURIComponent(vw[2]) } : { page: 'auftrag', nummer: decodeURIComponent(vw[2]), liefern: true }
  const bp = /^\/(partner|partner-anzeigen)\/([^/]+)$/i.exec(path)
  if (bp?.[1] && bp[2]) return { page: 'partner', nummer: decodeURIComponent(bp[2]), ...(bp[1].toLowerCase() === 'partner-anzeigen' ? { nurAnzeigen: true } : {}) }
  // Sprungmarken (#…) und leere Adressen sind die Startseite; alles andere sagt, dass es die Seite nicht gibt.
  return path.startsWith('/') ? unbekannt(path) : { page: 'launchpad' }
}

export function hrefFor(route: Route): string {
  switch (route.page) {
    case 'launchpad': return '#/'
    case 'unbekannt': return `#${route.adresse}`
    case 'kalkulation': return route.artikel ? `#/kalkulation/artikel/${encodeURIComponent(route.artikel)}` : route.vorlage === 'beispiel' ? '#/kalkulation/beispiel' : route.vorlage ? `#/kalkulation/vorlage/${route.vorlage}` : '#/kalkulation'
    case 'kalkulationen': return '#/kalkulationen'
    case 'kalkulation-bearbeiten': return `#/kalkulationen/${route.nummer}${route.version ? `/${route.version}` : ''}`
    case 'anfragen': return route.nurAnzeigen ? '#/anfragen-anzeigen' : '#/anfragen'
    case 'anfrage': return `#/${route.nurAnzeigen ? 'anfragen-anzeigen' : 'anfragen'}/${route.nummer}`
    case 'anfrage-anlegen': return '#/anfrage-anlegen'
    case 'anfrage-position': return `#/anfragen/${route.nummer}/${route.position}`
    case 'anfrage-staffel': return `#/anfragen/${route.nummer}/staffel`
    case 'arbeitsplaetze': return '#/arbeitsplaetze'
    case 'arbeitsplatz': return `#/arbeitsplaetze/${encodeURIComponent(route.nummer)}`
    case 'arbeitsplatz-anlegen': return route.vorlage ? `#/arbeitsplatz-anlegen/${encodeURIComponent(route.vorlage)}` : '#/arbeitsplatz-anlegen'
    case 'arbeitsplatz-einstieg': return '#/arbeitsplatz-aendern'
    case 'betriebskalender': return '#/betriebskalender'
    case 'schichtmodelle': return '#/schichtmodelle'
    case 'schnittwerte': return '#/schnittwerte'
    case 'richtpreise': return '#/richtpreise'
    case 'materialpreise': return '#/materialpreise'
    case 'fremdleistungen': return '#/fremdleistungen'
    case 'arbeitsgangfolgen': return '#/arbeitsgangfolgen'
    case 'schemata': return route.nurAnzeigen ? '#/schemata-anzeigen' : '#/schemata'
    case 'schema': return `#/${route.nurAnzeigen ? 'schemata-anzeigen' : 'schemata'}/${encodeURIComponent(route.id)}`
    case 'schema-anlegen': return route.vorlage ? `#/schema-anlegen/${encodeURIComponent(route.vorlage)}` : '#/schema-anlegen'
    case 'kapazitaet': return '#/kapazitaet'
    case 'benutzer': return '#/benutzer'
    case 'benutzer-detail': return `#/benutzer/${encodeURIComponent(route.id)}`
    case 'rollen': return '#/rollen'
    case 'rolle': return route.vorlage ? `#/rollen/neu/${encodeURIComponent(route.vorlage)}` : `#/rollen/${encodeURIComponent(route.id)}`
    case 'passwort': return '#/passwort'
    case 'mandanten': return '#/mandanten'
    case 'module': return '#/module'
    case 'update': return '#/update'
    case 'einheiten': return '#/einheiten'
    case 'werkstoffe': return '#/werkstoffe'
    case 'werkstoff': return `#/werkstoffe/${encodeURIComponent(route.nummer)}`
    case 'werkstoff-anlegen': return route.vorlage ? `#/werkstoff-anlegen/${encodeURIComponent(route.vorlage)}` : '#/werkstoff-anlegen'
    case 'artikelliste': return '#/artikel'
    case 'artikel': return `#/${route.nurAnzeigen ? 'artikel-anzeigen' : 'artikel'}/${encodeURIComponent(route.nummer)}`
    case 'artikel-anlegen': return route.vorlage ? `#/artikel-anlegen/${encodeURIComponent(route.vorlage)}` : '#/artikel-anlegen'
    case 'vorartikel': return '#/vorartikel'
    case 'dubletten': return '#/dubletten'
    case 'belegangaben': return '#/belegangaben'
    case 'zuschnittvorgaben': return '#/zuschnittvorgaben'
    case 'verschnittplan': return '#/verschnittplan'
    case 'vorartikel-freigeben': return `#/vorartikel/${encodeURIComponent(route.nummer)}`
    case 'nummernkreise': return '#/nummernkreise'
    case 'chargen': return `#/${route.nurAnzeigen ? 'charge-anzeigen' : 'chargen'}${route.artikel ? `/artikel/${encodeURIComponent(route.artikel)}` : ''}`
    case 'charge': return `#/${route.nurAnzeigen ? 'charge-anzeigen' : 'chargen'}/${encodeURIComponent(route.nummer)}`
    case 'charge-anlegen': return route.eltern ? `#/charge-anlegen/${encodeURIComponent(route.eltern)}` : '#/charge-anlegen'
    case 'verwendung': return route.nummer ? `#/verwendung/${encodeURIComponent(route.nummer)}` : '#/verwendung'
    case 'betriebsmittelliste': return route.nurAnzeigen ? '#/betriebsmittel-anzeigen' : '#/betriebsmittel'
    case 'betriebsmittel': return `#/${route.nurAnzeigen ? 'betriebsmittel-anzeigen' : 'betriebsmittel'}/${encodeURIComponent(route.nummer)}`
    case 'betriebsmittel-anlegen': return route.vorlage ? `#/betriebsmittel-anlegen/${encodeURIComponent(route.vorlage)}` : '#/betriebsmittel-anlegen'
    case 'energiepreise': return '#/energiepreise'
    case 'presszeiten': return '#/presszeiten'
    case 'preislisten': return route.nurAnzeigen ? '#/preislisten-anzeigen' : '#/preislisten'
    case 'preisliste': return `#/${route.nurAnzeigen ? 'preislisten-anzeigen' : 'preislisten'}/${encodeURIComponent(route.nummer)}${route.version ? `/${route.version}` : ''}`
    case 'preisliste-anlegen': return '#/preisliste-anlegen'
    case 'preisliste-einlesen': return `#/preisliste-einlesen${route.nummer ? `/${encodeURIComponent(route.nummer)}` : ''}`
    case 'preisliste-druck': return `#/preislisten-druck/${encodeURIComponent(route.nummer)}/${route.version}`
    case 'preise-aendern': return '#/preise-aendern'
    case 'vereinbarungen': return '#/vereinbarungen'
    case 'vereinbarung': return `#/vereinbarungen/${encodeURIComponent(route.nummer)}`
    case 'preisauskunft': return '#/preisauskunft'
    case 'preisregeln': return '#/preisregeln'
    case 'angebote': return route.nurAnzeigen ? '#/angebote-anzeigen' : '#/angebote'
    case 'angebot': return `#/${route.nurAnzeigen ? 'angebote-anzeigen' : 'angebote'}/${encodeURIComponent(route.nummer)}${route.version ? `/${route.version}` : ''}`
    case 'angebot-anlegen': return '#/angebot-anlegen'
    case 'angebote-nachfassen': return '#/angebote-nachfassen'
    case 'angebote-einstellen': return '#/angebote-einstellen'
    case 'auftraege': return `#/${route.rahmen ? 'rahmen' : 'auftraege'}${route.nurAnzeigen ? '-anzeigen' : ''}`
    case 'termine': return '#/versandtermine'
    case 'auftrag': return route.liefern ? `#/lieferung-melden/${encodeURIComponent(route.nummer)}` : `#/${route.rahmen ? 'rahmen' : 'auftraege'}${route.nurAnzeigen ? '-anzeigen' : ''}/${encodeURIComponent(route.nummer)}`
    case 'auftrag-anlegen': return route.vorlage ? `#/auftrag-wiederholen/${encodeURIComponent(route.vorlage)}` : route.abruf ? `#/abruf-anlegen/${encodeURIComponent(route.abruf)}${route.position ? `/${route.position}` : ''}` : `#/${route.rahmen ? 'rahmen' : 'auftrag'}-anlegen${route.partner ? `/${encodeURIComponent(route.partner)}` : ''}`
    case 'auftraege-einstellen': return '#/auftraege-einstellen'
    case 'fertigungsauftraege': return route.nurAnzeigen ? '#/fertigungsauftraege-anzeigen' : '#/fertigungsauftraege'
    case 'fertigungsauftrag': return `#/${route.nurAnzeigen ? 'fertigungsauftraege-anzeigen' : 'fertigungsauftraege'}/${encodeURIComponent(route.nummer)}`
    case 'fertigungsauftrag-anlegen': return '#/fertigungsauftrag-anlegen'
    case 'rueckmelden': return route.code ? `#/rueckmelden/${encodeURIComponent(route.code)}` : '#/rueckmelden'
    case 'fertigung-einstellen': return '#/fertigung-einstellen'
    case 'pruefmittelliste': return route.nurAnzeigen ? '#/pruefmittel-anzeigen' : '#/pruefmittel'
    case 'pruefmittel': return `#/${route.nurAnzeigen ? 'pruefmittel-anzeigen' : 'pruefmittel'}/${encodeURIComponent(route.nummer)}`
    case 'pruefmittel-anlegen': return route.vorlage ? `#/pruefmittel-anlegen/${encodeURIComponent(route.vorlage)}` : '#/pruefmittel-anlegen'
    case 'messprotokoll': return route.nummer ? `#/messprotokoll/${encodeURIComponent(route.nummer)}` : '#/messprotokoll'
    case 'kalibrierung': return route.nummer ? `#/kalibrierung/${encodeURIComponent(route.nummer)}` : '#/kalibrierung'
    case 'pruefmittelausgabe': return '#/pruefmittel-ausgabe'
    case 'sendungen': return '#/sendungen'
    case 'sendung': return `#/sendungen/${encodeURIComponent(route.nummer)}`
    case 'pruefmittelkosten': return '#/pruefmittel-kosten'
    case 'pruefmittel-einstellen': return '#/pruefmittel-einstellen'
    case 'qualitaetsliste': return `#/${route.bereich ?? 'qualitaet'}${route.nurAnzeigen ? '-anzeigen' : ''}`
    case 'befund': return `#/befunde${route.nurAnzeigen ? '-anzeigen' : ''}/${encodeURIComponent(route.nummer)}`
    case 'reklamation': return `#/reklamationen${route.nurAnzeigen ? '-anzeigen' : ''}/${encodeURIComponent(route.nummer)}`
    case 'befund-anlegen': return route.auftrag ? `#/befund-melden/${encodeURIComponent(route.auftrag)}` : '#/befund-melden'
    case 'qualitaet-einstellen': return '#/qualitaet-einstellen'
    case 'werkzeugbestand':
    case 'komplettwerkzeuge':
    case 'werkzeuglisten': return `#/${route.page}${route.nurAnzeigen ? '-anzeigen' : ''}`
    case 'werkzeugkomponente': return `#/werkzeugbestand${route.nurAnzeigen ? '-anzeigen' : ''}/${encodeURIComponent(route.nummer)}`
    case 'komplettwerkzeug': return `#/komplettwerkzeuge${route.nurAnzeigen ? '-anzeigen' : ''}/${encodeURIComponent(route.nummer)}`
    case 'werkzeugliste': return `#/werkzeuglisten${route.nurAnzeigen ? '-anzeigen' : ''}/${encodeURIComponent(route.nummer)}${route.version ? `/${route.version}` : ''}`
    case 'werkzeugkomponente-anlegen':
    case 'komplettwerkzeug-anlegen': return `#/${route.page}${route.vorlage ? `/${encodeURIComponent(route.vorlage)}` : ''}`
    case 'ruesten':
    case 'werkzeugausgabe': return `#/${route.page}${route.code ? `/${encodeURIComponent(route.code)}` : ''}`
    case 'werkzeugmagazin': return `#/${route.page}${route.arbeitsplatz ? `/${encodeURIComponent(route.arbeitsplatz)}` : ''}`
    case 'werkzeugkomponenten-einlesen':
    case 'werkzeugliste-anlegen':
    case 'werkzeuge-bestellen':
    case 'werkzeuge-einstellen': return `#/${route.page}`
    case 'partnerliste': return route.nurAnzeigen ? '#/partner-anzeigen' : '#/partner'
    case 'partner': return `#/${route.nurAnzeigen ? 'partner-anzeigen' : 'partner'}/${encodeURIComponent(route.nummer)}`
    case 'partner-anlegen': return '#/partner-anlegen'
    case 'partner-einlesen': return '#/partner-einlesen'
    case 'kunden-zuordnen': return '#/kunden-zuordnen'
    case 'bedingungen': return '#/bedingungen'
    case 'belegvorlagen': return '#/belegvorlagen'
    case 'firmendaten': return '#/firmendaten'
    case 'aufgaben': return '#/aufgaben'
    case 'automatiken': return '#/automatiken'
    case 'abmelden': return '#/'
  }
}

/**
 * Eingabe im Transaktionscode-Feld auswerten: "/nKA01", "/n ka01" oder "KA01" öffnet die Anwendung,
 * "/n" allein führt zum Launchpad, "/nCR02 3101" öffnet Arbeitsplatz 3101. Unbekannte Codes liefern null.
 */
export function routeForTcode(input: string): Route | null {
  const s = input.trim()
  const oben = s.toUpperCase()
  if (oben === '/N') return { page: 'launchpad' }
  const ohnePraefix = oben.startsWith('/N') ? s.slice(2).trimStart() : s
  const mitNummer = /^CR02\s+(\S+)$/i.exec(ohnePraefix)
  if (mitNummer?.[1]) return { page: 'arbeitsplatz', nummer: mitNummer[1] }
  const kalk = /^KA02\s+(\d+)(?:\/(\d+))?$/i.exec(ohnePraefix)
  if (kalk?.[1]) return { page: 'kalkulation-bearbeiten', nummer: Number(kalk[1]), ...(kalk[2] ? { version: Number(kalk[2]) } : {}) }
  const an = /^(KA22|KA23)\s+(\d+)(?:\/(\d+))?$/i.exec(ohnePraefix)
  if (an?.[1] && an[2]) {
    if (an[3] && an[1].toUpperCase() === 'KA22') return { page: 'anfrage-position', nummer: Number(an[2]), position: Number(an[3]) }
    return { page: 'anfrage', nummer: Number(an[2]), ...(an[1].toUpperCase() === 'KA23' ? { nurAnzeigen: true } : {}) }
  }
  const teil = /^KA01\s+(\S+)$/i.exec(ohnePraefix)
  if (teil?.[1]) return { page: 'kalkulation', artikel: teil[1] }
  // Werkstoffnummern dürfen Leerzeichen enthalten („MW02 EN AW-6082“).
  const mat = /^(MW01|MW02|MM01|MM02|MM03|MM05)\s+(\S.*)$/i.exec(ohnePraefix)
  if (mat?.[1] && mat[2]) {
    const nr = mat[2].trim()
    switch (mat[1].toUpperCase()) {
      case 'MW01': return { page: 'werkstoff-anlegen', vorlage: nr }
      case 'MW02': return { page: 'werkstoff', nummer: nr }
      case 'MM01': return { page: 'artikel-anlegen', vorlage: nr }
      case 'MM02': return { page: 'artikel', nummer: nr }
      case 'MM05': return { page: 'vorartikel-freigeben', nummer: nr }
      default: return { page: 'artikel', nummer: nr, nurAnzeigen: true }
    }
  }
  const ch = /^(MSC1|MSC2|MSC3|MB56)\s+(\S+)$/i.exec(ohnePraefix)
  if (ch?.[1] && ch[2]) {
    switch (ch[1].toUpperCase()) {
      case 'MSC1': return { page: 'charge-anlegen', eltern: ch[2] }
      case 'MSC2': return { page: 'charge', nummer: ch[2] }
      case 'MSC3': return { page: 'charge', nummer: ch[2], nurAnzeigen: true }
      default: return { page: 'verwendung', nummer: ch[2] }
    }
  }
  const bm = /^(CF01|CF02|CF03)\s+(\S+)$/i.exec(ohnePraefix)
  if (bm?.[1] && bm[2]) {
    switch (bm[1].toUpperCase()) {
      case 'CF01': return { page: 'betriebsmittel-anlegen', vorlage: bm[2] }
      case 'CF02': return { page: 'betriebsmittel', nummer: bm[2] }
      default: return { page: 'betriebsmittel', nummer: bm[2], nurAnzeigen: true }
    }
  }
  const vk = /^(VK12|VK13)\s+([^\s/]+)(?:\/([1-9]\d{0,5}))?$/i.exec(ohnePraefix)
  if (vk?.[1] && vk[2]) return { page: 'preisliste', nummer: vk[2], ...(vk[3] ? { version: Number(vk[3]) } : {}), ...(vk[1].toUpperCase() === 'VK13' ? { nurAnzeigen: true } : {}) }
  const vp = /^VK19\s+(\S+)$/i.exec(ohnePraefix)
  if (vp?.[1]) return { page: 'vereinbarung', nummer: vp[1].toUpperCase() }
  const va = /^(VA22|VA23)\s+([^\s/]+)(?:\/([1-9]\d{0,5}))?$/i.exec(ohnePraefix)
  if (va?.[1] && va[2]) return { page: 'angebot', nummer: va[2], ...(va[3] ? { version: Number(va[3]) } : {}), ...(va[1].toUpperCase() === 'VA23' ? { nurAnzeigen: true } : {}) }
  const vo = /^(VA02|VA03|VA05|VA42|VA43)\s+([^\s/]+)$/i.exec(ohnePraefix)
  if (vo?.[1] && vo[2]) return { page: 'auftrag', nummer: vo[2], ...(vo[1].endsWith('3') ? { nurAnzeigen: true } : {}), ...(vo[1].charAt(2) === '4' ? { rahmen: true } : {}) }
  // „VA01 3000004“: Abruf aus diesem Rahmen, „VA01 3000004/20“ seiner Position 20.
  const ab = /^VA01\s+(\d{7})(?:\/(\d{1,6}))?$/i.exec(ohnePraefix)
  if (ab?.[1]) return { page: 'auftrag-anlegen', abruf: ab[1], ...(ab[2] ? { position: Number(ab[2]) } : {}) }
  const pm = /^(PM01|PM02|PM03|PM05|PM11|PM13|PM31)\s+([^\s/]+)$/i.exec(ohnePraefix)
  if (pm?.[1] && pm[2]) {
    switch (pm[1].toUpperCase()) {
      case 'PM01': return { page: 'pruefmittel-anlegen', vorlage: pm[2] }
      case 'PM03': return { page: 'pruefmittel', nummer: pm[2], nurAnzeigen: true }
      case 'PM11': return { page: 'messprotokoll', nummer: pm[2] }
      case 'PM13': return { page: 'kalibrierung', nummer: pm[2] }
      case 'PM31': return { page: 'sendung', nummer: pm[2] }
      default: return { page: 'pruefmittel', nummer: pm[2] }
    }
  }
  // „QM02 QB-2027-00001“ öffnet den Befund, „QM02 QR-2027-00001“ die Reklamation, „QM01 4000001“ meldet zu diesem Fertigungsauftrag.
  const qm = /^(QM01|QM02|QM03|QM05)\s+([^\s/]+)$/i.exec(ohnePraefix)
  if (qm?.[1] && qm[2]) {
    const wert = qm[2].toUpperCase()
    if (qm[1].toUpperCase() === 'QM01') return { page: 'befund-anlegen', auftrag: wert }
    return { page: wert.startsWith('QR') ? 'reklamation' : 'befund', nummer: wert, ...(qm[1].toUpperCase() === 'QM03' ? { nurAnzeigen: true } : {}) }
  }
  const ruesten = /^(WZ25|WZ27|WZ31)\s+(\S+)$/i.exec(ohnePraefix)
  if (ruesten?.[1] && ruesten[2]) return werkstattseite(ruesten[1].toUpperCase(), ruesten[2].toUpperCase())
  const wz = /^WZ(\d\d)\s+([^\s/]+)(?:\/([1-9]\d{0,5}))?$/i.exec(ohnePraefix)
  if (wz?.[1] && wz[2]) {
    const nummer = wz[2].toUpperCase()
    const anzeigen = wz[1].endsWith('3') ? { nurAnzeigen: true } : {}
    switch (wz[1]) {
      case '01': return { page: 'werkzeugkomponente-anlegen', vorlage: nummer }
      case '02':
      case '03':
      case '05': return { page: 'werkzeugkomponente', nummer, ...anzeigen }
      case '11': return { page: 'komplettwerkzeug-anlegen', vorlage: nummer }
      case '12':
      case '13': return { page: 'komplettwerkzeug', nummer, ...anzeigen }
      case '22':
      case '23': return { page: 'werkzeugliste', nummer, ...(wz[3] ? { version: Number(wz[3]) } : {}), ...anzeigen }
      default: return null
    }
  }
  const co = /^(CO02|CO03|CO05|CO11)\s+([^\s/]+)$/i.exec(ohnePraefix)
  if (co?.[1] && co[2]) return co[1].toUpperCase() === 'CO11' ? { page: 'rueckmelden', code: co[2] } : { page: 'fertigungsauftrag', nummer: co[2], ...(co[1].toUpperCase() === 'CO03' ? { nurAnzeigen: true } : {}) }
  const bp = /^(BP02|BP03)\s+(\S+)$/i.exec(ohnePraefix)
  if (bp?.[1] && bp[2]) return { page: 'partner', nummer: bp[2], ...(bp[1].toUpperCase() === 'BP03' ? { nurAnzeigen: true } : {}) }
  return TCODES[ohnePraefix.toUpperCase()] ?? null
}

/**
 * Route beim Start: ?t=KA03 (Link aus E-Mail oder Lesezeichen) hat Vorrang vor dem Hash, sonst der Hash.
 * Liefert zusätzlich, ob die Adresse in die Hash-Form umgeschrieben werden soll.
 */
export function startRoute(search: string, hash: string): { route: Route; umschreiben: boolean } {
  const t = new URLSearchParams(search).get('t')
  if (t) {
    const r = routeForTcode(t)
    if (r) return { route: r, umschreiben: true }
  }
  return { route: parseHash(hash), umschreiben: false }
}

/**
 * Nötiger Schlüssel je Route (Konzept Benutzerverwaltung 3.3); null = jeder Angemeldete. „systemverwalter“ ist das
 * Kennzeichen am Benutzer. Der Server prüft unabhängig davon jeden Endpunkt.
 */
export function berechtigungFuer(route: Route): string | null {
  switch (route.page) {
    case 'launchpad':
    case 'unbekannt':
    case 'passwort':
    case 'module':
    case 'abmelden': return null
    case 'kalkulation': return 'kalkulation.kalkulation.anlegen'
    case 'kalkulationen':
    case 'arbeitsgangfolgen':
    case 'kalkulation-bearbeiten': return 'kalkulation.kalkulation.sehen'
    case 'anfragen':
    case 'anfrage':
    case 'anfrage-staffel': return 'kalkulation.anfrage.sehen'
    case 'anfrage-anlegen': return 'kalkulation.anfrage.aendern'
    case 'anfrage-position': return 'kalkulation.kalkulation.aendern'
    case 'schnittwerte': return 'kalkulation.schnittwerte.sehen'
    case 'richtpreise': return 'kalkulation.richtpreis.sehen'
    case 'materialpreise': return 'preise.einsatz.sehen'
    case 'fremdleistungen': return 'kalkulation.fremdleistung.sehen'
    case 'schemata':
    case 'schema': return 'kalkulation.schema.sehen'
    case 'schema-anlegen': return 'kalkulation.schema.aendern'
    case 'arbeitsplaetze':
    case 'arbeitsplatz':
    case 'arbeitsplatz-einstieg':
    case 'kapazitaet': return 'ressourcen.arbeitsplatz.sehen'
    case 'arbeitsplatz-anlegen': return 'ressourcen.arbeitsplatz.anlegen'
    case 'betriebskalender': return 'ressourcen.kalender.sehen'
    case 'schichtmodelle': return 'ressourcen.stammdaten.sehen'
    case 'benutzer':
    case 'benutzer-detail': return 'system.benutzer.sehen'
    case 'rollen':
    case 'rolle': return 'system.rollen.sehen'
    case 'mandanten': return 'systemverwalter'
    case 'update': return 'system.update.ausfuehren'
    case 'einheiten': return 'system.mengeneinheit.sehen'
    case 'werkstoffe':
    case 'werkstoff': return 'material.werkstoff.sehen'
    case 'werkstoff-anlegen': return 'material.werkstoff.anlegen'
    case 'artikelliste':
    case 'belegangaben':
    case 'artikel': return 'material.artikel.sehen'
    case 'zuschnittvorgaben': return 'material.zuschnittvorgabe.aendern'
    case 'verschnittplan': return 'kalkulation.verschnitt.rechnen'
    case 'artikel-anlegen': return 'material.artikel.anlegen'
    case 'vorartikel': return 'material.vorartikel.anlegen'
    case 'dubletten': return 'material.dublette.pruefen'
    case 'vorartikel-freigeben': return 'material.artikel.freigeben'
    case 'nummernkreise': return 'system.nummernkreis.sehen'
    case 'chargen':
    case 'charge':
    case 'verwendung': return 'material.charge.sehen'
    case 'charge-anlegen': return 'material.charge.anlegen'
    case 'betriebsmittelliste':
    case 'betriebsmittel': return 'ressourcen.betriebsmittel.sehen'
    case 'betriebsmittel-anlegen': return 'ressourcen.betriebsmittel.anlegen'
    case 'energiepreise': return 'ressourcen.stammdaten.sehen'
    case 'presszeiten': return 'ressourcen.arbeitsplatz.sehen'
    case 'preislisten':
    case 'preisliste':
    case 'preisliste-druck':
    case 'vereinbarungen':
    case 'vereinbarung':
    case 'preisregeln':
    case 'preisauskunft': return 'preise.liste.sehen'
    case 'preisliste-einlesen':
    case 'preisliste-anlegen': return 'preise.liste.aendern'
    case 'preise-aendern': return 'preise.liste.freigeben'
    case 'angebote':
    case 'angebote-nachfassen':
    case 'angebote-einstellen':
    case 'angebot': return 'angebot.angebot.sehen'
    case 'angebot-anlegen': return 'angebot.angebot.anlegen'
    case 'auftraege':
    case 'auftraege-einstellen':
    case 'termine':
    case 'auftrag': return 'auftrag.auftrag.sehen'
    case 'auftrag-anlegen': return 'auftrag.auftrag.anlegen'
    case 'pruefmittelliste':
    case 'pruefmittel':
    case 'kalibrierung':
    case 'pruefmittel-einstellen': return 'pruefmittel.pruefmittel.sehen'
    case 'pruefmittel-anlegen': return 'pruefmittel.pruefmittel.anlegen'
    case 'messprotokoll': return 'pruefmittel.kalibrierung.erfassen'
    case 'pruefmittelausgabe': return 'pruefmittel.ausgabe.buchen'
    case 'sendungen':
    case 'sendung': return 'pruefmittel.sendung.bearbeiten'
    case 'pruefmittelkosten': return 'pruefmittel.kosten.sehen'
    case 'qualitaetsliste':
    case 'befund':
    case 'reklamation':
    case 'qualitaet-einstellen': return 'qualitaet.befund.sehen'
    case 'befund-anlegen': return 'qualitaet.befund.melden'
    case 'werkzeugbestand':
    case 'werkzeugkomponente':
    case 'komplettwerkzeuge':
    case 'komplettwerkzeug':
    case 'werkzeuglisten':
    case 'werkzeugliste':
    case 'werkzeuge-einstellen': return 'werkzeuge.stamm.sehen'
    case 'werkzeugkomponente-anlegen':
    case 'werkzeugkomponenten-einlesen':
    case 'komplettwerkzeug-anlegen': return 'werkzeuge.stamm.aendern'
    case 'werkzeugliste-anlegen': return 'werkzeuge.liste.aendern'
    case 'ruesten':
    case 'werkzeugausgabe': return 'werkzeuge.ruesten.buchen'
    case 'werkzeugmagazin': return 'werkzeuge.stamm.sehen'
    case 'werkzeuge-bestellen': return 'werkzeuge.bestellung.vorschlagen'
    case 'fertigungsauftraege':
    case 'fertigungsauftrag':
    case 'fertigung-einstellen': return 'fertigung.auftrag.sehen'
    case 'fertigungsauftrag-anlegen': return 'fertigung.auftrag.anlegen'
    case 'rueckmelden': return 'fertigung.rueckmeldung.melden'
    case 'partnerliste':
    case 'partner': return 'partner.stamm.sehen'
    case 'partner-anlegen': return 'partner.stamm.anlegen'
    case 'partner-einlesen': return 'partner.import.ausfuehren'
    case 'kunden-zuordnen': return 'partner.zuordnung.ausfuehren'
    case 'bedingungen': return 'partner.konditionen.sehen'
    case 'belegvorlagen':
    case 'firmendaten': return 'druck.vorlage.aendern'
    case 'aufgaben': return 'vorgang.aufgabe.sehen'
    case 'automatiken': return 'system.automatik.sehen'
  }
}

const TCODE_JE_SEITE: Partial<Record<Route['page'], string>> = {
  kalkulationen: 'KA03',
  'kalkulation-bearbeiten': 'KA02',
  'anfrage-position': 'KA22',
  'anfrage-staffel': 'KA23',
  arbeitsplatz: 'CR02',
  'arbeitsplatz-anlegen': 'CR01',
  'benutzer-detail': 'SU01',
  rolle: 'PFCG',
  werkstoff: 'MW02',
  'werkstoff-anlegen': 'MW01',
  'artikel-anlegen': 'MM01',
  'vorartikel-freigeben': 'MM05',
  'charge-anlegen': 'MSC1',
  verwendung: 'MB56',
  'werkzeugkomponenten-einlesen': 'WZ01',
  sendung: 'PM31',
  pruefmittelkosten: 'PM31',
}

/** Transaktionscode der Seite für Meldungen („Keine Berechtigung für KA01“); null, wenn es keinen gibt. */
export function tcodeFuer(route: Route): string | null {
  if (route.page === 'artikel') return route.nurAnzeigen ? 'MM03' : 'MM02'
  if (route.page === 'charge' || route.page === 'chargen') return route.nurAnzeigen ? 'MSC3' : 'MSC2'
  if (route.page === 'betriebsmittel' || route.page === 'betriebsmittelliste') return route.nurAnzeigen ? 'CF03' : 'CF02'
  if (route.page === 'preisliste' || route.page === 'preislisten') return route.nurAnzeigen ? 'VK13' : 'VK12'
  if (route.page === 'preisliste-druck') return 'VK13'
  if (route.page === 'preisliste-einlesen') return route.nummer ? 'VK12' : 'VK11'
  if (route.page === 'vereinbarung') return 'VK19'
  if (route.page === 'angebot' || route.page === 'angebote') return route.nurAnzeigen ? 'VA23' : 'VA22'
  if ((route.page === 'auftraege' || route.page === 'auftrag') && route.rahmen) return route.nurAnzeigen ? 'VA43' : 'VA42'
  if (route.page === 'auftrag-anlegen') return route.rahmen ? 'VA41' : 'VA01'
  if (route.page === 'auftraege') return route.nurAnzeigen ? 'VA03' : 'VA05'
  if (route.page === 'termine') return 'VA06'
  if (route.page === 'auftrag') return route.nurAnzeigen ? 'VA03' : 'VA02'
  if (route.page === 'pruefmittelliste') return route.nurAnzeigen ? 'PM03' : 'PM05'
  if (route.page === 'pruefmittel') return route.nurAnzeigen ? 'PM03' : 'PM02'
  if (route.page === 'qualitaetsliste') return route.nurAnzeigen ? 'QM03' : 'QM05'
  if (route.page === 'befund' || route.page === 'reklamation') return route.nurAnzeigen ? 'QM03' : 'QM02'
  if (route.page === 'werkzeugbestand') return route.nurAnzeigen ? 'WZ03' : 'WZ05'
  if (route.page === 'werkzeugkomponente') return route.nurAnzeigen ? 'WZ03' : 'WZ02'
  if (route.page === 'komplettwerkzeuge' || route.page === 'komplettwerkzeug') return route.nurAnzeigen ? 'WZ13' : 'WZ12'
  if (route.page === 'werkzeuglisten' || route.page === 'werkzeugliste') return route.nurAnzeigen ? 'WZ23' : 'WZ22'
  if (route.page === 'fertigungsauftraege') return route.nurAnzeigen ? 'CO03' : 'CO05'
  if (route.page === 'fertigungsauftrag') return route.nurAnzeigen ? 'CO03' : 'CO02'
  if (route.page === 'partner' || route.page === 'partnerliste') return route.nurAnzeigen ? 'BP03' : 'BP02'
  if (route.page === 'anfrage' || route.page === 'anfragen') return route.nurAnzeigen ? 'KA23' : 'KA22'
  if (route.page === 'schema' || route.page === 'schemata') return route.nurAnzeigen ? 'KS03' : 'KS02'
  return TCODE_JE_SEITE[route.page] ?? Object.entries(TCODES).find(([, r]) => r.page === route.page)?.[0] ?? null
}

/** Seite zum Anlegen: Sie öffnet immer leer (bzw. mit ihrer Vorlage), nie mit dem eben angelegten Satz. */
export const istAnlegen = (r: Route): boolean => r.page === 'kalkulation' || r.page.endsWith('-anlegen') || ('id' in r && r.id === 'neu')

/** Satz, den eine Seite zeigt; Listen und der Verwendungsnachweis (ein Suchfeld) wechseln ihren Inhalt selbst. */
const satz = (r: Route): string => `${r.page}/${'nummer' in r && r.page !== 'verwendung' ? r.nummer : 'id' in r ? r.id : ''}`

/** Aktuelle Seite; mit jeder neuen `folge` baut App sie neu auf, Meldungen und Eingaben der vorigen bleiben nicht stehen. */
export interface Seitenstand { route: Route; folge: number }

/**
 * Nächste Seite. Stehen bleibt sie nur beim selben Satz (z. B. andere Version) und direkt nach dem Anlegen (`angelegt`): Dort wechselt allein die
 * Adresse, Meldung und noch laufende Ablagen bleiben. Jeder andere Aufruf baut neu auf, das Anlegen auch bei derselben Adresse.
 */
export const naechsteSeite = (alt: Seitenstand, route: Route, angelegt = false): Seitenstand =>
  ({ route, folge: angelegt || (!istAnlegen(route) && satz(route) === satz(alt.route)) ? alt.folge : alt.folge + 1 })

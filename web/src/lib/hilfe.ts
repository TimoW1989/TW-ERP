// Hilfe im Programm (F1 und „?“ im Kopf): je Transaktionscode wozu, Schritte, Tasten, Verwandtes und Suchwörter aus dem Alltag.
// Einzige Quelle; lib/hilfe.test.ts meldet jeden Code ohne Eintrag. Wer Knöpfe oder Tasten einer Seite ändert, ändert sie auch hier.
// Texte für den ersten Arbeitstag: kurz, ohne Fachkürzel, Knöpfe in „…“ genau so, wie sie auf der Seite heißen.
import { normalisiere, sucher, suchwoerter } from './suche'

export interface Hilfe {
  titel: string
  /** Wozu die Seite da ist, ein bis zwei Sätze. */
  wozu: string
  /** Die drei bis fünf wichtigsten Schritte. */
  schritte: readonly string[]
  tasten?: readonly (readonly [taste: string, wirkung: string])[]
  verwandt: readonly string[]
  /** So fragt man im Alltag danach. */
  suche: readonly string[]
}

const SICHERN = ['Strg+S', 'Sichern'] as const
const ZUR_LISTE = ['F3', 'Zur Liste'] as const
const BLAETTERN = ['Alt+Bild ab', 'Nächste Seite der Liste'] as const

export const STARTHILFE: Hilfe = {
  titel: 'Startseite',
  wozu: 'Von hier geht es zu allem, was Sie tun dürfen. Oben stehen Ihre dringendsten Aufgaben und was Sie zuletzt bearbeitet haben.',
  schritte: [
    'Eine Kachel anklicken, um eine Anwendung zu öffnen.',
    'Schneller geht es mit dem Feld im Kopf: Kürzel wie KA21 oder die Nummer eines Belegs eintippen und Enter drücken.',
    'Unter „Meine Aufgaben“ das Überfällige zuerst öffnen.',
    'Mit „TW-ERP“ links oben kommen Sie jederzeit hierher zurück.',
  ],
  tasten: [['F1', 'Hilfe zur aktuellen Seite']],
  verwandt: ['SBWP', 'KA21', 'KA22', 'SU3'],
  suche: ['Anfang', 'Übersicht', 'Menü'],
}

export const HILFE: Readonly<Record<string, Hilfe>> = {
  // ---------- Anfrage, Kalkulation ----------
  KA21: {
    titel: 'Anfrage anlegen',
    wozu: 'Eine Kundenanfrage mit ihren Teilen erfassen. Aus jeder Zeile wird eine Position, die später kalkuliert wird.',
    schritte: [
      'Mail, PDF, STEP oder Tabelle auf die Seite ziehen oder mit Strg+V einfügen. Kunde, Frist und Teile werden daraus vorgeschlagen.',
      'Vorschläge prüfen (F7 springt, F4 übernimmt, die Quelle steht dabei) und eintragen, was fehlt.',
      'Oder in „Teile“ eintippen: Tab nächstes Feld, Enter nächstes Teil. Ohne Zeichnung bleibt das Feld leer, der Name genügt.',
      'Mengen gelten für alle Teile. Mengen in einer Zeile gelten nur für dieses Teil.',
      'Mit Strg+S sichern. Bis dahin ist nichts angelegt, auch kein Artikel. Fehlt etwas, springt die Eingabe dorthin.',
    ],
    tasten: [['Strg+S', 'Anfrage mit allen Teilen sichern'], ['Strg+V', 'Teileliste einfügen'], ['Einfg', 'In die leere Zeile'], ['Enter', 'Nächstes Teil'], ['↑ ↓', 'Gleiche Spalte'], ['Strg+Entf', 'Zeile herausnehmen'], ['F2', 'Weitere Angaben zum Teil'], ['F7', 'Nächstes Feld, das einen Blick braucht'], ['F4', 'Angebotenen Wert übernehmen'], ZUR_LISTE],
    verwandt: ['KA22', 'KA01', 'VA21', 'BP01'],
    suche: ['Kunde fragt an', 'neue Anfrage', 'Teileliste einfügen', 'Zeichnung einlesen', 'Mail einlesen', 'Preisanfrage erfassen'],
  },
  KA22: {
    titel: 'Anfragen bearbeiten',
    wozu: 'Alle Kundenanfragen, die dringendsten zuerst. In der Anfrage sehen Sie, welche Teile noch offen sind.',
    schritte: [
      'In der Liste eine Anfrage öffnen; „nur meine“ zeigt Ihre eigenen, „Fällig“ was drängt.',
      '„Kalkulieren ab nächster offener“ führt Teil für Teil weiter. Ein Klick auf die Positionsnummer öffnet ein einzelnes Teil.',
      'Angaben direkt in der Zeile ändern, sichern mit Strg+S. F2 öffnet weitere Angaben, Strg+Entf entfernt die Position.',
      'Fehlt eine Angabe, an der Position eine Rückfrage stellen. Der Vertrieb bekommt sie als Aufgabe.',
      'Sind Teile freigegeben, „Angebot anlegen“; zum Schluss über „Abschließen“ festhalten, wie es ausging.',
    ],
    tasten: [['F8', 'Nächste offene Position kalkulieren'], ['F2', 'Weitere Angaben zur Position'], ['Einfg', 'Teil dazutippen'], ['Strg+V', 'Weitere Teile einfügen'], SICHERN, ZUR_LISTE],
    verwandt: ['KA21', 'KA23', 'VA21', 'SBWP'],
    suche: ['Anfragen ansehen', 'Angebotsfrist', 'Rückfrage an den Kunden', 'Anfrage verloren', 'was ist zu kalkulieren'],
  },
  KA23: {
    titel: 'Anfragen anzeigen',
    wozu: 'Anfragen nachschlagen, ohne etwas zu ändern.',
    schritte: ['Nach Nummer, Kunde oder Kundenreferenz suchen.', 'Die Anfrage öffnen: Kopf, Positionen und Stand sind zu sehen.', '„Staffelübersicht“ zeigt alle Preise je Menge auf einen Blick.'],
    tasten: [ZUR_LISTE, BLAETTERN],
    verwandt: ['KA22', 'VA23', 'KA03'],
    suche: ['Anfrage nachschlagen', 'Stand der Anfrage', 'Staffelpreise ansehen'],
  },
  KA01: {
    titel: 'Kalkulation anlegen',
    wozu: 'Ausrechnen, was ein Teil kostet und zu welchem Preis es angeboten wird.',
    schritte: [
      'Bezeichnung, Stückzahl und bei Bedarf weitere Mengen eintragen.',
      'Material hinzufügen; der Preis kommt aus den Materialpreisen.',
      'Arbeitsgänge mit Arbeitsplatz, Rüstzeit und Stückzeit eintragen.',
      'Rechts läuft der Preis mit. Dann sichern.',
      '„Freigeben“ macht den Preis verbindlich; erst dann kann er ins Angebot.',
    ],
    tasten: [['F7', 'Arbeitsgangfolge übernehmen'], ['F6', 'Zeit eines Arbeitsgangs genau berechnen'], ['F8', 'Fremdleistung zur Oberfläche hinzufügen'], SICHERN, ZUR_LISTE],
    verwandt: ['KA03', 'KA21', 'VK16', 'KA14'],
    suche: ['Preis berechnen', 'Teil kalkulieren', 'Stückkosten', 'Herstellkosten', 'was kostet das Teil'],
  },
  KA02: {
    titel: 'Kalkulation bearbeiten',
    wozu: 'Eine gespeicherte Kalkulation öffnen und ändern. Freigegebene Stände bleiben, wie sie sind.',
    schritte: [
      'KA02 mit der Nummer eintippen, z. B. KA02 12, oder die Kalkulation in der Liste öffnen.',
      'Zeiten, Material oder Mengen ändern; der Preis rechnet sofort mit.',
      'Sichern. Ist die Kalkulation schon freigegeben, zuerst „Neue Version“.',
      '„Freigeben“, wenn der Preis stimmt.',
    ],
    tasten: [['F6', 'Zeit eines Arbeitsgangs genau berechnen'], ['F7', 'Arbeitsgangfolge übernehmen'], SICHERN, ZUR_LISTE],
    verwandt: ['KA03', 'KA01', 'KA22'],
    suche: ['Kalkulation ändern', 'Preis freigeben', 'neue Version der Kalkulation', 'neu rechnen'],
  },
  KA03: {
    titel: 'Kalkulationen',
    wozu: 'Alle gespeicherten Kalkulationen finden, öffnen und als Vorlage nehmen.',
    schritte: ['Nach Nummer, Teil, Kunde oder Bezeichnung suchen.', 'Die Zeile anklicken, um die Kalkulation zu öffnen.', 'Für ein ähnliches Teil darin „Als Vorlage kopieren“.'],
    tasten: [BLAETTERN],
    verwandt: ['KA01', 'KA02', 'KA22'],
    suche: ['alte Kalkulation suchen', 'ähnliches Teil', 'Kalkulation kopieren', 'Kalkulation finden'],
  },
  KA11: {
    titel: 'Schnittwerte',
    wozu: 'Schnittgeschwindigkeit, Vorschub und Zustellung je Werkstoffgruppe. Daraus rechnet die Kalkulation Bearbeitungszeiten.',
    schritte: ['Tabelle, Werkstoffgruppe und Schneidstoff wählen.', '„Ändern“ an der Zeile, Wert eintragen, „Sichern“.', '„Fehlende Richtwerte ergänzen“ füllt Lücken mit Startwerten.', 'Startwerte nach und nach durch eigene Erfahrung ersetzen.'],
    tasten: [['Enter', 'Zeile sichern'], ['Esc', 'Zeile verwerfen']],
    verwandt: ['KA01', 'MW02', 'CR01'],
    suche: ['Drehzahl', 'Vorschub', 'Schnittgeschwindigkeit', 'Fräsen', 'Drehen', 'Bearbeitungszeit'],
  },
  KA12: {
    titel: 'Preise Fremdleistungen',
    wozu: 'Was andere Betriebe für Verzinken, Eloxieren, Härten und Ähnliches verlangen, je Lieferant und mit Staffel.',
    schritte: ['Links die Fremdleistung wählen oder „Fremdleistung anlegen“.', '„Preis hinzufügen“: Lieferant, Preis und Gültigkeit eintragen.', 'Suchbegriffe pflegen, damit die Kalkulation die Leistung selbst vorschlägt.', 'Sichern.'],
    tasten: [['Einfg', 'Preis hinzufügen'], SICHERN],
    verwandt: ['KA01', 'VK16', 'BP02'],
    suche: ['Verzinken', 'Eloxieren', 'Härten', 'Lohnbearbeitung', 'Fremdbearbeitung', 'Oberfläche Preis'],
  },
  KA13: {
    titel: 'Richtpreise Material',
    wozu: 'Bisherige Preise je Kilogramm. Abgelöst durch die Materialpreise; nach der Übernahme nur noch zum Nachlesen.',
    schritte: ['Bis zur Übernahme: den neuen Preis je Kilogramm eintragen und sichern.', 'Unter „Materialpreise“ die Preise ansehen und übernehmen.', '„Verlauf“ zeigt frühere Preise.'],
    tasten: [SICHERN],
    verwandt: ['VK16', 'KA01', 'MW02'],
    suche: ['alter Materialpreis', 'früherer Richtpreis'],
  },
  KA14: {
    titel: 'Arbeitsgangfolgen',
    wozu: 'Vorlagen für wiederkehrende Abläufe wie Sägen, Drehen, Entgraten. In der Kalkulation genügt dann F7.',
    schritte: ['„Folge anlegen“ oder links eine Folge wählen.', 'Bezeichnung eintragen und unter „Vorschlagen für“ die Verfahren wählen.', 'Arbeitsgänge mit Arbeitsplatz und Zeiten eintragen.', 'Sichern. In der Kalkulation mit F7 übernehmen.'],
    tasten: [SICHERN],
    verwandt: ['KA01', 'CR01'],
    suche: ['Arbeitsplan Vorlage', 'Standardablauf', 'Ablauf speichern'],
  },
  KA31: {
    titel: 'Verschnittplan',
    wozu: 'Welche Platte passt für einen Zuschnitt am besten, und wie wird sie gesägt? Für verkaufte Zuschnitte und für Rohmaße von Fertigteilen.',
    schritte: [
      '„Zuschnitte“ oder „Fertigteile“ wählen, dann Werkstoff, Maße und Menge. Angebot und Kalkulation öffnen den Plan ohne Abtippen.',
      'Säge wählen: Ihr Klemmrand (Platz für den Spanner) begrenzt, wie schmal der letzte Streifen sein darf.',
      'Pressplatten und Reststücke unter „Eigene Formate“ eintragen; freier Platz auf Pressplatten wird mit Lagerplatten gefüllt.',
      'Im Vergleich das Format wählen; „Druckansicht“ zeigt den Plan mit Schnittfolge für die Säge.',
      '„Übernehmen“ ersetzt Rohmaß und Verschnitt in der Kalkulation; „Ins Angebot“ legt ein neues Angebot an.',
    ],
    verwandt: ['OMB2', 'KA01', 'VA22', 'VK33', 'CR02'],
    suche: ['Verschnitt', 'Zuschnitt optimieren', 'Schachteln', 'Platte aufteilen', 'Rohmaß', 'wie viele Stück aus einer Platte', 'Schnittplan', 'Pressplatte', 'Lagerplatten mitfertigen', 'Besäumen'],
  },
  KS01: {
    titel: 'Kalkulationsschema anlegen',
    wozu: 'Festlegen, mit welchen Zuschlägen aus den Kosten der Preis wird.',
    schritte: ['Am besten ein vorhandenes Schema „Als Vorlage kopieren“.', 'Kennung und Bezeichnung eintragen.', 'Zeilen und Zuschläge anpassen; die Probe rechnet ein Beispielteil mit.', '„Entwurf anlegen“, später „Aktivieren“.'],
    verwandt: ['KS02', 'KS03', 'KA01'],
    suche: ['Zuschläge festlegen', 'Gemeinkosten', 'Gewinnaufschlag', 'neues Schema'],
  },
  KS02: {
    titel: 'Kalkulationsschemata ändern',
    wozu: 'Zuschlagssätze für Material, Fertigung, Verwaltung und Gewinn pflegen.',
    schritte: ['Das Schema in der Liste öffnen.', 'Ist es aktiv, zuerst „Neue Version“; bestehende Kalkulationen bleiben unverändert.', 'Sätze ändern und die Probe mit dem Beispielteil ansehen.', 'Sichern und „Aktivieren“.'],
    verwandt: ['KS03', 'KS01', 'KA01'],
    suche: ['Zuschlagssatz ändern', 'Gemeinkostensatz', 'Gewinn ändern', 'Skonto in der Kalkulation'],
  },
  KS03: {
    titel: 'Kalkulationsschemata anzeigen',
    wozu: 'Nachsehen, nach welchen Regeln ein Preis entsteht.',
    schritte: ['Das Schema in der Liste öffnen.', 'Die Zeilen lesen sich von oben nach unten: Kosten, Zuschläge, Preis.', 'Die Probe zeigt die Rechnung an einem Beispielteil.'],
    verwandt: ['KS02', 'KA01'],
    suche: ['Rechenweg', 'Zuschläge ansehen', 'wie entsteht der Preis'],
  },
  // ---------- Verkauf ----------
  VA21: {
    titel: 'Angebot anlegen',
    wozu: 'Aus einer kalkulierten Anfrage ein Angebot machen, oder ohne Anfrage direkt für einen Kunden.',
    schritte: ['Die Anfrage in der Liste suchen und „Angebot anlegen“; Positionen, Preise und Anschrift kommen von selbst.', 'Ohne Anfrage den Kunden wählen oder nur seinen Namen eintippen, dann „Ohne Anfrage anlegen“.', 'Texte und Bedingungen prüfen, „Vorschau“ ansehen.', '„Ausgeben“ erzeugt das verbindliche PDF.'],
    verwandt: ['VA22', 'KA22', 'VK33'],
    suche: ['Angebot schreiben', 'Angebot erstellen', 'Angebot ohne Anfrage', 'Offerte', 'dem Kunden anbieten'],
  },
  VA22: {
    titel: 'Angebote bearbeiten',
    wozu: 'Angebote fertigstellen und ausgeben, danach Bestellung oder Absage des Kunden festhalten.',
    schritte: ['Das Angebot in der Liste öffnen; „Status“ und „Fällig“ grenzen ein.', '„Zuschnitt“ oder „Lagerartikel“ fügt eine Position mit Listenpreis hinzu; „Zählt“ macht sie zur Alternative oder zum Wunsch.', 'Preise, Texte und Gültigkeit prüfen. „Vor dem Ausgeben“ nennt, was fehlt.', '„Ausgeben“ und das PDF an den Kunden schicken. Steht dort „Freigabe anfordern“, muss erst eine zweite Person zustimmen.', 'Danach „Versendet …“ festhalten; ändert sich etwas, „Neue Version“. Antwortet der Kunde, „Bestellung …“ oder „Absage …“.'],
    tasten: [SICHERN, ['Strg+Enter', 'Ausgeben'], ['Einfg', 'Freie Position einfügen'], ZUR_LISTE],
    verwandt: ['VA21', 'VA25', 'KA22', 'OVA2'],
    suche: ['Angebot ändern', 'Alternative anbieten', 'Zuschnitt anbieten', 'Nachlass geben', 'Angebot drucken', 'Angebot verschicken', 'Angebot als PDF', 'Angebot läuft ab', 'Gültigkeit', 'Angebot freigeben', 'Freigabe anfordern', 'Kunde hat bestellt', 'Bestellnummer', 'Angebot abgesagt'],
  },
  VA01: {
    titel: 'Auftrag anlegen',
    wozu: 'Aus der Bestellung eines Kunden einen Auftrag machen.',
    schritte: ['Gibt es ein angenommenes Angebot, daneben „Auftrag anlegen“: Preise, Mengen und Bestellung kommen von selbst.', 'Ohne Angebot den Kunden wählen, dann Bestellnummer, Artikel, Menge und Wunschtermin eintragen. Der Preis erscheint gleich.', 'Wiederholteil: rechts „Zuletzt bestellt“, oder am alten Auftrag „Noch einmal bestellen“. Preis und Index sind von heute.', 'Am Telefon „Bestellt“ auf „am Telefon“ stellen und den Namen des Bestellers notieren.', 'Die Bestellung als PDF auf die Seite ziehen, dann „Anlegen“ oder, wenn nichts mehr offen ist, „Anlegen und bestätigen“.'],
    tasten: [SICHERN, ['Strg+Enter', 'Anlegen und bestätigen'], ['Einfg', 'Artikel einfügen'], ['F2', 'Mehr Angaben zur Position'], ZUR_LISTE],
    verwandt: ['VA05', 'VA02', 'VA22', 'VK33'],
    suche: ['Bestellung erfassen', 'Kunde hat bestellt', 'telefonische Bestellung', 'Wiederholteil', 'noch einmal bestellen', 'Auftrag kopieren', 'Kundenauftrag', 'Bestelleingang'],
  },
  VA02: {
    titel: 'Auftrag bearbeiten',
    wozu: 'Einen Auftrag vervollständigen, Termine zusagen und die Auftragsbestätigung ausgeben.',
    schritte: ['„Offen vor der Bestätigung“ nennt, was fehlt und wer es erledigt. Ein Klick springt zum Feld.', 'Arbeitsvorbereitung: Termine prüfen, bei Bedarf ändern, „Termine wie vorgeschlagen zusagen“.', '„Vorschau“ ansehen, „Bestätigen“, und ist das PDF beim Kunden, rechts „Versendet“ melden.', 'Will der Kunde es danach anders: „Ändern“ und nur das Neue eintragen. Bis zur Bestätigung gilt der alte Stand.', 'Geht Ware hinaus: „Lieferung melden“, auch für eine Teilmenge.'],
    tasten: [SICHERN, ['Strg+Enter', 'Bestätigen'], ['Einfg', 'Artikel einfügen'], ['F2', 'Mehr Angaben zur Position'], ZUR_LISTE],
    verwandt: ['VA05', 'VA01', 'VA22', 'OVA1'],
    suche: ['Auftrag ändern', 'Auftragsbestätigung', 'AB schreiben', 'Termin zusagen', 'Liefertermin', 'Auftrag bestätigen', 'Auftrag freigeben', 'Auftrag löschen', 'Menge ändern', 'Termin vorziehen', 'Auftrag stornieren', 'Position stornieren', 'Teillieferung', 'Lieferung melden', 'Auftrag anhalten'],
  },
  VA03: {
    titel: 'Auftrag anzeigen',
    wozu: 'Aufträge nachschlagen, ohne etwas zu ändern.',
    schritte: ['Nach Nummer, Kunde, Bestellnummer oder Artikel suchen.', 'Den Auftrag öffnen; zugesagte Versandtermine stehen in der Tabelle.', '„PDF öffnen“ zeigt die Auftragsbestätigung, die der Kunde bekommen hat.'],
    tasten: [ZUR_LISTE, BLAETTERN],
    verwandt: ['VA05', 'VA23'],
    suche: ['Auftrag suchen', 'wann liefern wir', 'was hat der Kunde bestellt'],
  },
  VA05: {
    titel: 'Offene Aufträge',
    wozu: 'Sehen, welche Aufträge laufen und bei wem sie gerade liegen.',
    schritte: ['„Wartet auf“ grenzt ein: Vertrieb, Arbeitsvorbereitung oder Freigabe.', '„nur meine“ zeigt die eigenen Aufträge.', 'Ein Klick auf die Zeile öffnet den Auftrag.', '„Zu prüfen“ oben: Eine Sperre oder Kundenvorgabe ist seit der Bestätigung anders. Je Position entscheiden.'],
    tasten: [BLAETTERN],
    verwandt: ['VA01', 'VA02', 'VA06', 'OVA1'],
    suche: ['Auftragsliste', 'Aufträge ohne Termin', 'nicht bestätigte Aufträge', 'Auftragsbestand', 'Arbeitsvorrat Aufträge'],
  },
  VA06: {
    titel: 'Versandtermine',
    wozu: 'Sehen, was als Nächstes hinausgehen muss und was überfällig ist.',
    schritte: ['Überfälliges steht oben, danach nach Versandtag. „Versand“ wählt den Zeitraum.', 'Unter „Rückstand“ auf einen Kunden klicken: Die Liste zeigt nur seine überfälligen Lieferungen.', 'Ist die Ware hinaus, in der Zeile „Lieferung melden“.', 'Lässt sich ein Tag nicht halten, den Auftrag öffnen, „Ändern“ und einen neuen Termin vereinbaren.'],
    tasten: [BLAETTERN],
    verwandt: ['VA05', 'VA02', 'VA01'],
    suche: ['überfällige Aufträge', 'Rückstand', 'Lieferrückstand', 'Termintreue', 'was muss heute raus', 'Versandliste', 'Terminübersicht', 'offene Lieferungen'],
  },
  OVA1: {
    titel: 'Aufträge einstellen',
    wozu: 'Festlegen, mit welcher Lieferzeit gerechnet wird und wer Termine zusagt.',
    schritte: ['Übliche Lieferzeiten in Arbeitstagen eintragen; leer heißt kein Vorschlag.', 'Wählen, ob der Vertrieb Zuschnitte und Lagerartikel selbst zusagt.', 'Sichern. Es gilt für jeden Auftrag, der noch nicht bestätigt ist.'],
    verwandt: ['VA05', 'VA02', 'OVA2', 'SCAL'],
    suche: ['Lieferzeit einstellen', 'Terminvorschlag', 'Umsatzsteuer in der Auftragsbestätigung', 'wer sagt Termine zu'],
  },
  CO01: {
    titel: 'Fertigungsauftrag anlegen',
    wozu: 'Einen Fertigungsauftrag für das Lager, ein Muster oder eine Auftragsposition anlegen.',
    schritte: ['Aufträge für Kunden legt das Programm mit der Bestätigung selbst an; hier geht es um alles andere.', 'Für einen Kundenauftrag seine Nummer eintragen und „Alle fehlenden anlegen“, oder eine Position wählen.', 'Für Lager und Muster den Artikel wählen und die Menge eintragen. Arbeitsplan und Material kommen aus der letzten Kalkulation.', 'Danach in CO02 prüfen und freigeben.'],
    tasten: [SICHERN, ZUR_LISTE],
    verwandt: ['CO05', 'CO02', 'VA02'],
    suche: ['Werkstattauftrag', 'Fertigung für Lager', 'Muster fertigen', 'Laufkarte'],
  },
  CO02: {
    titel: 'Fertigungsauftrag ändern',
    wozu: 'Arbeitsplan, Material und Menge eines Fertigungsauftrags prüfen und anpassen.',
    schritte: ['„Vor der Freigabe“ nennt, was fehlt.', 'Arbeitsgänge ändern, einfügen oder entfallen lassen; „Mehr“ zeigt Programm, Werkzeugliste und Prüfmittel.', '„Freigeben und Karte drucken“. Ab dann braucht jede Änderung einen Grund.', 'Eine falsche Meldung unten „Berichtigen“ oder „Zurücknehmen“; die alte bleibt sichtbar.', 'Ändert der Kunde seinen Auftrag, fragt das Programm oben, ob die Fertigung folgt.'],
    tasten: [SICHERN, ZUR_LISTE],
    verwandt: ['CO05', 'CO11', 'CO03', 'VA02'],
    suche: ['Arbeitsplan ändern', 'Menge ändern', 'Fertigung anhalten', 'Karte nachdrucken', 'Karte verloren', 'Rückmeldung stornieren', 'Zeit berichtigen', 'Auftrag abschließen'],
  },
  CO03: {
    titel: 'Fertigungsauftrag anzeigen',
    wozu: 'Nachsehen, wo ein Fertigungsauftrag steht.',
    schritte: ['Nach Nummer, Artikel, Bezeichnung oder Kundenauftrag suchen.', 'Den Auftrag öffnen: Je Arbeitsgang stehen Mengen, Soll- und Ist-Zeit da.', 'Unter „Rückmeldungen“ steht, was wann gemeldet worden ist.'],
    tasten: [ZUR_LISTE, BLAETTERN],
    verwandt: ['CO05', 'VA03'],
    suche: ['Stand der Fertigung', 'wie weit ist der Auftrag'],
  },
  CO05: {
    titel: 'Fertigungsaufträge',
    wozu: 'Aufträge prüfen, freigeben und die Karten für die Werkstatt drucken.',
    schritte: ['Die Schalter oben zeigen, was wartet, zum Beispiel „Angelegt“ oder „Halt“.', 'In der Spalte „Prüfung“ steht, was vor der Freigabe fehlt.', 'Aufträge ankreuzen, der Haken im Kopf nimmt alle freigebbaren. Dann „Freigeben und Karten drucken“.', 'Die Karten öffnen sich als PDF im Format 100 × 150 mm.', '„Ohne Fertigungsauftrag“ nennt Kundenaufträge, zu denen einer fehlt: ankreuzen und anlegen oder, mit Papier, ausblenden.'],
    tasten: [BLAETTERN],
    verwandt: ['CO02', 'CO01', 'CO11', 'OCO1'],
    suche: ['Fertigung freigeben', 'Karten drucken', 'Kundenaufträge ohne Fertigungsauftrag', 'fehlende Fertigungsaufträge', 'alte Aufträge nachholen', 'Laufkarten', 'Arbeitsvorrat', 'Werkstattaufträge'],
  },
  CO11: {
    titel: 'Rückmelden',
    wozu: 'Arbeit beginnen und fertig melden, mit Scanner oder von Hand.',
    schritte: ['Einmal den Arbeitsplatz wählen; das Gerät merkt ihn sich.', 'Karte scannen und „Start“. Am Ende die Karte wieder scannen und „Fertig“. Mit dem Scanner genügt die Eingabetaste.', 'Sind Teile Ausschuss, „Abweichung“, Zahl eintragen und den Grund antippen. Die Gutmenge rechnet sich selbst.', 'Bleibt nach dem Senden die Verbindung weg, „Noch einmal senden“: Gebucht wird nur einmal.', 'Steht „Karte ungültig“ da, die neue Karte nehmen; am Auftrag hat sich etwas geändert.'],
    verwandt: ['CO05', 'CO03'],
    suche: ['Zeit erfassen', 'Betriebsdaten', 'BDE', 'fertig melden', 'Ausschuss melden', 'Störung melden', 'Karte scannen', 'stempeln', 'unterbrechen'],
  },
  OCO1: {
    titel: 'Fertigung einstellen',
    wozu: 'Festlegen, wie an den Arbeitsplätzen gemeldet wird und welche Gründe zur Wahl stehen.',
    schritte: ['Je Arbeitsplatzgruppe wählen, ob Start und Ende oder nur „Fertig“ gemeldet wird.', '„Name erfassen“ nur, wo ein Nachweis die Person verlangt. Es gilt für Aufträge, die danach entstehen.', 'Gründe umbenennen, ergänzen oder sperren. Gesperrte stehen in alten Meldungen weiter da.'],
    verwandt: ['CO11', 'CO05', 'OP4A'],
    suche: ['Ausschussgründe', 'Störgründe', 'Betriebsart', 'nur Fertig melden'],
  },
  VA25: {
    titel: 'Angebote nachfassen',
    wozu: 'Sehen, welche Angebote noch ohne Antwort sind, und beim Kunden nachfragen.',
    schritte: ['Oben steht, was als Nächstes dran ist; „Anzeigen“ grenzt ein, z. B. auf „jetzt fällig“.', 'Nach dem Gespräch „Nachgefasst …“ und kurz notieren, was besprochen ist. Ein neuer Termin ist möglich.', 'Hat der Kunde entschieden, das Angebot öffnen: „Bestellung …“ oder „Absage …“.'],
    verwandt: ['VA22', 'OVA2', 'VK19'],
    suche: ['offene Angebote', 'Kunde meldet sich nicht', 'nachhaken', 'Angebot abgelaufen', 'Wiedervorlage', 'warten auf Freigabe'],
  },
  OVA2: {
    titel: 'Angebote einstellen',
    wozu: 'Festlegen, wann ein Angebot eine zweite Person braucht, wann nachgefasst wird und wie lange es gilt.',
    schritte: ['Grenzen der Freigabe prüfen: Genau die Grenze ist noch frei.', 'Fristen zum Nachfassen in Arbeitstagen eintragen.', 'Sichern. Wer freigeben darf, steht in den Rollen (PFCG).'],
    verwandt: ['VA22', 'VA25', 'PFCG', 'OVK1'],
    suche: ['Freigabegrenze', 'Vier-Augen', 'ab wann Freigabe', 'Gültigkeit der Angebote', 'Endbetrag im Angebot', 'Nachfassfrist'],
  },
  VA23: {
    titel: 'Angebote anzeigen',
    wozu: 'Angebote nachschlagen, ohne etwas zu ändern.',
    schritte: ['Nach Nummer, Kunde oder Referenz suchen.', 'Das Angebot öffnen; frühere Versionen stehen unter „Versionen“.', '„PDF öffnen“ zeigt genau das, was der Kunde bekommen hat.'],
    tasten: [ZUR_LISTE, BLAETTERN],
    verwandt: ['VA22', 'KA23'],
    suche: ['Angebot suchen', 'altes Angebot', 'was haben wir angeboten'],
  },
  VK33: {
    titel: 'Preisauskunft',
    wozu: 'Schnell sagen können, was ein Artikel oder ein Zuschnitt für einen Kunden kostet.',
    schritte: ['„Artikel“ oder „Zuschnitt nach Maß“ wählen.', 'Kunde, Werkstoff bzw. Artikel, Maße und Menge eintragen.', 'Rechts steht der Preis; „Rechenweg“ zeigt, woher er kommt. Bei anderer Dickentoleranz dort die Platte wählen.', '„Ins Angebot“ legt daraus ein Angebot an, mit Kunde, Maßen und Menge.', 'Für ein anderes Datum den Stichtag ändern.'],
    verwandt: ['VK13', 'VK12', 'OVK1', 'VA21'],
    suche: ['Preis für Platte', 'Preis am Telefon', 'was kostet', 'Zuschnitt', 'Plattenzuschnitt', 'Preis nachsehen'],
  },
  VK11: {
    titel: 'Preisliste anlegen',
    wozu: 'Eine neue Preisliste für alle Kunden oder ein Preisblatt für einen einzelnen Kunden.',
    schritte: ['Im Kopf Bezeichnung, Kunde (oder keiner) und Gültigkeit eintragen.', 'Preise je Preisgruppe oder Artikel hinzufügen.', 'Bei Platten hilft die Ansicht „Matrix“ mit Dicken und Preisen.', 'Sichern, prüfen, dann „Freigeben“. Erst danach gelten die Preise.'],
    tasten: [SICHERN, ['Einfg', 'Preiszeile einfügen'], ZUR_LISTE],
    verwandt: ['VK12', 'VK13', 'VK33'],
    suche: ['neue Preisliste', 'Kundenpreise', 'Sonderpreis', 'Preisblatt'],
  },
  VK12: {
    titel: 'Preislisten ändern',
    wozu: 'Preise anpassen. Die geltende Liste bleibt unverändert, bis die neue Version freigegeben ist.',
    schritte: ['Die Preisliste öffnen.', '„Neue Version“ legt einen Entwurf an.', 'Preise ändern; F2 zeigt in der Matrix Staffel und Mindestpreis.', 'Sichern und „Freigeben“.'],
    tasten: [SICHERN, ['F2', 'Staffel und Mindestpreis (Matrix)'], ZUR_LISTE],
    verwandt: ['VK11', 'VK13', 'VK33', 'OVK1'],
    suche: ['Preiserhöhung', 'Preise ändern', 'Staffelpreis', 'Preisanpassung'],
  },
  VK13: {
    titel: 'Preislisten anzeigen',
    wozu: 'Nachsehen, welche Preise für wen und ab wann gelten.',
    schritte: ['Nach Liste oder Kunde suchen.', 'Die Preisliste öffnen; „Tabelle“ und „Matrix“ zeigen dieselben Preise.', '„PDF“ öffnet die Liste mit unserem Briefkopf, zum Verschicken an den Kunden.', 'Der Preis des Kunden geht immer vor dem Standardpreis.'],
    tasten: [ZUR_LISTE, BLAETTERN],
    verwandt: ['VK33', 'VK12'],
    suche: ['Preisliste ansehen', 'welcher Preis gilt', 'Listenpreis', 'Preisliste als PDF', 'Preisliste verschicken'],
  },
  VK15: {
    titel: 'Preise gemeinsam ändern',
    wozu: 'Viele Preislisten auf einmal erhöhen oder senken. Es entstehen Entwürfe; vor der Freigabe ändert sich kein Preis.',
    schritte: ['Prozent oder Betrag wählen und den Wert eintragen; mit Minus wird gesenkt.', '„Gültig ab“ eintragen und die Preislisten ankreuzen.', '„Vorschau“ zeigt alte und neue Preise nebeneinander.', '„Entwurf anlegen“; bei mehreren Listen steht die Anzahl am Knopf.', 'Unter „Letzte Sammeländerungen“ „Freigeben“ oder „Zurücknehmen“.'],
    verwandt: ['VK12', 'VK11', 'VK13', 'OVK1'],
    suche: ['alle Preise erhöhen', 'Preisrunde', 'Preiserhöhung für alle', 'Teuerung', 'Preise senken'],
  },
  VK16: {
    titel: 'Materialpreise',
    wozu: 'Einkaufspreise für Werkstoffe und Artikel. Damit rechnet die Kalkulation; für Kunden sind sie nicht bestimmt.',
    schritte: [
      '„Materialpreis anlegen“: Werkstoff oder Artikel wählen; Sorte, Form und Dicke nur, wenn der Preis nicht für alle gilt.',
      'Preis, Einheit und „Gültig ab“ eintragen, dann sichern.',
      'Kostet dasselbe Material künftig etwas anderes: „Neuer Preis“. Der alte gilt bis zum Vortag.',
      '„Berichtigen“ nur bei einem Tippfehler. „Verlauf“ zeigt, wer was geändert hat.',
      'Beim ersten Mal: die bisherigen Richtpreise ansehen und mit einem Klick übernehmen.',
    ],
    verwandt: ['KA01', 'KA13', 'KA12', 'MW02'],
    suche: ['Materialpreis', 'Stahlpreis', 'Preis je Kilo', 'Einkaufspreis Material', 'Plattenpreis'],
  },
  VK19: {
    titel: 'Vereinbarte Preise',
    wozu: 'Preise, die mit einem Kunden für einen Artikel fest vereinbart sind. Sie gehen vor Preisblatt und Standardpreis.',
    schritte: ['Nach Kunde oder Artikel suchen; „Stand“ grenzt ein.', '„Vereinbarung anlegen“ für einen neuen Preis.', 'Eine Vereinbarung öffnen, um sie nachzusehen, neu zu vereinbaren oder zu beenden.', 'Weit unter dem Standardpreis gilt ein Preis erst, wenn eine zweite Person ihn freigibt; bis dahin gilt der bisherige.', 'Freigeben: „Stand“ auf „wartet auf Freigabe“ stellen, öffnen, vergleichen, entscheiden.'],
    verwandt: ['VK33', 'VK13', 'VK11', 'VA22'],
    suche: ['Festpreis', 'Preis zugesagt', 'Preis mit Kunde vereinbart', 'Sondervereinbarung', 'Preisabsprache'],
  },
  OMB1: {
    titel: 'Belegangaben',
    wozu: 'Festlegen, was Angebote und andere Belege zu einem Artikel nennen.',
    schritte: ['Die Artikelvorlage wählen.', 'Je Angabe einstellen, ob sie auf dem Beleg steht; die Reihenfolge lässt sich ändern.', 'Das Muster zeigt, wie die Zeilen gedruckt aussehen.', 'Darunter: die Toleranzen, wenn nichts anderes vereinbart ist, bei ganzen Platten je nach Dicke. Sie haben einen eigenen Knopf.', 'Sichern. Ausgegebene Belege bleiben, wie sie sind.'],
    tasten: [SICHERN],
    verwandt: ['OVT1', 'VA22'],
    suche: ['was steht im Angebot', 'Pflichtangaben auf dem Beleg', 'Werkstoff im Beleg', 'Angaben im Angebot', 'Angaben auf dem Lieferschein', 'Toleranz', 'Dickentoleranz', 'DIN ISO 2768'],
  },
  OMB2: {
    titel: 'Zuschnittvorgaben',
    wozu: 'Schnittfuge, Mindestrest und Zugaben festlegen, mit denen der Verschnittplan rechnet.',
    schritte: ['Fuge bis zur Grenzdicke und darüber eintragen, oder „Immer feste Fuge“ wählen.', 'Mindestrest eintragen: Was kleiner ist, zählt als Abfall.', 'Besäumrand für Pressplatten und Klemmrand der Säge eintragen; Pressform (CF02) und Säge (CR02) gehen vor.', 'Zugaben für Hobeln und Fertigteile eintragen; leere fragt der Verschnittplan ab.', 'Sichern. Fertige Ausdrucke bleiben, wie sie sind.'],
    tasten: [SICHERN],
    verwandt: ['KA31', 'CR02'],
    suche: ['Schnittfuge', 'Sägeblatt Breite', 'Sägespalt', 'Mindestrest', 'Reststück', 'Aufmaß', 'Hobelzugabe', 'Besäumen', 'Pressrand', 'Klemmrand', 'Spanner'],
  },
  OVK1: {
    titel: 'Preisregeln und Zuschläge',
    wozu: 'Zuschläge und Regeln, die für Preisauskunft und Belege gelten.',
    schritte: ['Unter „Zuschläge“ den Zuschlag mit „Ändern“ öffnen oder „Zuschlag hinzufügen“.', 'Unter „Einstellungen“ die allgemeinen Regeln prüfen.', 'Sichern; die Preisauskunft rechnet sofort damit.'],
    verwandt: ['VK33', 'VK12', 'OBB8'],
    suche: ['Zuschlag', 'Mindestpreis', 'Rundung', 'Preisregel'],
  },
  // ---------- Partner ----------
  BP01: {
    titel: 'Partner anlegen',
    wozu: 'Eine neue Firma aufnehmen: Kunde, Interessent, Lieferant oder Fremdbearbeiter.',
    schritte: ['Den Namen eintragen; ein Hinweis zeigt, ob es die Firma schon gibt.', 'Rolle wählen, z. B. Kunde oder Lieferant.', 'Anlegen mit „Sichern“. Die Nummer vergibt das System.', 'Danach Adressen, Ansprechpartner und Bedingungen ergänzen.'],
    tasten: [SICHERN, ZUR_LISTE],
    verwandt: ['BP02', 'BP08', 'BP09'],
    suche: ['neuer Kunde', 'neuer Lieferant', 'Kunde anlegen', 'Firma erfassen'],
  },
  BP02: {
    titel: 'Partner ändern',
    wozu: 'Kunden und Lieferanten pflegen: Adressen, Ansprechpartner, Bedingungen und Sperren.',
    schritte: ['Nach Name, Ort oder Nummer suchen und die Firma öffnen.', 'Firmendaten ändern und sichern.', 'Mit „Adresse hinzufügen“ und „Ansprechpartner hinzufügen“ ergänzen.', '„Zum Kunden machen“, sobald ein Interessent bestellt.'],
    tasten: [SICHERN, ZUR_LISTE],
    verwandt: ['BP01', 'BP03', 'BP09', 'OBB8'],
    suche: ['Adresse ändern', 'Ansprechpartner', 'Kunde sperren', 'Lieferanschrift', 'Telefonnummer eintragen'],
  },
  BP03: {
    titel: 'Partner anzeigen',
    wozu: 'Anschrift, Ansprechpartner und Bedingungen einer Firma nachschlagen.',
    schritte: ['Nach Name, Ort oder Nummer suchen.', 'Die Firma öffnen.', 'Telefonnummer und E-Mail lassen sich direkt anklicken.'],
    tasten: [ZUR_LISTE, BLAETTERN],
    verwandt: ['BP02', 'KA23', 'VA23'],
    suche: ['Telefonnummer', 'Adresse nachsehen', 'Kundennummer', 'Kunde suchen', 'Lieferant suchen'],
  },
  BP08: {
    titel: 'Partner einlesen',
    wozu: 'Viele Kunden und Lieferanten auf einmal aus einer CSV-Datei anlegen. Vorhandene bleiben unverändert.',
    schritte: ['„Vorlage herunterladen“ und füllen oder eine eigene CSV-Datei wählen.', 'Unter „Spalten“ prüfen, was wohin gehört.', 'Unter „Was eingelesen wird“ die Fehler und Doppelten ansehen.', '„Partner anlegen“ übernimmt alles zusammen.'],
    tasten: [['Strg+Enter', 'Partner anlegen']],
    verwandt: ['BP01', 'BP02', 'BP09'],
    suche: ['Kunden importieren', 'Excel einlesen', 'Kundenliste übernehmen', 'CSV'],
  },
  BP09: {
    titel: 'Partner zuordnen',
    wozu: 'Belege, auf denen nur ein Name steht, mit dem richtigen Partner verbinden.',
    schritte: ['Eine Schreibweise in der Liste wählen.', 'Den passenden Partner wählen oder „Daraus einen neuen Partner anlegen“.', '„Vorschau“ zeigt, welche Belege sich ändern.', 'Zuordnen. Unter „Läufe“ lässt es sich zurücknehmen.'],
    verwandt: ['BP02', 'BP01', 'BP08'],
    suche: ['Kunde doppelt geschrieben', 'Schreibweise', 'Name ohne Nummer', 'Kunden zusammenführen'],
  },
  OBB8: {
    titel: 'Zahlungs- und Lieferbedingungen',
    wozu: 'Bedingungen, die sich beim Kunden und im Angebot auswählen lassen, dazu der Mindestauftragswert.',
    schritte: ['„Zahlungsbedingung hinzufügen“ oder „Lieferbedingung hinzufügen“.', 'Kennung und Text eintragen, wie er auf dem Beleg stehen soll.', 'Sichern und beim Partner auswählen.'],
    verwandt: ['BP02', 'OVT1', 'OVK1'],
    suche: ['Zahlungsziel', 'Skonto', 'frei Haus', 'Mindestbestellwert', '30 Tage netto'],
  },
  // ---------- Material ----------
  MM01: {
    titel: 'Artikel anlegen',
    wozu: 'Einen neuen Artikel aufnehmen: Fertigteil, Rohmaterial, Kaufteil und mehr.',
    schritte: ['Die Art wählen; die Tasten 1 bis 9 gehen auch.', 'Die Felder ausfüllen und mit „Weiter“ durch die Schritte gehen.', 'Meldet die Seite einen ähnlichen Artikel, erst dort nachsehen.', '„Gleich anlegen“ geht, sobald das Nötigste da ist. Die Nummer vergibt das System.'],
    tasten: [['1 bis 9', 'Art wählen'], ['Strg+Enter', 'Nächster Schritt'], ['Strg+S', 'Gleich anlegen'], ZUR_LISTE],
    verwandt: ['MM03', 'MM05', 'MM07', 'MW01'],
    suche: ['neuer Artikel', 'Material anlegen', 'Rohmaterial', 'Kaufteil', 'Artikelnummer vergeben'],
  },
  MM02: {
    titel: 'Artikel ändern',
    wozu: 'Angaben eines Artikels pflegen: Bezeichnung, Zeichnung, Einheiten und Index.',
    schritte: ['Den Artikel suchen und öffnen.', 'Felder ändern und sichern.', 'Bei neuer Zeichnung „Neuer Index“, danach den Index „Freigeben“.', 'Was nicht mehr gebraucht wird, „Archivieren“ statt löschen.'],
    tasten: [SICHERN, ZUR_LISTE],
    verwandt: ['MM03', 'MM01', 'MSC2', 'KA01'],
    suche: ['Artikel bearbeiten', 'neuer Zeichnungsindex', 'Zeichnung geändert', 'Artikel sperren'],
  },
  MM03: {
    titel: 'Artikel',
    wozu: 'Artikel nachschlagen: Bezeichnung, Maße, Werkstoff und Zeichnung.',
    schritte: ['Nach Nummer, Bezeichnung oder Maß suchen, z. B. „rund 40 c45“. Bei „pe 1000 schwarz 20“ stehen die 20 mm dicken Platten oben.', 'Den Artikel öffnen.', 'Der „Proberechner“ rechnet Stück, Meter und Kilogramm um.'],
    tasten: [ZUR_LISTE, BLAETTERN],
    verwandt: ['MM02', 'MM01', 'VK33', 'MSC3'],
    suche: ['Artikel suchen', 'Materialnummer', 'Gewicht berechnen', 'Kilo in Meter', 'Zeichnung ansehen'],
  },
  MM05: {
    titel: 'Vorartikel',
    wozu: 'Teile aus Anfragen, die noch keine fertigen Artikel sind. Kommt der Auftrag, werden sie hier freigegeben.',
    schritte: ['Das Teil in der Liste anklicken; die Seite führt durch die fehlenden Angaben.', 'Am Ende „Artikel freigeben“.', 'Fehlt nur der Zeichnungsindex, „Index nachreichen“.', 'Was nie bestellt wurde, „Archivieren“.'],
    tasten: [['Einfg', 'Vorartikel erfassen'], ['Strg+S', 'Anlegen oder berichtigen'], ['Esc', 'Schließen']],
    verwandt: ['MM01', 'MM07', 'KA22', 'SBWP'],
    suche: ['Teil freigeben', 'Artikel freigeben', 'Auftrag kommt', 'Teil aus Anfrage'],
  },
  MM07: {
    titel: 'Mögliche Dubletten',
    wozu: 'Artikel, die vermutlich doppelt angelegt sind. Entschieden wird immer von Hand.',
    schritte: ['Beide Artikel eines Paars vergleichen.', 'Sind sie gleich, den Knopf mit der Nummer drücken, die gelten soll.', 'Sind sie verschieden, „Kein Duplikat“.', 'Unter „Ansicht“ stehen auch die bereits entschiedenen.'],
    verwandt: ['MM03', 'MM05', 'MM01'],
    suche: ['doppelter Artikel', 'Artikel zweimal', 'Artikel ersetzen', 'aufräumen'],
  },
  MW01: {
    titel: 'Werkstoff anlegen',
    wozu: 'Einen neuen Werkstoff mit Dichte und Zerspanungsgruppe aufnehmen.',
    schritte: ['Nummer und Kurzname eintragen, z. B. 1.4301 und X5CrNi18-10.', 'Dichte und Zerspanungsgruppe eintragen; daraus folgen Gewicht und Schnittwerte.', 'Sichern und danach den Materialpreis pflegen.'],
    tasten: [SICHERN, ZUR_LISTE],
    verwandt: ['MW02', 'VK16', 'KA11'],
    suche: ['neuer Werkstoff', 'neue Stahlsorte', 'Legierung', 'Kunststoff anlegen'],
  },
  MW02: {
    titel: 'Werkstoffe',
    wozu: 'Werkstoffe nachschlagen und pflegen: Dichte, Gruppe und Namen.',
    schritte: ['Nach Nummer oder Name suchen, z. B. „c45“.', 'Den Werkstoff öffnen, ändern und sichern.', '„Sperren“, wenn er nicht mehr verwendet werden soll.'],
    tasten: [SICHERN, ZUR_LISTE],
    verwandt: ['MW01', 'VK16', 'MM03'],
    suche: ['Dichte', 'Stahl', 'Aluminium', 'Kunststoff', 'Werkstoffnummer'],
  },
  MSC1: {
    titel: 'Charge anlegen',
    wozu: 'Eine Lieferung oder ein Fertigungslos festhalten, damit sich Material zurückverfolgen lässt.',
    schritte: ['Artikel, Menge und Lieferant eintragen.', 'Entstand sie aus anderem Material, „Eltern-Charge hinzufügen“.', 'Sichern.', 'Das Werkszeugnis unter „Zeugnisse“ ablegen.'],
    tasten: [SICHERN, ZUR_LISTE],
    verwandt: ['MSC2', 'MSC3', 'MB56'],
    suche: ['Wareneingang Charge', 'Schmelze', 'neue Lieferung', 'Los anlegen'],
  },
  MSC2: {
    titel: 'Chargen ändern',
    wozu: 'Angaben, Zeugnisse und Regeneratanteil einer Charge pflegen oder sie sperren.',
    schritte: ['Die Charge suchen und öffnen.', 'Angaben ändern und sichern.', '„Zeugnis hinzufügen“ legt das Prüfzeugnis dazu.', '„Folgecharge anlegen“, wenn daraus etwas Neues entsteht.'],
    tasten: [SICHERN, ZUR_LISTE],
    verwandt: ['MSC3', 'MSC1', 'MB56'],
    suche: ['Zeugnis ablegen', 'Charge sperren', 'Werkszeugnis', 'Regeneratanteil'],
  },
  MSC3: {
    titel: 'Chargen anzeigen',
    wozu: 'Chargen und ihre Zeugnisse nachschlagen.',
    schritte: ['Nach Charge, Artikel oder Werkstoff suchen.', 'Die Charge öffnen; Zeugnisse stehen unten.', '„Verwendungsnachweis“ zeigt, woher sie kommt und wohin sie ging.'],
    tasten: [ZUR_LISTE, BLAETTERN],
    verwandt: ['MSC2', 'MB56', 'MM03'],
    suche: ['Zeugnis suchen', 'Abnahmeprüfzeugnis', 'Schmelzennummer', 'Charge finden'],
  },
  MB56: {
    titel: 'Verwendungsnachweis',
    wozu: 'Material zurückverfolgen: Woraus ist eine Charge entstanden und wohin ging sie?',
    schritte: ['Die Charge eintragen und „Verfolgen“.', '„Rückwärts: woraus?“ zeigt die Herkunft, „Vorwärts: wohin?“ die Verwendung.', 'Eine Charge im Baum anklicken, um sie zu öffnen.'],
    verwandt: ['MSC3', 'MSC2'],
    suche: ['Rückverfolgung', 'Reklamation', 'wo ist das Material verbaut', 'woher kommt das Material'],
  },
  CUNI: {
    titel: 'Mengeneinheiten',
    wozu: 'Einheiten wie Stück, Meter und Kilogramm. Eigene wie Platte oder Sack legen Sie hier an.',
    schritte: ['Unter „Feste Einheiten“ nachsehen, ob es die Einheit schon gibt.', 'Sonst unter „Zähleinheit anlegen“ Kennung und Bezeichnung eintragen.', '„Anlegen“. Danach steht sie am Artikel zur Auswahl.'],
    verwandt: ['MM02', 'MM03'],
    suche: ['Einheit', 'Platte', 'Sack', 'Karton', 'Umrechnung'],
  },
  // ---------- Ressourcen ----------
  CR01: {
    titel: 'Arbeitsplätze',
    wozu: 'Maschinen und Handarbeitsplätze mit Stundensatz und verfügbarer Zeit.',
    schritte: ['Nach Nummer, Bezeichnung oder Gruppe suchen.', 'Den Arbeitsplatz öffnen, um Sätze und Kapazität zu sehen.', '„Arbeitsplatz anlegen“ für eine neue Maschine; ein ähnlicher taugt als Vorlage.'],
    verwandt: ['CR02', 'CM01', 'OP4A', 'SCAL'],
    suche: ['Maschine', 'neue Maschine', 'Stundensatz', 'Maschinenliste'],
  },
  CR02: {
    titel: 'Arbeitsplatz ändern',
    wozu: 'Stundensätze, Schichten, Maschinendaten und Energiebedarf eines Arbeitsplatzes pflegen.',
    schritte: ['Die Nummer eintragen und „Weiter“, oder „Liste anzeigen“.', 'Die Karte mit den gesuchten Angaben ändern.', 'Sichern. Neue Kalkulationen rechnen mit dem neuen Satz.', '„Sperren“, wenn die Maschine wegfällt.'],
    tasten: [SICHERN, ZUR_LISTE],
    verwandt: ['CR01', 'OP4A', 'OP4E', 'OP4P', 'CM01'],
    suche: ['Stundensatz ändern', 'Maschinenstundensatz', 'Maschine sperren', 'Lohnsatz', 'Säge', 'Klemmrand', 'Spanner', 'Schnittlänge', 'Presse'],
  },
  SCAL: {
    titel: 'Betriebskalender',
    wozu: 'Feiertage und Betriebsurlaub. An diesen Tagen wird nicht gearbeitet und keine Frist gezählt.',
    schritte: ['Mit den Pfeilen das Jahr wählen und das Bundesland prüfen.', 'Unter „Zeitraum eintragen“ Beginn, Ende und Bezeichnung angeben.', '„Eintragen“. Die Kapazität ändert sich sofort.'],
    verwandt: ['OP4A', 'CM01', 'CR01'],
    suche: ['Feiertag', 'Urlaub', 'Betriebsferien', 'Brückentag'],
  },
  OP4A: {
    titel: 'Gruppen und Schichtmodelle',
    wozu: 'Festlegen, wann gearbeitet wird und zu welcher Gruppe Maschinen gehören.',
    schritte: ['Ein Schichtmodell mit „Bearbeiten“ öffnen oder „Schichtmodell anlegen“.', 'Arbeitszeiten und Wochentage eintragen, dann „Sichern“.', 'Am Arbeitsplatz das Modell auswählen.'],
    verwandt: ['CR02', 'SCAL', 'CM01'],
    suche: ['Schicht', 'Arbeitszeit', 'Frühschicht', 'Zweischicht', 'Maschinengruppe'],
  },
  CM01: {
    titel: 'Kapazitätsübersicht',
    wozu: 'Wie viele Stunden je Gruppe und Woche zur Verfügung stehen.',
    schritte: ['Mit „Frühere Wochen“ und „Spätere Wochen“ blättern.', 'Eine Gruppe aufklappen, um die einzelnen Arbeitsplätze zu sehen.', 'Einen Arbeitsplatz anklicken, um Schicht und Zeiten zu ändern.'],
    verwandt: ['CR01', 'SCAL', 'OP4A'],
    suche: ['Auslastung', 'freie Stunden', 'Kapazität', 'wie viel Zeit haben wir'],
  },
  OP4E: {
    titel: 'Energiepreise',
    wozu: 'Preise für Strom, Gas und andere Energie. Sie gehen in den Stundensatz der Maschinen ein.',
    schritte: ['Energieart, Preis und Beginn der Gültigkeit eintragen.', '„Sichern“.', 'Am Arbeitsplatz (CR02) steht, was die Maschine verbraucht.'],
    verwandt: ['CR02', 'CR01'],
    suche: ['Strompreis', 'Gaspreis', 'Energiekosten', 'Kilowattstunde'],
  },
  OP4P: {
    titel: 'Presszeiten',
    wozu: 'Nachsehen, welche Presse eine Platte pressen kann, und feste Zeiten je Werkstoff und Dicke pflegen.',
    schritte: ['Oben Werkstoff, Fertigdicke und Format eintragen, dann „Pressen prüfen“. Bei jeder ungeeigneten Presse steht der Grund.', 'Unten die Zeiten je Bereich der Rohdicke eintragen und sichern. Bereiche dürfen sich nicht überschneiden.', 'Fehlt für eine Dicke eine Zeit, nennt die Seite die Lücke.'],
    verwandt: ['CR02', 'CF01', 'KA31', 'OMB2'],
    suche: ['Presse', 'Zykluszeit', 'Heizen', 'Kühlen', 'Rohdicke', 'Etagen', 'pressen'],
  },
  CF01: {
    titel: 'Betriebsmittel anlegen',
    wozu: 'Ein Werkzeug, eine Form, eine Vorrichtung oder ein Prüfmittel aufnehmen.',
    schritte: ['Bezeichnung und Art eintragen.', 'Unter „Eigentum“ festhalten, ob es dem Kunden gehört.', 'Unter „Ort und Fristen“ den Lagerort und die nächste Prüfung eintragen.', 'Sichern. Vor der Prüfung entsteht von selbst eine Aufgabe.'],
    tasten: [SICHERN, ZUR_LISTE],
    verwandt: ['CF02', 'CF03'],
    suche: ['neues Werkzeug', 'neue Form', 'Vorrichtung', 'Messschieber', 'Prüfmittel aufnehmen'],
  },
  CF02: {
    titel: 'Betriebsmittel ändern',
    wozu: 'Ort, Zustand und Prüffrist von Werkzeugen, Formen und Prüfmitteln pflegen.',
    schritte: ['Das Betriebsmittel suchen und öffnen.', 'Nach einer Prüfung die nächste Fälligkeit eintragen.', 'Sichern. Die Aufgabe dazu erledigt sich damit.'],
    tasten: [SICHERN, ZUR_LISTE],
    verwandt: ['CF03', 'CF01', 'SBWP'],
    suche: ['Prüfung eintragen', 'Kalibrierung', 'Werkzeug verlagert', 'Prüffrist', 'Pressform', 'Pressformat', 'Besäumrand'],
  },
  CF03: {
    titel: 'Betriebsmittel anzeigen',
    wozu: 'Nachsehen, wo ein Werkzeug liegt, wem es gehört und wann es geprüft werden muss.',
    schritte: ['Nach Nummer, Bezeichnung, Kunde oder Arbeitsplatz suchen.', 'In der Spalte „Prüfung / Wartung“ steht die nächste Frist.', 'Das Betriebsmittel öffnen: Lagerort, Eigentum und Fristen stehen dort.'],
    tasten: [ZUR_LISTE, BLAETTERN],
    verwandt: ['CF02', 'CF01'],
    suche: ['wo ist das Werkzeug', 'Form suchen', 'Kundenwerkzeug', 'Prüfmittel fällig'],
  },
  // ---------- Aufgaben, System ----------
  SBWP: {
    titel: 'Meine Aufgaben',
    wozu: 'Was Sie und Ihre Rollen zu tun haben, das Dringendste zuerst. Die meisten Aufgaben erledigen sich, sobald die Arbeit getan ist.',
    schritte: ['Mit „Fällig“ auf Überfälliges oder diese Woche eingrenzen.', 'Das Objekt in der Zeile anklicken und dort die Arbeit tun.', '„Bearbeiten“, um die Aufgabe anzunehmen, weiterzugeben oder zurückzustellen.', 'Unter „Zuständig“ sehen Sie auch, was Ihre Kollegen übernommen haben.'],
    tasten: [BLAETTERN],
    verwandt: ['KA22', 'MM05', 'SM36'],
    suche: ['was ist zu tun', 'To-do', 'überfällig', 'Erinnerung', 'Aufgabe weitergeben', 'Vertretung'],
  },
  SM36: {
    titel: 'Automatiken',
    wozu: 'Was das System von selbst tut, z. B. an Fristen erinnern. Nach außen schickt es nie etwas ohne Sie.',
    schritte: ['In der Liste nachlesen, was jede Automatik tut.', '„Ausschalten“ oder „Einschalten“ nach Bedarf.', 'Darunter festlegen, wer Aufgaben bekommt, wie lange Zeit ist und wer danach dran ist.', 'Sichern.'],
    tasten: [SICHERN],
    verwandt: ['SBWP', 'PFCG', 'SCAL'],
    suche: ['Erinnerung einstellen', 'Frist einstellen', 'Eskalation', 'automatische Aufgaben'],
  },
  OVT1: {
    titel: 'Briefkopf und Textbausteine',
    wozu: 'Logo, Briefkopf und die Standardtexte auf Angeboten und anderen Belegen.',
    schritte: ['Logo wählen und den Briefkopf ausfüllen, dann „Briefkopf sichern“.', 'Unter „Textbausteine“ einen Text ändern oder hinzufügen.', 'Am „Muster-Beleg“ sofort ansehen, wie es gedruckt aussieht.'],
    tasten: [['Strg+S', 'Briefkopf sichern']],
    verwandt: ['OX02', 'VA22', 'OBB8'],
    suche: ['Logo', 'Briefpapier', 'Text im Angebot', 'Fußzeile', 'Einleitungstext'],
  },
  OX02: {
    titel: 'Firmendaten',
    wozu: 'Pflichtangaben und Bankverbindungen Ihrer Firma, wie sie auf jedem Beleg stehen.',
    schritte: ['„Angaben zur Firma“ ausfüllen.', '„Bankverbindung hinzufügen“.', 'Die „Prüfliste“ nennt, was noch fehlt; „Zum Feld“ springt hin.', 'Sichern und „Muster ansehen“.'],
    tasten: [SICHERN],
    verwandt: ['OVT1', 'OBB8'],
    suche: ['IBAN', 'Bankverbindung', 'Steuernummer', 'Geschäftsführung', 'eigene Adresse'],
  },
  SU01: {
    titel: 'Benutzer',
    wozu: 'Wer sich anmelden darf und mit welchen Rollen.',
    schritte: ['„Benutzer anlegen“ oder einen Benutzer öffnen.', 'Name, Anmeldename und Startpasswort eintragen.', 'Je Mandant die Rollen ankreuzen; sie bestimmen, was jemand sieht.', 'Sichern. Nach zu vielen Fehlversuchen hilft „Entsperren“.'],
    verwandt: ['PFCG', 'SU3', 'SCC4'],
    suche: ['neuer Mitarbeiter', 'Passwort vergessen', 'Benutzer gesperrt', 'Zugang einrichten', 'Berechtigung geben'],
  },
  SU3: {
    titel: 'Eigenes Profil',
    wozu: 'Ihr eigenes Passwort ändern.',
    schritte: ['Das bisherige Passwort eintragen.', 'Das neue Passwort zweimal eintragen.', '„Passwort ändern“.'],
    verwandt: ['SU01', 'EX'],
    suche: ['Passwort ändern', 'mein Konto', 'Kennwort'],
  },
  PFCG: {
    titel: 'Rollen',
    wozu: 'Berechtigungen zu Rollen bündeln, z. B. Vertrieb oder Kalkulator, und Benutzern zuordnen.',
    schritte: ['Eine ähnliche Rolle öffnen und „Kopieren“ oder „Rolle anlegen“.', 'Die Berechtigungen ankreuzen, die gebraucht werden.', 'Sichern.', 'Die Rolle unter „Benutzer“ (SU01) zuordnen.'],
    verwandt: ['SU01', 'SM36'],
    suche: ['Rechte vergeben', 'keine Berechtigung', 'wer darf was', 'Zugriff'],
  },
  SCC4: {
    titel: 'Mandanten',
    wozu: 'Getrennte Datenbestände verwalten, z. B. eine Firma und einen Demo-Bestand zum Üben.',
    schritte: ['Unter „Mandant anlegen“ Nummer und Namen eintragen.', 'Danach Benutzern den Mandanten zuordnen (SU01).', '„Umbenennen“ oder „Sperren“ stehen an der Zeile.', 'Im Demo-Mandanten: „Testdaten ergänzen“ legt übliche Lagerplatten oder Beispielpressen mit Pressformen und Zeiten an.'],
    verwandt: ['SU01', 'OX02'],
    suche: ['zweite Firma', 'Demo', 'Testdaten', 'Firma anlegen', 'Testartikel'],
  },
  SNRO: {
    titel: 'Nummernkreise',
    wozu: 'Aus welchem Bereich Artikel, Angebote und andere Belege ihre Nummern bekommen.',
    schritte: ['Den Nummernkreis suchen; die Spalten zeigen Bereich und freie Nummern.', '„Ändern“ und „Von“, „Bis“ und „Warnung ab“ eintragen.', 'Sichern. Schon vergebene Nummern bleiben.'],
    tasten: [SICHERN],
    verwandt: ['MM01', 'SCC4'],
    suche: ['Nummern gehen aus', 'Artikelnummer', 'Angebotsnummer', 'nächste Nummer'],
  },
  SM01: {
    titel: 'Module',
    wozu: 'Welche Bereiche installiert sind und welche Version läuft.',
    schritte: ['Die Version steht oben neben „Module“.', 'Die Liste zeigt installierte und geplante Module.', 'Bei einer Rückfrage an die Betreuung die Version mitschicken.'],
    verwandt: ['SPAM'],
    suche: ['welche Version', 'Programmversion', 'was ist installiert'],
  },
  SPAM: {
    titel: 'Update',
    wozu: 'Neue Versionen prüfen und einspielen.',
    schritte: ['„Jetzt prüfen“ fragt nach neuen Versionen.', 'Die Änderungen lesen und „einspielen …“ wählen.', 'Vorlauf wählen: So lange haben angemeldete Benutzer Zeit zu sichern.', '„Update starten“. Das Protokoll zeigt den Verlauf.'],
    verwandt: ['SM01'],
    suche: ['neue Version', 'aktualisieren', 'Programm erneuern'],
  },
  EX: {
    titel: 'Abmelden',
    wozu: 'Die Arbeit beenden und sich abmelden.',
    schritte: ['Offene Eingaben sichern.', 'EX in das Feld im Kopf eintippen oder im Menü mit Ihrem Namen „Abmelden“ wählen.', 'An gemeinsam genutzten Rechnern immer abmelden.'],
    verwandt: ['SU3'],
    suche: ['ausloggen', 'beenden', 'Feierabend', 'Benutzer wechseln'],
  },
}

export interface Hilfetreffer { code: string; hilfe: Hilfe }

/** Füllwörter einer Frage; ohne sie findet „Wie schreibe ich ein Angebot“ dasselbe wie „Angebot“. */
const FUELLWOERTER = /(?<![\p{L}\p{N}])(?:wie|wo|was|ich|wir|man|kann|ein|eine|einen|einem|einer|der|die|das|den|dem|für|zu|zum|zur|im|in|an|am|auf|mit|und|von)(?![\p{L}\p{N}])/giu

/**
 * Transaktionen zur Eingabe, die besten zuerst: die ganze Wendung steht so im Alltagswort, jedes Wort beginnt eines, es kommt irgendwo
 * darin vor („tun“ in „Fremdleistung“), nur die Beschreibung nennt es.
 */
export function sucheHilfe(eingabe: string, codes: readonly string[]): Hilfetreffer[] {
  const alle = codes.flatMap((code) => { const hilfe = HILFE[code]; return hilfe ? [{ code, hilfe }] : [] })
  if (!eingabe.trim()) return alle
  const kern = eingabe.replace(FUELLWOERTER, ' ').replace(/[?!.]+/g, ' ').trim() || eingabe
  const woerter = suchwoerter(kern)
  const wendung = normalisiere(eingabe)
  const trifft = sucher(kern)
  const rang = ({ code, hilfe }: Hilfetreffer): number => {
    const felder = [code, hilfe.titel, ...hilfe.suche]
    if (felder.some((f) => normalisiere(f).startsWith(wendung))) return 0
    const teile = felder.flatMap(suchwoerter)
    if (woerter.every((w) => teile.some((t) => t.startsWith(w)))) return 1
    return trifft(...felder) ? 2 : trifft(...felder, hilfe.wozu) ? 3 : 4
  }
  return alle.map((t) => ({ t, r: rang(t) })).filter((x) => x.r < 4).sort((a, b) => a.r - b.r).map((x) => x.t)
}

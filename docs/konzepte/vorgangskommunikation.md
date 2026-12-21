# Konzept Vorgangskommunikation (Anliegen, Rückmeldungen, Benachrichtigungen)

Stand 21.12.2026 · Status: Entwurf zur Abstimmung · Bezug: BACKLOG (Auftrag, DMS, Plantafel, Werker-Terminal,
Statusmonitor), [Benutzerverwaltung](benutzerverwaltung.md) (Rollen, Rechte, Änderungsprotokoll),
[Kern-Datenmodell](kern-datenmodell.md) (Kern bleibt technisch, Fachmodule mit `*.Contracts`).

## 1 Ziel und Leitgedanke

Alles, was heute per Zuruf, Telefon, Zettel an der Laufkarte oder E-Mail zwischen Vertrieb, Kalkulation, AV,
Meister, Werker, Einkauf, Lager und Qualität läuft, wird zu einem **Vorgang** mit Bezug zum Geschäftsobjekt
(Anfrage, Angebot, Auftrag, Position, Arbeitsgang, Artikel/Index, Charge, Lieferant). Ein Vorgang hat einen
Empfänger, eine Frist und einen Status, und der Absender bekommt die Antwort **automatisch zurück**. Es gibt einen
gemeinsamen Dienst für alle Module, keine eigene Nachrichtenlogik je Modul.

Was die Recherche dazu zeigt:

- Papierlos heißt vor allem: Auftrag und Rückmeldung laufen digital zwischen ERP und Arbeitsplatz statt über einen
  gedruckten Laufzettel, und zwar in beide Richtungen ([symestic](https://www.symestic.com/de-de/was-ist/paperless-manufacturing),
  [mrpeasy](https://www.mrpeasy.com/blog/de/papierlose-produktion/), [computer-automation](https://www.computer-automation.de/produktionssoftware/die-verbindung-von-sap-und-mes-welt.htm)).
- Änderungsmanagement in großen ERP-Systemen: Die Änderungsanfrage sucht alle offenen Kundenaufträge,
  Bestellungen, Fertigungsaufträge und Bestände, die betroffen sind. Von dort aus kann man sperren, die
  Verantwortlichen benachrichtigen und als „erledigt“ markieren ([Microsoft Learn](https://learn.microsoft.com/en-us/dynamics365/supply-chain/engineering-change-management/engineering-change-management)).
  Das ist das Muster für die gewünschte **Indexänderung mit Prüfung offener Aufträge**.
- Störungen nach dem Andon-Prinzip: Jede Rufart hat einen Verantwortlichen und eine Zeitgrenze. Danach eskaliert
  ein Timer automatisch, und jede Stufe muss entscheiden, nicht nur benachrichtigt werden. Zu jedem Ruf werden
  Zeitstempel und Ursache festgehalten ([m365.fm](https://www.m365.fm/de/learn/shop-floor-management/andon/),
  [symestic Andon](https://www.symestic.com/de-de/was-ist/andon)).
- Papierne Schichtbücher verlieren kurze Stillstände. Ein digitales Schichtbuch übernimmt Störgründe direkt aus der
  Erfassung, und die Übergabe bleibt trotzdem ein Gespräch ([symestic Schichtbuch](https://www.symestic.com/de-de/was-ist/schicht%C3%BCbergabe-digitales-schichtbuch),
  [fabrico](https://www.fabrico.io/de/blog/mes-shift-handover-visualizing-losses-work-orders-quality-holds/)).
- Abweichgenehmigung (bereits gefertigt, weicht ab) und Sonderfreigabe (vorab, geplante Abweichung) sind
  verschieden. Beide brauchen eine Bewertung durch Technik, Qualität und Einkauf, eine Entscheidung mit Auflagen und
  Befristung sowie eine Überwachung ([tacto](https://www.tacto.ai/de/einkaufer-lexikon/abweichgenehmigung),
  [tacto Sperrbestand](https://www.tacto.ai/de/einkaufer-lexikon/sperrbestand-management)).
- 8D: Für D1–D4 setzt man intern eine Frist (z. B. wenige Tage bis zur ersten Antwort an den Kunden mit
  Sofortmaßnahme). Die Fristen selbst kommen vom Kunden ([WEKA](https://www.weka.de/qualitaetsmanagement/8d-methode-zur-fehlerbehebung/),
  [TÜV Rheinland](https://akademie.tuv.com/blog/fehlerbehebung-8d-report/)).
- Benachrichtigungen: Nicht jedes Ereignis verdient eine Nachricht ([mrpeasy](https://www.mrpeasy.com:443/blog/manufacturing-inventory-notifications)).
  Bewährt sind Abonnements je Ereignis mit wählbarem Kanal ([Aptean](https://www.aptean.com/en-GB/resources/industry-insights/blog/single-site-erp-software-feature-event-manager-mobile-alerts))
  und eine Eskalation mit Zeitgeber an die nächste Stufe ([Kissflow](https://kissflow.com/workflow/workflow-automation-for-manufacturing/),
  [Epicor](https://epicor.com/en/products/manufacturing-execution-software-mes/advanced-mes/alerts)).
  Fristüberwachung und Vertretung sind auch in SAP My Inbox die heiklen Stellen ([SAP Blog](https://blogs.sap.com/2020/07/31/sap-fiori-my-inbox-suspend-deadline-monitoring-and-outbox/)).
- Die Kundenfrage „Wo ist mein Auftrag?“ beantworten Lohnfertiger zunehmend über ein Portal, das dieselben Daten wie
  die interne Statusübersicht zeigt ([Cetec](https://cetecerp.com/blog/using-cetec-erp-for-proactive-customer-service-in-manufacturing/),
  [The Fabricator](https://www.thefabricator.com/thefabricator/article/shopmanagement/everyone-on-the-same-page-electronically)).

## 2 Fälle entlang der Kette

Phase = Modul, mit dem der Vorgangstyp kommt (Zuschnitt siehe Abschnitt 7). „Auto“ = das System erkennt den
Auslöser selbst und legt den Vorgang an oder schlägt ihn vor.

| Fall | Auslöser / Rolle | Empfänger | Was muss zurück | Auto? | Phase |
|---|---|---|---|---|---|
| Rückfrage zur Zeichnung (Maß, Toleranz, Werkstoff fehlt) | Kalkulation | Vertrieb → Kunde | Antwort, ggf. neue Zeichnung/Index ins DMS | nein | Auftrag (an Anfrage) |
| Technische Klärung / Machbarkeit (Biegeradius, Schweißfolge, Entformbarkeit) | Kalkulation | AV, Meister, Schweißaufsicht | machbar ja/nein/mit Auflage, Aufwandshinweis | nein | Auftrag |
| Fremdleistung anfragen (Pulver, Verzinken, Härten) | Kalkulation | Einkauf | Preis, Lieferzeit | nein | Einkauf |
| Angebot nachfassen | Vertrieb | Vertrieb (Wiedervorlage) | Ergebnis: gewonnen/verloren/Grund | ja (Datum) | Auftrag |
| Angebotsänderung (Menge, Index, Termin) | Kunde → Vertrieb | Kalkulation | neue Version mit Preis | nein | Auftrag |
| Bestellung weicht vom Angebot ab (Preis, Index, Menge, Termin) | Vertrieb bei Erfassung | Vertrieb, Kalkulation | akzeptiert / Rückfrage an Kunden | ja (Vergleich) | Auftrag |
| Auftragsbestätigung mit abweichendem Termin | AV | Vertrieb | Kunde informiert, Termin bestätigt | ja | Auftrag |
| Kundenwunsch / Änderung im laufenden Auftrag | Vertrieb | AV (Meister informiert) | umsetzbar, Mehrkosten, Folgetermin | nein | Auftrag |
| Termin vorziehen | Vertrieb | AV / Planer | zugesagt / Gegenvorschlag mit Datum / abgelehnt | nein | Auftrag |
| Storno / Mengenreduzierung | Vertrieb | AV, Einkauf, Lager | Stand: Material bestellt, Teile gefertigt, Kosten | nein | Auftrag |
| Indexänderung am Artikel (neue Zeichnung) | Vertrieb/Kalkulation | Vertrieb + AV je betroffenem Auftrag | je Auftrag: alter Index bleibt / umstellen / nacharbeiten / verschrotten | ja (offene Aufträge, Bestände, Bestellungen) | DMS/Artikel |
| Bestellung mit älterem Index | Vertrieb bei Erfassung | Vertrieb (Hinweis) | Kunde bestätigt alten Index bewusst | ja | DMS/Artikel |
| Arbeitsplan zur Freigabe | AV | Meister / Schweißaufsicht | freigegeben / Korrektur | nein | Plantafel/AV |
| Material nicht verfügbar | System (Bedarf) | Einkauf, AV | Liefertermin, Ersatzwerkstoff (Kunde fragen?) | ja | Einkauf |
| Fremdbearbeitung anstoßen | AV (Arbeitsgang extern) | Einkauf, Versand | Bestellung, Lieferschein, Rücklauftermin | ja (Arbeitsgang) | Einkauf |
| Werkzeug-/Vorrichtungsbedarf (Biegewerkzeug, Form, Schweißvorrichtung) | AV | Werkzeugbau/Einkauf | verfügbar ab | nein | Plantafel/AV |
| Rückmeldung Menge/Zeit, Arbeitsgang fertig | Werker | AV, Statusmonitor | – (Information) | ja | Terminal |
| Terminabweichung (Arbeitsgang/Auftrag rutscht über Wunschtermin) | System aus Rückmeldung/Planung | Vertrieb (Planer informiert) | Kunde informiert, neuer Termin bestätigt | ja | Plantafel |
| Verzögerung durch Fertigung gemeldet | Meister/Planer | Vertrieb | Kunde informiert | nein | Auftrag |
| Ausschuss / Nacharbeit | Werker | Meister, AV (Nachfertigung), Qualität | Entscheidung Nacharbeit/Nachfertigen, Restmenge | ja (Menge < Soll) | Terminal |
| Störung / Maschinenausfall | Werker | Meister → Instandhaltung (Eskalation) | Reaktion, voraussichtliche Dauer, Umplanung | teils (Maschinensignal später) | Terminal/MES |
| Materialfehler (Charge, Zeugnis, Maß) | Werker | Meister, Qualität, Einkauf | Sperrung, Lieferantenreklamation | nein | Terminal + QM |
| Rückfrage an AV/Konstruktion (Zeichnung unklar) | Werker | Meister / AV | Antwort, ggf. Zeichnung im DMS | nein | Terminal |
| Schichtübergabe / Schichtnotiz | Werker/Meister | nächste Schicht, Meister | gelesen | teils (Störungen der Schicht) | Terminal |
| Prüfbefund außerhalb Toleranz | Werker / Prüfer | Qualität, Meister | weiter / stoppen / sortieren | ja (Messwert) | QM |
| Erstmusterfreigabe (Erstteil, EMPB) | Werker/Prüfer | Qualität; ggf. Vertrieb → Kunde | freigegeben / Korrektur; Serie gesperrt bis Freigabe | ja (Arbeitsgang-Merkmal) | QM |
| Reklamation / 8D | Kunde → Vertrieb | Qualität (Team) | Sofortmaßnahme, Ursache, Abstellmaßnahme, 8D an Kunden | nein | QM |
| Sperrung (Bestand, Charge, Auftrag) | Qualität | Lager, AV, Vertrieb | Entscheidung, Freigabe/Verschrottung | nein | QM |
| Sonderfreigabe / Abweichgenehmigung | Meister/Qualität | Qualität, ggf. Kunde über Vertrieb | genehmigt mit Auflage/Befristung / abgelehnt | nein | QM |
| Prüfmittel / Schweißerzertifikat fällig | System | Qualität / Schweißaufsicht | kalibriert / verlängert | ja (Datum) | QM |
| Lieferverzug Lieferant | Einkauf / System (Termin überschritten) | AV, ggf. Vertrieb | neuer Termin, Auswirkung auf Auftrag | ja | Einkauf |
| Fremdbearbeitung zurück / Wareneingang mit Befund | Lager | AV, Qualität | Menge ok, Befund, Weitergabe an nächsten Arbeitsgang | ja | Einkauf/Lager |
| Teillieferung nötig/gewünscht | AV oder Kunde | Vertrieb, Versand | Kunde einverstanden, Menge | nein | Versand |
| Verpackungs-/Kennzeichnungsvorgabe unklar | Versand | Vertrieb | Vorgabe | nein | Versand |
| Versandbereit / Abholung | Versand | Vertrieb (→ Kunde Avis) | Abholtermin / Spedition | ja (letzter Arbeitsgang) | Versand |
| Kunde fragt „Wo ist mein Auftrag?“ | Kunde → Vertrieb | – (Selbstauskunft aus Status) | Status, Termin | ja (Statusmonitor, später Portal) | Auftrag/Portal |
| Nachkalkulation Soll/Ist mit Abweichung > Schwelle | System bei Abschluss | Kalkulation, Vertrieb | Ursache, Kalkulationswert anpassen | ja | Auftrag/Kalkulation |
| Auftragsabschluss / Lessons learned | AV/Kalkulation | Kalkulation, AV | Erkenntnis am Artikel (nächstes Angebot) | nein | Auftrag |

Die Nachkalkulation vergleicht sinnvoll nur endgelieferte Aufträge
([Haufe](https://haufe.de/finance/haufe-finance-office-premium/nachkalkulation_idesk_PI20354_HI571600.html),
[WEKA](https://www.weka.ch/themen/finanzen-controlling/controlling/kennzahlen-und-kennzahlensysteme/article/soll-ist-vergleich-abweichungen-erkennen-und-analysieren/)).

## 3 Einheitliches Modell „Vorgang“

**Vorgangstyp** (deklariert vom besitzenden Modul im Manifest, wie die Berechtigungen): Kennung
(`auftrag.termin_vorziehen`), Bezeichnung, **Art** (`Aufgabe` = Entscheidung/Antwort nötig, `Information` =
nur zur Kenntnis), erlaubte Bezugsobjektarten, Standard-Empfängerrolle, Standardfrist (Arbeitsstunden),
Entscheidungsoptionen (z. B. `zugesagt | gegenvorschlag(datum) | abgelehnt`), Pflichtfelder, Eskalationsregel,
Berechtigungsschlüssel für Anlegen und Entscheiden, Sichtbarkeit (intern / kundenrelevant für das spätere Portal).

**Vorgang** (Schema `vorgang`):

| Feld | Inhalt |
|---|---|
| `nummer`, `typ`, `art`, `titel`, `text` | VG-2026-000123; Typ aus Katalog |
| `bezug` (Haupt) + `weitere_bezuege` | `{modul, objektart, schluessel, anzeige}`, z. B. Auftrag 4711 / Pos. 2 / AG 30; Artikel + Index |
| `quelle` | `manuell` (Benutzer) oder `automatisch` (Regel-Kennung + `dedup_schluessel`, damit eine Terminabweichung nicht 50 Vorgänge erzeugt) |
| `absender` | Benutzer oder „System (Regel)“; bei Werker der angemeldete Werker + Terminal |
| `empfaenger_rolle`, `zustaendig` (Person, optional), `beteiligte` | Rolle ist Pflicht, Person übernimmt („Ich kümmere mich“) |
| `frist`, `prioritaet` | fällig am; niedrig / normal / hoch / **Stopp** (Fertigung steht) |
| `status` | `offen → in_bearbeitung → wartet (auf Kunde/Lieferant/intern) → entschieden → erledigt`; `verworfen` |
| `entscheidung` | Option, Werte (z. B. neues Datum), Begründung, Entscheider, Zeit |
| `eskalationsstufe` | 0..n, mit Zeitpunkt |
| `anhaenge` | Verweise auf DMS-Dokumente **mit Version/Index**, keine Dateikopien |
| `verlauf` | Nachrichten und Statuswechsel, nur anhängend (nicht editierbar), mit Lesestatus je Empfänger |

**Folgeaktion:** Der Vorgangsdienst ändert nie selbst den Auftrag. Bei `entschieden` veröffentlicht er
`VorgangEntschieden`. Das besitzende Modul reagiert darauf, übernimmt z. B. den zugesagten Termin, protokolliert ihn
in seinem `aenderung` und schließt den Vorgang. Die Fachlogik bleibt dort, wo die Daten liegen.

## 4 Rückmeldewege

| Muster | Nutzen | Empfehlung |
|---|---|---|
| Posteingang je Rolle/Person (Arbeitsvorrat) | eine Liste „was muss ich tun“, filterbar nach Frist, Typ, Bezug | **Kern.** Einzige Quelle; alles andere sind Sichten darauf |
| Abschnitt „Vorgänge“ am Objekt | Vertrieb sieht am Auftrag alle offenen Anliegen samt Antworten | **Kern**, neben „Änderungen“ |
| Benachrichtigung in der App (Glocke, Zähler) | sofort sichtbar, ohne Mail-Flut | **Kern**, nur für Aufgaben an mich, Antworten auf meine Vorgänge, Eskalationen, Abos |
| Antwort an Absender | Statuswechsel nach `entschieden`/`wartet` landet automatisch beim Absender | **Kern** (heute die größte Lücke bei Zuruf) |
| Abonnement („mich interessiert Auftrag X / Kunde Y“) | Außendienst, Projektleiter | Phase Auftrag; Abo auf Objekt oder Typ, Kanal wählbar |
| Statusampel / Monitor | AV und Meister sehen offene Vorgänge, Stopps, überfällige Fristen je Arbeitsplatz | mit Statusmonitor; liest Vorgänge über den Vertrag |
| Automatische Ereignisse | Terminabweichung, Ausschuss, Lieferverzug, Fristen erkennt das System | Regel im **besitzenden** Modul, legt den Vorgang über den Vertrag an |
| Eskalation bei Fristablauf | Timer → Stufe 1 Vertretung/Rollenleitung, Stufe 2 Leitung; Stopp-Vorgänge in Minuten statt Tagen | Kern mit einfacher Regel je Typ; Schichtkalender später |
| E-Mail | Außendienst unterwegs, Leitung | optional je Benutzer, nur Kurzfassung + Link, täglicher Sammelbericht statt Einzelmails |
| Push auf Tablet | Meister im Hallenrundgang | später (Web-Push/PWA); am Kiosk-Terminal stattdessen Anzeige beim Anmelden |
| Tages-/Schichtbericht | Übergabe, Leitung | generiert aus Vorgängen und Rückmeldungen der Schicht |
| Kundenportal | Status, Termine, Freigaben, 8D-Antwort | später; zeigt nur Typen mit Sichtbarkeit „kundenrelevant“ |

**Empfehlung:** Ein Posteingang und ein Abschnitt „Vorgänge“ am Objekt als Grundlage, dazu Benachrichtigungen in
der App für Aufgaben, Antworten und Eskalationen. Alles Weitere (Monitor, Abos, E-Mail, Push, Portal) sind Kanäle
oder Sichten auf **dieselben** Vorgänge. Informationen ohne Handlungsbedarf erzeugen keine Glocke, sie stehen nur im
Verlauf und auf dem Monitor.

## 5 Einbindung in den modularen Monolithen

- **Eigenes Fachmodul `vorgang`** (Schema `vorgang`, `TwErp.Vorgang` + `TwErp.Vorgang.Contracts`), nicht im Kern,
  denn der Kern bleibt technisch (Kern-Datenmodell, Abschnitt 1). Im Kernel stehen nur der Werttyp `Objektbezug` und
  die Outbox-Infrastruktur in `ModulDbContext`, analog zu `<schema>.aenderung`.
- **Verträge** (`TwErp.Vorgang.Contracts`): `IVorgaenge.Anlegen(typ, bezug, empfaenger, frist, text, anhaenge,
  dedup)`, `Antworten`, `Entscheiden`, `Offene(bezug)`. Ereignisse `VorgangAngelegt`, `VorgangEntschieden`,
  `VorgangErledigt`, `FristUeberschritten`. Je Modul `IObjektbezugAufloeser`: Anzeigetext, Link und die Frage „darf
  Benutzer X dieses Objekt sehen?“.
- **Ereignisse zwischen Modulen** als versionierte Integrationsereignisse in einer Outbox je Schema, geschrieben in
  derselben Transaktion wie die Fachänderung. Ein Hintergrunddienst stellt sie zu, Empfänger arbeiten idempotent
  ([Milan Jovanović](https://milanjovanovic.tech/blog/event-driven-communication-modules),
  [ABP](https://abp.io/community/posts/using-outboxinbox-pattern-for-reliable-event-handling-in-a-multimodule-monolithic-application-eurs9own)).
  Das Modul `vorgang` kennt nur die Contracts anderer Module, nie deren Interna.
- **Berechtigungen:** `vorgang.posteingang` (eigene/Rolle), `vorgang.alle.sehen` (Leitung), `vorgang.typen.pflegen`
  (Fristen, Empfängerrolle, Eskalation je Mandant). Anlegen und Entscheiden hängen am Typ: Der Schlüssel des
  besitzenden Moduls zählt, z. B. `auftrag.termin.zusagen`. Einen Vorgang sieht nur, wer Absender, Empfänger,
  Beteiligter oder Abonnent ist **und** das Bezugsobjekt sehen darf. Sensible Felder (Preise, Kosten) laufen durch
  den vorhandenen Feldfilter. Werker sehen am Terminal nur Typen mit `AmTerminal`.
- **Änderungsprotokoll:** Der Vorgangskopf ist `[Protokolliert]` (Status, Frist, Zuständiger, Entscheidung). Der
  Verlauf ist unveränderlich, Korrekturen erscheinen als neuer Eintrag. Die Folgeänderung am Auftrag steht im
  `aenderung` des Auftragsmoduls mit Verweis auf die Vorgangsnummer, so ist nachvollziehbar, warum der Termin
  geändert wurde.

## 6 Abhängigkeiten

| Modul | Abhängigkeit |
|---|---|
| Benutzerverwaltung | Rollen als Empfänger, Rechte je Typ, Vertretung/Abwesenheit (neu, klein), Werker-Anmeldung am Terminal, Protokoll |
| DMS | Anhänge als Dokument + Version/Index; Indexänderung löst die Prüfung offener Aufträge aus (Muster „Business impact“) |
| Auftrag | erste Typen und Folgeaktionen (Termin, Änderung, Storno); Spalte „offene Vorgänge“ in der Auftragsliste |
| Plantafel | automatische Terminabweichung; Marker am Arbeitsgang; „Termin vorziehen“ wird dort entschieden |
| Werker-Terminal | Störung, Rückfrage, Ausschuss, Schichtnotiz mit wenigen Tipps; Hinweise zum Arbeitsgang beim Anmelden |
| Statusmonitor / MES | Ampeln aus Vorgängen (Stopp, überfällig); Maschinensignale später als Ereignisquelle |
| QM, Einkauf, Versand | bringen ihre Typen mit (8D, Sperrung, Sonderfreigabe, Lieferverzug, Versandbereit) |

## 7 Zuschnitt

1. **Mit dem Auftrag (früh):** Modul `vorgang` mit Datenmodell, Typkatalog aus den Manifesten, Posteingang,
   Abschnitt „Vorgänge“ am Objekt, Glocke, Antwort an Absender, Frist mit einstufiger Eskalation, Rechte, Protokoll,
   Outbox. Typen: Rückfrage Zeichnung, Kundenwunsch/Änderung, Termin vorziehen, Verzögerung, Storno, Abweichung
   Bestellung/Angebot, Nachfassen.
2. **Mit DMS/Artikelindex:** Indexänderung mit Liste der betroffenen offenen Aufträge, Bestände und Bestellungen.
   Daraus entsteht je Auftrag ein Vorgang mit Entscheidung, plus ein Hinweis bei Bestellung mit altem Index.
3. **Mit Plantafel/AV:** automatische Terminabweichung, Arbeitsplanfreigabe, Werkzeug-/Vorrichtungsbedarf, Abos.
4. **Mit Werker-Terminal/Statusmonitor:** Störung mit Andon-Eskalation, Rückfrage, Ausschuss/Nacharbeit,
   Schichtnotiz und Schichtbericht, Ampeln für AV und Meister.
5. **Mit QM, Einkauf, Versand:** 8D, Sperrung, Sonder-/Abweichgenehmigung, Erstmuster, Prüfmittel/Zertifikate,
   Lieferverzug, Fremdbearbeitung, Teillieferung, Versandbereit.
6. **Später:** E-Mail-Sammelbericht, Web-Push, Schichtkalender für Fristen, Kundenportal (Typen „kundenrelevant“).

## 8 Entscheidungen des Nutzers (21.12.2026)

1. **Eskalation und Fristen:** Eskalationskette je Rolle einstellbar, Vorgaben Werker → Meister →
   Fertigungsleitung → Geschäftsführung, Vertrieb → Vertriebsleitung → Geschäftsführung,
   AV → AV-Leitung → Geschäftsführung; eine Person darf mehrere Rollen haben. Fristen zählen in
   Arbeitszeit nach Betriebskalender und Schichtmodell; Termine gegenüber dem Kunden in Kalendertagen.
2. **Werkerweg:** Werker melden direkt an die zuständige Rolle je Vorgangstyp (Störung → Instandhaltung,
   Zeichnungsrückfrage → AV, Materialfehler → Lager/Qualität, Ausschuss → Qualität und Meister); der
   Meister bekommt jede Meldung als Information. Je Typ später umstellbar auf „Meister gibt frei“.
3. **Kanäle zum Start:** nur Benachrichtigung in TW-ERP; Kunden-E-Mails früh per Drag & Drop an Vorgang
   oder Auftrag (Ablage im DMS). Automatisches Postfach (Abholen und Zuordnen) später.

## Quellen

[symestic Paperless](https://www.symestic.com/de-de/was-ist/paperless-manufacturing) ·
[mrpeasy papierlose Produktion](https://www.mrpeasy.com/blog/de/papierlose-produktion/) ·
[computer-automation SAP/MES](https://www.computer-automation.de/produktionssoftware/die-verbindung-von-sap-und-mes-welt.htm) ·
[Microsoft Learn Engineering Change Management](https://learn.microsoft.com/en-us/dynamics365/supply-chain/engineering-change-management/engineering-change-management) ·
[m365.fm Andon](https://www.m365.fm/de/learn/shop-floor-management/andon/) ·
[symestic Andon](https://www.symestic.com/de-de/was-ist/andon) ·
[symestic Schichtbuch](https://www.symestic.com/de-de/was-ist/schicht%C3%BCbergabe-digitales-schichtbuch) ·
[fabrico Schichtübergabe](https://www.fabrico.io/de/blog/mes-shift-handover-visualizing-losses-work-orders-quality-holds/) ·
[tacto Abweichgenehmigung](https://www.tacto.ai/de/einkaufer-lexikon/abweichgenehmigung) ·
[tacto Sperrbestand](https://www.tacto.ai/de/einkaufer-lexikon/sperrbestand-management) ·
[WEKA 8D](https://www.weka.de/qualitaetsmanagement/8d-methode-zur-fehlerbehebung/) ·
[TÜV Rheinland 8D](https://akademie.tuv.com/blog/fehlerbehebung-8d-report/) ·
[Infor LN Fremdbearbeitung](https://docs.infor.com/ln/10.7/de-de/lnolh/docs/ln_10.7_crosssubcug__de-de.pdf) ·
[symestic Erstmusterprüfbericht](https://www.symestic.com/de-de/was-ist/erstmusterpr%C3%BCfbericht) ·
[mrpeasy Notifications](https://www.mrpeasy.com:443/blog/manufacturing-inventory-notifications) ·
[Aptean Event Manager](https://www.aptean.com/en-GB/resources/industry-insights/blog/single-site-erp-software-feature-event-manager-mobile-alerts) ·
[Kissflow Workflow](https://kissflow.com/workflow/workflow-automation-for-manufacturing/) ·
[Epicor Alerts](https://epicor.com/en/products/manufacturing-execution-software-mes/advanced-mes/alerts) ·
[SAP My Inbox Fristen](https://blogs.sap.com/2020/07/31/sap-fiori-my-inbox-suspend-deadline-monitoring-and-outbox/) ·
[Cetec Kundenportal](https://cetecerp.com/blog/using-cetec-erp-for-proactive-customer-service-in-manufacturing/) ·
[The Fabricator](https://www.thefabricator.com/thefabricator/article/shopmanagement/everyone-on-the-same-page-electronically) ·
[Haufe Nachkalkulation](https://haufe.de/finance/haufe-finance-office-premium/nachkalkulation_idesk_PI20354_HI571600.html) ·
[WEKA Soll-Ist](https://www.weka.ch/themen/finanzen-controlling/controlling/kennzahlen-und-kennzahlensysteme/article/soll-ist-vergleich-abweichungen-erkennen-und-analysieren/) ·
[Milan Jovanović Modulkommunikation](https://milanjovanovic.tech/blog/event-driven-communication-modules) ·
[ABP Outbox/Inbox](https://abp.io/community/posts/using-outboxinbox-pattern-for-reliable-event-handling-in-a-multimodule-monolithic-application-eurs9own)

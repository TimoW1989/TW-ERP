# Backlog

Was ist jetzt zu tun, was danach, was ist noch offen? Diese Datei beantwortet das ohne Vorwissen. **Die Reihenfolge steht nur hier**;
andere Dokumente verweisen hierher. Erledigtes und ältere Stände stehen in [ERLEDIGT.md](ERLEDIGT.md).

Regeln:
- **Erledigt** ist ein Punkt erst, wenn die Prüfstufen grün sind (`npm run test:all`, `tools-dotnet/freigabe.ps1`) und er committet und
  gepusht ist. Dann wandert er mit Datum nach [ERLEDIGT.md](ERLEDIGT.md), und „Jetzt“ rückt nach.
- **Nutzerwünsche:** Jeder neue Wunsch oder jede Entscheidung des Nutzers kommt sofort in
  das interne Wunschregister (Register mit Status, privates Repo `TW-ERP-intern`); dort wird nichts gestrichen.
- **Selbst nutzen, aus Sicht der Fachanwender:** Jedes Modul hat seine eigenen Nutzer.
  Beim Bauen und nach jedem größeren Punkt TW-ERP im Browser in deren Rolle bedienen
  (realistische Aufgabe, Demomandant 900): Kalkulation → Kalkulator; Fertigungsplanung →
  Arbeitsvorbereiter/Fertigungsleiter; Werker-Terminal → Maschinenbediener mit Handschuhen;
  Vertrieb/CRM → Innendienst und Außendienst; Einkauf → Einkäufer; Lager/Logistik →
  Lagerist und Versand; Qualität → QS/Schweißaufsicht; Faktura → Buchhaltung; Personal →
  Personalsachbearbeitung; System → Administrator. Was hakt oder fehlt, kommt als neuer
  Punkt in diese Liste (Abschnitt „Offene Punkte“, beim passenden Modul).
- **Nach jedem Paket** eine Testrunde in wechselnder Rolle.
- **Fachliche Vorgaben des Nutzers:** Arbeitsplätze legt der Anwender selbst an; daraus
  ergeben sich die Kapazitäten.
- Rückfragen an den Nutzer nur bei wirklich wichtigen Entscheidungen; sonst sinnvolle
  Annahme treffen und hier unter „Annahmen“ notieren.

## Jetzt, Danach, Später

**Stand:** v2027.1.4 ist veröffentlicht (1.1.2027), nichts ist halb fertig. Ein Release pro Woche.

**Jetzt: `lager` Paket 1** ([Konzept](konzepte/lager.md)). Das Konzept liegt als Entwurf vor. Vor dem Bau braucht es die Freigabe des Nutzers und seine Antworten auf die Fragen 2 bis 4 (Abschnitt 16); Frage 1 vor Paket 2, Frage 5 vor Paket 8.

**Danach**, in dieser Reihenfolge:

1. `lager` Paket 2 (Fertigung), direkt nach Paket 1, sonst wird Material doppelt erfasst
2. `lager` Paket 3 (Reservierung und Auftrag)
3. `einkauf`
4. `qualitaet` Stufe 3: Wareneingang, Zeugnis, Versand ([Qualität](konzepte/qualitaet.md))
5. `fertigung` Pakete 3 bis 5 ([Fertigung](konzepte/fertigung.md) 14), damit `werkzeuge` Stufe 3 ([Werkzeuge](konzepte/werkzeuge.md)) und `pruefmittel` Stufe 4 ([Prüfmittel](konzepte/pruefmittel.md)).
   Mit Paket 4 (Sammelgang) kommen, weil sie `lager` und `fertigung` brauchen: Chargen der Pressung und Pressauftrag ([Pressen](konzepte/pressen.md) 8, P3 und P4; P4 braucht auch `technik`),
   Einlagerung mitgefertigter Lagerplatten, Sammelplan, Reste aus dem Bestand und Aufkleber ([Verschnittplan](konzepte/verschnittplan.md) 5, V3 bis V5, und 8)
6. `qualitaet` Stufe 2: Prüfplan und Messwerte
7. `plantafel` für CNC
8. `versand`
9. `faktura`

`lager` Pakete 4 bis 8 kommen nach `einkauf` dazwischen, sobald ihre Voraussetzungen da sind (Paket 4 mit `qualitaet` Stufe 3): [Konzept](konzepte/lager.md), Abschnitt 13.

**Parallel, unabhängig von `lager`** und zwischen zwei Modulpaketen einschiebbar: Detailkalkulation Lasern → Kanten → Schweißen
([Konzept](konzepte/detailkalkulation-technologien.md)). Ebenso klein und unabhängig: Aufmaß in `KA31` je Benutzer merken.

**Später**, ohne feste Reihenfolge: `angebot` Paket 4 mit `partner` Paket 4, `technik` (Stammarbeitsplan), `terminal`, `integration`, `instandhaltung`, `maschinendaten`, die
übrigen Detailkalkulationen und Stufen. Einzelheiten stehen unten beim Modul.

## Offene Punkte

Früher „Aus der Nutzung“ (so heißt der Abschnitt noch in Leitplanke B3). Nach Modul, jeder Punkt für sich verständlich. Kürzel wie `CO11` sind Transaktionen (Seiten). Nennt ein Punkt ein Modul, das es noch nicht gibt, kommt er mit diesem Modul.
Weitere, bewusst zurückgestellte Punkte stehen in den Wellen-Notizen (`docs/welle*.md`) unter „Offene Punkte mit Empfehlung“.

### Vor dem ersten Echtbetrieb fachkundig prüfen lassen

- [ ] **Pflichtangaben auf Belegen:** Prüfliste in `OX02` (§ 35a GmbHG, § 80 AktG, §§ 37a, 125, 177a HGB, § 14 UStG, § 31 UStDV), Wortlaut der Texte in `OVT1` und englische Fachwörter für Platten.
- [ ] **Auftragsbestätigung:** alle Belegtexte; ab Werk sind es gekennzeichnete Beispiele. Dazu Begleittext und rechtliche Wirkung des Blocks „Abweichungen von Ihrer Bestellung“.
- [ ] **Änderung und Storno:** Text der geänderten Auftragsbestätigung und Regel zu den Stornokosten.
- [ ] **Rahmen:** Text der Bestätigung (Laufzeit, Abnahme der Gesamtmenge, Preisbindung).
- [ ] **Aufbewahrung und Datenschutz:** Fristen für Belege und ob die Ablage dafür genügt; Fristen und Rechtsgrundlage für personenbezogene Partnerdaten. Anonymisieren erreicht keine Sicherungen, abgelegten
  Dokumente und Protokolle anderer Module.
- [ ] **Richtwerte Zerspanung:** Schnittwerte, Fräserklassen und Nebenzeiten sind an keinem echten Teil geprüft. Vor Angeboten ein paar Teile nachkalkulieren und in `CR02` kalibrieren.

### Rahmen und Oberfläche

- [ ] **Offene Seiten:** Eine neue Antwort auf eine Rückfrage erscheint erst nach dem Neuladen. Empfehlung: beim Zurückkehren in das Fenster nachladen.
- [ ] **Zurück mit ungesicherten Eingaben:** Wechselt die Adresse zweimal, bevor die Oberfläche steht, bleibt der Eintrag dazwischen ohne Nummer. „Zurück“ fragt dann, die Adresszeile zeigt aber die
  falsche Seite. Nur beim Start möglich und sehr selten.
- [ ] **CO01 am Handy (400 px):** Die feststehende Taste verdeckt Menge und Termin, bis man die Tabelle schiebt.
- [ ] **Rahmen, Kopfleiste am Handy (400 px):** UI5 beschriftet den Inhaltsbereich, gibt ihm bei nur einem sichtbaren Inhalt aber keine Rolle (axe `aria-prohibited-attr`, auf jeder Seite); außerdem
  überdeckt „TW-ERP“ das Symbol für die Aufgaben. Empfehlung: am Handy nur einen Inhalt übergeben und den Schriftzug weglassen; dann entfällt die Ausnahme in `e2e/fertigung.spec.ts`.
- [ ] **Getipptes geht verloren, wenn die Seite gleichzeitig den Fokus setzt:** `setX((x) => ({ ...x, feld: e.target.value }))` liest das Feld zu spät. In Fertigung und Prüfmittel behoben,
  auf 35 älteren Seiten und Bausteinen steht das Muster noch 71-mal. Bekannt ist dort kein Fall. Empfehlung: alle umstellen und mit einer eigenen ESLint-Regel verbieten.
- [ ] **Leerer Streifen am Seitenende:** Auf langen Seiten rollt das ganze Fenster weiter, die Kopfleiste verschwindet (gesehen beim Anlegen einer Anfrage). Unsichtbare Hinweise (`.tw-visually-hidden`) ragen aus
  `.tw-main` heraus. Empfehlung: dort `position: relative`, danach alle Bilder vergleichen.
- [ ] **Änderungsprotokoll am Handy (400 px):** Die Tabelle schiebt Auftrag und Rahmen in die Breite. Empfehlung: in einen eigenen Bereich zum Blättern setzen, für alle Seiten zugleich.
- [ ] **„Zuletzt bearbeitet“ kennt keine Kundenaufträge (`VA02`):** Der Listenendpunkt braucht dafür `nummern` wie die anderen, dann `auftrag` in `ARTEN` und `namen` (`web/src/lib/zuletzt.ts`).
- [ ] **`SM01`** nennt unter den geplanten Modulen „Werker-Terminal“, obwohl `CO11` rückmeldet. Gemeint sind Ausweis und Gerätekopplung; Text ändern.
- [ ] **Scrollposition:** Beim Wechsel per Link (z. B. `CR02` → `OP4E`) bleibt die Position der vorigen Seite stehen.
- [ ] **Listen ausbauen:** Spaltenauswahl, gespeicherte Ansichten, Export als CSV oder XLSX.
- [ ] **Undo** in der Arbeitsgangtabelle und im Detaildialog fehlt.
- [ ] **Designsystem:** fehlende Tokens ergänzen, im Brand Book „Einheit in Zellen“ klären, „Klassische Ansicht“ streichen.
- [ ] **Umrechnungstabelle am Artikel (1280 px):** Zeilen mit umbrochenem Rechenweg stoßen ohne Abstand an die Zellränder.
- [ ] **Anmeldung:** Restzeit einer Kontosperre nennen; „Passwort anzeigen“ auch in der Ersteinrichtung; Farbe des Dev-Favicons aus `--warning`; Feldbreite (`short`) auch an der Charge.
- [ ] **Gemeinsame Startadresse** für Prod und Dev (optional).
- [ ] **Text in einem Zahlenfeld der Schnittstelle** ergibt im Entwicklungshost 500 statt 400. Im Betrieb nicht geprüft; die Oberfläche schickt so etwas nicht.

### Benutzer, Rechte, Protokoll

- [ ] **Anmeldename statt Name** in „Freigegeben von …“ an Auftrag, Angebot und Preis. Empfehlung: Anzeigenamen wie bei den Rückfragen.
- [ ] **Rollen (`PFCG`):** Eine mitgelieferte Rolle zeigt alle Rechte statt nur der vergebenen. Empfehlung: Schalter „nur vergebene“.
- [ ] **Zentrale Protokollseite** (wie `SM20`) für Systemverwalter fehlt; die Schnittstelle `/api/system/protokoll` steht.
- [ ] **Mandanten-Administrator ohne Systemverwalter:** eigene Oberfläche fehlt.
- [ ] **Rechte der Arbeitsvorbereitung überdenken:** Sie darf jede Kalkulation in Arbeit ändern, Artikel freigeben und sieht Sätze, Kosten und Preislisten.
- [ ] **Rolle Lager/Einkauf** fehlt (Artikel, Werkstoffe, Chargen und Zeugnisse sehen und pflegen, ohne Kalkulationen und Kosten). Mit `lager` und `einkauf` mitliefern.
- [ ] **Der Werker sieht,** wer den Fertigungsauftrag angelegt und freigegeben hat. Klären, ob das so bleiben soll.
- [ ] **Meldung „Keine Berechtigung“** je Rolle verständlicher machen.
- [ ] **Änderungsprotokoll:** Einzelne technische Namen („Prüfsumme des PDF“); eine neue Lieferung nach einer Rücknahme liest sich wie eine Änderung der alten; eine neue Schemaversion zeigt „Angelegt“ ohne „aus Version 1“.
- [ ] **Anmeldung am Windows-Verzeichnisdienst** (optional).

### Aufgaben, Rückfragen, Automatik (`vorgang`)

- [ ] **RF-Nummer im Befehlsfeld** findet die Rückfrage nicht, nur `SBWP`.
- [ ] **Name des Fragenden** fehlt an Geräten mit gemeinsamer Anmeldung. Empfehlung: mit `terminal`.
- [ ] **E-Mail und Abos.** Empfehlung: erst mit `integration`.
- [ ] **Aufbewahrung** abgeschlossener Aufgaben und Rückfragen ist nicht geregelt.
- [ ] **Aufgabenliste ordnet nach Wunschtermin:** „heute, 15:00“ steht unter „18.01.“.
- [ ] **„Preis weitergeben“** bleibt offen, obwohl angeboten und bestellt ist.
- [ ] **`SM36` beim Auslesen:** zeigt immer „0 angenommen“, weil Vorschläge nur bis zum Übernehmen auf der Seite stehen. Der Vorschlagsspeicher hat noch keinen Nutzer.
- [ ] **Regelbasierte Automatiken** aus dem [Katalog](konzepte/automatisierung.md) kommen mit dem Modul, das ihre Daten führt.

### Betrieb und Installation

- [ ] **Windows-Ereignisprotokoll nicht beschreibbar:** Der Host bricht dann beim Start ab, sobald er etwas dorthin meldet (gesehen am 1.1.2027 im Start-Rauchtest auf GitHub, in der Wiederholung nicht). Empfehlung: den Fehler
  abfangen und nur in die Logdatei schreiben, mit Test.
- [ ] **Stummer Betriebsdienst:** Meldet er sich nicht mehr, steht das nur in `SPAM`, nicht im Hinweisstreifen der Systemverwalter. Empfehlung: Streifen wie bei der ausgefallenen Sicherung.
- [ ] **Leseprozess unter macOS:** Für die Texterkennung gilt keine Speichergrenze (eigenes Programm, der Wächter läuft dort nicht mit). Nur auf Entwicklungsrechnern.
- [ ] **Programm endet beim Start im Windows-Auftrag** (einmal am 01.01.2027 nach 2,7 s, im zweiten Versuch grün). Seitdem zeigt `freigabe.ps1` das Startprotokoll. Empfehlung: beim nächsten Mal dort die Ursache ablesen.
- [ ] **Host ohne Recht auf die Ereignisanzeige (Windows):** Darf er nicht hineinschreiben („Access is denied“), bricht der Start ab; zweimal im Rauchtest auf dem GitHub-Läufer, beim Wiederholen grün. Zu prüfen: ohne
  Ereignisanzeige weiterstarten.
- [ ] **Zertifikatsdatei fehlt ganz** (eigene Domain): Es warnt nur `twerp-betrieb status`, nicht die Oberfläche.
- [ ] **Update über `SPAM` mit Prod und Dev auf einer Maschine** ist nur am Code geprüft, von Hand auch im Serverlauf. Ebenso den Lauf mit echten Windows-Diensten einmal protokollieren.
- [ ] **Sicherung auf ein zweites Ziel** selbst kopieren; **nächtliche Sicherung unter Windows**; **Prod-Kopie nach Dev** (`--prod-kopie`).
- [ ] **Sicherheit der Updates:** Releases und Pakete signieren; Betriebsdienst mit engerem Konto als SYSTEM.
- [ ] **`ruecksichern`** braucht eine lesbare bisherige Datenbank; bei beschädigter hilft nur eine neu eingerichtete Maschine.
- [ ] **Abgleich meldet das leere Datum 0001-01-01** als Abweichung, wenn der Server in einer Zeitzone westlich von UTC steht.
- [ ] **Update sichert vor dem Anhalten:** Nach einem Rückfall fehlt, was in diesen Sekunden erfasst wurde.
- [ ] **Sicherung schneller:** `pg_dump` mit `-Z zstd:3` braucht für 50 MB 2,4 s statt 6,7 s (`Postgres.SichernAsync`).
- [ ] **Mehrere Host-Instanzen:** Rechte-Cache, Anmelde-Ratenlimit und Start ohne Sperre sind dafür nicht gebaut; die Poolgröße (`Datenbank:Poolgrenze`) verteilt der Betreiber.
- [ ] **Totliste der Ereignisse** in der Oberfläche ansehen und erneut zustellen.
- [ ] **Lizenzhinweise:** Zwei fremd gebaute Programme (PDF-Darstellung, Texterkennung) nennen ihre Bestandteile nicht; die Liste ist aus Bauskript und Quellstand erschlossen.
- [ ] **Alte leere Schemas** (110 Stück `t_…_material`) in der Entwicklungsdatenbank löschen, nur nach Freigabe durch den Nutzer.

### Prüfung und Tests

- [ ] **Bildvorlage für die Sicherungswarnung in `SPAM` fehlt,** der Bildvergleich sieht sie also nicht.
- [ ] **Workflow „Prüfung“:** Ein Commit, der ihn selbst kürzt, weist sich mit dem gekürzten Lauf aus. Änderungen an `pruefung.yml`, `tools/pruefung.mjs` und `tools/pruefnachweis.sh` immer gegenlesen.
- [ ] **Läufer rechnen in UTC:** Fehler um Mitternacht deutscher Zeit fallen dort nicht auf.
- [ ] **`CO11`, E2E „Charge tauschen mitten im Los“:** Einmal ging das erste Zeichen des gleich nach der Karte gescannten Aufklebers verloren („HFT…“ statt „CHFT…“). Empfehlung: nachstellen und klären, ob es auch am
  Gerät vorkommt, wenn die Karte noch lädt; nicht nur im Test warten.
- [ ] **E2E `arbeitsplaetze.spec` „Arbeitsplatz anlegen und sichern“:** Einmal war die Auswahl der Gruppe nach dem Klick wieder zu. Prüfen, ob `CR01` die offene Liste beim Nachladen schließt.
- [ ] **Bildtests `KA31`:** Zwei meldeten einmal einen 404 in der Konsole, Ursache offen. Die Meldung nennt jetzt die Adresse.

### Artikel, Werkstoffe, Chargen (`material`)

- [ ] **`MM05`, abgelehnte Dateien zu spät gemeldet:** Legt man Dateien ab, bevor die erlaubten Endungen geladen sind, meldet die Seite eine abgelehnte Endung erst beim Anlegen. Empfehlung: nach dem Laden
  noch einmal prüfen. `e2e/dokumente.spec.ts` wartet so lange und verdeckt es.
- [ ] **Beigestelltes Material:** Der Eigentümer einer Charge fehlt im Stamm; ob sie dem richtigen Kunden gehört, prüft das Programm nicht. Empfehlung: Eigentümer an der Charge, vor `lager`.
- [ ] **`MSC1` neben der Fertigung:** Eine Folgecharge von Hand rechnet Zugeordnetes aus Aufträgen ohne Fertigungslos nicht ab. Empfehlung: mit `lager`.
- [ ] **Regenerat beim Versand:** Die Prüfung „kein Regenerat“ an der Charge muss beim Versand greifen (mit `versand`). Eine Ausnahmefreigabe (`material.rezyklat.freigeben`) fehlt noch. Belege müssen den Vertrag des
  Partners nutzen, nicht die freie Probe `/api/material/rezyklat/pruefung`.
- [ ] **Bestand und Lagerplatz je Charge** sowie Chargen aus dem Wareneingang: mit `lager` und `einkauf`.
- [ ] **Zeugnisdatei am Zeugnis** über `dms` ablegen.
- [ ] **Folgecharge (`MSC1`):** schlägt den ganzen Rest vor statt des Bedarfs aus Stückzahl × Zuschnittlänge; die Eltern-Chargen und die Warnung zum Überverbrauch stehen unter dem sichtbaren Bereich; bei Stahl wird die Stufe
  „Pressung“ vorgeschlagen.
- [ ] **Dubletten:** an echten Stammdaten und mit vielen Benutzern ungeprüft. Tippfehler, Abkürzungen und andere Wörter für dasselbe Teil findet die Regel nicht.
- [ ] **Hinweis auf den vorhandenen Artikel (`MM01`)** steht unten und ist bei 1707 × 960 erst nach dem Blättern zu sehen; Strg+S führt hin.
- [ ] **Stangen:** Ausführung und Toleranz (blank h9, gewalzt) haben kein Feld, die Dublettenprüfung sieht sie nicht. „3 m“ als Länge wird abgewiesen statt umgerechnet.
- [ ] **Gebinde:** „Bündel“ und „Palette“ fehlen, anlegen geht nur in `CUNI`. Ein Feld für den Lieferanten fehlt (mit `einkauf`).
- [ ] **Bekannte Zeichnung in `MM05`:** verlangt trotzdem Bezeichnung und Verfahren; Vorschlag und Übernehmen haben keine eigene Taste; das Verfahren wird nicht aus der Bezeichnung vorgeschlagen, in der Anfrage schon.
- [ ] **Vertippter Index** lässt sich nicht berichtigen, nur als neuer Index erfassen (so entschieden, beobachten).
- [ ] **`MM05`, Zusammenfassung** nennt den Index in Arbeit nur im Hinweis. Am freigegebenen Index lädt die Karte „Dokumente“ den Vertrieb zum Ablegen ein, nimmt aber keine Zeichnung an.
- [ ] **Toleranzen:** andere Norm oder unsymmetrisches Maß für Länge und Breite, unsymmetrische Toleranz am Artikel, Kalkulation von Fertigteilen. Hobelzugabe: Wert unbekannt, gerechnet wird nichts.
- [ ] **Übernehmen einer Teileliste:** Bricht der Server genau zwischen Vorartikel und Position ab, bleiben Vorartikel ohne Position; erneutes Übernehmen findet sie wieder.
- [ ] **Material und Arbeitsplätze aus CSV oder XLSX einlesen** (Partner und Preislisten gehen schon aus CSV).

### Verschnitt und Pressen

- [ ] **Verschnittplan V3 bis V5:** Sammelplan über mehrere Aufträge, Lager und Reste aus dem Bestand, Aufkleber ([Verschnittplan](konzepte/verschnittplan.md) 5).
- [ ] **Einlagerung:** Einlagerungsaufträge und erwarteter Zugang mitgefertigter Lagerplatten ([Verschnittplan](konzepte/verschnittplan.md) 8). Braucht `lager` und `fertigung`.
- [ ] **Verschnittplan, kleinere Lücken:** mehrere Platten im Paket sägen, Zugabe für gefaste Kanten, eigener Verschnitt je Staffelmenge, Übernahme mehrerer Fertigteile, Metall (Blechtafeln).
- [ ] **`KA31`, Aufmaß:** Das zuletzt benutzte merkt sich der Browser, nicht der Benutzer; die Vorgabe des Mandanten steht in `OMB2`.
- [ ] **`KA31`, Stückzahl mit und ohne Spanner** steht nur bei einem einzigen Maß da, sonst nur der Hinweis.
- [ ] **Alte Verschnittpläne** (bis v2026.12.26) in Kalkulationen bleiben unverändert; erst ein neuer Plan zeigt die richtige Schnittfolge.
- [ ] **Pressen:** Chargen der Pressung (P3), Pressauftrag (P4) und Planung (P5); Zeitvorschlag im Arbeitsgang; Rahmenhöhe, mehrere Formen je Etage, Presskraft, Temperatur, Schwindung ([Pressen](konzepte/pressen.md) 8).

### Arbeitsplätze, Kalender, Betriebsmittel (`ressourcen`)

- [ ] **Arbeitsraum zum Drehen (`CR02`):** größter Dreh-Ø, Drehlänge und Stangendurchlass fehlen, ebenso Dickenbereich und Pressform; sie kommen mit der Technologie, die sie prüft. Liste zugeordneter Betriebsmittel fehlt.
- [ ] **Gruppe in der Arbeitsplatz-Auswahl** zeigt die Nummer („ZER“), nicht die Bezeichnung (Vertrag `ArbeitsplatzInfo`).
- [ ] **Kapazitätsvorschau** am Arbeitsplatz zeigt erst nach dem Sichern den neuen Stand.
- [ ] **Schichtmodell (`OP4A`):** „Tag auf weitere Tage kopieren“ fehlt.
- [ ] **Betriebskalender:** halbe Tage vorschlagen, z. B. 24. und 31.12. bis 12 Uhr. `CM01` zählt freie Samstage als „Tage frei“.
- [ ] **Betriebsmittelliste (`CF03`):** Filter „fällig/überfällig“, Art „Spannmittel“; seitenweise laden, wenn der Stamm in die Tausende wächst; scrollt bei 1024 px waagerecht.
- [ ] **Betriebsmittel verwenden:** am Arbeitsgang (Kalkulation, Arbeitsplan) mit Löschschutz, mehrere passende Arbeitsplätze, Belegung (`plantafel`), Zählerjournal und Wartungsplan (`instandhaltung`).
- [ ] **Prüffrist ohne Nachweis:** Bei Betriebsmitteln erledigt sich die Aufgabe allein mit dem neuen Datum, ohne Ergebnis und Prüfer. Mit `instandhaltung`.
- [ ] **Stichtag:** Frist und „einsetzbar“ rechnet der Server, die Energiekosten in `CR02` der Browser; bei falscher Uhr weichen beide ab.
- [ ] **Energie in der Kalkulation:** Anteil Betrieb und Bereitschaft je Arbeitsgang fehlt.
- [ ] **Maschinendaten:** nur Zustandswechsel ins Ausgangsbuch, Rohereignisse gebündelt mit Löschfrist; der Zusteller schafft heute höchstens 50 je Sekunde und Schema.

### Kalkulation

- [ ] **Teile direkt in der Baugruppe anlegen** (Bezeichnung, Material, ein Arbeitsgang). Spart die meisten Wege; heute ist jedes Teil vorher eine gesicherte Kalkulation.
- [ ] **Baugruppe, kleinere Lücken:** Fertiggewicht steht unter „Weitere Angaben“ und kostet je Teil einen Klick; ein Halt mehr im Tab-Weg der `KA01`; kein gemeinsames Los für dasselbe Teil an mehreren Stellen; weitere
  Kostenbausteine.
- [ ] **Staffel:** Fertigungslos je Staffelzeile; Preiseinheit je Staffelzeile (bei Menge 1 und Einheit 100 steht „38.215,33 € je 100 Stk“); Vorschlag der Preiseinheit nach Rundungsanteil statt nur unter 1 €; Hinweis, wenn umgelegte
  Programmierung die Staffel 1 voll belastet; Stückpreis anzeigen.
- [ ] **Version:** „gültig bis“ fehlt.
- [ ] **Rohteil aus dem Detail** auch bei Sägen und Pressen; Preis eines Kaufteils über seine Artikeleinheiten (z. B. je Karton).
- [ ] **Charge:** Die Kalkulation kennt keine.
- [ ] **Löschschutz:** Werkstoffe in Materialpositionen und Richtpreisen schützen (`IWerkstoffverwendung`, in `preise` und `ressourcen` gebaut).
- [ ] **Schema:** einzelne Zeilen im Angebot ausweisen (`ImAngebotAusweisen` gilt nur für Einmalkosten); Schema je Kunde oder Warengruppe vorschlagen.
- [ ] **„Aktivieren“ in `KS02`** nimmt den gesicherten Entwurf, ungesicherte Zeilen gehen verloren. Dass „Neue Version“ der Weg für geänderte Sätze ist, erklärt nur ein Hinweis.
- [ ] **Esc im Detaildialog** bricht ohne Rückfrage ab, auch wenn Elemente geändert sind.
- [ ] **Anzeigemodus:** Der Fokus steht nirgends, bis zu „Staffelmengen“ sind es viele Tabs.
- [ ] **Fehlermeldung bleibt stehen:** Wird ein Pflichtfeld nach „Nicht gesichert“ aus dem Artikel nachgefüllt, verschwindet sie erst beim nächsten Sichern.
- [ ] **Liste:** Filter nach Datum. **Druckansicht** der Kalkulation als PDF.
- [ ] **Arbeitsgangfolgen (`KA14`)** der Demodaten beginnen ohne Zuschnitt; die Säge gibt es nur im Testdatenpaket „Säge und Hobel“ (`SCC4`).

### Detailkalkulation

- [ ] **Lasern, Kanten, Schweißen** als Bausteine ([Konzept](konzepte/detailkalkulation-technologien.md), 5e und 5f), dazu Schnittlänge aus DXF.
- [ ] **Sägen mit Hobeln, Plattenpressen, Spritzguss, Pulverbeschichten** (5c, 5d, 5g, 5h; [Plattenbearbeitung](konzepte/plattenbearbeitung.md)).
- [ ] **Kurzbausteine** und **Kalibrierfaktor je Werkstoffgruppe** fehlen. Später aus Ist-Zeiten lernen.
- [ ] **Drehen, 2. Aufspannung:** „Ø außen“ schlägt weiter den Ausgangs-Ø vor statt des fertig gedrehten; ebenso nach einem Absatz.
- [ ] **Drehen, außermittige Bohrungen** rechnen ohne Prüfung auf angetriebene Werkzeuge. Empfehlung: Maschinenmerkmal „angetriebene Werkzeuge/C-Achse“ und Warnung.
- [ ] **Hinweis auf n-max** wiederholt denselben Satz für Schruppen und Schlichten; Schnitt nennen oder zusammenfassen.
- [ ] **Fräsen:** Gewindefräsen, Zentrieren, Aufbohren, Bohrbild als Baustein; Abtrag beim Planfräsen aus Roh- und Fertigteil; andere Teilezahl je Aufspannung; eine Nebenzeit je Schnitt am Arbeitsplatz geht vor die
  Positionierart.
- [ ] **Schnittkräfte beim Bohren und Drehen** sind aus Stahl abgeleitet und eher vorsichtig. Ein neuer Ansatz ändert Drehzeiten; eigene Entscheidung.

### Anfrage

- [ ] **Teiletabelle, Tastenkürzel am Mac:** Sie gehen dort nur mit Strg, üblich ist Cmd. Empfehlung: beide annehmen.
- [ ] **Anfragemodul Schritte 7 und 8** ([Anfragebearbeitung](konzepte/anfragebearbeitung.md) 11.9). Anbindungen (A4) jeweils mit dem Modul, E-Mail-Postfach mit `integration`.
- [ ] **Echte Zeichnungen messen** (30 bis 50, siehe [ENTWICKLUNG](ENTWICKLUNG.md) „Zeichnungen auslesen“), bevor sich jemand auf die Vorbelegung verlässt.
- [ ] **Dateien:** STEP mit Maßen, Volumen und Gewicht (Geometriekern über 50 MB, eigene Entscheidung); TIFF, DXF, PNG mit Transparenz; Blätter über A3 in voller Auflösung; Scans mit 96 bis 144 dpi werden oft nicht gelesen.
- [ ] **Text lesen:** In freiem Text bleibt gut ein Drittel der Werte leer, vor allem Teile ohne Zeichnungsnummer und Nummern mit nur zwei Ziffern.
- [ ] **Text lesen, falsche Vorschläge:** Teile, die nur zum Vergleich genannt sind oder entfallen („wie NB-600“, „entfällt“), werden mit „bitte prüfen“ vorgeschlagen; mit `hidden` versteckter Text einer Mail gilt als sichtbar.
- [ ] **„Bitte prüfen“** lässt sich sichern, ohne dass es jemand bestätigt (so entschieden, Konzept 11.6; beobachten).
- [ ] **Entfernen einer Position:** Der Text nennt Belegnummern anderer Module auch dem Vertrieb.
- [ ] **Ungenutzter Index:** Entsteht an einer Position ein neuer Index und danach noch einer, kann der erste stehen bleiben.
- [ ] **Strg+Enter in `KA21`** direkt nach dem Einfügen, noch vor der Vorschau, bleibt ohne Wirkung (Befund vor Welle 16, auf der neuen Seite nachsehen).
- [ ] **Nachkalkulation:** Die Frist (zwei Arbeitstage) ist fest. Ist die Position schon angeboten, geht der Weg erst nach „Wieder öffnen“.
- [ ] **Partner:** Beim Kalkulieren aus der Anfrage entsteht keine Partnerzuordnung zur Kalkulation; die Nummer kommt ersatzweise aus der Anfrage.
- [ ] **Auswertung der Abschlussgründe** und **Preisverlauf je Position** fehlen.

### Preise

- [ ] **`Einsatzpreise.JeGanzesStueck`** rechnet mit gerundeter Preismenge weiter; das kann die sechste Nachkommastelle ändern, keinen Cent. Empfehlung: wie `Preis.Je` in einem Bruch.
- [ ] **Andere Liste im selben Zeitraum:** Der Hinweis darauf sieht Blätter der ersetzten Kundennummer nicht.
- [ ] **Sorte** ist nicht gegen Löschen geschützt, wenn nur eine Preisgruppe sie nennt.
- [ ] **Eigens gepresste Formate:** Ein Zuschnitt, der auf keine Lagerplatte passt, hat keinen Listenpreis und geht nur als freie Position hinaus. Eine Preisregel fehlt.
- [ ] **Materialpreise (`VK16`):** Material eines bestimmten Kunden, Einlesen aus CSV, Aufgabe vor dem Ablauf. Wird derselbe Richtpreis im selben Augenblick in `KA13` geändert und in `VK16` übernommen, kann die Änderung nur in
  `KA13` stehen.
- [ ] **Vereinbarungen (`VK19`):** Aufgabe vor dem Ende einer einzelnen; Hinweis auf lange unveränderte Standardpreise; die Gleitklausel wird aufbewahrt, nicht gerechnet.
- [ ] **Preisliste als PDF** nur auf Deutsch und ohne Ansprechpartner.
- [ ] **Ungeprüft:** echte Preisblätter von Kunden, viele Benutzer zugleich, Ausdruck auf Papier. XLSX liest das System nicht.

### Angebot

- [ ] **Angenommenes Angebot:** Es bietet nur „Auftrag anlegen“. Empfehlung: „Rahmen anlegen“ daneben.
- [ ] **Paket 4:** „E-Mail vorbereiten“, Auswertungen (Quote, Grund, Technologie, wie oft welche Freigaberegel greift), zusammen mit `partner` Paket 4 ([Angebot](konzepte/angebot.md) 13).
- [ ] **Erinnerung vor dem Ablauf** kommt einen Arbeitstag zu früh, wenn die Gültigkeit an einem freien Tag endet: gültig bis Samstag, drei Arbeitstage vorher ergibt Dienstag statt Mittwoch. Empfehlung: den letzten Arbeitstag
  davor als ersten zählen; den Kalender selbst nicht ändern, weil andere Fristen darauf bauen; Test mit Samstag, Sonntag und Feiertag.
- [ ] **Anfrage am Telefon:** Im Angebot steht „Vielen Dank für Ihre Anfrage Telefon Fr. Beispiel“; ein eigener Text fehlt.
- [ ] **Bestellung als Datei:** Der Vertrag nimmt sie an, der Dialog fragt nicht danach.
- [ ] **Preisgrenze** ist auf Cent je Preiseinheit gerundet; bei großen Preiseinheiten ist der Vergleich grob.
- [ ] **Fremde Währung:** Ein Kurs fehlt. Den Preis trägt der Vertrieb ein, eine zweite Person gibt ihn frei; der Angebotswert wird ohne Kurs mit der Freigabegrenze in Euro verglichen.
- [ ] **Angebot mit offenen Positionen** ist nicht mehr mit den Positionen der Anfrage verknüpft: Hinweise zur Nachkalkulation und neue Mengen kommen dort nicht an.
- [ ] **Kopieren und anlegen:** „Kopieren …“ fehlt in der Liste `VA22`; der Kalkulator darf keine Angebote anlegen; bei Kunden ohne Stammsatz bietet „Angebot erstellen“ deren Entwürfe erst mit gewähltem Stammkunden an.
- [ ] **Zuschnitt:** aus `VK33` in ein vorhandenes Angebot übernehmen; bestimmte Platte je Zuschnitt in `VA22` wählen (die Schnittstelle kann es).
- [ ] **Freie Position** kann den Bezug der Einmalkosten nicht wählen, er kommt nur aus der Kalkulation.
- [ ] **Kundenzeichnungen ohne Index** halten das Angebot an. „ohne“ im Feld Index hilft; ob das reicht, zeigt der Betrieb.

### Auftrag und Rahmen

- [ ] **Nach „Übernehmen“ aus „Zuletzt“ (`VA01`, `VA41`)** steht der Cursor nirgends. Empfehlung: in die Menge der neuen Position.
- [ ] **Lieferung melden** schlägt die ganze offene Menge vor, auch wenn erst ein Teil gut gemeldet ist. Empfehlung: auf die Gutmenge hinweisen, nicht sperren.
- [ ] **Zahlen für die Leitung:** Auftragseingang und Auftragsbestand je Monat, Auswertung verschobener Termine, Erinnerung an unbestätigte Aufträge nach einer Frist ([Auftrag](konzepte/auftrag.md) 17).
- [ ] **Preisvereinbarung direkt aus dem Auftrag** anlegen.
- [ ] **Halt an einer anderen Position** zählt der Terminwächter auch bei den übrigen Positionen des Auftrags als Hindernis.
- [ ] **Reststorno nach Teillieferung** braucht Vertrieb, Arbeitsvorbereitung und Administrator (so gewollt, beobachten). Danach wechselt die Herkunft des Preises von „Angebot“ zu „Kundenblatt“, obwohl er gleich bleibt.
- [ ] **Regenerat gegen die Kundenvorgabe:** Der Hinweis nennt als Neuware die ganze Platte statt des Zuschnitts.
- [ ] **Frühere Zusage als gewünscht** zählt als Abweichung und steht im Beleg, auch bei stornierten Positionen. Empfehlung: nur spätere nennen.
- [ ] **Lieferanschrift auf der Auftragsbestätigung** nennt die Bezeichnung („Werk Süd“) nicht. Klären, ob sie auf den Beleg gehört.
- [ ] **Lieferscheinnummern** findet `VA05` nicht. Mit `versand`.
- [ ] **Bestellung wird nicht gelesen:** Eine Abweichung, die niemand einträgt, bleibt unbemerkt.
- [ ] **Aufgaben fehlen:** „neuen Index bewerten“ an die Kalkulation, „Bestellung trotz Auftragssperre“, „Artikel freigeben“ erst, wenn ein Auftrag wartet.
- [ ] **Freigabe umgehen:** Die 500 € gelten je Auftrag, ein Geschäft lässt sich aufteilen. Ein freier Auftrag statt der Übernahme aus dem Angebot verliert den Bezug auf dessen Einmalkosten. Wer `OVA1` ändern darf, kann die Grenzen
  anheben (steht im Protokoll).
- [ ] **Einmalkosten** kommen nur aus einem Angebot, sonst als freie Position. Von Hand erfasste zählen beim Storno nicht als Nachlass.
- [ ] **Prüfliste** zeigt denselben Index nach erneuter Sperre aus demselben Grund nicht noch einmal.
- [ ] **Rahmen, Einmalkosten:** Wann sie berechnet werden, klärt `faktura`. Empfehlung: mit dem ersten Abruf.
- [ ] **Rahmen, Mindestabruf und Mindermengenzuschlag** sind nach der Bestätigung fest. Empfehlung: erst auf Wunsch änderbar machen.
- [ ] **Rahmen, Lieferplan des Kunden** mit vielen Abrufen einlesen. Empfehlung: mit den Anbindungen.
- [ ] **Rahmen, zu große Menge** bringt den Staffelpreis, auch wenn der Kunde wenig abruft. Empfehlung: Auswertung „abgerufen gegen vereinbart“ zum Ende der Laufzeit, keine Sperre.
- [ ] **Rahmen, zu wenig geliefert und erledigt:** Der Abruf gibt die Fehlmenge nicht zurück. Empfehlung: in den Hilfetext, sobald jemand fragt.
- [ ] **Rahmen mit mehreren Waren** zeigt `VA05` und `VA42` mit ganzer Bezeichnung; lange machen die Zeile hoch. Empfehlung: so lassen, sonst sind ähnliche Waren nicht zu unterscheiden.

### Geschäftspartner

- [ ] **Paket 4 Kundenblatt** und **Paket 5 Komfort** ([Partner](konzepte/partner.md)).
- [ ] **„Chargenpflichtig“** für alle Artikel eines Kunden; heute nur Vorschlag am genannten Artikel.
- [ ] **Suche:** Treffer über Ansprechpartner oder E-Mail nennt die Liste nicht als Grund.

### Belege und Dokumente (`druck`, `dms`)

- [ ] **Belege barrierefrei und als PDF/A:** kein PDF/A, keine Auszeichnung für Vorleseprogramme (die Bibliothek kann keine Strukturmarken). PDF/A-3 mit eingebetteter Rechnung geht laut Probe; offen sind ein PDF/A-Prüfprogramm und die
  XMP-Erweiterung für ZUGFeRD.
- [ ] **Belegdienst unter Linux** einmal von Hand bedienen (bisher gebaut und in der CI getestet). Bilddaten eines JPEG prüft erst der Betrachter.
- [ ] **Beleg im Rahmen von `OVT1`** war in einem Testbrowser nicht zu sehen, im eigenen Fenster schon.
- [ ] **Prüfziffer der USt-IdNr.** gibt es zweimal (`partner`, `druck`); gehört in den Kern.
- [ ] **Belegangaben:** Aufgabe an die Stammdatenpflege, wenn jemand den Artikel nicht ändern darf; Liste „Artikel mit fehlenden Belegangaben“; Zeilen neben dem Logo gibt es nur in einer Sprache.
- [ ] **Belegangaben Paket B2** ([Belegangaben](konzepte/belegangaben.md)) für Lieferschein und Einkauf; Folgebelege mit Lieferung und Rest je Charge, Leistungsdatum und Skonto als Datum.
- [ ] **Dokumente:** Volltextsuche, Vorschaubilder, Ansicht von TIFF, STEP und DXF; Verlauf eines Dokuments in der Oberfläche; Entferntes endgültig löschen.
- [ ] **Hinweis „keine Zeichnung am Index“** in der Freigabeprüfung (`IDokumente` ist dafür da).
- [ ] **Gedruckte Zeichnung:** Fußzeile „Ausdruck vom …, gilt nur mit Index …“ fehlt. Empfehlung: mit dem Druck aus `dms`.

### Fertigung

- [ ] **„Fertig“ mit großer Fehlmenge (`CO11`):** 40 von 120 gehen ohne Nachfrage durch, zurücknehmen können es nur Meister und Arbeitsvorbereitung. Bewusst so; Empfehlung: ab der Hälfte nachfragen.
- [ ] **Arbeitsvorrat (`CO11`)** sagt „Läuft seit“, die Karte „Rüsten seit“. Empfehlung: im Vorrat auch „Rüsten“.
- [ ] **Vertrieb sieht Papieraufträge nicht:** Steht eine Position auf „Kein Fertigungsauftrag nötig“, sagt der Kundenauftrag nichts darüber. Ändert der Kunde, weiß der Vertrieb nicht, dass in der
  Werkstatt schon mit Papier gearbeitet wird. Empfehlung: Zeile „läuft ohne Fertigungsauftrag“ unter „Stand der Fertigung“.
- [ ] **Aus dem Lager geliefert, während der Fertigungsauftrag schon freigegeben ist:** Das Programm rechnet die Lieferung ihm zu und meldet keine Abweichung, auch wenn dort noch nichts gut gemeldet ist.
  Empfehlung: bei „Lieferung melden“ fragen, ob die Ware aus dem Lager kommt, sobald mehr hinausgeht, als gut gemeldet ist.
- [ ] **Fertigungsmenge, Absturz zwischen Sichern und Nachziehen:** Der Rest zieht dann erst beim nächsten Ereignis am Auftrag nach; bis dahin steht „Menge weicht ab“ da.
- [ ] **Musterauftrag mit Bezug auf einen Kundenauftrag** (nur über die Schnittstelle möglich) zählt als Deckung der Position.
- [ ] **Zuschnitte** bekommen keinen Arbeitsplatz und stehen so in keinem Arbeitsvorrat, bis ihn die Arbeitsvorbereitung einträgt. Empfehlung: Vorgabe je Mandant in `OCO1`.
- [ ] **`CO05`, Knopf „Ohne Fertigungsauftrag“** ohne Zahl. Empfehlung: Zahl wie an den Schaltern, wenn sie ohne zweite Abfrage zu haben ist.
- [ ] **Fertigungsauftrag teilen:** Sind mitten im Auftrag Teile nach dem alten Index oder aus einer gesperrten Charge, lehnt das Programm das Umstellen ab und nennt die Schritte von Hand (Menge senken oder abbrechen,
  Rest in `CO01` anlegen). Empfehlung: „Auftrag teilen“ in `CO02`, das die gefertigten Teile mit ihrem Los behält und den Rest mit Arbeitsplan, Material und Kundenauftrag als neuen Auftrag anlegt; mit Paket 3.
- [ ] **Rest-Aufkleber mit Demohinweis:** Im Demomandanten schneidet die Fußzeile des Aufklebers 100×50 das Druckdatum ab. Echte Mandanten betrifft es nicht.
- [ ] **Pakete 3 bis 6:** Menge und Weg, Sammelgang, Prüfung und Nachkalkulation, Anschluss der Nachbarmodule ([Fertigung](konzepte/fertigung.md) 14).
- [ ] **Kunde teilt eine freigegebene Menge (100 → 60 + 40):** Für die 40 entsteht ein neuer Auftrag. Lehnt die Arbeitsvorbereitung die 60 ab, sind 140 in Arbeit. Empfehlung: Der Hinweis nennt den neuen Auftrag.
- [ ] **Über Nacht vergessener Start:** Die ganze Nacht zählt als Ist-Zeit, bis der Meister berichtigt. Empfehlung: Hinweis ab einer Grenze.
- [ ] **Neuer Index bei schon Gemeldetem:** Der alte Arbeitsplan bleibt, ohne dass `CO02` es sagt.
- [ ] **Erweiterungspunkte:** Felder aus `IRueckmeldemaske` zeigt `CO11` noch nicht, `ArbeitsgangInfo` nennt die Prüfpflichten nicht. Beides ergänzt das erste Modul, das sie braucht.

### Prüfmittel

- [ ] **Kalibrierfristen gehen an die Arbeitsvorbereitung,** auch wenn es einen Prüfmittelbeauftragten gibt. Empfehlung: an ihn, sobald die Rolle besetzt ist.
- [ ] **Prüfmittel (`PM05`):** Ein ausgegebenes steht als „Frei“ da, wer es hat, nennt nur `PM21`. Empfehlung: Namen in die Zeile.
- [ ] **Istmaß des Normals:** Gerechnet wird gegen das Nennmaß. Ein Sollwert von 25,0003 lässt sich bei Messbereich 0–25 nicht eintragen. Empfehlung: Korrektur je Messpunkt als kleines eigenes Paket; zu Ausgabe und Versand (Stufe 3) gehörte sie nicht.
  Bis dahin beim Einstellring das Istmaß als Sollwert des Messpunkts eintragen (geht nur innerhalb des Messbereichs).
- [ ] **Passt das Normal?** Fordert der Plan keinen Typ, nimmt das Protokoll jedes gültige Normal, auch mit fremder Einheit oder eingeschränktem Bereich. Empfehlung: Hinweis, nicht sperren.
- [ ] **Zwei Normale, die sich gegenseitig kalibrieren**, fallen nicht auf. Empfehlung: Hinweis beim Scannen.
- [ ] **Messunsicherheit am Tablet geändert:** Die Abweichung vom Plan steht nirgends. Empfehlung: Hinweis im Protokoll und im Nachweis.
- [ ] **Nachweis (`PM13`)** zeigt Bezeichnung und Seriennummer aus dem heutigen Stamm. Empfehlung: mit dem Plan in den Vorgang kopieren.
- [ ] **Rückläufer ohne Zeugnis im Haus kalibriert:** Die Position bleibt in der Sendung offen. Empfehlung: „Zeugnis entfällt“ mit Grund, sobald es vorkommt.
- [ ] **Zeugnis zuordnen** geht nur nach dem Dateinamen. Empfehlung: Nummern im Text mit der Texterkennung im `dms`.
- [ ] **Ausweis scannen** statt Namen wählen (`PM21`). Empfehlung: mit `terminal`.
- [ ] **Begleitschein ohne Code.** Empfehlung: so lassen, bis ein Labor ihn nutzt.
- [ ] **Scan in `PM31` verwirft ungesicherte Eingaben:** Wer den Rücktermin geändert und noch nicht gesichert hat, verliert ihn mit dem nächsten Rücklaufscan. Empfehlung: offene Eingaben beim Scan stehen lassen.
- [ ] **Fremder Code im Bemerkungsfeld (`PM31`):** Steht der Fokus dort, landet ein unbekannter Code im Text und damit auf dem Begleitschein. Empfehlung: auch fremde Scans erkennen und abweisen.
- [ ] **„Zurück aus PS-…“ verdeckt den früheren Sperrgrund**, z. B. „Heruntergefallen“. Gesperrt ist es richtig; der alte Grund steht im Verlauf. Empfehlung: beide Gründe zeigen.
- [ ] **Kalibrierung nachträglich auf „im Haus“ geändert:** Der Bezug zur Sendung bleibt stehen. Zwei Kalibrierungen zur selben Sendung zeigen beide deren Betrag, die Summe stimmt. Empfehlung: Bezug beim Wechsel des Wegs leeren.
- [ ] **Große Sendungen:** Versand und Storno laden je Prüfmittel einen eigenen Verlauf (höchstens 100). Empfehlung: gesammelt laden, wenn jemand mehr als 30 auf einmal schickt.
- [ ] **Suche und „Auch zurückgegebene“ in `PM21`** sind am Tablet 28 px hoch, alles zum Buchen ist groß genug. Empfehlung: Filterleisten am Tablet für alle Seiten zusammen auf 44 px.
- [ ] **Stufe 4 Rückwirkung** und **Stufe 5 mit `qualitaet`** ([Prüfmittel](konzepte/pruefmittel.md)).

### Werkzeuge

- [ ] **Kennzeichen nur aus Ziffern** gelten eingetippt als Auftragsnummer; gescannt klappt es. Empfehlung: beim Anlegen ablehnen.
- [ ] **Fremder Code in WZ25** (Charge, Lagerplatz, Internetadresse) meldet „Halter … gibt es nicht“. Empfehlung: „Dieser Code ist keine Karte und kein Halter“.
- [ ] **Gemeinsames Futter:** Brauchen zwei Zeilen der Rüstliste dieselbe Komponente, zählt „reicht für n“ sie bei beiden. Beim Zusammenbauen stimmt der Bestand.
- [ ] **Zählung ohne Abweichung** (`WZ03`) hinterlässt keine Buchung; eine Rücknahme danach ist deshalb noch möglich.
- [ ] **„Bleibt immer in der Maschine“** wird ohne Eintrag im Verlauf umgeschaltet; wer es war, ist nicht zu sehen.
- [ ] **Verschlissene Schneide zerlegen:** Mit dem Ziel „Zerlegen“ kommt sie als „gebraucht“ zurück. Empfehlung: bei Verschlissenem nachfragen.
- [ ] **Stufe 3 Standzeit und Kosten**, **Stufe 4 Dateiwege**, **Stufe 5 lebende Daten** ([Werkzeuge](konzepte/werkzeuge.md)).

### Qualität

- [ ] **Foto gleich beim Melden in `QM01`:** Der Werker kann keines anhängen. Empfehlung: mit dem Werker-Terminal.
- [ ] **Auflage einer Sonderfreigabe auf dem Lieferschein.** Empfehlung: mit `versand`.
- [ ] **Anschrift des Lieferanten im 8D-Bericht:** Es steht nur der Name da. Empfehlung: mit `einkauf` im Vertrag `partner` ergänzen.
- [ ] **Befunde am Fertigungsauftrag (`CO02`) zeigen.** Empfehlung: Karte mit dem nächsten Paket der Fertigung; bis dahin `QM05` nach der Auftragsnummer durchsuchen.
- [ ] **Stufen 2 bis 6** ([Qualität](konzepte/qualitaet.md)).

### Noch nicht gebaute Module

- [ ] **`terminal`:** Anmeldung per PIN oder Ausweis an gekoppelten Geräten, Tablets im Kiosk-Modus ([Benutzerverwaltung](konzepte/benutzerverwaltung.md) 2.6).
- [ ] **`technik`:** Stammarbeitsplan, aus der Kalkulation übernommen.
- [ ] **`plantafel`:** Terminierung und Plantafel; `CM01` zieht aus `ressourcen` dorthin um.
- [ ] **`versand`:** Lieferschein mit Charge und Zeugnis.
- [ ] **`faktura`:** Rechnung, XRechnung/ZUGFeRD, Export an die Finanzbuchhaltung, dann vollständig. Bis dahin Übergabe der Auftrags- und Lieferdaten an eine vorhandene Faktura.

Rahmen: TW-ERP ist ein ERP für Lohnfertigung (Metall und Kunststoff); fachliche Hintergründe im internen Repo.

## Annahmen

- Welle 22, Qualität Stufe 1 (01.01.2027, Gründe in [Welle 22](welle22-qualitaet1.md)):
  - Ausschuss und Nacharbeit aus der Rückmeldung sind schon entschieden; eine Aufgabe entsteht nur, wo etwas zu entscheiden ist.
  - Eine Sonderfreigabe erteilt eine zweite Person. `OQM1` kann es einer allein erlauben, das steht dann am Entscheid.
  - Ist der Fertigungsauftrag abgeschlossen, wird der Entscheid nur vermerkt.
  - Keine Auswertung je Person; wer entschieden hat, steht nur am Entscheid selbst.
- Welle 21, Rückfragen (01.01.2027, Gründe in [Welle 21](welle21-vorgang.md)):
  - Gelesen heißt erledigt, außer ein zugesagter Termin wartet noch auf die Übernahme.
  - Ein gelieferter Auftrag gilt als abgeschlossen; offene Rückfragen daran schließen sich mit Grund.
  - Zugesagt werden nur Arbeitstage. Übernehmen füllt die Felder, gültig macht es ein Mensch.
- Testrunde (01.01.2027):
  - Ein Rest ist mindestens 10 mm lang und breit, außer die Charge ist selbst schmaler. Kürzere Zahlen sind getippte Meter.
  - Mehr Reststand, als eine neue Schneide hat, ist eine Rückfrage und kein Verbot: Ein Werkzeug kann länger halten als der Richtwert.
  - Vor dem Unterbrechen und bei einer Störung zeigt `CO11` ungemeldete Mengen, sendet sie aber nicht von selbst mit: Ob die Teile schon gut sind, weiß nur der Werker.
  - Überfällig ist ein Fertigungsauftrag ab dem Tag nach dem Endtermin, solange er weder fertig noch beendet ist. Die Zahl auf der Kachel von `CO05` sehen nur, wer freigeben darf: Die anderen können nichts daran tun.
  - Die Aufgabe „Fehlmenge entscheiden“ entsteht schon, wenn ein einzelner Arbeitsgang mit zu wenig fertig gemeldet ist: Spätere Arbeitsgänge ersetzen nichts. Erlaubt der Kunde eine Unterlieferung, zählt erst, was
    darunter liegt. Am Gerät steht immer die Tatsache („3 fehlen“), gerechnet gegen das, was der Arbeitsgang bekommen hat.
  - Einen Arbeitsplan übernimmt `CO02` nur von Fertigungsaufträgen desselben Artikels, die schon freigegeben waren und nicht abgebrochen sind. Das Material bleibt, wie es ist.
  - Die Rüstzeit endet nie von selbst mit der Rüstliste: Nach dem Abschließen wird oft noch eingefahren.
  - „Fräser“, „Bohrstange“ und andere Worte, die mehrere Klassen meinen können, rät das Einfügen nie. Eine Antwort gilt für alle Zeilen dieser Tabelle, gemerkt wird sie nicht.
- Welle 16 (29.12.):
  - `VA06` hat kein eigenes Recht: Die Arbeitsvorbereitung braucht sie täglich, Beträge schützt der Feldfilter.
  - Eine Aufgabe „Termin droht“ gibt es nur mit bekanntem Hindernis; sonst wäre sie bei jedem Auftrag dieselbe.
  - Ein Preis von Hand wird beim Wiederholen nicht übernommen, sondern mit dem damaligen Grund genannt. Der Bezug zum früheren Auftrag steht im Protokoll, bei mehreren der erste.
  - Der Vertrieb darf Angaben einer Anfrageposition auch ändern, wenn ein Kalkulator sie bearbeitet; die Kalkulation bleibt dem Bearbeiter vorbehalten.

- Welle 14 (28.12.):
  - „Bestellung entspricht“ ist kein eigener Klick, es steckt im „Bestätigen“ eines schriftlich bestellten Auftrags.
  - Bestätigt wird das zugeordnete Teil mit seiner Zeichnung und seinem Werkstoff. Ist es ein anderes als bestellt, steht das in der Auftragsbestätigung und lässt sich dort nicht entfernen, solange der Artikel zugeordnet ist.
  - Zeichnung, Werkstoff und Oberfläche der Bestellung lassen sich nicht übernehmen; das wäre ein anderes Teil. „C45“ und „1.0503“ sind derselbe Werkstoff.
  - Eine übernommene Zahlungs- oder Lieferbedingung braucht immer eine zweite Person, unabhängig vom Betrag. Beträge in fremder Währung messen sich nie an einer Grenze in Euro, auch im Angebot.
  - „Sonstiges“ und interne Gründe stehen nie in der Auftragsbestätigung. Wer keine Preise sieht, erfährt auch im Änderungsprotokoll nicht, dass über einen gestritten wird.
  - Teilbestellung gilt je Position: Bestellt der Kunde von einer Position weniger als angeboten, ist die Position bestellt. Nichts lässt sich zweimal bestellen; von zwei gleichzeitigen Bestellungen zum selben Rest gilt eine.
  - Nach dem Ablauf nimmt das Angebot den Rest nur noch mit einem Bestelldatum innerhalb der Gültigkeit an. „Wieder öffnen“ nimmt nur die letzte Bestellung zurück.
  - Teilbestellungen von vor dem Update behalten ihren abgesagten Rest. Eine einzelne Absage lässt sich zurücknehmen, solange das Angebot gilt.
  - Der Mengenhinweis nennt die kleinste angebotene Menge, die insgesamt weniger kostet (180 × 18,32 = 3.297,60 €, 200 × 15,50 = 3.100,00 €, also 197,60 €). Er ist intern und nur für Benutzer mit Recht auf Preise.
  - `tests/protokollfelder.json` nennt jedes protokollierte Feld aller Module; ein neues Feld ohne Klartext lässt `protokollfelder.test.ts` scheitern.
- Welle 13 (28.12.):
  - Das Bestelldatum bzw. der Eingang der Bestellung ist der Stichtag der Preise; der letzte Gültigkeitstag eines Angebots zählt mit.
  - „Bestätigen“ fragt nur zurück, wenn es Hinweise gibt, zum Beispiel eine fehlende Bestellung als PDF. Für Zuschnitte und Lagerartikel sagt es den Wunschtag zu, frühestens den frühesten möglichen Termin.
  - Wer einen Preis oder die Zahlungsbedingung eines Auftrags eingetragen hat, gibt ihn nicht frei, auch nicht als Administrator. In fremder Währung braucht jeder Preis von Hand ohne Vergleich eine zweite Person.
  - Die Arbeitsvorbereitung sieht am Auftrag weder Preise noch das PDF; im Angebot sieht sie Preise weiterhin.
  - Eine zweite telefonische Bestellung ohne Nummer mit denselben Positionen vom selben Tag ist ein Hinweis, kein Verbot.
  - Regeneratvorgabe des Kunden und fehlende Bestellung halten nicht an, sie warnen.
- Welle 12 (28.12.):
  - **Der Demo-Systemverwalter (`demo.system`) darf mandantenübergreifend nur ansehen.** Leitplanke S4 erlaubt bekannte Passwörter nur im Mandanten 900; ein echter Systemverwalter mit bekanntem Passwort erreichte
    alle Mandanten. Wer Mandanten anlegt oder Updates einspielt, braucht den Systemverwalter aus der Ersteinrichtung. Das gilt auch für andere Demobenutzer mit diesem Kennzeichen. Im Demomandanten ist er Administrator
    und damit ein zweiter Freigeber für Angebote.
  - Eine Kopie ist ein neues Geschäft, ohne Anfrage und Kundenreferenz; das Angebot mit den offenen Positionen behält beides. Eigene Kopf- und Fußtexte kommen nie mit, die Vorschau nennt sie.
  - Preise von Hand kommen nur mit Schalter und Recht mit. Wer das alte Angebot bearbeitet hat, zählt beim Vier-Augen-Prinzip mit, sonst ließe es sich durch Kopieren umgehen.
  - Ein altes offenes Angebot bleibt offen; die Vorschau sagt es, absagen muss es der Vertrieb.
  - Dieselbe Kalkulation ein zweites Mal für denselben Kunden oder an ihrer offenen Anfrage vorbei: Rückfrage, kein Verbot. In einem Angebot steht sie höchstens einmal.
  - Die neue Staffel einer Kalkulation ersetzt die Mengen im Angebot nur, wenn dort noch genau die alten stehen.
  - Kalkulierte Euro werden in einem Angebot mit anderer Währung nie übernommen. Wechselt ein Entwurf die Währung, weil er einem Kunden zugeordnet wird, fallen Nachlässe und Preise von Hand weg.
- Welle 11 (24.12.):
  - Suche: Kennungen werden getrennt, wo Buchstabe und Ziffer aneinanderstoßen oder schon ein Trennzeichen steht; höchstens neun Muster je Wort, alle über den Index. Reine Wörter und reine Zahlen ohne Trennzeichen bleiben, wie sie sind.
  - Belege: Fläche und Gewicht je Stück stehen mit zwei Stellen, wenn Angabe × Stückzahl die gedruckte Summe ergibt, sonst mit drei; je Meter bleiben es zwei. Ausgegebene Belege ändern sich nicht, ihr PDF liegt im Dokumentenspeicher.
  - Sitzungen: Welche Konten sich geändert haben, merkt sich der Host im Speicher; das genügt bei einem Host je Installation. Nach einem Neustart wird jede Sitzung einmal geprüft.
  - Detailkalkulation: Bei mehreren Aufspannungen oder 3+2 Achsen steht die Lage eines Elements nicht fest; dann zählt das größte Maß des Rohteils. Ohne „Rohteil L“ gibt es für die Drehlänge nur einen Hinweis ab
    15 × Ausgangs-Ø. Bei Baugruppen genügt ein passender Zuschnitt.
- Welle 9, Verschnittplan (24.12.): Besäumrand 15 mm je Seite, Klemmrand ohne Angabe an der Säge 150 mm. Aufgefüllt wird nur mit Lagerplatten in fertiger Dicke: gehobelt nach dem Hobeln, sonst pressblank. Sie zählen
  bei der Empfehlung zwischen den Formaten nicht mit. Haben mehrere Artikel dasselbe Format, gilt die kleinste Artikelnummer. Testdatenpakete ergänzen nur: Schon angelegte Formen und Sägen bleiben, wie sie sind.
- Welle 9, Angebot (24.12.): Zwischen zwei angebotenen Mengen gilt der Preis der erreichten Stufe, der Listenpreis nur unter der kleinsten und über der größten. Mehr als angeboten wird je Stück nie teurer; ohne Listenpreis
  bleibt der angebotene, mit Bestätigung. Je Angebotsnummer gilt eine Bestellung; sie lässt sich immer wieder öffnen, auch wenn es eine neuere Version gibt. Ein neuer Zuschnitt übernimmt Werkstoff, Sorte, Farbe, Dicke
  und Oberfläche, aber keine Toleranz, Kanten oder Regenerat-Vorgabe; eine Alternative übernimmt alles. Eine neue Vereinbarung gilt vor einer bestehenden erst nach Bestätigung.
- Welle 8, Angebot (24.12.):
  - Freigabe nötig bei Wert über 10.000 €, Nachlass über 5 %, freiem Preis ohne Vergleich über 500 € je Mengenzeile, Gültigkeit über 90 Tage, anderer Zahlungsbedingung und immer unter der Preisgrenze; genau an der
    Grenze ist frei. Es zählt der höchste mögliche Wert mit Alternativen und Wunschpositionen. Bis auf Preisgrenze und Zahlungsbedingung einstellbar in OVA2; im Demomandanten ist die Grenze für freie Preise aus.
  - Ab Werk gibt nur der Administrator frei, Vier-Augen gilt auch für ihn (abschaltbar). Jeder niedrigere Preis und jeder neue Grund hebt die Freigabe auf. Ein höherer Preis hebt sie nicht auf, solange der
    Angebotswert höchstens 10.000 € beträgt oder nicht über den freigegebenen Wert steigt; darüber verfällt sie. Eine neue Version beginnt ohne.
  - Nachfassen 7 Arbeitstage nach dem Versand und 3 vor dem Ablauf. „Abgelaufen“ ist nur eine Anzeige. Zwischen zwei Staffeln gilt der Preis der erreichten Stufe. Einmalkosten folgen ihrem Teil. Dieselbe Bestellung ein
    zweites Mal ändert nichts. Die Migration rechnet Termine offener Angebote in Kalendertagen (9 und 5), weil SQL den Betriebskalender nicht kennt.
  - Eine Auftragssperre hält die Bestellannahme nicht an, verlangt aber einen Grund; gesperrt ist erst der Auftrag. „Kein Regenerat“ am Kunden bleibt eine Warnung; gesperrt wird, was an der Position selbst verlangt ist.
  - Bestellt der Kunde eine andere Menge, gelten dieselbe Platte, die Preise vom Angebotsdatum und derselbe Nachlass in Prozent. Ein Preis von Hand gilt nur für die angebotene Menge.
- Welle 8, Materialpreise (24.12.): Der spätere Beginn löst den früheren ganz ab; endet er, lebt der alte nicht auf. Ist ein genauerer Preis abgelaufen, gilt der allgemeinere mit Hinweis. Umgerechnete Preise haben sechs
  Nachkommastellen. Der Stand eines Richtpreises wird bei der Übernahme zum „gültig ab“. Selbst angelegte Rollen bekommen `preise.einsatz.sehen` nicht von allein.
- Welle 8, Verschnittplan (24.12.): Empfohlen wird, was alles deckt, dann kleinster Abfall, kleinste Fläche, wenigste Schnitte. „Bestmöglich“ bezieht sich auf die Zahl der Platten. Pressblanke Platten zählen nicht als
  fertige Dicke. Fertigteile werden beidseitig gehobelt, Zuschnitte nicht; beides änderbar. Der Kilopreis im Verkauf enthält den Verschnitt, deshalb ändert der Plan dort keinen Preis; in der Kalkulation ersetzt er den Satz von
  Hand (Abfall ÷ Zuschnitte, verwertbare Reste zählen nicht).
- Welle 8, Pressen (24.12.): Sorte und Farbe ändern die Presszeit nicht. Zyklus = Heizen + Halten + Kühlen + Entnahme, die Vorbereitung läuft nebenher. Zeit je Platte = Zyklus ÷ Etagen. Alle Demowerte sind erfunden.
- Welle 8, Abrundung (24.12.): In der Suche zählt als Dicke die Endstärke, sonst das erste Maß; die Zahl im Werkstoffnamen nicht. Die Toleranz am Artikel geht vor der Staffel, die an der Position vor beiden. Das PDF einer
  Preisliste wird nicht abgelegt; abgelaufene, ersetzte und zurückgezogene Listen gibt es nicht als PDF.
- Welle 7, Angebot und Toleranzen (23.12.):
  - Alternativen und Wahlpositionen lösen keine Zuschläge aus und zählen wie Einmalkosten nicht zum Mindestauftragswert. Ein Staffelangebot hat keine Summe, Zuschläge stehen dann als Satz bei den Konditionen.
  - Ein geholter Listenpreis bleibt, bis jemand Ware oder Menge ändert oder „Preise neu holen“ klickt. Ohne Stammsatz gelten Standardpreise und kein Mindestauftragswert. Gerechnet wird mit den Preisen von heute.
  - Der Mindestauftragswert gilt auch für Angebote aus Zeichnungsteilen; vor dem Ausgeben eines alten Entwurfs nennt ein Hinweis die Änderung.
  - Jede Dickentoleranz, die von der Vorgabe abweicht, verlangt am gehobelten Zuschnitt die Wahl der Platte, auch eine gröbere; die übliche Platte ist eine gültige Wahl. Die Wahl bleibt bei weiteren Änderungen stehen.
  - Preisregel und Herkunft sehen nur Benutzer mit Recht auf Preislisten. Ohne Angabe druckt der Beleg „Kanten sägerau“.
- Welle 7, Belegangaben (23.12.): Fehlende Lieferzeit, Durchwahl, E-Mail und fehlendes Eigentum sind Hinweise und halten nicht an. Zuschnitte heißen überall Länge × Breite × Dicke. Kunden mit anderer Sprache als Deutsch
  bekommen englische Belege, vorhandene Angebote bleiben deutsch. Eine freie Position mit Zeichnungsnummer gilt als Fertigteil. Summe, Konditionen und Schlusstext bleiben bei der letzten Position. OMB1 steht seit Welle 18 im Verzeichnis der Startseite.
- Welle 7, Preise (23.12.): Eine Vereinbarung gilt erst ab ihrer kleinsten Menge und nur für ihren Zeichnungsindex; bei Überschneidung zählt der spätere Beginn, bei gleichem die jüngere. Vereinbaren darf der Vertrieb ohne
  Freigabe, weil ein Beleg dahintersteht; eine Preisrunde (VK15) braucht das Freigaberecht.
- Welle 7, Nachkalkulation (23.12.): Regeln im [Konzept](konzepte/anfragebearbeitung.md) Abschnitt 10. „Neue Preise anbieten“ entsteht auch, wenn der Kalkulator von sich aus nachgerechnet hat.
- Welle 7, Leitungsübersicht (23.12.): Das Recht `vorgang.leitung.sehen` hat ab Werk nur der Administrator. „Diese Woche“ heißt ab morgen bis Sonntag, die drei Zahlen überschneiden sich nicht. Der Systemverwalter findet
  „Eigenes Passwort“ im Benutzermenü und „Installierte Module“ auf der Seite Update, nicht mehr als Kachel; so passt die Startseite ohne Scrollen.
- Welle 7, Lagerplatten (23.12.): **Dichte des gemischten Materials 0,94 g/cm³ angenommen** (Mitte zwischen PE 1000 und PE 500, das Verhältnis ist nicht bekannt), ebenso die Dichte der Platten, die in `Demo/Lagerplatten.cs`
  mit `DichteAngenommen` gekennzeichnet sind. Neuware ist die Sorte REIN, auch farbig.
- Welle 7, Regenerat (23.12.): Gespeicherte Schlüsselwerte, Spalten und API-Felder heißen weiter `rezyklat`. Die Migration ändert nur „(Rezyklat)“ in Artikelbezeichnungen; Belege, gesicherte Entwürfe und Kalkulationen behalten
  ihre Bezeichnung. Das Wort in den LEITPLANKEN ändert nur der Nutzer.
- Angebote (23.12.): Alle fünf Fragen im [Konzept](konzepte/angebot.md) 14 sind nach Empfehlung entschieden. Gebaut sind die Pakete 1 bis 3, Paket 4 ist offen.
- `preise` Paket 1 und Mindestauftragswert (23.12.):
  - Es gilt die höchste freigegebene Version mit „gültig ab“ bis zum Stichtag. Ist sie abgelaufen, lebt eine ältere nicht wieder auf; nach einem Rückzug gilt die vorige wieder.
  - Listen gleichen Rangs: spätere Gültigkeit vor höherer Nummer; was der einen fehlt, liefert die nächste. Ein eigenes Blatt des Kunden geht immer vor dem seiner ersetzten Nummer, auch wenn dieses später beginnt.
  - Dickengrenzen zählen beidseitig mit, der engste Bereich gewinnt. Ein gehobelter Zuschnitt wird mit dem Gewicht der Platte vor dem Hobeln berechnet. Fremde Währung wird gemeldet, nicht umgerechnet.
  - Mindestauftragswert immer in Euro. Ein eigener Wert von genau 250 € bleibt ein eigener und folgt dem Standard nicht. Auffüllen und Belegzeile kommen mit `preise` Paket 2.
  - Den Stichtag übergibt der Aufrufer; dass der Bestelleingang zählt, setzt später `auftrag` um. `kalkulation` rundet bis `preise` Paket 4 selbst.
- Kalkulation Paket 4 (23.12.):
  - Teile gehen mit Herstellkosten ein, ohne Materialzuschlag; Verwaltung, Vertrieb, Gewinn und Skonto rechnet nur die oberste Baugruppe. Kaufteile sind Materialpositionen.
  - Rüsten zählt je Teil und Los der Baugruppe einmal, steckt ein Teil an mehreren Stellen, je Stelle. Separate Einmalkosten zählen je Teil einmal.
  - Teile mit freigeben: dieselben Rechte und Prüfungen wie einzeln; jedes Teil braucht Artikel und Index. Teile, die schon freigegeben sind, bleiben unberührt.
  - Ein verwendetes Teil lässt sich verwerfen, nicht löschen. Zeiten aus einem Kostenbaustein gelten als geschätzt.
- Belegdienst (23.12.):
  - Briefkopf und Texte pflegt ab Werk nur der Administrator (`druck.vorlage.aendern`). Ein neuer Mandant beginnt mit leerem Briefkopf.
  - Je Belegversion ein eigener Dateiname; derselbe Name mit anderem Inhalt wird abgelehnt. Der Text eines Kunden geht vor dem allgemeinen. Das Logo wird sofort gesichert, der übrige Briefkopf mit Strg+S.
  - **Fachkundig prüfen, vor dem ersten echten Beleg:** Pflichtangaben, Wortlaut der Texte, Aufbewahrungsfristen und ob die Ablage dafür genügt. OVT1 weist darauf hin.
- KA12 und A3 (23.12.):
  - Staffel: „ab Menge“ gilt einschließlich und für die ganze Menge des Loses. Dass eine größere Menge billiger wäre, sagt das System nicht.
  - Ein Lieferant je Kalkulation, gewählt bei der Losgröße; ist er bei anderen Mengen nicht der günstigste, steht das dabei.
  - Fehlte beim Vorschlag Gewicht oder Fläche, wird er wiederholt, sobald die Angabe da ist. Eine vollständige oder eigene Wahl ändert sich nie von selbst.
  - Zeiten aus einem Ähnlichteil zählen als geschätzt. Material kommt nur mit, wenn noch keines dasteht.
  - Sammeländerung: höchstens 200 Positionen; freigegebene und fremde bleiben stehen und werden genannt. „Nicht nötig“ zur Oberfläche gilt je Browser.
  - KA14 steht seit Welle 18 für jeden auf der Startseite, der Kalkulationen sieht.
- 11b Überführung (23.12.):
  - Einlesen (BP08) und Zuordnen (BP09) hat ab Werk nur der Administrator; beides ist in PFCG zuweisbar. Klären eines Konflikts verlangt `material.artikel.aendern`.
  - Bestandskunden legt der Import als Interessent an; „vollständige gleich aktiv anlegen“ ist ein bewusster Haken. Gleich ist dieselbe Buchungsnummer oder derselbe Name am selben Ort, alles Ähnliche ein Prüffall.
  - Die Rücknahme hebt nur die Zuordnung auf; ein beim Klären gesperrter Artikel bleibt gesperrt.
  - Ist der Partner einer Anfrage inzwischen als Stammsatz gesperrt, lassen sich keine weiteren Teile übernehmen; die Meldung nennt den Grund.
  - Strg+S in MM05 während des Auslesens: angelegt wird danach von selbst, außer ein vorbelegter Wert ist unsicher oder jemand schreibt weiter.
- A2 Anfragemappe (23.12.):
  - Rechte `kalkulation.anfrage.sehen` und `.aendern` (Konzept: anzeigen, pflegen); Vertrieb, Kalkulator und Arbeitsvorbereitung haben beide. „offen“ ist als Indexwert reserviert.
  - Die Kalkulation entsteht beim ersten Sichern der Position. Der Kunde steht fest, sobald Teile erfasst sind: Er gehört zum Schlüssel der Vorartikel.
  - Die Angebotsfrist meldet sich zwei Arbeitstage vorher; für neue Anfragen gibt es keine Aufgabe an die Kalkulation. `IAnfragemappe` und ein Ereignis „Anfrage kalkuliert“ kommen mit `angebot`.
- A5 Zeichnungen auslesen (23.12.):
  - Eine Zeichnung ohne Index wird nie von selbst „offen“; eine Taste genügt, ohne sie geht das Übernehmen nicht weiter. Bei einer eingefügten Liste ohne Index bleibt es beim Hinweis.
  - Der Eingang gehört dem, der hochlädt, auch der Administrator sieht ihn nicht. Drei Tage Frist, damit eine am Freitag begonnene Anfrage bis Montag hält.
  - Nummer und Index entscheiden, was ein Teil ist. Unsicher Gelesenes führt zwei Zeichnungen nie zusammen; ein STEP gehört zur Zeichnung mit gleichem Namen oder gleicher Nummer.
  - Was der Benutzer oder seine Liste eingetragen hat, ändert das Auslesen nicht; die Abweichung steht zur Wahl.
  - Gelernt wird beim Übernehmen, höchstens drei Sekunden je Datei; gelingt es nicht, gilt die Übernahme trotzdem. Schlüssel ist die Partnernummer, sonst der Name des Kunden.
- 8 Kalkulation Paket 3 (22.12.):
  - Zum Freigeben genügt ein Index in Arbeit; ein Vorartikel hat noch keinen freigegebenen. Der Kalkulator gibt Preise frei, nicht Zeichnungen.
  - Archivieren verhindert nur eine Version in Arbeit, Löschen jede Version. Freigegebene und abgelöste Versionen löscht niemand, auch nicht der Administrator.
  - Hinweis auf alte Materialpreise ab 90 Tagen, großer Abtrag ab 10 mm; beides fest im Programm (Abtrag pflegbar mit der Technologie Hobeln).
  - Zeit je Zuschnitt zählt die Zuschnitte der ersten Zuschnittposition. Aufgabe „Preis weitergeben“ verschwindet nach 30 Tagen von selbst.
  - `kalkulation.preisgrenze.sehen` haben Kalkulator und AV, der Vertrieb nicht.
- 11a Geschäftspartner (22.12.), auch Abweichungen vom Konzept; die fünf Punkte aus dessen Abschnitt 12 sind bestätigt:
  - Zusätzliche Rechte `partner.stamm.loeschen` (Löschen, Anonymisieren) und `partner.bedingung.aendern`, beide nur Administrator.
  - Steuerangaben, Buchungsnummern und Sperrgründe gehören zu den Konditionen; dass gesperrt ist, sieht jeder, der Partner sieht. Dokumente am Partner sieht nur, wer Konditionen sieht
    (Rahmenverträge nennen Preise); Packvorschriften für die AV brauchen später eine eigene Regel je Dokumentart. Telefon und E-Mail der Firma hängen am Feldrecht der Ansprechpartner.
  - Neue Kunden bekommen Zahlungs- und Lieferbedingung vorbelegt, Lieferanten nicht.
  - Eine Vorgabe gilt für den Kunden, eine Lieferadresse oder einen Artikel, nie für zwei davon. „Rezyklat erlaubt“ verlangt eine Quelle, Entfernen immer einen Grund. Fehlt die
    Lieferadresse und verlangt nur eine Adresse „kein Rezyklat“, ist das Ergebnis zulässig mit Hinweis.
  - Eine falsche Prüfziffer der USt-IdNr. wird abgelehnt (DE, AT, BE, DK, FI, IT, LU, PL; sonst nur der Aufbau).
  - Der Ablauf einer befristeten Sperre löst kein Ereignis aus. Eine Liefersperre erlaubt den Auftrag mit Warnung.
  - Aktive Partner werden nie gelöscht, auch ohne Belege. Anonymisieren gibt es erst an inaktiven Ansprechpartnern. Mindestrestlaufzeit („Kann“) ist nicht im Katalog.
  - Die Kundenfelder schlagen den **Kurznamen** vor: So heißen die Kunden in den vorhandenen Artikeln; der volle Firmenname ergäbe zur selben Zeichnung einen zweiten Artikel.
- Datenbankverbindungen (23.12.): Endpunkte mit zwei Verbindungen bekommen höchstens ein Drittel des Pools und warten bis zu 10 s, danach 503. Schreibende Anfragen wiederholt die
  Oberfläche nie selbst, auch wenn nichts gesichert wurde.
- 5b Fräsen (22.12.):
  - Schnittwerte, Fräserklassen, Neben- und Wechselzeiten sind Startwerte aus üblichen Bereichen, an keinem echten Teil geprüft. **Vor Angeboten mit ein paar nachkalkulierten Teilen
    abgleichen** (Kalibrierfaktor in CR02). Die Migration ersetzt nur Zeilen mit Herkunft „Richtwert“.
  - Alle Teile einer Aufspannung werden mit einem Werkzeug bearbeitet, bevor gewechselt wird; beide Aufspannungen haben gleich viele Teile.
  - Reicht die Leistung nicht, rechnet Fräsen mit kleinerem Vorschub weiter; Drehen warnt nur.
  - Werkstückwechsel: Vorgabe am Arbeitsplatz und Richtwert gelten je Zuschnitt, die Eingabe an der Aufspannung für alle Zuschnitte zusammen.
  - Innenkontur rechnet die Konturlänge statt der kürzeren Mittelpunktbahn, mehrere Umläufe außen alle mit der Bahn am Fertigmaß.
  - Die Vakuumplatte steht als L × B am Arbeitsplatz und zieht um, sobald Betriebsmittel Maße haben.
- 9 Dokumente (22.12.): siehe [Konzept](konzepte/dokumente.md), „Festlegungen“. Inhalte liegen in der Datenbank. Dokumente an der Kalkulation sieht nur, wer Kosten sieht.
  Leitplanken F2, F3 und F14 können in „Absicherung“ jetzt Tests nennen (Änderung nur durch den Nutzer).
- 9a Aufgaben und Automatik (22.12.):
  - „Artikel freigeben“ entsteht nur, wenn einem Vorartikel **alles außer der Freigabe** vorliegt oder ein freigegebener Artikel einen Index in Arbeit hat; sonst erzeugte jede Anfrage
    eine Aufgabe. Mit `auftrag` enger fassen: erst, wenn ein Auftrag wartet.
  - Arbeitszeit 7 bis 15 Uhr ohne Pausen, je Mandant in SM36; Fristen nach Schichtmodell mit dem Werker-Terminal.
  - Ohne Rollen Meister, AV-Leitung, Vertriebsleitung und Geschäftsführung endet jede Eskalation beim Administrator. Sie fügt eine Rolle hinzu, die bisherige behält die Aufgabe.
  - Selbst erledigende Aufgaben lassen sich von Hand nur mit Begründung abschließen und kommen für denselben Anlass nicht wieder.
  - Neue Fristen gelten für neue Aufgaben; eine neue zuständige Rolle nimmt die offenen mit.
  - Die Herkunft steht im Benutzernamen `system (Automatik <Kennung>)`, nicht in eigener Spalte; nachrüsten geht ohne Datenverlust.
  - Anbindung über Vertrag statt Ereignis: ein Modul abonniert sein eigenes Ereignis nicht, und `vorgang` kennt kein höheres Modul.
- 7b Lange Listen (22.12.):
  - 100 Zeilen je Seite, höchstens 200 je Anfrage; blättern statt endlos nachladen, damit Seite und Adresse zusammenpassen und Drucken und Tastatur berechenbar bleiben.
  - Suche, Filter, Sortierung und Seite ersetzen den Verlaufseintrag: „Zurück“ führt aus der Liste heraus, nicht durch jeden Tastendruck.
  - Kleine Stämme (Arbeitsplätze, Werkstoffe, Betriebsmittel, Benutzer, Schemata, Einheiten) bleiben ungeteilt; Gründe stehen in `ListenendpunktTests`.
  - Sortieren nach einem verborgenen Feld ist verboten (403) statt still ignoriert: schon die Reihenfolge verriete die Preise.
  - `/api/system` bleibt unkomprimiert (Anmeldung, Sitzung, Benutzer; Angriff über die Länge komprimierter Antworten), alles andere nicht.
- 7a Update über die Oberfläche (22.12.):
  - Eigener Windows-Dienst statt Zeitgeber: er räumt nach einem Stromausfall vor den Hosts auf, meldet Fortschritt und Lebenszeichen.
  - Das Recht allein genügt nicht, der Benutzer muss Systemverwalter sein: ein Update betrifft alle Mandanten. Demobenutzer nie, ihre Passwörter sind bekannt.
  - Den Vorlauf zählt der Host; ohne Vorlauf sind es trotzdem 30 s, damit jeder offene Browser den Hinweis bekommt. Stand TW-ERP zum Termin still, verfällt
    das Update nach 5 Minuten, statt später zu überraschen.
  - Gesperrt wird die Oberfläche ab der Sicherung: spätere Eingaben gingen bei einem Rückfall verloren.
  - Der Betriebsdienst übernimmt eine Version für sich erst, wenn sie in Prod läuft (ohne Prod: in Dev).
  - Alle Releases sind bisher Vorabversionen; die Seite kennzeichnet sie, sperrt sie aber nicht für Prod (Konzept 4.3 kommt mit Paket 2).
- `einrichten` setzt seit 7a die Dateirechte der ganzen Installation (22.12.): Ordner unter `C:\` erben Änderungsrechte für jeden angemeldeten Benutzer, das betraf
  Programme, Datenbankdateien und Sicherungen. War die Wurzel offen, entfernt es außerdem unbenutzte Releases.
- Rückspielen leert vorher alle Schemas der Umgebungsrolle (22.12.): `pg_restore --clean` allein scheiterte, sobald die neue Version eine Tabelle angelegt hatte.

- R2 Fehler aus dem Praxisweg (22.12.):
  - Löschen geht in den ersten 24 Stunden, solange der Artikel nie zum Auftrag freigegeben, nicht erneut angefragt und nirgends verwendet ist. Das gilt auch für einen
    in MM01 angelegten Artikel, der dort gleich als freigegeben entsteht: ein Tippfehler soll keine Nummer für immer belegen. Danach nur Sperren oder Archivieren.
  - Abweichende Werte übernimmt, wer den Vorartikel berichtigen darf: der Erfasser, Kalkulation und Arbeitsvorbereitung. Andere im Vertrieb sehen sie nur.
    Gemeldet wird auch eine andere Bezeichnung; leere Angaben zählen nicht als Abweichung. Das Verfahren wechselt nur innerhalb der Artikelart (Nummernkreis).
  - Der Index lässt sich nicht berichtigen, ein anderer Stand ist ein neuer Index. Gesperrte Vorartikel berichtigt niemand, erst entsperren.
  - Zugeordnet wird ein Werkstoff nur, wenn die Angabe genau seine Nummer oder einen seiner Namen nennt; „C45 (1.0503)“ ist ein Vorschlag mit einem Klick. Ein
    Zustand (+QT, T6) zählt als Abweichung. Bei Baugruppen bleibt der Werkstoff freiwillig, der Text wird trotzdem gespeichert.
  - Ein gesperrter Werkstoff verhindert das Erfassen nicht mehr: der Text bleibt, zugeordnet wird er nicht.
  - Erfasser älterer Vorartikel kommt aus dem Änderungsprotokoll; ohne Eintrag berichtigen nur Kalkulation und Arbeitsvorbereitung.
- Automatisierung (Nutzer 22.12.2026): Regelbasierte Automatiken aus [automatisierung.md](konzepte/automatisierung.md) kommen mit dem Modul, das ihre
  Daten führt. **Lokale KI ist zurückgestellt** (Hardware fehlt); die Einträge, die sie brauchen, bleiben im Katalog, werden aber nicht
  eigens vorbereitet. Ist-Zeiten für Richtwerte nur je Arbeitsplatz und Arbeitsgang, ohne Personenbezug.
- 5a Detailkalkulation je Technologie (22.12.), auch Abweichungen vom Entwurf:
  - Bei genau einer Technologie am Arbeitsplatz steht sie nur im Titel; die Auswahlzeile erscheint erst bei mehreren, bei freier Wahl oder wenn das Detail nicht passt
    (der Entwurf zeigte alle, die unpassenden ausgegraut).
  - Drehen setzt den Bedienanteil des Arbeitsgangs nicht: 0,5 mit Stangenlader bliebe sonst nicht stehen und der Preis stiege beim Übernehmen.
  - Bestand: eine Gruppe bekommt die Technologie nur, wenn sie genau so heißt (z. B. „Drehen“); „Blech“ oder „Drehen CNC“ bleiben leer und zeigen „Technologie fehlt“.
  - „Sonstige“ (nur Zeitvorgabe) steht am Arbeitsplatz allein. Demo: Entgraten ist „Sonstige“, Fräsen 5-Achs kann auch Bohren.
  - Werkstoffgruppe und Schneidstoff sind Pflicht und bleiben leer, bis der Kalkulator wählt; rot werden sie erst, wenn ein Element sie braucht.
  - KA11 zeigt die Auswahl „Tabelle“ erst, wenn eine Technologie eigene Richtwerttabellen mitbringt (Drehen nutzt nur die Schnittwerte).
- N3 geführte Artikelanlage (22.12.), auch Abweichungen von Entwurf und Konzept:
  - Nach der Wahl zeigt der Schritt Werkstoff nur noch die gewählte Zeile, damit Sorte und Farbe gleich darunter stehen. Das Nummernfeld bei den Angaben entfällt (steht in der
    Vorschau). Kacheln im Raster 3 × 3 in der Größe der Startseite.
  - Bei Baugruppe, Handelsware und Hilfsstoff ist der Schritt Werkstoff freiwillig und bleibt sichtbar, mit dem Hinweis „einfach Weiter“; Pressplatte, Extrusionsprofil, Spritzgussteil,
    Granulat, Eigenmischung und Mahlgut bieten nur Kunststoffe an (Filter, keine Prüfung).
  - Sorten hängen am Werkstoff und ändern sich mit ihm (eine Version, ein Protokoll, Rechte wie Werkstoff ändern). Verwendete Sorten: Name fest, sperren statt löschen, und die Einordnung
    darf keinem Artikel widersprechen, der sie trägt.
  - Migration in allen Mandanten: jede Sorte, die ein Kunststoffartikel als Text trägt, wird Stammsatz; Neuware nur „REIN“, wenn alle Artikel damit Neuware sind. Artikel
    bleiben unverändert, auch ein als Neuware geführtes „Schwarz“; erst eine Änderung an Werkstoff, Sorte oder Kennzeichen wird geprüft.
  - Einordnung einer Kunststoffsorte (Regel des Nutzers): steht sie im Sortenstamm, gilt deren Kennzeichen; sonst ist REIN als eigenes Wort Neuware und alles andere Rezyklat.
    In MW02 ist der Haken „Neuware“ für „REIN“ vorbelegt und änderbar. MM01 legt keine Sorten an.
  - Ein zugekauftes Halbzeug oder Fertigteil aus Kunststoff ohne Sorte gilt weiter als Neuware (Sorte ist dort Kann); das Feld sagt es.
  - Dickentoleranz (± mm) und Kantenausführung gibt es laut Konzepttabelle nur am Standardzuschnitt, Vorgabe „sägerau“; für Platten kommt die Toleranz mit Plattenpressen.
  - Der Dublettenhinweis zählt gesperrte Artikel und Vorartikel mit, archivierte nicht; Profile unterscheidet zusätzlich das Metergewicht.
  - Vorartikel: Strg+S sichert zwischen, freigegeben wird erst im letzten Schritt; vorgewählt ist der jüngste Index in Arbeit, die Freigabe braucht dafür auch `material.index.freigeben`.
    Wer nicht freigeben darf, kommt aus MM05 weiter in den Artikel (MM02/MM03).
- N1/N2/A1 Nummernkreise, Artikelarten, Vorartikel (22.12.), auch Abweichungen von den Konzepten:
  - Umnummerierung nur im Demomandanten 900, einmalig beim ersten Start mit Demodaten und ohne Zurücksetzen: auch eigene Testartikel dort
    bekommen neue Nummern, die alte bleibt als Altnummer suchbar, das Protokoll nennt sie. In allen anderen Mandanten behält jeder Artikel
    seine Nummer. Dort setzt die Migration nur Art und Vorlage; „Teil“ wird Fertigteil ohne Vorlage und kann sie einmal nachtragen. Felder,
    die eine Vorlage heute verlangt und dem Bestand fehlen, dürfen beim Ändern weiter fehlen.
  - Ein Artikelkreis springt nicht hinter eine vorhandene Nummer in seinem Bereich, sondern überspringt belegte Nummern einzeln. Sonst
    würde eine handvergebene 59999999 den Kreis auf einen Schlag leeren. Aus demselben Grund zieht ein Import den Kreis nicht nach.
  - Das Import-Recht heißt `material.artikelnummer.vorgeben` (Leitplanke T11: drei Segmente). Es fehlt auch der Rolle Administrator
    (Merkmal `NurGezielt`) und wird über eine eigene Rolle vergeben.
  - Der Kreis der Kalkulationen bekommt keinen Bereich (Auftrag: bestehende Kreise laufen unverändert); in SNRO nachtragbar.
  - Erster Zeichnungsindex: ohne `material.index.freigeben` bleibt er „in Arbeit“. MM01 legt weiter freigegebene Artikel an; das Ereignis
    `ArtikelFreigegeben` entsteht nur beim Übergang aus dem Vorartikel.
  - Archivieren geht auch für freigegebene Artikel (Endpunkt), aber nur ohne Chargen und Belege; die Frist zählt ab der letzten Anfrage oder
    Änderung. MM05 öffnet, wer Vorartikel anlegen darf (Vertrieb, Kalkulator, AV); archivieren und die Frist ändern darf die AV.
  - Eine Charge darf dünner sein als die Nenndicke ihrer Platte (gehobelter Zuschnitt), nie dicker.
  - Nach N3 verschoben: Sortenstamm (die Regel „Sorte REIN = Neuware“ bleibt), Toleranz und Kantenausführung am Zuschnitt,
    Hersteller-Teilenummer. „Bestellter ≠ kalkulierter Index“ kommt mit Kalkulation Paket 3.
  - Der Knopf zum Aufheben einer Sperre heißt am Artikel „Entsperren“, weil „Freigeben“ jetzt die Freigabe des Vorartikels ist.

- G2 Kalkulationsseite (22.12.), auch Abweichungen vom Entwurf:
  - Nebeneinander stehen Arbeitsgänge und Schema erst ab 1.600 px Seitenbreite. Darunter (1280, 1500 px) nehmen die Arbeitsgänge die volle Breite, Schema und Staffel
    folgen darunter; der Preis bleibt im feststehenden Kopf sichtbar. Im Entwurf blieb es bei 1500 px nebeneinander, das war die Ursache des Überlaufs. Ohne Recht
    auf Kosten (schmalere Tabelle) steht die Staffel schon ab 1.000 px daneben.
  - Meldungen zum Sichern stehen auf dieser Seite im feststehenden Kopf statt über dem Formular: wer unten in der Tabelle sichert, sähe sie sonst nicht.
  - Tab läuft nur über Eingaben; Aufklappen, Detail und Entfernen haben Tasten (F2, F6, Strg+Entf) und bleiben mit Maus und Screenreader erreichbar. Pfeil ab
    öffnet im Feld Arbeitsplatz weiter die Auswahlliste (Baustein G1), Enter geht dort zur nächsten Zeile. Enter in der letzten Zeile führt zum Knopf „hinzufügen“.
  - Einfg fügt hinter der Zeile mit dem Fokus ein (Nummer dazwischen, „0015“), sonst am Ende. Entfernen fragt nur bei Zeilen mit Inhalt.
  - Beim Fremdarbeitsgang gelten Lieferzeit und Lieferant als sichtbare Nebenwerte, die Zeile klappt damit von selbst auf. Beträge unter „€“-Köpfen ohne €-Zeichen.
  - Die Kurzfassung des Rechenwegs („4 Arbeitsgänge · 55 min“, „4 Arbeitsgänge · 50 × 4,92 min“) bildet die Oberfläche aus dem Text des Rechenkerns; Rechenkern
    und Schnappschuss sind unverändert.
  - „Rüsten/Laufen teilen“ gilt für das ganze Schema. Geteilt rechnet gleich (Eigenschaftstest, Unterschied höchstens in der letzten Rechenstelle); stehen Teile in
    verschiedenen Zeilen, ist der Schalter gesperrt, weil Zusammenfassen das Schema ändern würde.
  - Stilllegen = Status „Abgelöst“ ohne Nachfolger, nur für aktive Schemata ohne Kalkulation und nicht für die Vorgabe (409 mit Grund); zurück über „Neue Version“.
  - Alte Protokolleinträge bleiben unverändert gespeichert; leere Felder neuer Kindzeilen blendet die Anzeige aus.

- G1 GUI-Rahmen (22.12.):
  - Kopfleiste: Ursache des toten Klicks ist UI5 selbst – die ShellBar meldet `onLogoClick` nur, wenn ein Bild im Logo-Platz liegt. Statt eines
    Ersatzbilds steht im Platz `startButton` ein eigener Link. Kein Tastenkürzel zur Startseite: Alt+Pos1 öffnet in Chrome, Edge und
    Firefox die Startseite des Browsers; es bleiben Tab (erstes Ziel), `/n` im Transaktionscode und die Pfadanzeige.
  - Pfadanzeige zeigt die Titel aus dem Manifest wörtlich („Artikel ändern MM02“ statt „Artikel MM02“ im Entwurf); dafür heißen MW02
    „Werkstoff ändern“, SU3 „Eigenes Profil“ und SCC4 „Mandanten“. Der Bereich ist der Modulname und kein Link (keine Bereichsseiten).
  - „Zuletzt bearbeitet“ = zuletzt geöffnete Objekte (auch nur angesehene), im Browser je Benutzer und Mandant als Art und Nummer. Die
    Bezeichnungen holt die Startseite aus den Listen des Servers: keine Tabelle, keine Migration, keine Bezeichnung bleibt nach dem Abmelden zurück,
    Rechte und Löschungen wirken sofort. Nachteil: je Browser eigene Liste, bei sehr großen Beständen besser ein eigener Endpunkt.
  - SM01 „Module“ ohne Recht (Version hilft jedem bei Rückfragen, die Daten kamen schon bisher mit `ich`); in der Startseite steht es nur bei dem, der Benutzer verwaltet.
  - Auswahlliste: Tab übernimmt den markierten Eintrag; ein unvollständig getippter Text verfällt beim Verlassen, bei Nummernfeldern bleibt er stehen
    und wird wie bisher am Feld gemeldet. Pos1/Ende springen bei offener Liste in der Liste, nicht im Text.
  - Löschen fragt jetzt überall, auch bei Schichtmodell, Gruppe, Kalendereintrag und Index in Arbeit (vorher sofort). Esc in MSC1/MSC2
    fragt nur bei Änderungen; die Leitplanke B4 bleibt unverändert.
  - Startfokus nicht auf der Startseite, nicht auf Touch, nicht in der Anzeige und nicht auf Felder unter dem Falz.

- R1 Funde der AV-Testrunde (22.12.):
  - Chargen: Das Konzept ließ Überbuchung bewusst zu (Kern-Datenmodell 4.2 Regel 4, „harte Prüfung mit dem Lager“); seit
    der Testrunde prüft schon die Charge, die Regel ist dort nachgeführt. „Nicht verwendet“ = Entstehung − Bezüge der
    Folgechargen in kg und in der Einheit der Charge; was ohne Folgecharge entnommen wurde, kennt erst `lager`. Bis 1 g
    über dem Rest gilt als Rundung und wird gekürzt. Vor R1 überbuchte Bezüge bleiben ohne Grund änderbar, solange sie
    nicht wachsen; ein eingetragener Grund lässt sich nicht löschen, solange die Charge überbucht ist. Eine schwerere
    Folgecharge ist nur ein Hinweis (Beschichtung, Einlegeteile), kein Verbot.
  - Suche: Leerzeichen zählen nirgends, ein Wort kann deshalb über eine Wortgrenze im selben Feld treffen („10c“ findet
    „Teil 10 C45“), nie über zwei Felder. „40 × 40“ bleibt ein Wort. Bei gleichem Kurznamen gewinnt der nicht gesperrte
    Werkstoff; gesichert wird immer die Nummer.
  - Zuschläge: Das Recht `kalkulation.zuschlaege.aendern` schützt die Satzübersteuerungen und bei gesicherten
    Kalkulationen den Wechsel von Schema oder Schemaversion (andere Zuschläge). Neue Kalkulationen dürfen jedes aktive
    Schema mit dessen freigegebenen Sätzen nehmen. Kopiert jemand ohne das Recht eine Kalkulation mit übersteuerten
    Sätzen, gelten die Schemasätze und eine Meldung nennt die Zeilen. Stundensätze am Arbeitsgang darf die AV
    übersteuern (Arbeitsgang, kein Zuschlag).
  - Rollen: Der Start gleicht nur mitgelieferte Rollen ab, eigene bleiben unberührt. Eigene Rollen, die Kalkulationen
    ändern dürfen (Kopien des Kalkulators), brauchen „Zuschläge und Gewinn ändern“ deshalb einmal von Hand (PFCG).
  - Ungesichert: verglichen wird mit dem geladenen Stand, zurückgeänderte Eingaben und reine Vorbelegungen (Vorlage,
    Vorschlagswerte) sind keine Änderung. Formulare sind gesperrt, bis der Satz geladen ist (frühe Eingaben überschrieb
    sonst die Antwort des Servers; Ursache eines zweiten Wacklers in SU01).

- Artikelanlage (21.12., Empfehlungen, nicht einzeln bestätigt): Kunden-Sachnummer ist bis `partner` ein Feld am Artikel; keine Unterkreise je Gruppe; beigestelltes Material über den Eigentümer an der Charge, im Bestand mitgeführt ([Lager](konzepte/lager.md) 6); Wechsel der Artikelart = neuer Artikel, alter gesperrt mit „ersetzt durch“. Demo-Umnummerierung einmalige Ausnahme von F13.
- Detailkalkulation je Technologie (21.12., Empfehlungen, nicht einzeln bestätigt): mehrere Technologien je Arbeitsplatz mit Haupttechnologie; Sägen und Plattenpressen vor Blech; Maschinen- und Personenzeit getrennt.
- Anfragebearbeitung (21.12.): Kunde am Vorartikel und an der Anfragemappe ist bis `partner` Freitext, Zuordnung zu Partnernummern einmalig über eine Zuordnungsliste. Zuschläge/Gewinn ändern, Löschen und Freigeben bleiben beim Kalkulator.
- Umgebungswahl (2f, 21.12.): Statt UI5 SegmentedButton zwei Segmente als Liste in einer `nav` „Umgebung“: die
  aktuelle Umgebung als markierter Text (`aria-current`), die andere als gewöhnlicher Link – eine Wahl ist ein
  Seitenwechsel, Tastatur und Screenreader verhalten sich wie bei jedem Link. Der Link führt auf die Startadresse der
  anderen Umgebung (deren Anmeldeseite) ohne Abfrage oder Anker, nichts wird mitgegeben. Eine ungültige
  `Umgebung:Partner:Adresse` verhindert den Start (wie eine unbekannte Kennung). `twerp-betrieb` überschreibt eine
  vorhandene Partnerangabe nie (Server mit HTTPS-Adressen von Hand). Der Host liest die Angabe nur beim Start: Dev
  wird nach dem Nachtragen neu gestartet, Prod aus einem Dev-Ablauf nie (Hinweis; Prod übernimmt beim nächsten
  Neustart bzw. Update). Bestehende Installationen bis 2026.12.2: das alte Werkzeug kennt den Partner nicht, also
  nach dem Update einmal das neue `einrichten --umgebung prod` (siehe BETRIEB.md). Mit eigenem Umgebungsnamen zeigt
  der Dev-Hinweis diesen statt „Entwicklung“.

- Anmeldeseite Variante A (2g, 21.12.), Abweichungen vom Entwurf: Der Hinweis „Entwicklung · Version …“ in der
  Kopfleiste bleibt (Vorgabe), in Dev steht die Version damit in Kopfleiste und Fußzeile der Karte. Das Badge zeigt
  sich bei jeder Umgebung prod/dev, auch ohne Partnerumgebung (Verwechslungsschutz), ohne Umgebung (Entwicklung am
  Arbeitsplatz) fehlt es. Der Fehlertext behält die Server-Meldung („… falsch, oder das Konto ist gesperrt bzw.
  deaktiviert.“, gleich für falschen Namen und falsches Passwort) und ergänzt Umgebung und „Passwort neu eingeben“;
  Restzeit einer Sperre bleibt offen (Backend unverändert). Mandant `maxlength` 10 statt 3 (Nummer bis 10 Zeichen).
  Hilfetext der Umgebungswahl „Jede Umgebung hat eigene Benutzer, Passwörter und Daten.“ (passt in eine Zeile).
  „Dunkle Darstellung“ bleibt an ihrer Stelle in der ShellBar (UI5-Inhaltsbereich), nicht ganz rechts. Offen aus dem
  Gutachten: „Anzeigen“ auch in der Ersteinrichtung, Dev-Favicon-Farbe aus `--warning`, `tw-input-short` in MM01/
  Charge (gleiche Breitenfrage wie beim Mandanten, jetzt per `Field short` lösbar).

- Betriebsmittel und Energie (Paket B2, 21.12.): Leistung ist eine eigene Dimension im Kern (W, kW; Produkt mit der Zeit
  über `Leistungsrechnung.Energie`, F7), sonst stünde die Einheitenrechnung im Modul. Der Arbeitsplatz eines
  Betriebsmittels ist als Nummer gespeichert (gleiches Schema, lesbares Protokoll), ein Arbeitsplatz mit zugeordneten
  Betriebsmitteln ist nicht löschbar (409). Nur eine feste Zuordnung statt einer Liste „passt auf“. Status verfügbar/
  in Wartung/extern/gesperrt/ausgemustert; Frist als ein Datum, „bald fällig“ 30 Tage vorher; Überfälliges
  bleibt einsetzbar mit Warnung (Prüfmittel nicht, sie liegen seit Welle 17 im Modul `pruefmittel`). Kunde bis `partner` als
  freier Text (z. B. „Demokunde 10001“), bei „Eigen“ geleert. Standmenge in Anzahl, Zeit oder Länge. Energiebedarf je
  Energieart eine Zeile mit einer Einheit; Betrieb leer = Anschlussleistung (vorsichtig), Bereitschaft leer = 0.
  Druckluft als kWh Verdichterleistung mit Preis je kWh (samt Verlusten). Energiepreise nutzen den Kernel-`Preis`
  (Betrag je Preismenge in kWh oder Wh); Rechte `stammdaten.sehen/aendern`, der Preis selbst Feldrecht `saetze.sehen`
  (Pflege ohne es → 403, damit niemand Preise blind überschreibt). Energieart eines Preises ist nach dem Anlegen fest.
  `ArbeitsplatzInfo.StundensatzEuro` bleibt Maschine + Lohn; die Kalkulation nutzt die Energie noch nicht (Auftrag).
  Keine eigene Kachel für OP4E (Link aus CR02, T-Code), damit das Launchpad nicht scrollt.
- Kern-Datenmodell nach `docs/konzepte/kern-datenmodell.md` (21.12.): Mengen im Kern, neues Modul `material` (Werkstoff, Halbzeugform, Artikel-Minimum, Charge/Genealogie, Zeugnis), Betriebsmittel und Energie in Fertigungsplanung (seit 2d: `ressourcen`). Vom Nutzer bestätigt (21.12.): direkt rückgeführter Anguss zählt als Rezyklat; kg von Platten/Zuschnitten berechnet aus Maß und Dichte; Chargenpflicht Metall nur wenn gefordert (Schalter je Artikel).
- Benutzerverwaltung nach Konzept `docs/konzepte/benutzerverwaltung.md` (21.12.): Cookie-Sitzung mit SameSite=Strict, CSRF-Schutz über Pflichtkopf `X-TW-Anfrage` + `Sec-Fetch-Site` statt Antiforgery-Token (gleichwertig für eine SPA im Firmennetz). Demobenutzer mit bekannten Passwörtern nur im Demomandanten; bei Serverinstallation Demobenutzer sperren bzw. Passwortwechsel erzwingen.
- Kapazität je Tag = Schichtstunden ohne Pausen × Plätze × Nutzungsgrad, kaufmännisch auf 2 Stellen; Wochen summieren die gerundeten Tage.
- Schicht über Mitternacht zählt zum Beginntag. Arbeitsplatznummer nach dem Anlegen nicht änderbar.
- Gruppen und Schichtmodelle pflegt die Transaktion OP4A, den Betriebskalender SCAL.
- Kalkulation → Fertigungsplanung nur über Contracts (fachlicher Schlüssel Arbeitsplatznummer, kein Fremdschlüssel).
  Stammsatz = Maschine + Lohn; „bestehender“ AG = gleiche AG-Nummer und gleicher Arbeitsplatz in der bisherigen
  Fassung. Gesperrte Plätze bleiben in bestehenden Kalkulationen gültig; Kopie („Als Vorlage“) prüft wie neu.
- Kalkulationsschema (Paket 2, 21.12.): Die Kalkulation speichert nur Übersteuerungen (`saetze`), die Herkunft
  „aus dem Schema/übersteuert“ folgt daraus; ein Satz gleich dem Schemasatz entfernt die Übersteuerung. Rüsten und
  Laufen bleiben als Gesamtkostenart neben ihren Teilen bestehen, damit STANDARD bitgleich zu Paket 1 rechnet.
  Entwürfe prüfen beim Sichern nur formal (Kennung, Längen, Zeilenzahl), fachlich erst beim Aktivieren; die Probe
  zeigt die Meldungen sofort. „Gültig ab“ setzt das Aktivieren (leer = heute) und ist Information, keine
  Stichtagsrechnung. Rollen Materialkosten/Selbstkosten sind optional. Festbeträge sind über `saetze` übersteuerbar
  (Wert = Betrag €). STANDARD 1 legt der Start bzw. der erste Zugriff je Mandant an (Startaufgabe wie M4, kein SQL über
  Schemas). Gesicherte Kalkulationen dürfen bei ihrer abgelösten Version bleiben; neue nur aktive Versionen; Vorlagen
  springen auf die aktive Version derselben Kennung. Ohne `details.sehen` fehlen Sätze, Schemabezug am Auftrag und
  Schnappschussdetails (Feldfilter „schema“); die Liste zeigt das Schema als `kalkulationsschema`.
- Rechenkern (Paket 1, 21.12.): Regelwerk 1 bleibt eingefroren (`Regelwerk1`) nur für Schnappschüsse und das Lesen
  von Altbestand ohne Schnappschuss; die Startaufgabe `AltbestandSchnappschuesse` schreibt sie einmalig (Schalter
  `Kalkulation:AltbestandBeimStart`, in Tests aus), die Version der Kalkulation bleibt dabei unverändert. Migrierte
  Arbeitsgänge tragen „Satz ungeteilt“ (ganzer Satz als Maschinensatz) bis „Nach Stamm aufteilen“. Einmalkosten nur
  als Betrag; Zuschlag auf separat ausgewiesene Einmalkosten neu 10 %, migriert 0 %. Vorgaben je Einmalkostenart in
  `Einmalkostenvorgaben` (Werkzeug/Vorrichtung separat, Programmierung/Erstmuster/Sonstiges umlegen). Energie-Stichtag
  ist das Anlagedatum der Kalkulation (bis Versionen). Mindestpreis je Los und Fremdarbeitsgang (A6). Die Liste zeigt
  Preis je PE, PE und Positionswert; ohne `details.sehen` fehlen HK, alle Sätze, Beträge der Einmalkosten und
  Fremdpreise, Arbeitsplatz und Bezeichnung bleiben sichtbar. MEK wird ohne feste Nachkommastellen gespeichert
  (Kleinteile 0,1227… € je Stück).
- Kalkulationsnummer: fortlaufend je Mandant ab 1; KA01 startet leer mit Standardzuschlägen 8/10/9/6/12/2 %.
- Chargen (Paket B1, 21.12.): Herkunft folgt aus der Stufe (Zukauf = Zugang, Mahlgut = Mahlgut, sonst Produktion);
  Status nur frei/gesperrt, gesperrt braucht einen Grund, die Sperre vererbt sich nicht (Nachfahren zeigen „gesperrte
  Vorfahren“). Neue Chargen nur für Artikel mit Schalter „Chargenpflichtig“; Chargennummer leer = Vorschlag JJ-NNNNNN.
  Masse von Hand nur, wenn Maß, Dichte und Umrechnung fehlen. Rezyklat-Kennzeichen bleibt am Artikel (derselbe
  Werkstoff gibt es als Neuware und als Rezyklat); Sorte mit „REIN“ muss Neuware sein. Zukauf eines Rezyklat-Artikels
  ohne Lieferantenangabe zählt 100 % (vorsichtig). „Kein Rezyklat“ sperrt auch eine Rezyklat-Sorte mit 0 % (Kennzeichen
  genügt). Mit Chargen sind Basiseinheit und Kennzeichen Neuware (bei Chargen mit Anteil) fest; Artikel mit Chargen
  nicht löschbar. Zeugnisse der Vorfahren erscheinen an jeder Charge (Recht `material.charge.sehen`). Der Abnehmer ist
  ein Parameter-record statt einer Schnittstelle (jede Schnittstelle in Contracts braucht eine Implementierung im
  Modul); `material.rezyklat.freigeben` kommt erst mit einem Endpunkt, der es braucht. Kachel nur „Chargen“ (MSC3);
  MB56 über Liste, Charge und T-Code, weil eine siebte Material-Kachel das Launchpad auf 1707 × 960 scrollen ließe.
- Plattform-Nachträge (2c, 21.12.): Nummernkreise heißen `<modul>.<objekt>`; eine Nummer wird in einer eigenen kurzen
  Anweisung vergeben, scheitert das spätere Speichern, bleibt eine Lücke („lückenarm“, nicht lückenlos – für
  Rechnungsnummern später eine Variante in der Belegtransaktion). Jahr = lokales Jahr des Servers. Der erste Zug je
  Mandant/Kreis/Jahr startet bei der höchsten vorhandenen Nummer (bestehende Nummern bleiben gültig); eine von Hand
  vergebene Chargennummer im Kreisformat zieht den Kreis nach, belegte Nummern überspringt die automatische Vergabe,
  bei Kalkulationen zieht ein Eindeutigkeitsfehler den Kreis auf den Bestand. Demodaten zurücksetzen löscht die
  Kreise des Mandanten. Mandantenfilter streng: Abfrage ohne Mandant wirft. Ereignisse: ein Zusteller je Datenbank
  genügt, `FOR UPDATE SKIP LOCKED` und Eingangsbuch machen mehrere Hosts dennoch sicher; zugestellte Zeilen werden
  nach 7 Tagen, Eingangszeilen nach 30 Tagen gelöscht; Behandler einer Zeile werden nacheinander je in eigenem Scope
  gerufen, ein Fehler lässt die ganze Zeile offen (erfolgreiche überspringen beim nächsten Versuch per Eingangsbuch).
  Erstes Ereignis ist die Indexfreigabe (Änderungsdienst F6), Abonnenten erst mit Auftrag/Arbeitsplan; ein
  Testbehandler nur in Tests. Schicht „Technologie“ referenziert niemand (nur Erweiterungspunkte); innerhalb einer
  Schicht nur Stammdaten und Abwicklung. Kalkulation = Vorgaben, Material und Fertigungsplanung = Stammdaten;
  `Nutzt` ordnet die Module (Fertigungsplanung vor Kalkulation – Migrationen, Demodaten, Liste „Installierte Module“).
  Feldrechte modulübergreifend über `[Feldrecht]` am Vertragsfeld (typbasiert) statt Namensvereinigung aller Module
  (Namenskollisionen, Datenverlust bei PUT); auch `ArbeitsgangAbgleich.StammsatzEuro` der Kalkulation trägt das
  Feldrecht der Fertigungsplanung. Betriebskalender = Montag bis Freitag ohne Kalendertage (Feiertag, Betriebsurlaub);
  Schichtmodelle bleiben je Arbeitsplatz. Vorgangstypen: alle Module leer.
- Umbenennung `fertigungsplanung` → `ressourcen` (2d, 21.12.): frühere Kennungen stehen im Manifest
  (`FruehereKennungen`) und dürfen nie wieder vergeben werden; der Umzug läuft beim Migrieren (Host-Start in Dev und
  `migrieren` über `twerp-betrieb`), ohne eigenen Befehl. Gibt es altes und neues Schema zugleich, bricht der Start ab
  statt zu raten. Die alten Migrationsdateien tragen jetzt das Schema `ressourcen` (nur der Name, Ids gleich); neue
  Installationen legen direkt `ressourcen` an. Rechte werden in allen Rollen umgeschrieben (mitgelieferte ohnehin aus
  dem Manifest), ohne Eintrag im Änderungsprotokoll (Start ist keine Benutzeränderung), mit Logzeile. Frühere
  Rollenänderungen in `benutzer.aenderung` bleiben wörtlich mit den alten Schlüsseln (Verlauf). Die Route heißt
  `/api/ressourcen` (keine Umleitung von `/api/fertigungsplanung`: nur die eigene Oberfläche nutzt die API;
  Direktlinks `#/t/<Code>` bleiben). Launchpad-Gruppe heißt „Ressourcen“ statt „Arbeitsvorbereitung“; die
  Leitplanke F13 nennt nur den umbenannten Test (`RessourcenDatenbankTests`), die Regel selbst ist unverändert.

- Welle 6, Firmendaten (23.12.): Sitz in Deutschland, danach werden Postleitzahl, USt-IdNr. und Register geprüft; andere Rechtsformen laufen unter „Sonstige“ (nur Name und Anschrift Pflicht). Vorsitz des Aufsichtsrats ist
  bei der AG Pflicht, bei der GmbH wahlweise. „Gutschrift“ ist die Korrektur einer eigenen Rechnung. Bank und AGB sind Empfehlungen; die Steuernummer steht nur ohne USt-IdNr. auf dem Beleg. Bedingte Fälle
  (innergemeinschaftlich, Kleinbetrag, Kleinunternehmer) entscheidet das Rechnungsmodul. Eine Entwicklungsumgebung ohne Kennung druckt Demobelege. Bei der W-IdNr. ist nur der Aufbau geprüft. Fehlende Kanten sind ein Hinweis.
- Welle 6, Preise (23.12.): Bei mehreren Sorten, Farben oder Oberflächen fragt die Auskunft, sie wählt nie selbst; gibt es dieselbe Platte als Neuware und Rezyklat, nimmt sie Neuware und sagt es. Zwischenstärken sind immer
  gehobelt; über 10 mm Abtrag Warnung, keine Sperre. Die Regel eines Kunden geht jeder allgemeinen vor, 0 heißt ausgenommen. Zuschläge nur in Euro, sonst Hinweis. Bei Warenwert 0 wird nicht aufgefüllt. Teuerungszuschlag
  nicht für kalkulierte Teile; Zuschnitt- und Hobelpauschale nur zu Preisen der Preisgruppe. Der Mengenhinweis steht vor Zuschlägen und Mindestauftragswert, entfällt, wenn der Vorteil dadurch verschwindet, und prüft bei
  „Pauschale“ nur den Beginn jeder Stufe (kann fehlen, ist aber nie falsch). Ob er erscheint, lässt ohne Konditionenrecht auf den Mindestauftragswert schließen; der Betrag bleibt verborgen.
- Welle 6, Angebot (23.12.): Ein Angebot entsteht nur aus einer Anfrage, ein zweites nur nach Rückfrage. Alle Mengen einer Position haben dieselbe Preiseinheit: die kleinste, bei der das Runden in jeder Zeile unter 0,05 % bleibt,
  nie größer als die größte Menge. Bei neuer Kalkulationsversion wirkt ein Nachlass in % auf den neuen Preis, ein Preis von Hand bleibt. Nicht kalkulierte Mengen bekommen keinen geschätzten Preis und halten das Ausgeben
  an. Nicht machbare Positionen stehen als Text, der Grund bleibt intern. Endbetrag nur mit Schalter im Steuerfall „Inland“. Stammsatzsperre hält an, Auftragssperre warnt. Ohne `druck` oder `dms` gibt es ein Angebot ohne PDF.
  Beim Werkstoff gilt der Text der Zeichnung, die Nummer kommt nur bei genauer Nennung dazu. Baugruppen brauchen keinen Werkstoff, freie Positionen ohne Zeichnung nichts.
- Welle 6, Artikeldubletten (23.12.): Vertauschte Länge und Breite ist nur wahrscheinlich gleich (Walz- oder Pressrichtung), ebenso andere Trennzeichen in der Hersteller-Teilenummer; eine abweichende eigene Dichte macht keinen
  anderen Artikel. Der Grund gilt für die gesehenen Treffer, bei einem neuen fragt der Server noch einmal. Alte Dubletten halten Änderungen an anderen Feldern nicht auf. Archivierte warnen nur; höchstens fünf Treffer je
  Artikel. MM07 ersetzt nur innerhalb der Artikelart und nie einen freigegebenen durch einen nicht freigegebenen. Mitgenommene Eingaben leben, solange die Seite offen ist.
- „Kein Rezyklat“ (23.12.): Der Hinweis erscheint nur bei Kunststoff. Am Beleg entfällt er, sobald der Artikel einen anderen Werkstoff aus dem Stamm hat, sonst bleibt er zur Vorsicht stehen; im Angebot steht er nur, wenn eine
  Position erkennbar aus Kunststoff ist. Die Prüfung von Charge und Artikel (F11) ist unverändert.

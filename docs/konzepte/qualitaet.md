# Konzept Qualität (`qualitaet`)

Stand 28.12.2026. **Stufe 1 ist gebaut** (01.01.2027, [Welle 22](../welle22-qualitaet1.md); Abweichungen stehen dort unter „Entscheidungen“), alles Weitere ist Konzept. Grundlage: Zielmodell in [ARCHITEKTUR](../ARCHITEKTUR.md) (Zeilen `qualitaet`, `fertigung`, `instandhaltung`, `personal`, `dms`, `vorgang`, `maschinendaten`, `versand`), Leitplanken B1, B13, B14, F1, F2, F5, F12, F14–F16, T1–T13, Q5, Konzepte [Fertigungsauftrag](fertigung.md) (6, 7, 8, 9, 14), [Auftrag](auftrag.md) (7), [Kern-Datenmodell](kern-datenmodell.md) (4), [Vorgangskommunikation](vorgangskommunikation.md) (2), [Automatisierung](automatisierung.md) (Zeilen 6, 14, 22, 23, 28), [Dokumente](dokumente.md) und ein Marktvergleich von fünfzehn Lösungen (eigenständige Qualitätssoftware, Qualitätsteile von ERP-Systemen, freie Lösungen, Spezialwerkzeuge; liegt intern). Prüfmittel behandelt ein eigener Entwurf; hier steht nur die Nahtstelle (Abschnitt 6.5). **Keine Rechtsberatung:** Normtexte wurden nicht eingesehen, Aussagen zu Normen stammen aus Merkblättern von Prüfstellen, Verbänden und Schulungsanbietern und tragen eine Angabe zur Sicherheit.

Fachbegriffe: **Prüfplan** = Liste der Merkmale eines Teils mit Sollwert, Toleranz, Prüfmittel und Häufigkeit. **Stempeln** = jedes Maß der Zeichnung bekommt eine nummerierte Marke; die Nummer verbindet Zeichnung, Prüfplan und Messwert. **Erstmusterprüfbericht** = Nachweis an den Kunden, dass die ersten Teile alle Zeichnungsforderungen erfüllen. **8D** = Reklamationsbericht in acht Schritten (Team, Problem, Sofortmaßnahme, Ursache, Abstellmaßnahme, Wirksamkeit, Vorbeugung, Abschluss). **SPC** = Regelkarte: Messwerte über die Zeit, um eine Drift zu sehen, bevor Ausschuss entsteht. **Fähigkeit** (Cp, Cpk) = Kennzahl, wie sicher ein Prozess in der Toleranz liegt. **FMEA** = vorab geschriebene Liste möglicher Fehler mit Bewertung. **Produktionslenkungsplan** = Tabelle je Teil: welcher Arbeitsgang, welches Merkmal, wie geprüft, was tun bei Abweichung. **MSA** = Nachweis, dass ein Messverfahren genau genug ist.

## 1 Ergebnis in Kürze

1. **Qualität wird kein zweites System neben der Fertigung, sondern ein Teil der Rückmeldung.** Der Werker misst im selben Bildschirm, in dem er „Fertig“ meldet. Prüfaufträge entstehen selbsttätig aus Prüfplan und Fertigungsauftrag.
2. **Die kleinste nützliche Stufe ist nicht der Prüfplan, sondern „Befund, Sperre, Entscheid, Reklamation“.** Sie braucht keine Stammdaten und hilft ab dem ersten Ausschussteil.
3. **Der Marktvergleich zeigt drei Lücken, die eine eigene Software schließen kann:** Schweißnachweise hat keine der verglichenen Lösungen; Sperrbestand und Zeugnisse fehlen den eigenständigen Qualitätssystemen, weil sie am Bestand hängen; und keines zielt auf Betriebe mit wenigen Leuten. Bemängelt wird fast nur der Aufwand für Einrichtung und Stammdaten. Daraus folgt die Regel dieses Konzepts: **Kein Baustein darf Stammdatenpflege verlangen, bevor er nützt.**
4. **Nicht gebaut werden** FMEA, Messverfahren-Nachweise (MSA) und tiefe Statistik. Die Software der Messmaschine bleibt Spezialprogramm; ihre Ergebnisse kommen als Datei herein (Abschnitt 8).

## 2 Bausteine und Urteil

**bauen** = voller Umfang für diesen Betrieb · **schlank** = bewusst kleiner als in gekaufter Qualitätssoftware · **später** = erst bei Forderung eines Kunden oder einer Norm (F12) · **nein** = nicht vorgesehen.

| Baustein | Urteil | Nutzen im kleinen Lohnbetrieb und Begründung | Stufe |
|---|---|---|---|
| Befund, Sperrbestand, Sonderfreigabe | **bauen** | Fehlerhafte Ware muss gebucht, gekennzeichnet und entschieden werden (Nacharbeit, Ausschuss, Sonderfreigabe, zurück an Lieferant). Ohne das wandert sie weiter. Die Menge bleibt in `fertigung`, `lager` und `material`; `qualitaet` führt nur die Entscheidung | 1 |
| Reklamation und 8D (Kunde, intern, Lieferant) | **bauen** | Jede Reklamation kostet Kundenvertrauen; der 8D-Bericht ist auch ohne Zertifikat üblich. Ein Objekt mit drei Richtungen, vorbelegt aus Auftrag, Charge und Prüfergebnis; Bericht als PDF | 1 |
| Maßnahmen | **bauen** | Sofort- und Abstellmaßnahmen sind Aufgaben in `vorgang` mit Frist und Verantwortlichem; neu ist nur die Wirksamkeitsprüfung (Wiedervorlage) | 1 |
| Fehlerkatalog und Fehlerkosten | **bauen**, Kosten schlank | Ein Katalog für Ausschuss, Nacharbeit, Wareneingang und Reklamation, vorbelegt ausgeliefert. Kosten: Menge und Nacharbeitszeit entstehen von selbst; in Euro bewertet `kalkulation` unter Feldrecht; direkte Kosten (Gutschrift, Fracht, Sortieren) als Zahl an der Reklamation | 0, 1 |
| Prüfplan mit Merkmalen aus der Zeichnung (Stempeln) | **bauen** | Quelle für Selbstprüfung, Erstmuster, Messprotokoll und Regelkarte. Stempeln per Klick auf die Zeichnung im System, Wert wird vorgeschlagen und bestätigt (F16); ein neuer Index übernimmt die Stempel und zeigt nur Geändertes | 2 |
| Fertigungsbegleitende Prüfung, Werkerselbstprüfung | **bauen** | Messwerte als Teil der Rückmeldung, sofortige Grenzwertanzeige. Bis Stufe 2 genügt der Haken „geprüft nach Zeichnung“ in `fertigung` | 0, 2 |
| Erstmuster mit Prüfbericht | **bauen** | Lohnfertiger werden regelmäßig danach gefragt; von Hand kostet ein Bericht Stunden. Entsteht aus Stempeln und Messwerten ohne Abtippen. Zusatzpakete der Automobilkunden: später | 2 |
| Endprüfung | **schlank** | Kein eigener Baustein: ein Prüfschritt am letzten Arbeitsgang plus Sperre am Versand, solange Prüfaufträge offen sind | 2, 3 |
| Wareneingangsprüfung | **schlank** | Zeugnis vorhanden und passend, Identität, Maßstichprobe; an der Charge, nicht an der Belegzeile. Keine Stichprobentabellen, kein dynamischer Prüfverzicht | 3 |
| Zeugnisse und Werksbescheinigung | **bauen** | Zeugnis des Vormaterials entlang der Chargenkette durchreichen; eigene Bescheinigung für die eigene Leistung mit den gemessenen Werten. Spart das Zusammensuchen am Versand | 3 |
| Chargenrückverfolgung | **vorhanden / geplant** | Gehört `material` (Kette) und `fertigung` (Einsatz); `qualitaet` nutzt sie für Sperre und Reklamation („wohin ging diese Charge?“) | – |
| Lieferantenbewertung | **schlank** | Reine Auswertung vorhandener Daten: Termintreue, Befunde, Reklamationen. Keine Fragebögen, keine Punktetabellen zum Ausfüllen | 3 |
| Prüfmittel | **bauen**, eigenes Modul | eigener Entwurf; hier nur die Nahtstelle | – |
| Schweißnachweise (Schweißanweisung, Schweißerprüfung) | **schlank**, bei Forderung | Gültigkeit beim Start des Arbeitsgangs prüfen, Zuordnung Schweißer und Anweisung zum Auftrag ohne Zusatzklick. Lücke aller verglichenen Lösungen | 4 |
| Prozessnachweise Beschichten (Schichtdicke, Einbrennen) | **schlank** | Messwerte je Ofencharge gelten für alle Aufträge darin | 4 |
| Messgeräte und Messmaschine | **schlank** | Handmessmittel als Tastatureingabe sofort; Dateiübernahme aus der Messmaschine später | 2, 5 |
| SPC und Fähigkeit | **schlank, später** | Regelkarte und Cp/Cpk als Auswertung vorhandener Messwerte, nur wo ein Merkmal in Serie läuft (etwa Plattendicke je Presse). Keine Verteilungsmodelle, keine Auswertestrategien nach Konzernvorgabe | 6 |
| Kennzahlen | **schlank** | Ausschuss je Grund und Arbeitsplatz, Reklamationsquote, Fehlerkosten, offene Maßnahmen; Listen ab Stufe 1, Übersicht in Stufe 6 | 1, 6 |
| Produktionslenkungsplan | **schlank, später** | Keine eigene Pflege: Ausgabe aus Arbeitsplan und Prüfplan mit einer Spalte „Reaktion bei Abweichung“ | 6 |
| Audits | **schlank, später** | Fragenliste als Vorgang, Abweichungen werden Maßnahmen. Ohne Zertifikat unnötig | 7 |
| Dokumentenlenkung | **schlank, später** | Ausbau von `dms`: gelenktes Dokument mit Freigabe, „gültig ab“ und Kenntnisnahme. Prüfpläne und Zeichnungen sind schon versioniert | 7 |
| Schulungen und Qualifikation | **später**, in `personal` | Nur die Schweißerprüfung wird mit Stufe 4 vorgezogen | 4, 7 |
| FMEA | **nein** | Hoher Schreibaufwand, Nutzen erst mit eigener Entwicklung oder Großserie. Verlangt ein Kunde sie, liegt sie als Dokument am Artikel | – |
| MSA, Projektplanung nach Automobilmuster | **nein** | nur bei Automobilkunden; dann Spezialprogramm oder Dienstleister | – |

## 3 Mindestumfang je Lage

| Baustein | ohne Zertifikat | mit ISO 9001 | mit EN 1090 (tragende Stahl- und Aluminiumbauteile) | Automobilkunde (Betrieb ohne eigenes Branchenzertifikat) |
|---|---|---|---|---|
| Befund, Sperre, Reklamation, Maßnahmen | empfohlen | nötig | nötig | nötig, 8D-Form mit Kundenfrist |
| Prüfnachweise, Freigabe mit Name | bei Kundenwunsch | nötig | nötig | nötig |
| Prüfmittel mit Kalibriernachweis | empfohlen | nötig | nötig | nötig, dazu Eignungsnachweis |
| Erstmuster | bei Kundenwunsch | bei Kundenwunsch | – | nötig, Umfang nach Kundenvorgabe |
| Rückverfolgung, Zeugnisse | nur wo gefordert (F12) | wo gefordert | nötig, abgestuft nach Ausführungsklasse | nötig |
| Schweißanweisung, Schweißerprüfung, Schweißaufsicht | – | – | nötig, abgestuft | bei Schweißteilen |
| Lieferantenbewertung | – | nötig | Teil der werkseigenen Produktionskontrolle | nötig |
| Audit, Bewertung durch die Leitung, Qualifikationsnachweise | – | nötig | Überwachung durch die Prüfstelle | nötig |
| FMEA, Produktionslenkungsplan, Fähigkeit, MSA | – | – | – | meist verlangt |

| Aussage | Quelle | Sicherheit |
|---|---|---|
| ISO 9001 verlangt Nachweise u. a. zu Eignung und Kalibrierung der Messmittel, Kompetenz, Prüfung der Kundenanforderungen, Bewertung der Lieferanten, Rückverfolgbarkeit soweit gefordert, Freigabe (wer hat freigegeben), fehlerhaften Ergebnissen, Korrekturmaßnahmen, internem Audit und Bewertung durch die Leitung | Schulungsanbieter | wahrscheinlich |
| ISO 9001 schreibt weder Software noch Papier noch bestimmte Formulare vor; ein Handbuch ist seit 2015 nicht mehr verlangt | Sekundärquellen | wahrscheinlich |
| Im September 2026 ist eine neue Ausgabe erschienen: gezielte Anpassungen, kein Neuaufbau, Übergang rund drei Jahre | drei Zertifizierer | wahrscheinlich; Folgen für Nachweise nicht geprüft |
| EN 1090 gilt für tragende Bauteile aus Stahl und Aluminium, die als Bauprodukt mit CE-Zeichen in Verkehr kommen; verlangt werden werkseigene Produktionskontrolle, Erstprüfung, Überwachung durch eine anerkannte Stelle und Leistungserklärung | Prüfstelle | wahrscheinlich |
| Maschinenteile und allgemeine Lohnfertigung fallen nicht darunter; dort verlangen Kunden beim Schweißen oft die Normenreihe zu Schweiß-Qualitätsanforderungen | eigene Folgerung | unsicher |
| Die Anforderungen steigen mit der Ausführungsklasse: Schweißaufsicht ab der zweiten Klasse, geprüfte Schweißer und qualifizierte Schweißanweisungen, strengere Nahtbewertung, Rückverfolgung von „Zeugnisse ablegen“ bis „je Teil“ | Leitfäden von Kammer und Prüfstellen, teils ältere Normstände | wahrscheinlich im Grundsatz, Einzelheiten unsicher |
| Automobilkunden verlangen von kleinen Zulieferern meist ISO 9001 und die Bereitschaft, die Branchenmethoden anzuwenden; die Bemusterung ist dann Vertragsforderung | Lieferantenrichtlinien zweier Zulieferer | wahrscheinlich |
| Das amerikanische Bemusterungsverfahren kennt 18 Elemente und fünf Vorlagestufen; das deutsche Verfahren hat die Vorlagestufen 2020 gestrichen und richtet den Umfang am Risiko des Teils aus; eine neue Auflage ist für 2026 angekündigt | Fachportal, Verbandsveröffentlichung | wahrscheinlich; neue Auflage unsicher |
| Häufig geforderte Fähigkeitswerte: 1,67 kurzzeitig, 1,33 langzeitig | Vorlage eines Lieferantenportals | kundenabhängig |
| Prüfbescheinigungen für Werkstoffe: Alle vier Arten stellt der Hersteller aus; die beiden einfachen sind Erklärungen ohne unabhängigen Bestätiger, die dritte bestätigt ein von der Fertigung unabhängiger Beauftragter des Herstellers, die vierte zusätzlich eine externe Stelle oder der Besteller | Zertifizierer, Fachartikel | wahrscheinlich |
| Ein Lohnfertiger reicht das Zeugnis des Vormaterials durch und bescheinigt selbst nur die eigene Leistung | eigene Folgerung | unsicher |

Folge für den Bau: Die Stufen 1 bis 3 decken „ohne Zertifikat“ und den Kern von ISO 9001. Stufe 4 kommt mit dem ersten Normauftrag im Stahlbau, Stufe 6 und 7 mit einer Zertifizierung oder einem Automobilkunden. Vor jeder dieser Schwellen ist der Umfang mit der Zertifizierungsstelle oder dem Kunden abzugleichen.

## 4 Drei Abläufe, klickgenau

Geräte: **Büro-PC**; **Hallengerät** (fester PC oder Tablet am Arbeitsplatz, [Fertigungsauftrag](fertigung.md) 5) mit Handscanner; **Funk-Messmittel**, das den Wert auf Tastendruck am Messmittel sendet; **Messraum-PC**. Ein Scan und ein Tastendruck am Messmittel zählen nicht als Klick.

### 4.1 Drehteil mit Erstmuster

| Wer, wo | Handlung | Klicks | Entsteht von selbst |
|---|---|---|---|
| Vertrieb, Büro | nichts Zusätzliches | 0 | Kennzeichen „Erstmuster“ an der Position aus Kundenvorgabe und „erster Auftrag je Artikel und Index“ ([Auftrag](auftrag.md) 7) |
| System | – | – | Aufgabe „Prüfplan fehlt“ an die AV; Fertigungsauftrag der Art Muster; der Serienauftrag wartet |
| AV, Büro `QP01` | Zeichnung erscheint. Klick auf ein Maß setzt Stempel 1; Sollwert und Toleranz stehen als Vorschlag daneben (aus dem Zeichnungstext an dieser Stelle, sonst aus der Allgemeintoleranz des Schriftfelds); Eingabetaste bestätigt | 1 je Merkmal | Prüfmitteltyp je Merkmal als Vorschlag aus der Toleranz; alle Merkmale gelten für das Erstmuster |
| AV | drei Merkmale als „Serie, Werker“ markieren, Arbeitsgang wählen, freigeben | 3 + 1 | Prüfaufträge zum Fertigungsauftrag |
| Werker, Hallengerät `CO11` | Karte scannen, **Start** | 1 | Bildschirm zeigt Zeichnung mit Stempeln |
| Werker | erstes Teil messen: drei Merkmale, je ein Tastendruck am Messmittel; ohne Funk die Zahl tippen | 0 | Wert springt ins markierte Feld, grün oder rot, nächstes Feld; nach dem letzten Wert Meldung „Erstteil zur Prüfung“ |
| Prüfer (zweite Person), Messraum `QE11` | Prüfauftrag „Erstmuster“ steht in der Liste. Fünf Teile, alle Merkmale: Funk-Messmittel oder Protokolldatei der Messmaschine in den Eingang legen | 0 bis 1 | Datei wird über die Auftragsnummer zugeordnet, Werte den Stempeln; Prüfmittelnummer am Messwert |
| Prüfer | **Freigeben** | 1 | Ereignis „Erstmuster freigegeben“; Prüfbericht als PDF (Deckblatt, gestempelte Zeichnung, Messwerttabelle, Zeugnis der Materialcharge) im `dms` am Auftrag; Aufgabe an den Vertrieb |
| Vertrieb, Büro | Bericht senden; Antwort des Kunden ablegen, **Kunde hat freigegeben** | 1 | Serienauftrag verliert das Warten |
| Werker, Serie | Karte scannen, Start; fünf Teile über das Los messen (fünf Felder, je Tastendruck); **Fertig** | 1 + 1 | Bei Rot: Vorschlag „Befund“, Abschnitt 4.2 |

Ehrlich: „Jedes zehnte Teil“ kann das System erst anmahnen, wenn die Maschine Stückzahlen meldet (`maschinendaten`). Bis dahin heißt die Vorgabe „n Teile über das Los verteilt“.

**Entfällt (B14):** Maße in eine Tabelle abtippen, Zeichnung von Hand stempeln, Bericht zusammenbauen, Zeugnis suchen, Messwerte vom Zettel übertragen, Serie von Hand anhalten.

### 4.2 Kunststoffplatte mit Dickentoleranz

| Wer, wo | Handlung | Klicks | Entsteht von selbst |
|---|---|---|---|
| AV | nichts | 0 | Prüfplan aus dem Artikel: Dicke mit Toleranz, fünf Messpunkte (Ecken und Mitte), Sichtprüfung Oberfläche, Länge und Breite am Zuschnitt. Kein Stempeln, weil die Merkmale Felder des Halbzeugs sind |
| Werker am Hobel, Hallengerät | Karte scannen, **Start**; nach dem Hobeln fünfmal messen (Tastendruck am Messmittel) | 1 | kleinster, größter und mittlerer Wert, grün oder rot |
| Werker | in Toleranz: **Fertig** | 1 | tatsächliche Dicke an Platte und späterem Reststück; Werte in der Regelkarte der Presse |
| Werker | zu dick: Vorschlag „noch einmal hobeln“ annehmen | 1 | eingefügter Nacharbeitsgang |
| Werker | zu dünn: **Befund** (Grund „Dicke unter Maß“ ist vorbelegt) | 1 | Menge geht in „in Klärung“, rote Sperrkarte druckt, Aufgabe an den Meister |
| Meister, Hallengerät oder Büro `QM02` | Entscheid: Ausschuss ins Mahlgut · als dünnere Standarddicke ans Lager · Sonderfreigabe über den Vertrieb | 1 bis 2 | Mengen, Charge und Karte folgen; Nachfertigung als Vorschlag; bei Sonderfreigabe Rückfrage an den Kunden als Vorgang, Auflage steht am Lieferschein |
| Versand | nichts Zusätzliches | 0 | Werksbescheinigung mit den gemessenen Dicken und der Aussage zu Neuware oder Regenerat aus der Chargenkette, wenn der Kunde sie verlangt |

**Entfällt:** Messprotokoll auf Papier, Sperrzettel schreiben, Rückfrage per Zuruf, Bescheinigung tippen.

### 4.3 Geschweißte Baugruppe, pulverbeschichtet

| Wer, wo | Handlung | Klicks | Entsteht von selbst |
|---|---|---|---|
| Lager, Wareneingang | Lieferung buchen, Zeugnis als Datei oder Foto ablegen; Prüfauftrag „Werkstoff, Schmelze, Abmessung stimmen“: **Stimmt** | 1 | Charge wird frei, Aufkleber druckt; ohne Zeugnis bleibt sie „in Prüfung“ und lässt sich nicht einsetzen |
| AV | Schweißanweisung am Schweißarbeitsgang wählen (einmal je Artikel) | 1 | gilt für jeden Folgeauftrag |
| Schweißer, Hallengerät | Karte scannen, **Start** | 1 | System prüft, ob der Angemeldete eine gültige Prüfung für diese Anweisung hat; sonst Sperre mit Klartext. Anweisung steht neben der Zeichnung. Person und Anweisung stehen am Auftrag |
| Schweißer | nur bei geforderter Rückverfolgung: Aufkleber des Zusatzwerkstoffs scannen | 0 | Charge am Auftrag |
| Schweißer | **Fertig, Nähte sichtgeprüft** | 1 | Selbstprüfung; Stichprobenauftrag an die Schweißaufsicht je nach Vorgabe |
| Schweißaufsicht, Hallengerät `QE11` | Stichprobe i. O.; bei Befund Foto und Grund | 1 | – |
| Beschichter, Aufhängeplatz | Karten der Aufträge und Gehängemarke scannen | 0 | Ofencharge als Sammelgang |
| Beschichter | Einbrenntemperatur und Zeit bestätigen (vorbelegt mit dem Soll des Pulvers) | 1 je Ofencharge | gilt für alle Aufträge der Ofencharge; später liefert der Ofen die Werte |
| Beschichter, Abnahmeplatz | Schichtdicke an fünf Punkten messen, Sichtprüfung **i. O.** | 1 | Protokoll je Auftrag |
| Versand | nichts Zusätzliches | 0 | Lieferschein ist gesperrt, solange ein Prüfauftrag offen oder eine Menge in Klärung ist. Nachweispaket: Bescheinigung, Zeugnisse der Chargenkette, Liste Schweißer und Anweisung, Schichtdickenprotokoll |

**Entfällt:** Schweißerliste und Ablaufdaten in einer Tabelle, Zeugnisordner, Beschichtungsprotokoll auf Papier, Nachweise am Versandtag zusammensuchen.

## 5 Fachmodell

| Objekt | Inhalt | Schlüssel nach außen |
|---|---|---|
| Prüfplan | je Artikel **und Index** (F5), Version, Status; Merkmale mit Nummer, Art (Maß, Ja/Nein, Sicht, Foto, Prozesswert), Soll, Toleranz, Einheit, Prüfmitteltyp, Zeitpunkt (Wareneingang, Arbeitsgang, Erstteil, Erstmuster, Ende), Umfang (alle, n je Los), Stempelort auf der Zeichnung | Artikelnummer, Index, Dokumentversion, Arbeitsgangnummer |
| Prüfauftrag | Anlass und Bezug (Charge oder Fertigungsauftrag mit Arbeitsgang, Sammelgang), Merkmale als Stand von damals (B7), Status, Urteil, wer geprüft und wer freigegeben hat | Chargen- oder Auftragsnummer |
| Messwert | Merkmal, Teil im Los, Wert, Zeit, Benutzer, Prüfmittelnummer, Quelle (Hand, Messmittel, Datei) | – |
| Befund | Fehlerart aus dem Katalog, Menge, Fundort, Verursacher (eigen, Lieferant, Kunde), Foto, Bezug; Entscheid mit Auflage | Objektbezug |
| Reklamation | Richtung, Partner, betroffene Aufträge und Chargen, acht Schritte als Felder, direkte Kosten, Frist | Partnernummer |
| Schweißanweisung | Nummer, Verfahren, Werkstoffgruppe, Dickenbereich, Nahtart, Dokument | – |
| Bericht | Erstmusterbericht, Messprotokoll, Bescheinigung: festgeschriebenes PDF im `dms` | Dokumentverweis |

Regeln: Prüfung hängt an Charge oder Arbeitsgang, nie an einer Belegzeile. Fehlerhafte Ware ist immer buchbar; sie landet in „in Klärung“, statt die Buchung zu verhindern. Prüfer und Freigeber sind angemeldete Benutzer; die Erstmusterfreigabe gibt nie der Meldende selbst. Messwerte sind `decimal` mit Einheit (F7, F8). Rechnungen (Toleranzgrenzen aus Soll und Abmaß, Mittelwert, Spannweite, Cp, Cpk, Annahme der Stichprobe) bekommen von Hand gerechnete Referenzwerte und Eigenschaftstests (Q5).

## 6 Architektur

### 6.1 Was geplant ist und was sich ändert

Das Zielmodell führt `qualitaet` in Schicht 4 hinter `plantafel` und vor `versand`: Prüfplan, Prüfauftrag, Ergebnis, Sperre, Erstmuster, Intervallprüfungen, Schweißnachweise; Auskunft `IPruefstatus`, Erweiterungspunkt `IPruefmerkmalart`. Das bleibt. **Vorschläge** (nichts wird still umgesetzt; ARCHITEKTUR und LEITPLANKEN bleiben unverändert, bis der Inhaber entschieden hat):

| Nr | Vorschlag | Grund |
|---|---|---|
| Q1 | Befund und Reklamation als Objekte von `qualitaet` ergänzen; ihr Ablauf (Frist, Zuständigkeit, Verlauf) läuft über Vorgangstypen in `vorgang` | Fachdaten gehören ins Fachmodul, Fristen in die Plattform; so sieht es die Vorgangskommunikation vor |
| Q2 | Prüfmittel und Kalibrierung verlassen `qualitaet` und `instandhaltung` zugunsten des eigenen Moduls, falls der Inhaber dem dortigen Entwurf folgt | eine führende Stelle (F15) |
| Q3 | Sperre heißt: `qualitaet` entscheidet, die Menge führt der Besitzer. Neue Kommandos: Halt und Menge „in Klärung“ in `fertigung`, Chargenstatus in `material` (über `IChargen`), später Sperrbestand in `lager` | `qualitaet` darf fremde Daten nur über deren Kommando ändern |
| Q4 | Fehlerkatalog: `fertigung` bietet einen Erweiterungspunkt für Ausschuss- und Fehlergründe mit eigener Grundliste; `qualitaet` liefert später den Katalog und übernimmt die vorhandenen Schlüssel | `fertigung` kommt zuerst und darf `qualitaet` nicht kennen; Muster wie beim Betriebskalender |
| Q5 | Die Rückmeldemaske ist datengetrieben: `qualitaet` liefert Felder, `fertigung` zeichnet sie | Seiten importieren keine Seiten anderer Module; nur so misst der Werker in `CO11` |
| Q6 | `dms` bekommt die Auskunft „Text an dieser Stelle der Zeichnung“ und zeigt eine Zeichnung mit fremden Marken (Stempel als Überlagerung, das Original bleibt unverändert) | Vorschlag beim Stempeln; F2 |
| Q7 | Schweißerprüfungen als Qualifikation mit Ablauf in `personal` (Minimum vorziehen); Schweißanweisung in `qualitaet` | Zielmodell sieht `IQualifikation` dort vor |
| Q8 | Dateiübernahme von Messmaschine und Messgerät über `integration` (`IImportformat`), implementiert von `qualitaet` | Zielmodell |
| Q9 | Ereignisnamen nach gebautem Muster: `qualitaet.pruefung.bestanden`, `.nichtbestanden`, `qualitaet.erstmuster.freigegeben`, `qualitaet.befund.gemeldet`, `qualitaet.sperre.gesetzt`, `.aufgehoben`, `qualitaet.reklamation.abgeschlossen` | einheitliche Namen |

### 6.2 Verträge und Ereignisse

| Art | Inhalt |
|---|---|
| Auskunft `IPruefstatus` | je Charge, Fertigungsauftrag oder Lieferposition: frei, in Prüfung, gesperrt, mit Auflage; offene Prüfaufträge; Nachweise als Dokumentverweise. Nutzer: `versand` |
| Kommando `IBefundMelden` | Befund mit Bezug idempotent anlegen. Nutzer: `versand`, Störknopf des Terminals; `fertigung` und `einkauf` melden stattdessen über ihre Ereignisse |
| Erweiterungspunkt `IPruefmerkmalart` | Technologie-Bausteine bringen eigene Merkmalarten mit (Schichtdicke, Nahtbewertung, Plattendicke) |
| Implementiert | `IRueckmeldemaske`, `IRueckmeldesperre` und den Katalog-Erweiterungspunkt (`fertigung`); `IPruefmittelverwendung` (Prüfmittel); `IAufgabenquelle`, `IObjektbezugAufloeser` (Kern, `vorgang`); `IDokumentobjekt` (`dms`); `IImportformat` (`integration`) |
| Abonniert | Fertigungsauftrag freigegeben (Prüfaufträge anlegen), Arbeitsgang gemeldet, Ausschuss gemeldet; Wareneingang gebucht, Fremdbearbeitung zurück (`einkauf`; bis dahin die neu angelegte Zukaufcharge aus `material`); Artikelindex freigegeben (Prüfplan auf den neuen Index übernehmen, Aufgabe an die AV); Prüfmittel gesperrt; Qualifikation läuft ab |
| Vorgangstypen | `qualitaet.pruefplan.fehlt`, `.befund.entscheiden`, `.sonderfreigabe`, `.reklamation.kunde`, `.reklamation.lieferant`, `.massnahme`, `.wirksamkeit.pruefen`, `.erstmuster.freigeben` |
| Nummernkreise | Prüfplan, Prüfauftrag, Befund, Reklamation, Schweißanweisung |
| Automatiken (F16) | Prüfauftrag aus Prüfplan: selbsttätig. Merkmalvorschlag beim Stempeln, Entscheidvorschlag, Nachfertigung: vorschlagen und bestätigen. Freigabe, Sonderfreigabe, Antwort an den Kunden: immer ein Mensch |

Abhängigkeiten: `qualitaet` referenziert nur Verträge von Modulen, die in der Kette davor stehen, und Stammdaten; alle optional (T4). Ohne `einkauf` und `lager` arbeitet es an Charge und Fertigungsauftrag. `fertigung` kennt `qualitaet` nie.

### 6.3 Rechte und Rollen

Neue mitgelieferte Rolle **Qualität**; im Kleinbetrieb trägt sie der Inhaber, Meister oder die AV zusätzlich. Schweißaufsicht ist dieselbe Rolle mit dem Recht für Schweißnachweise.

| Recht | Werker | Meister | AV | Qualität | Vertrieb |
|---|---|---|---|---|---|
| `qualitaet.pruefplan.sehen` (AmTerminal) | x | x | x | x | |
| `qualitaet.pruefplan.aendern` / `.freigeben` | | | x | x | |
| `qualitaet.pruefung.erfassen` (AmTerminal) | x | x | x | x | |
| `qualitaet.pruefung.entscheiden` (Urteil, Erstmuster) | | x | | x | |
| `qualitaet.befund.melden` (AmTerminal) | x | x | x | x | x |
| `qualitaet.befund.entscheiden` | | x | | x | |
| `qualitaet.sonderfreigabe.erteilen` | | | | x | |
| `qualitaet.reklamation.bearbeiten` | | | | x | x |
| `qualitaet.bericht.ausgeben` | | | x | x | x |
| `qualitaet.schweissnachweis.pflegen` | | | | x | |
| `qualitaet.kosten.sehen` (Feldrecht) | | | | x | |
| `qualitaet.einstellung.aendern` | | | | x | |

Der Werker sieht Sollwert, Toleranz und sein Ergebnis, nie Kosten und nie den Kunden (Feldrechte wie in `fertigung`).

### 6.4 T-Codes (B1; keiner ist heute vergeben)

`QP01`/`QP02`/`QP03` Prüfplan mit Stempeln · `QA03` Prüfauftrag anzeigen · `QA05` Prüfaufträge, Arbeitsliste · `QE11` Ergebnisse erfassen und freigeben · `QM01`/`QM02`/`QM03` Befund und Reklamation · `QM05` Befunde, Reklamationen, Maßnahmen · `QC05` Berichte und Bescheinigungen · `QW01`/`QW02`/`QW03` Schweißanweisung · `QW05` Schweißerprüfungen und Fälligkeit · `QK05` Kennzahlen und Regelkarte · `OQM1` Katalog, Regeln, Vorlagen. Der Werker braucht keinen davon: Er bleibt in `CO11`.

### 6.5 Nahtstelle zu den Prüfmitteln

`qualitaet` nutzt die Auskunft des Prüfmittelmoduls (einsetzbar am Stichtag, Messbereich, Auflösung) für den Vorschlag des Prüfmitteltyps am Merkmal und für den Hinweis „Auflösung zu grob für diese Toleranz“. Es speichert die Prüfmittelnummer am Messwert (Scan oder Kennung des Funk-Messmittels) und beantwortet über `IPruefmittelverwendung` die Frage „welche Messwerte entstanden mit diesem Mittel?“. Wird ein Prüfmittel gesperrt, zeigt die Erfassung es rot. Stamm, Kalibrierung, Ausgabe und Rückwirkungsprüfung bleiben dort.

## 7 Stufen, Aufwand, Reihenfolge

Aufwand in Wellen wie bisher (eine Welle = ein Paket mit Tests und Testrunde); Schätzung, **unsicher**.

| Stufe | Inhalt | Aufwand | Voraussetzung |
|---|---|---|---|
| **0 In `fertigung`** | Erstteil ja/nein, Haken Selbstprüfung, Ausschuss mit Grund, Halt, Sperrkarte; dazu die Vorkehrungen aus 7.1 | Teil von `fertigung` | – |
| **1 Befund und Reklamation** (kleinste nützliche, gebaut) | Modul, Befund aus Ausschuss, Störknopf, Wareneingang und Kundenmeldung; Menge in Klärung, Entscheid, Sonderfreigabe; Reklamation in drei Richtungen mit 8D-Bericht; Maßnahmen mit Wirksamkeit; Katalog; Listen | 1 Welle | `fertigung` Paket 1, `vorgang` Ausbau, `druck` |
| **2 Prüfplan und Messwerte** | Stempeln, Prüfplan je Index, Prüfauftrag selbsttätig, Erfassung in der Rückmeldung, Erstteil und Erstmuster mit Bericht, Messprotokoll, Handmessmittel als Tastatur | 2 Wellen | Stufe 1; `fertigung` Paket 5; Prüfmittel Stufe 1; `dms` (Q6) |
| **3 Wareneingang, Zeugnis, Versand** | Prüfung an der Zukaufcharge, Zeugnisprüfung, eigene Bescheinigung, `IPruefstatus`, Nachweispaket, Lieferantenbewertung | 1 Welle | `lager`, `einkauf`; Versandsperre mit `versand` |
| **4 Schweißen und Beschichten** | Schweißanweisung, Schweißerprüfung mit Sperre beim Start, Stichprobe der Aufsicht, Ofencharge mit Prozesswerten, Schichtdicke | 1 Welle | Stufe 2; `fertigung` Paket 4; `personal` Minimum |
| **5 Dateien und Geräte** | Übernahme aus Messmaschine und Messgeräten, Funk-Messmittel mit Kennung, Ausgabe im Austauschformat | 1 Welle | Stufe 2; `integration` |
| **6 Auswertung** | Regelkarte, Cp/Cpk, Kennzahlen, Produktionslenkungsplan als Ausgabe | ½ bis 1 Welle | Daten aus Stufe 2 |
| **7 Zertifizierung** | Audit, gelenkte Dokumente, Qualifikationen, Bericht für die Leitung | 1 Welle | Entscheidung für ein Zertifikat |

**Einordnung in die Reihenfolge** (entschieden am 28.12.2026; maßgeblich: [BACKLOG](../BACKLOG.md), „Jetzt, Danach, Später“): `auftrag` Paket 4 und Anfragemodul → **`fertigung` Paket 1 mit den Vorkehrungen aus 7.1** → `pruefmittel` Stufe 1 → `werkzeuge` Stufe 1 → `fertigung` Paket 2 → `werkzeuge` Stufe 2 → `pruefmittel` Stufen 2 und 3 → `auftrag` Paket 5 → `vorgang` Ausbau → **Qualität Stufe 1** → `lager` → `einkauf` → **Qualität Stufe 3** → übrige `fertigung` → **Qualität Stufe 2** → `plantafel` → `versand` → `faktura`; Stufen 4 bis 7 nach Bedarf. Stufe 1 so früh, weil sie fast nichts voraussetzt und die erste Reklamation nicht auf das Modul wartet.

### 7.1 Was der Fertigungsauftrag von Anfang an mitbringen muss

Alles Folgende kostet in Paket 1 wenig und erspart später einen Umbau von Tabellen, Ereignissen oder Seiten.

1. **Vierter Mengentopf „in Klärung“** neben Gut, Ausschuss, Nacharbeit, je Rückmeldung und je Arbeitsgang. Sonst muss gesperrte Ware als Ausschuss oder als Gut gebucht werden, und beides ist falsch.
2. **Ausschuss und Nacharbeit als Zeilen** (Menge je Grund, mehrere je Rückmeldung), Grund als unveränderlicher Schlüssel aus einem Katalog mit Sperren statt Löschen (F13), geliefert über einen Erweiterungspunkt mit Grundliste (Q4).
3. **Beide Erweiterungspunkte schon in Paket 1**, auch wenn noch niemand sie implementiert: `IRueckmeldemaske` mit den Feldarten Zahl mit Einheit und Grenzen, Ja/Nein, Auswahl, Foto, Scan, jeweils wiederholbar je Teil; `IRueckmeldesperre` mit den Zeitpunkten vor Start, vor Gutmenge größer 1, vor Fertig, vor Abschluss des Auftrags, Antwort mit Klartext.
4. **Prüfpflichten am Arbeitsgang als Liste** (Art, Pflicht, Herkunft), nicht als zwei feste Ja/Nein-Felder; Erstteil und Selbstprüfung sind die ersten beiden Einträge.
5. **Stabile Bezüge:** Arbeitsgangnummer und Rückmeldung haben unveränderliche Schlüssel; die Herkunft des Arbeitsgangs (Kalkulationsversion und Zeile) bleibt erhalten, damit ein Prüfplan je Artikel und Index den richtigen Arbeitsgang findet, auch nach Einfügen eines Nacharbeitsgangs.
6. **Ereignisse mit voller Nutzlast:** „Arbeitsgang gemeldet“ unterscheidet Start, Teilmeldung und Ende und nennt Auftrag, Arbeitsgang, Arbeitsplatz, Artikel, Index, Mengen je Topf, Fertigungslos und Sammelgang; „Ausschuss gemeldet“ nennt Grund und Menge je Zeile.
7. **Halt und „in Klärung“ als Kommando** für andere Module, idempotent, mit Grund und Objektbezug auf den Auslöser; Aufheben nur durch den Auslöser oder mit Recht.
8. **Forderungen des Kunden als Stand von damals am Auftrag:** Zeugnisart, Erstmuster, Prüfprotokoll gewünscht, Rückverfolgung; `IAuftragAuskunft` muss sie liefern.
9. **Person an der Rückmeldung** als schaltbares Fachfeld je Arbeitsgang (im Fertigungskonzept schon vorgesehen), damit die Schweißerzuordnung kein Sonderweg wird.
10. **Sammelgang vererbt:** Ergebnisse an Ofencharge, Pressung oder Nest müssen sich allen beteiligten Arbeitsgängen zuordnen lassen (Schlüssel des Sammelgangs in der Rückmeldung).
11. **Benötigter Prüfmitteltyp am Arbeitsgang** als Feld (aus dem Prüfmittelentwurf).

## 8 Grenze von „einer Software für alles“

Das ERP führt, **was** geprüft wird, **welches Ergebnis** gilt und **was daraus folgt**. Spezialprogramm bleibt, was ein Gerät steuert oder eine eigene Fachwissenschaft ist:

| Bleibt Spezialprogramm | Warum | Übernahme |
|---|---|---|
| Software der Koordinatenmessmaschine und optischer Messgeräte | steuert das Gerät, Messprogramme sind geräteeigen, Hersteller pflegt sie | Protokoll als Datei in einen überwachten Ordner: zuerst das in der Automobilindustrie verbreitete Textformat für Messwerte (Kopf-, Merkmals- und Wertedaten), dazu CSV; das PDF des Geräts als Anhang. Zuordnung über Auftragsnummer und Stempelnummer als Merkmalsname. Ob das Gerät dieses Format ausgibt, ist vor dem Kauf zu prüfen |
| Schichtdicken-, Rauheits-, Härtemessgerät mit eigenem Speicher | geräteeigene Auslese | CSV-Datei oder Tastatureingabe |
| Handmessmittel | – | Adapter oder Funkempfänger, der sich als Tastatur meldet: läuft ohne Treiber im Browser. Mit Kennung des Messmittels erst über die serielle Anbindung im Adapterdienst (Stufe 5) |
| Tiefe Statistik nach Konzernmethodik, MSA | eigene Fachwissenschaft, wenige Anbieter, nur bei Automobilkunden | Ausgabe der Messwerte im selben Textformat |
| FMEA-Werkzeug | siehe Abschnitt 2 | Dokument am Artikel |
| CAD und CAM | erzeugt die Zeichnung | Zeichnung als PDF im `dms`; Stempeln im ERP |
| Auslegung und Berechnung von Schweißnähten, Prüfung der Schweißverfahren | Sache der Schweißaufsicht und der Prüfstelle | Nachweise als Dokument an der Schweißanweisung |

Regel (F15): Für jede Übernahme ist festgelegt, wer führt. Messwerte führt nach der Übernahme das ERP; das Messprogramm führt sein Messprogramm. Eine Übernahme ist wiederholbar (gleiche Datei ändert nichts) und zeigt, was nicht zugeordnet werden konnte, statt es zu verwerfen.

## 9 Risiken

| Risiko | Gegenmaßnahme |
|---|---|
| Prüfpläne werden nicht gepflegt, das Modul bleibt leer (Hauptkritik an gekaufter Software) | Stufe 1 braucht keine; Prüfplan nur, wo Kunde oder Artikel es verlangen; Halbzeuge erzeugen ihn aus dem Artikel; Stempeln mit Vorschlag |
| Messen in der Rückmeldung bremst den Werker, er tippt Wunschwerte | Funk-Messmittel, wenige Serienmerkmale, Messwert statt Haken nur wo nötig; auffällig gleiche Werte zeigt die Auswertung |
| Vorschlag beim Stempeln liest falsch (Toleranz, Passung) | nie ohne Bestätigung; Herkunft „gelesen“ sichtbar; gilt nur bei Zeichnungen mit echtem Text, sonst Handeingabe |
| Normforderung falsch eingeschätzt | Schalter je Artikel und Kunde statt fester Annahme; Abschnitt 3 vor dem ersten Normauftrag mit der Prüfstelle abgleichen |
| Zwei Kataloge für Fehlergründe | ein Erweiterungspunkt, eine Quelle (Q4) |
| Kennzahlen und Fähigkeitswerte falsch gerechnet | Q5: Referenzwerte von Hand, Eigenschaftstests |
| Auswertung je Person entsteht nebenbei (wer hat Ausschuss gemeldet) | Feldrecht wie in `fertigung`, keine Auswertung je Person; vor Änderung fachkundig prüfen |
| Vorkehrungen in Paket 1 vergrößern den Fertigungsauftrag | nur Felder, Schlüssel und leere Erweiterungspunkte; keine Oberfläche |

## 10 Fragen an den Inhaber

**Entschieden am 28.12.2026: alle sechs nach Empfehlung.**

1. **Soll „Befund und Reklamation“ (Stufe 1) direkt nach dem Ausbau von `vorgang` kommen, vor `lager`?** *Empfehlung: ja.* Sie setzt fast nichts voraus, und die erste Reklamation kommt mit den ersten Lieferungen. Später gebaut, entstehen bis dahin Nebenlisten (F15).
2. **Welche Kundengruppen sind in den ersten zwei Jahren zu erwarten: allgemeiner Maschinenbau, Stahlbau mit EN 1090, Automobil, Lebensmittel?** *Empfehlung: für Maschinenbau planen (Stufen 1 bis 3), Stufe 4 beim ersten Stahlbauauftrag, Automobilumfang nicht vorbauen.* Auf Verdacht gebaute Nachweise verletzen F12; die Vorkehrungen aus 7.1 halten den Weg offen.
3. **Ist eine ISO-9001-Zertifizierung geplant, und wann?** *Empfehlung: Entscheidung offenlassen, aber Stufe 1 bis 3 so führen, dass die Nachweise von Anfang an entstehen.* Dann ist die Zertifizierung später vor allem ein Audit und keine Aufräumaktion; Stufe 7 folgt erst mit dem Termin.
4. **Wer gibt frei, solange es nur wenige Leute gibt: Darf der Meister Erstmuster und Befunde allein entscheiden?** *Empfehlung: zweite Person als Regel, mit der Einstellung „Inhaber darf allein freigeben“ und Vermerk im Protokoll.* Ein Zwang zu vier Augen hält im Kleinbetrieb die Fertigung an; ganz ohne Regel verliert die Freigabe ihren Wert.
5. **Sollen Funk-Messmittel von Anfang an beschafft werden?** *Empfehlung: zwei bis drei für die häufigsten Messungen (Messschieber, Bügelmessschraube, Dickenmessung), als Tastatureingabe.* Sie machen aus fünf Zahleneingaben fünf Tastendrücke und verhindern Tippfehler; alle Messmittel umzurüsten lohnt erst, wenn Messwerte in Serie erfasst werden.
6. **Ist eine Koordinatenmessmaschine geplant?** *Empfehlung: bei der Auswahl darauf achten, dass ihr Programm Messprotokolle im verbreiteten Textformat und als CSV ausgibt.* Dann ist die Übernahme (Stufe 5) eine kleine Aufgabe; ohne offenes Format bleibt nur das PDF als Anhang.

## 11 Widersprüche und Lücken gegenüber den gelesenen Unterlagen

1. **Reihenfolge:** erledigt; BACKLOG führt Stufe 1 seit dem 29.12.2026 vor `lager` (Frage 1).
2. **Fertigungsauftrag:** erledigt; Erweiterungspunkte und Mengentopf „in Klärung“ gehören jetzt zu Paket 1 ([Fertigung](fertigung.md) Abschnitt 14).
3. **Ausschussgründe** stehen im Fertigungskonzept als eigene Einstellung (`OCO1`); mit Q4 werden sie zum gemeinsamen Katalog.
4. **`material`** kennt den Chargenstatus „Prüfung“, aber kein Kommando, ihn zu setzen; `IChargen` muss es mitbringen.
5. **Automatisierung** (Abschnitt 3) nennt Toleranzen aus der Zeichnung „nur als Hinweis, nie als Rechengrundlage“. Das Stempeln bleibt dabei: Der gelesene Wert ist ein Vorschlag, gültig wird nur der bestätigte.
6. **„Intervallprüfungen“** im Zielmodell sind nicht näher beschrieben; hier verstanden als wiederkehrende Prüfaufträge mit Frist (etwa Requalifikation eines Teils). Fristen an Betriebsmitteln bleiben bei `instandhaltung`.
7. **Lebensmittelkontakt:** Die Konformitätserklärung ist im Fertigungskonzept `versand` oder `qualitaet` zugeordnet; hier als Bescheinigungsart in Stufe 3 eingeplant, Form und Unterschrift sind fachkundig zu prüfen.

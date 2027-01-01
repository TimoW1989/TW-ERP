# Konzept Kundenauftrag und Auftragsbestätigung (`auftrag`)

Stand 01.01.2027. Die Pakete 1 bis 5 sind gebaut (Paket 5: [Welle 20](../welle20-rahmen.md)); die Fragen in Abschnitt 16 sind entschieden, alle nach Empfehlung. Wo der gebaute Stand vom Konzept abweicht, steht es in Abschnitt 17. Grundlage: Zielmodell in [ARCHITEKTUR](../ARCHITEKTUR.md) (Zeile `auftrag`, Schicht 4), Leitplanken B1, B7, B9,
B12, B14, F1–F5, F13–F16, T2–T5, T11–T13, Q5, Konzepte [Angebot](angebot.md) (Abschnitte 7, 9), [Preise](preise.md) (Abschnitte 4, 7, Frage 3), [Partner](partner.md) (Abschnitte 3, 4),
[Belegangaben](belegangaben.md), [Anfragebearbeitung](anfragebearbeitung.md) (3.3, 3.4), [Vorgangskommunikation](vorgangskommunikation.md), [Automatisierung](automatisierung.md)
(Zeilen 3, 8, 11, 12, 20). Geprüft gegen den Code: `Vorhaben.Auftrag` und `Sperrregel` in `partner`, `Belegart.Auftragsbestaetigung` in `druck`, `Dokumentart` in `dms`,
`IVorartikel` und `ArtikelFreigegeben` in `material`, `IBetriebskalender` im Kern, `LieferzeitAt` und Nummernkreis in `angebot`.

## 1 Ziel und Ist-Stand

Aus einer Bestellung wird ein Auftrag mit einer Auftragsbestätigung (AB), ohne dass jemand das Angebot abtippt. Was von der Bestellung abweicht, ist sichtbar und entschieden,
bevor die AB hinausgeht. Der Auftrag ist ab dann die eine Quelle für Menge, Preis, Index und Termin (F15), auf die Fertigung, Versand und Rechnung später verweisen.

| Heute | Folge für dieses Modul |
|---|---|
| Das Angebot endet mit „angenommen“ samt Bestellnummer, Bestelldatum und bestellter Mengenzeile (Paket 3, Welle 8) | Die Annahme **ist** die Erfassung der Bestellung; der Auftrag übernimmt sie mit einem Klick |
| `IKundenAuskunft.PruefeAsync(Vorhaben.Auftrag)`: Auftragssperre und Stammsatzsperre → gesperrt, Liefersperre → Warnung | wird genutzt, nichts Neues |
| `IPreisAuskunft` mit Stichtag vom Aufrufer; `BelegregelnAsync` für Zuschläge und Mindestauftragswert | `auftrag` übergibt den Bestelleingang als Stichtag |
| `druck` kennt die Belegart Auftragsbestätigung; `dms` kennt nur die Dokumentart „Angebot“ (Spalte 12 Zeichen) | Dokumentarten „Bestellung“ und „Auftragsbest.“ ergänzen, Spalte verbreitern |
| Vorartikel mit endgültiger Nummer, Freigabe durch die AV, Ereignis `material.artikel.freigegeben` ohne Abonnent | `auftrag` wird der Abonnent |
| Kein Fertigungsauftrag, kein Lager, kein Lieferschein, keine Rechnung, keine Plantafel | nur Nahtstellen (Abschnitt 9); bis dahin Liefermeldung von Hand |

**Handgriffe, die entfallen (B14):** Angebot in den Auftrag abtippen; Bestellung Zeile für Zeile gegen das Angebot halten und die Abweichung im Kopf behalten; Preis und Preisblatt
heraussuchen; Mindermengenzuschlag rechnen; bei der AV nach dem Termin fragen und die Antwort übertragen; AB schreiben und ablegen; Liste „offene Aufträge“ nebenher führen.

## 2 Abgrenzung

- **Keine Kosten, keine Zeiten.** Wie `angebot` hält `auftrag` nur Preise und den Schlüssel der Kalkulation (Nummer, Version). Die Nachkalkulation kommt später und liest von dort.
- **Kein Fertigungsauftrag, keine Bestellung, keine Reservierung, kein Lieferschein, keine Rechnung.** Diese Module entstehen später und hängen sich an die Verträge aus Abschnitt 9.
- **Keine Kapazitätsplanung.** Der Termin ist ein Vorschlag aus Lieferzeit und Kalender, zugesagt von einem Menschen (Abschnitt 6).
- **Kein Auslesen der Bestellung.** Das PDF wird abgelegt; den Vergleich führt der Vertrieb, das System zeigt und merkt ihn. Das Auslesen (Automatisierung Zeile 19) füllt später dieselben
  Felder „laut Bestellung“ als Vorschlag.
- **Recht:** Wann ein Vertrag zustande kommt, wie eine von der Bestellung abweichende Bestätigung wirkt, ob Schweigen des Kunden genügt, ob Stornokosten verlangt werden können und
  welche Angaben eine AB enthalten muss, ist **fachkundig zu prüfen**. Das Konzept sieht Felder, Texte und Kennzeichnungen vor und behauptet nichts dazu.

## 3 Wege von der Bestellung zum Auftrag

**Entscheidung: ein Auftragsobjekt, fünf Einstiege, alle in `VA01`.** Jeder Einstieg belegt dieselbe Seite vor; danach ist der Ablauf gleich. Begründung: ein Abgleich, eine Prüfung,
eine AB, statt je Weg eine eigene Logik.

| Weg | Einstieg | Was das System vorbelegt | Eingabe |
|---|---|---|---|
| **A Angebot ganz** | „Auftrag anlegen“ am angenommenen Angebot oder `VA01` mit Angebotsnummer | Kopf, Anschriften und Bedingungen als Abbild, alle angenommenen Positionen mit Artikel, Index, Menge, Preis samt Herkunft, Lieferzeit, Einmalkosten, Belegangaben; Bestellnummer, -datum und Bestell-PDF aus der Annahme | 1 Klick |
| **A Angebot teilweise oder andere Menge** | wie oben | nicht bestellte Positionen fehlen; bei anderer Menge Preis der erreichten Staffel (nächstkleinere angebotene Menge) mit Hinweis; Alternativen: genau eine je Gruppe | Menge je abweichender Position |
| **B Wiederholteil** | `VA01` mit Kunde und Artikel | aktueller freigegebener Index, Preis nach Abschnitt 4.2, Lieferzeit und Menge des letzten Auftrags als Vorschlag, letzter Preis als Hinweis daneben | Artikel, Menge, Bestellnummer, Wunschtermin |
| **C Direkt (Zuschnitt, Lagerartikel am Telefon)** | `VA01` mit Kunde | Zuschnittzeile wie im Angebot (Preis, Gewicht, Mindermenge beim Verlassen der Menge), Lieferzeit aus der Einstellung | 5 Felder je Zuschnitt |
| **D Abruf aus Rahmen** | `VA01` mit Rahmennummer oder „Abruf“ am Rahmen | Position, Preis und Bedingungen des Rahmens, Restmenge | Menge, Termin, Abrufnummer |
| **E Rahmen** | `VA41` (aus Angebot oder direkt) | wie A, mit Gesamtmenge und Laufzeit statt Termin | Laufzeit |

- **Annahme nur einmal erfassen:** Ist das Angebot noch nicht angenommen, nimmt `VA01` Bestellnummer, Datum, Mengen und PDF auf und ruft das Kommando `IAngebotAnnahme` von `angebot`
  (idempotent). Der Vertrieb erfasst die Bestellung also einmal, gleich von welcher Seite er kommt. `angebot` merkt sich den Auftrag über das Ereignis `auftrag.auftrag.angelegt`.
- **Telefon ohne Bestellnummer** ist erlaubt: Bestellart „telefonisch“ mit Name und Datum; die AB ist dann der schriftliche Beleg. Annahme, in Frage 2 mit abgefragt.
- **Bestell-PDF (F2):** Dokumentart „Bestellung“ am Objekt `auftrag`/`Auftrag`/`<Nummer>`, per Ziehen auf die Seite, auch vor dem ersten Sichern (Eingang des `dms`). Liegt es schon am
  Angebot, speichert der Auftrag nur den Verweis; es gibt keine zweite Datei. Fehlt das PDF bei Bestellart „schriftlich“, warnt die Seite beim Bestätigen (kein Halt).
- **Doppelte Bestellnummer:** Schlüssel Kunde + normalisierte Bestellnummer (Großschrift, ohne Leerzeichen und Trennzeichen). Treffer zeigt beim Verlassen des Felds „gibt es schon:
  Auftrag 3000123 vom 04.01.2027, 2 Positionen“ mit Sprung. Weiter geht es nur mit Grund (Nachbestellung, Abruf, Korrektur), der im Protokoll steht. **Kein hartes Verbot:** Kunden
  verwenden eine Nummer für mehrere Abrufe. Abrufe desselben Rahmens mit verschiedener Abrufnummer lösen keinen Hinweis aus.
- **Rahmen und Abruf:** Der Rahmen ist ein Auftrag der Art „Rahmen“ (Menge, Preis, Laufzeit, keine Termine, löst keine Fertigung aus). Jeder Abruf ist ein eigener Auftrag der Art
  „Abruf“ mit Bezug auf die Rahmenposition, eigener AB und eigenem Termin. Preis des Abrufs = Rahmenpreis, unabhängig von der Abrufmenge. Rest = Rahmenmenge − Summe der nicht
  stornierten Abrufe; ein Abruf über den Rest oder nach Laufzeitende braucht eine Entscheidung mit Grund. Aufgabe an den Betreuer 30 Tage vor Laufzeitende mit der Restmenge.

## 4 Abgleich und Preisfindung

### 4.1 Abgleich Bestellung gegen Angebot

**Entscheidung: Der Vertrieb trägt nur ein, was abweicht; jede Abweichung ist eine Zeile mit Pflichtentscheidung.** Vorbelegt ist „laut Bestellung = unser Wert“. Ein Feld „laut
Bestellung“ steht neben Preis, Menge, Index, Werkstoff, Termin sowie Zahlungs- und Lieferbedingung; ändert der Vertrieb es, entsteht die Abweichung.

| Merkmal | Vergleich | Mögliche Entscheidung |
|---|---|---|
| Preis | Preis je Preiseinheit laut Bestellung gegen gefundenen Preis; Differenz in € und % | Bestellpreis übernehmen (innerhalb der Grenze, sonst Freigabe) · unser Preis bleibt · Rückfrage |
| Menge | gegen die angebotenen Mengenzeilen | Staffelpreis der erreichten Stufe · unter der kleinsten Staffel: kein Preis, Klärung (Abschnitt 4.2) |
| Zeichnungsindex | bestellter gegen angebotenen und gegen aktuellen Index | bestellter Index gilt (F4, wenn freigegeben) · Index fehlt: anlegen und neu bewerten lassen · Rückfrage |
| Werkstoff, Oberfläche | Text der Bestellung gegen die Belegangaben des Artikels | unsere Angabe bleibt · Rückfrage; nie stilles Übernehmen |
| Termin | Wunschtermin gegen frühesten Termin (Abschnitt 6) | Wunsch bestätigen · späteren Termin bestätigen |
| Zahlungs-, Lieferbedingung | gegen Angebot bzw. Kundenstamm | unsere bleibt · übernehmen (immer Freigabe, wie im Angebot) |
| Sonstiges | freier Text (Einkaufsbedingungen des Kunden, Vertragsstrafe, Verpackung) | zur Kenntnis · Rückfrage; Wirkung **fachkundig prüfen** |

- **Sichtbar:** Marke an der Position, Zähler im Kopf, Reiter „Abgleich“ mit allen Zeilen (laut Bestellung, unser Wert, Differenz, Entscheidung, wer, wann). Solange eine Zeile
  „offen“ oder „Rückfrage“ ist, gibt es keine endgültige AB.
- **„Unser Wert bleibt“ erscheint in der AB als Abweichung** (Abschnitt 5). „Übernommen“ erscheint dort nicht, bleibt aber am Auftrag gegen das Angebot sichtbar (B7).
- **Ehrlich:** Ohne Auslesen erkennt das System keine Abweichung selbst; es erzwingt nur, dass der Vergleich bestätigt wird (ein Klick „Bestellung entspricht“ je Auftrag, protokolliert).

### 4.2 Preisfindung

**Entscheidung: gültiges Angebot vor Kundenpreis vor Standard; Stichtag ist der Bestelleingang** (entschieden in Preise, Frage 3). Reine Funktion in `Domain/`, sie liest keine Uhr.

| Rang | Quelle | Bedingung |
|---|---|---|
| 0 | Rahmenposition | nur Abruf; Laufzeit umfasst den Bestelleingang |
| 1 | Angebotsposition | Angebot versendet oder angenommen, Bestelleingang ≤ „gültig bis“, Artikel **und Index** gleich, Menge ≥ kleinste angebotene Menge; es gilt die größte Staffel ≤ Bestellmenge |
| 2 | `IPreisAuskunft` mit Stichtag Bestelleingang | dort Vereinbarung vor Kundenliste vor Standardliste (Preise, Abschnitt 4) |
| – | kein Treffer | Preis von Hand mit Grund und eigenem Recht; die freigegebene Kalkulation wird als Vorschlag gezeigt, nie still übernommen |

- **Angebot abgelaufen:** Rang 1 greift nicht. Die Seite zeigt „Angebot 2000123/2 seit 11.02.2027 abgelaufen, Angebotspreis 15,50 €, Preis heute 16,10 €“; der Vertrieb wählt, die Wahl
  des alten Preises verlangt einen Grund und zählt als Preis von Hand für die Freigaberegel.
- **Menge unter der kleinsten Staffel oder anderer Index:** kein Angebotspreis; Aufgabe „Staffel nachkalkulieren“ bzw. „neuen Index bewerten“ an die Kalkulation.
- **Der Liefertermin ändert den Preis nie.** Eine Änderung nach der Bestätigung behält Stichtag und Preis; nur eine neue Position bekommt den Preis zum Tag der Änderung.
- **Mindestauftragswert und Zuschläge** rechnet `IPreisAuskunft.BelegregelnAsync` über die Warenpositionen des Auftrags; die Zeilen stehen als „vom System“ im Auftrag (Preise,
  Abschnitt 7). Sie werden bei jeder Änderung neu gerechnet, auch nach Teilstorno. Entfernen braucht Grund und `auftrag.preis.aendern`. Abruf: siehe Frage 4.
- **Freigabe:** Preis von Hand ohne Quelle über 500 €, Preis mehr als 5 % unter dem gefundenen, abweichende Zahlungs- oder Lieferbedingung (weitere Regeln in Abschnitt 17, 25 bis 34) → Bestätigen nur mit
  `auftrag.auftrag.freigeben`, Vier-Augen wie im Angebot. Grenzen als Daten in `OVA1`, ab Werk wie im Angebot (Frage 3).
- **Herkunft** ist dieselbe Marke wie in `preise` und `angebot`; gespeichert als Stand von damals (B7).

## 5 Auftragsbestätigung

**Entscheidung: Der Auftrag ist ein fortlebendes Objekt mit festen Positionsnummern; jede AB ist ein eingefrorenes Abbild (Version 1, 2, …) mit eigenem PDF.** Anders als beim Angebot
wird nicht je Version eine Kopie der Zeilen angelegt, weil Fertigung, Versand und Rechnung auf Auftrag + Position verweisen und diese Schlüssel sich nie ändern dürfen (F13).

- **Inhalt:** Briefkopf und Pflichtangaben aus `druck`; Rechnungs- und Lieferanschrift; Ansprechpartner „Vorgabe für Auftragsbestätigung“; Auftragsnummer mit Version und Datum;
  Bestellnummer, -datum und Bestellart; Angebotsbezug. Je Position: Positionsnummer, **Bestellposition des Kunden**, Artikelnummer, Kunden-Sachnummer, Bezeichnung, die Angaben aus
  `IPositionsangaben` für den Belegzweck AB (Werkstoff, Oberfläche, Zeichnung **mit Index**, Zeugnis), Menge, Preis je Preiseinheit, Positionswert, **bestätigter Termin je
  Einteilung**, Hinweis „Material wird beigestellt“. Danach Einmalkosten, Zuschläge, Mindermengenzuschlag, Nettosumme (Steuer wie im Angebot: netto mit Hinweis, Endbetrag als Schalter),
  Zahlungs- und Lieferbedingung, Texte. Nie im Beleg: Kosten, Kalkulation, interne Preisherkunft, Klärungsvermerke.
- **Abweichungen von der Bestellung deutlich:** Über der Positionstabelle steht der Block „Abweichungen von Ihrer Bestellung“ als Tabelle (Position, Merkmal, laut Bestellung,
  bestätigt). Die betroffene Position trägt zusätzlich eine Kennzeichnung. Gibt es keine, steht dort nichts. Der Begleittext zum Block ist ein Textbaustein; Wortlaut und Wirkung
  **fachkundig prüfen**.
- **Termin:** je Einteilung ein Datum (Bedeutung siehe Frage 1). Bei Beistellung steht „… Arbeitstage nach Eingang des beigestellten Materials“, bis der Eingang gemeldet ist.
- **Versionen:** Jede bestätigte Änderung erzeugt Version n+1 mit „ersetzt Version n vom …“ und dem Block „Änderungen gegenüber Version n“ (Position, Merkmal, alt, neu). Alte
  Versionen bleiben lesbar mit ihrem PDF; ein ausgegebenes PDF wird nie neu erzeugt. Die Vorschau trägt „Entwurf“ und wird nicht abgelegt. Ablage: Dokumentart „Auftragsbest.“ am Auftrag.
- **Bestätigen prüft auf dem Server, in dieser Reihenfolge; jeder Fund hält an und nennt Position, Klartext und Sprungziel:**

| Prüfung | Quelle | Wirkung |
|---|---|---|
| Kunde aktiv, keine Auftrags- oder Stammsatzsperre | `IKundenAuskunft.PruefeAsync(Vorhaben.Auftrag)` | **gesperrt** (409 mit Grund); Liefersperre nur Warnung |
| Artikel freigegeben, kein Vorartikel, nicht gesperrt | `IArtikelAuskunft` | hält an; Aufgabe an die AV (Abschnitt 7) |
| Index vorhanden und freigegeben | `IArtikelAuskunft` | hält an |
| **Werkstoff im Stamm zugeordnet** und alle Pflichtangaben des Belegzwecks AB | `IPositionsangaben` (entschieden in Belegangaben, Frage 2) | hält an; ohne den Vertrag ersatzweise „Werkstoff am Artikel gesetzt“ |
| Preis vorhanden, Abweichungen entschieden, Freigabe erteilt | Abschnitt 4 | hält an |
| Klärungspunkte erledigt, Termin je Einteilung zugesagt | Abschnitte 6, 7 | hält an |
| Regeneratvorgabe des Kunden | `IKundenRezyklatpruefung` | Hinweis; Sperre erst an Reservierung und Lieferung (F11) |

- **Partnersperre (entschieden in Partner und Angebot):** Mit Auftragssperre lässt sich kein Auftrag anlegen und keiner bestätigen. Die Bestellung bleibt als Annahme am Angebot
  (dort erlaubt mit Warnung) oder als Dokument am Kunden; an die Rolle mit `partner.sperre.setzen` geht die Aufgabe „Bestellung trotz Auftragssperre“. Wird nach der Bestätigung
  gesperrt, läuft der Auftrag weiter; unbestätigte Aufträge des Kunden stehen in `VA05` mit der Marke „gesperrt“. Ein Interessent wird vor dem Bestätigen über „fehlt noch“ zum Kunden.
- **Ausgeben und Versenden** wie im Angebot: PDF erzeugen und ablegen, „E-Mail vorbereiten“, danach „Versendet“ mit Weg und Empfänger. Die AB bestätigt immer ein Mensch (F16).

## 6 Terminermittlung ohne Plantafel

**Entscheidung: Das System schlägt den frühesten Termin vor und zeigt die Terminlast; zugesagt wird von Hand mit eigenem Recht.** Mehr wäre Scheingenauigkeit.

| Was ohne Kapazitätsplanung geht | Was nicht geht (und nicht vorgetäuscht wird) |
|---|---|
| Frühester Termin = Starttag + Lieferzeit in Arbeitstagen über `IBetriebskalender` | Aussage, ob eine Maschine frei ist |
| Starttag = Tag der Bestätigung; bei Beistellung der gemeldete Materialeingang (entschieden 23.12.2026) | Durchlaufzeit aus Arbeitsgängen, Rüstfolgen, Schichten |
| Lieferzeit aus der Angebotsposition, sonst aus dem letzten Auftrag des Artikels, sonst Vorgabe je Positionsart (`OVA1`), sonst Eingabe | Beschaffungszeit für Material und Fremdleistung (die AV trägt Tage als Zuschlag ein, bis `einkauf` sie liefert) |
| Vergleich mit dem Wunschtermin: „Wunsch 5 Arbeitstage früher als möglich“ | Auswirkung eines neuen Auftrags auf schon bestätigte |
| Terminlast: Zahl der schon bestätigten, offenen Einteilungen je Kalenderwoche neben dem Datumsfeld, überfällige eigens | Auslastung in Stunden |

- **Wunsch auf einem freien Tag** (Wochenende, Feiertag, Betriebsruhe; entschieden 29.12.2026): Vorgeschlagen wird der letzte Arbeitstag davor, damit die Ware rechtzeitig kommt; liegt der vor dem frühesten Termin, der erste mögliche danach.
  Der Hinweis nennt den Wunsch, den Grund und den vorgeschlagenen Tag. Die Regel gilt überall, wo ein Termin vorgeschlagen oder vom Vertrieb selbst zugesagt wird, auch in der Änderung.
- **Drei Termine je Einteilung, getrennt gespeichert:** Wunschtermin (Kunde), **bestätigter Termin** (steht in der AB, ändert sich nur über eine neue AB-Version), geplanter Termin
  (kommt später aus der Planung, bis dahin leer). Jede Änderung steht mit Grund in der Terminhistorie.
- **Wer zusagt:** `auftrag.termin.zusagen` (AV). Positionsarten, die der Vertrieb innerhalb der Vorgabe-Lieferzeit selbst zusagt, stehen in `OVA1` (ab Werk Zuschnitt und
  Lagerartikel, Frage 2). Ein Termin vor dem frühesten Termin geht nur mit dem Recht und einem Grund.
- **Naht zu Fertigungsauftrag und Plantafel:** `fertigung` liest die Einteilungen mit bestätigtem Termin als Endtermin. `plantafel` meldet über das Kommando `ILiefertermin` den
  geplanten Termin je Einteilung zurück; `auftrag` zeigt die Differenz und legt bei „geplant nach bestätigt“ eine Aufgabe an den Betreuer an. Der bestätigte Termin wird dabei nie
  still geändert. Mit der Plantafel ersetzt deren Auskunft den Vorschlag aus der Lieferzeit; Felder und Seite bleiben.

## 7 Klärung vor der Bestätigung und Übergabe an die AV

**Entscheidung: eine Prüfliste je Position aus einem festen Katalog; was das System weiß, hakt es selbst ab.** Berechnete Punkte werden bei jedem Laden und beim Bestätigen neu
ermittelt und nicht gespeichert; bestätigte Punkte sind Zeilen mit Benutzer und Zeit.

| Punkt | Entsteht | Klärt | Erledigt durch |
|---|---|---|---|
| Artikel statt Vorartikel | Status „Vorartikel“ | AV (`material.artikel.freigeben`) | Ereignis `material.artikel.freigegeben`, selbsttätig |
| Zeichnung und Index freigegeben | Index fehlt, „in Arbeit“ oder gesperrt | AV | Indexfreigabe in `material`, selbsttätig |
| Werkstoff zugeordnet, Pflichtangaben | „Fehlend“ aus `IPositionsangaben` | AV, Kalkulation | Pflege am Artikel, selbsttätig |
| Beistellung | Kennzeichen an der Position (aus Kalkulation oder von Hand) | Vertrieb | Menge und erwarteter Eingang eingetragen; später Wareneingang |
| Zeugnis | Vorgabe des Kunden, Artikel oder Bestellung | Vertrieb bestätigt die Art | Haken; Art steht an der Position |
| Fremdleistung | Kalkulation enthält einen Fremdarbeitsgang | AV (später `einkauf`) | Durchlaufzeit in Tagen eingetragen |
| Erstmuster | Vorgabe des Kunden und erster Auftrag je Artikel + Index | AV | Haken mit Vermerk |
| Termin machbar | immer | AV, bei den Arten aus `OVA1` der Vertrieb | Terminzusage |
| Preis und Abweichungen | Abschnitt 4 | Vertrieb, ggf. Freigeber | Entscheidung je Zeile |

- **Übergabe mit einer Aufgabe:** Sichert der Vertrieb einen Auftrag mit offenen Punkten der AV, meldet `auftrag` als `IAufgabenquelle` genau **eine** Aufgabe „Auftrag 3000123
  klären“ an die Rolle AV, fällig nach einem Arbeitstag, mit Kunde, Positionen und offenen Punkten, ohne Preise. Sie erledigt sich selbst, wenn kein Punkt der AV mehr offen ist;
  dann entsteht die Aufgabe „Auftrag bestätigen“ beim Betreuer. Rückfragen der AV stehen als Notiz am Punkt (bis zum Ausbau von `vorgang`).
- **Gleichzeitig arbeiten:** Punkte und Terminzusage haben eigene Endpunkte und einen eigenen Versionsstand; die AV stört den Vertrieb am Kopf nicht (Abschnitt 10).
- **Vorartikel wird Artikel, ohne Dublette und ohne zweites Tippen:** Die Nummer bleibt (F13); freigegeben wird derselbe Stammsatz. Die Aufgabe springt in die geführte Anlage
  (`MM02`) dieses Artikels. `auftrag` übergibt dabei über `IVorartikel` (Ergänzung „Freigabe vorbereiten“) als **Vorschlag**, was aus Angebot und Kalkulation schon bekannt ist:
  Werkstoff, Stückgewicht, Kunden-Sachnummer, bestellter Index. `material` selbst kennt die Kalkulation nicht (Schichtregel). Die Dublettenprüfung läuft bei der Freigabe erneut; ein
  Treffer heißt „ersetzt durch“, und `auftrag` stellt die Position per Knopf auf den Nachfolger um. Die Aufgabe „Vorartikel freigeben“ aus `material.freigabe.melden` entfällt für
  Artikel, zu denen eine Auftragsaufgabe besteht (sonst zwei Aufgaben für dasselbe).
- **Neuer Index in der Bestellung:** `IVorartikel.AnlegenOderFinden` legt nur den fehlenden Index an; Position wartet, Aufgabe „neuen Index bewerten“ an die Kalkulation.

## 8 Status, Teillieferung, Änderung, Storno, Sperren, Nachverfolgung

**Status je Position** (gespeichert): Offen → Bestätigt → Teilgeliefert → Geliefert → Berechnet; daneben Storniert. **Status des Kopfs** wird aus den Positionen abgeleitet und nie
getrennt gesetzt: Erfasst (keine AB) → Bestätigt → Teilgeliefert → Geliefert → Abgeschlossen; Storniert, wenn alle Positionen storniert sind. Rahmen: Erfasst → Bestätigt →
Ausgeschöpft | Abgelaufen | Beendet. Kennzeichen neben dem Status, keine eigenen Stufen: „Klärung offen (n)“, „Änderung offen“, „Halt“, „Kunde gesperrt“.

- **Teillieferung über Einteilungen:** Jede Position hat 1 bis n Einteilungen (Menge, Wunschtermin, bestätigter Termin, geplanter Termin, geliefert, berechnet). Im Regelfall gibt es
  genau eine und die Seite zeigt sie nicht eigens; F2 klappt sie auf. Summe der Einteilungen = Positionsmenge. Ob Teillieferung erlaubt ist und welche Über- und Unterlieferung gilt,
  kommt als Vorbelegung aus der Kundenvorgabe. Eine Einteilung ist erledigt, wenn geliefert ≥ Menge × (1 − Unterlieferung).
- **Liefermeldung:** Bis es `versand` gibt, meldet ein Mensch „geliefert“ je Einteilung (Menge, Datum, Lieferscheinnummer als Text; Recht `auftrag.lieferung.melden`). Mit `versand`
  schreibt dessen Ereignis dieselbe Zeile, und die Handmeldung ist gesperrt. Ehrlich: Bis dahin entsteht der Lieferschein außerhalb des Systems.
- **Änderung nach der Bestätigung nur über einen Änderungsantrag.** Der Antrag hält Auslöser (Kunde, wir), Grund und die neuen Werte (Menge, Termin, Index, Preis, neue Position,
  Storno) getrennt vom Auftrag. Erst „Änderung bestätigen“ schreibt sie in einer Transaktion in den Auftrag, erzeugt die AB-Version n+1 und das Ereignis `auftrag.auftrag.geaendert`.
  Verwerfen ändert nichts. Begründung: Der Auftrag ist nie in einem halben Stand, den Fertigung oder Versand lesen könnten. Vor der ersten AB wird direkt geändert.
- **Was noch änderbar ist:** Menge nie unter die gelieferte; Preis einer berechneten Menge nie (Korrektur ist Sache von `faktura`); Index nur, solange nichts geliefert ist. Darüber
  hinaus fragt `auftrag` vor dem Bestätigen der Änderung alle Folgemodule über den Erweiterungspunkt `IAuftragsbindung` (Abschnitt 9): frei, Warnung mit Klartext („Material bestellt“,
  „40 von 100 gefertigt“) oder gesperrt. Solange kein Folgemodul besteht, beantwortet die AV dieselbe Frage über einen Pflichtpunkt „Stand der Fertigung“ am Antrag.
- **Storno** ist ein Änderungsantrag der Art Storno für Position oder Auftrag, mit Grund aus Katalog (Bedarf entfallen, Termin, Preis, Fehlbestellung, Sonstiges) und Recht
  `auftrag.auftrag.stornieren`. Angefallene Kosten lassen sich als Position „Stornokosten“ vorschlagen (Frage 5; Anspruch **fachkundig prüfen**). Ergebnis: AB-Version mit dem Vermerk
  „storniert“, Ereignis `auftrag.auftrag.storniert`. Nichts wird gelöscht; gelöscht wird nur ein nie bestätigter Auftrag ohne Dokumente.
- **Sperren:** „Halt“ je Position oder Auftrag mit Grund (z. B. Zeichnung in Klärung beim Kunden), eigenes Kennzeichen im Ereignis, damit Folgemodule nicht weiterarbeiten. Ein
  bestätigter Auftrag ist bis auf Halt, Notizen und Liefermeldung unveränderlich (409), alles andere läuft über den Antrag. Wird ein Index gesperrt oder eine Kundenvorgabe geändert,
  zeigt `auftrag` die betroffenen offenen Positionen als Liste mit Entscheidung je Zeile (F6, `IIndexverwendung`, `VorgabeGeaendert`).
- **Nachverfolgung als Aufgaben** (selbsttätig, je Mandant abschaltbar): „Auftrag klären“ (AV), „Auftrag bestätigen“ (Betreuer, fällig 2 Arbeitstage nach Bestelleingang, Vorgabe),
  „Beistellmaterial fehlt“ (am erwarteten Eingang), „Termin überschritten“ (Betreuer, am Arbeitstag nach dem bestätigten Termin), „Rahmen läuft aus“. Alle erledigen sich selbst.
  Nach bestätigter Änderung oder bestätigtem Storno kommt „Auftragsbestätigung versenden“ an den Betreuer, solange die neueste Fassung nicht als versendet gemeldet ist: je Fassung eine Aufgabe, eine neue löst die alte ab.

## 9 Nahtstellen: Verträge und Ereignisse

Gebaut werden jetzt nur die Ereignisse im Ausgangsbuch und die Tabellen, an denen später angeschlossen wird. Die Verträge entstehen mit dem ersten Nutzer (wie bei `angebot`),
ihre Form steht hier fest. Fachlicher Schlüssel für alle Folgebelege: **Auftragsnummer / Position / Einteilung**, dazu immer Artikel + Index (F5).

| Vertrag oder Ereignis | Art | Inhalt |
|---|---|---|
| `IAuftragAuskunft` | A | Auftrag mit Positionen, Einteilungen, Terminen, Status, Halt, Beistellung, Zeugnis, Kalkulation (Nummer, Version), Belegangaben als Stand von damals; offene Aufträge zu Kunde oder Artikel + Index. Preise, Werte und Bedingungen unter `[Feldrecht("auftrag.preis.sehen")]` |
| `ILiefertermin` | K | geplanten Termin je Einteilung melden (Aufrufer `plantafel`, idempotent); ändert nie den bestätigten Termin |
| `IAuftragsbindung` | E | „Was hängt an dieser Position?“ → frei, Warnung mit Text, gesperrt; implementiert von `fertigung`, `einkauf`, `lager`, `versand`, `faktura` |
| `auftrag.auftrag.angelegt` | Ereignis | Auftrag, Kunde, Angebot mit Version; `angebot` merkt sich den Auftrag |
| `auftrag.auftrag.freigegeben` | Ereignis | erste AB ausgegeben: Positionen mit Artikel, Index, Menge, Einteilungen, Terminen, Kalkulation; **ohne Preise** |
| `auftrag.auftrag.geaendert` | Ereignis | AB-Version, je Position alt und neu für Menge, Termin, Index, Halt |
| `auftrag.auftrag.storniert`, `.abgeschlossen` | Ereignis | betroffene Positionen |

**Freigabe = Ausgabe der ersten AB.** Eine zweite Stufe „zur Fertigung freigeben“ gibt es nicht; wer vor der Bestätigung beschaffen muss, tut das später über `einkauf` ohne Auftrag.

| Später | liest und abonniert | meldet zurück | Folge in `auftrag` |
|---|---|---|---|
| `fertigung` | Auskunft; freigegeben, geändert, storniert | Ereignis „Fertigungsauftrag fertig“; `IAuftragsbindung` | Anzeige „in Fertigung“, „gefertigt“ als Lesemodell an der Einteilung |
| `einkauf` | freigegeben (Handelsware, Fremdleistung, Zeugnis mitbestellen) | `IAuftragsbindung`; „Liefertermin verschoben“ | Aufgabe an den Betreuer; Beschaffungszeit ersetzt die Eingabe der AV |
| `lager` | freigegeben (Reservierung für Lagerartikel und Zuschnitt), Beistellung als Wareneingang im Eigentum des Kunden | „Reservierung fehlgeschlagen“, Wareneingang Beistellung | Klärungspunkt öffnet bzw. erledigt sich; Starttag des Termins |
| `versand` | lieferbare Einteilungen, Anschrift und Bedingungen als Abbild; Liefersperre selbst über `partner` | „Lieferschein gebucht“ mit Auftrag, Position, Einteilung, Menge, Datum | Liefermeldung mit Quelle `versand`, Status |
| `faktura` | Preise und Steuerfall als Stand von damals | „Rechnung gebucht“ je Einteilung | „berechnet“, Abschluss |
| `plantafel` | Einteilungen und Termine | `ILiefertermin`, „Termin gefährdet“ | geplanter Termin, Aufgabe |
| Nachkalkulation | – (liegt unter `auftrag`) | Erweiterungspunkt von `kalkulation`, den `auftrag` und `fertigung` implementieren | Auftrag liefert Menge, Erlös und Kalkulationsschlüssel |

Alle fremden Verträge werden optional aufgelöst (T4): ohne `angebot` Wege B und C, ohne `preise` Preise von Hand, ohne `druck` eine AB am Bildschirm, ohne `vorgang` keine Aufgaben.

## 10 Rechte, Protokoll, gleichzeitiges Bearbeiten

| Berechtigung | Inhalt | A | K | AV | V | VL | W | L |
|---|---|---|---|---|---|---|---|---|
| `auftrag.auftrag.sehen` | Aufträge, Positionen, Termine, Status, Klärung – **ohne Preise** | x | x | x | x | x | – | x |
| `auftrag.preis.sehen` (Feldbündel) | Preise, Werte, Summen, Herkunft, Zahlungsbedingung, Abgleichszeilen zum Preis | x | x | – | x | x | – | – |
| `auftrag.auftrag.anlegen` / `.aendern` | erfassen, Abgleich, Änderungsantrag stellen | x | – | – | x | x | – | – |
| `auftrag.preis.aendern` | Preis von Hand, Bestellpreis übernehmen, Systemzeile entfernen | x | – | – | x | x | – | – |
| `auftrag.klaerung.bearbeiten` | technische Klärungspunkte, Entscheidung zu gesperrtem Artikel oder Index | x | x | x | – | – | – | – |
| `auftrag.termin.zusagen` | Termin je Einteilung zusagen und ändern, Stand der Fertigung am Antrag | x | – | x | – | – | – | – |
| `auftrag.auftrag.bestaetigen` | AB ausgeben, „Versendet“, Änderung bestätigen | x | – | – | x | x | – | – |
| `auftrag.auftrag.freigeben` | Freigabe bei Grenzüberschreitung (Vier-Augen) | x | – | – | – | x | – | – |
| `auftrag.auftrag.stornieren` | Storno bestätigen | x | – | – | – | x | – | – |
| `auftrag.lieferung.melden` | Liefermeldung von Hand (bis `versand`) | x | – | x | – | – | – | – |
| `auftrag.auswertung.sehen` | nicht gebaut: `VA06` sieht, wer Aufträge sieht (Abschnitt 17, 51); kommt mit Bestand und Eingang für die Leitung | x | – | x | x | x | – | – |
| `auftrag.einstellung.aendern` | `OVA1` | x | – | – | – | – | – | – |

- **Kosten nur mit Kostenrecht:** `auftrag` speichert keine Kosten. Deckungsbeitrag und Soll-Ist zeigt später die Nachkalkulation unter dem Kostenrecht von `kalkulation`; bis dahin
  führt vom Auftrag nur ein Sprung zur Kalkulation, der deren Rechte prüft. Ein eigenes Kostenrecht in `auftrag` wird nicht angelegt (T11: kein unbenutzter Schlüssel).
- **AV ohne Preise** weicht bewusst vom Angebot ab (dort sieht die AV Preise); der Feldfilter entfernt die Felder aus jeder Antwort, die AB als PDF ist nur mit `auftrag.preis.sehen`
  abrufbar. Freigeben und Stornieren dürfen neben dem Administrator die Vertriebsleitung (VL).
- **Protokoll (T13):** alle Entitäten `[Protokolliert]`, `…/{nummer}/aenderungen`. Eigens festgehalten mit Benutzer, Zeit und Grund: Abgleichsentscheidung, Fortfahren trotz doppelter
  Bestellnummer, Preis von Hand, Freigabe, Terminzusage und -änderung, Halt, Änderungsantrag, Storno, Liefermeldung, „Versendet“.
- **Gleichzeitig (B9):** Kopf mit Positionen und Einteilungen ist eine Einheit mit einem Versionsstand; Sichern auf altem Stand → 409 mit „Neu laden“. Klärungspunkte, Terminzusage,
  Liefermeldung und Notizen haben eigene Endpunkte mit eigenem Stand. Bestätigen sperrt den Auftrag in der Transaktion und prüft den Stand, den der Benutzer gesehen hat; je Auftrag ist
  höchstens ein Änderungsantrag offen.

## 11 Bedienung

| T-Code | Seite |
|---|---|
| `VA01` | Auftrag anlegen: ein Feld „Angebot, Rahmen, Kunde oder Artikel“, darunter die Treffer; danach die Auftragsseite |
| `VA02` / `VA03` | Auftrag ändern / anzeigen |
| `VA05` | Offene Aufträge: Arbeitsliste mit Filter Status, Betreuer, Kunde, Termin, „wartet auf“ (Vertrieb, AV, Kunde, Freigabe) |
| `VA06` | Versandtermine und Rückstand |
| `VA41` / `VA42` / `VA43` | Rahmen anlegen / ändern / anzeigen, mit Abrufen und Restmenge |
| `OVA1` | Einstellungen: Lieferzeiten je Positionsart, Fristen, Freigabegrenzen, Stornogründe, wer welche Art selbst terminiert |

**Seitenaufbau `VA02`** im vorhandenen Designsystem, nur Design-Tokens (B11), ohne Seitenscrollen außerhalb der Positionstabelle auf 1707×960 (B13):

- **Kopf** als schmale `Card`: Kunde über `Partnerwahl` mit Marken für Sperre und Vorgaben, Bestellnummer, Bestelldatum, Eingang (vorbelegt heute), Bestellart, Betreuer, Angebotsbezug
  als Sprung; `MessageStrip` für Sperre, doppelte Bestellnummer, abgelaufenes Angebot.
- **Positionstabelle:** Pos., Artikel mit Index, Bezeichnung, Menge, Preis mit `Preisherkunft`, Wert, Wunschtermin, bestätigter Termin, `StatusBadge`, Marken für Abweichung und offene
  Punkte. Einteilungen und Belegangaben klappen je Zeile auf (`Klappe`). Zuschnittzeile und Mengenfeld sind dieselben Bausteine wie im Angebot; sie ziehen dafür aus den Seiten des
  Angebots nach `web/src/components` um (Seiten importieren keine Seiten anderer Module).
- **Rechte Spalte:** Summe (nur mit Preisrecht), „Offen vor der Bestätigung“ als Liste mit Sprung zum Feld, Status, Knopf „Bestätigen“.
- **Reiter:** Abgleich · Klärung · Texte · Dokumente (`Dokumentekarte`) · Bestätigungen (Versionen mit Vergleich) · Lieferungen · Verlauf (`Aenderungen`).
- **Tastatur (B4):** Einfg neue Position, F2 Einteilungen, Strg+S sichern, Strg+Enter bestätigen, Esc verwerfen. Ohne Änderungsrecht schreibgeschützt (B12).

**Gezählter Aufwand (Ziel für die Testrunde, B14)**

| Fall | Vertrieb | AV | Summe |
|---|---|---|---|
| **1** Bestellung über 6 kalkulierte Teile entspricht dem Angebot, Artikel freigegeben | Annahme am Angebot: Bestellnummer, Datum, PDF ziehen (2 Felder, 1 Handgriff; je Position mit Staffel 1 Auswahl); „Auftrag anlegen“, „Bestellung entspricht“, „Bestätigen“, „Versendet“ (4 Klicks) | „Termine wie vorgeschlagen zusagen“ (1 Klick) | 2 Felder, 5 Klicks, 0 Preisfelder |
| **2** Wiederholteil per Mail ohne Angebot | Kunde, Artikel, Menge, Bestellnummer, Wunschtermin (5 Felder), PDF ziehen, „Bestätigen“, „Versendet“ | 1 Klick | 5 Felder, 3 Klicks |
| **3** Drei Zuschnitte am Telefon | Kunde, Name des Bestellers, je Zuschnitt 5 Felder; Termin aus der Vorgabe, selbst zugesagt; „Bestätigen“, „Versendet“ | – | 17 Felder, 2 Klicks, unter 3 Minuten |

Dazu als vierter Messfall: Fall 1 mit einer Preisabweichung und einem Vorartikel (Ziel: je Abweichung 1 Feld und 1 Entscheidung; die AV gibt den Artikel frei, ohne etwas neu zu tippen).

**`VA05` Offene Aufträge:** eine Zeile je Auftrag (umschaltbar je Position): Nummer, Kunde, Bestellnummer, Eingang, nächster Termin, Status, „wartet auf“, Alter in Arbeitstagen,
Marken. Vorgabe-Filter „meine“ für den Vertrieb, „wartet auf AV“ für die AV. Seitenweise vom Server.

**`VA06` Versandtermine und Rückstand** (gebaut: Rückstand und Termintreue, siehe Abschnitt 17, 51), alle Kennzahlen mit Sprung in die Liste dahinter:

| Kennzahl | Regel |
|---|---|
| Rückstand | Einteilungen mit bestätigtem Termin vor heute und offener Menge (nach Unterlieferung); Zahl, offene Menge, Wert, Verzug in Arbeitstagen, je Kunde |
| Unbestätigt | Aufträge ohne AB, älter als die Frist; gruppiert nach „wartet auf“ |
| Termintreue | pünktliche Einteilungen ÷ Einteilungen mit bestätigtem Termin im Zeitraum; pünktlich = bis zum Termin geliefert ≥ Menge × (1 − Unterlieferung) |
| Auftragsbestand | offener Wert nach Monat des bestätigten Termins; Rahmen-Restmengen eigens |
| Auftragseingang | Wert der erstmals bestätigten Aufträge je Woche und Monat |
| Terminverschiebungen | Zahl der Änderungen des bestätigten Termins, nach Auslöser (Kunde, wir) |

## 12 Automatik nach Regeln (F16)

V = vorbelegen, P = vorschlagen und bestätigen, S = selbsttätig mit Protokoll; jede je Mandant abschaltbar (`SM36`).

| Automatik | Stufe | Regel |
|---|---|---|
| Auftrag aus angenommenem Angebot, Rahmen oder letztem Auftrag | V | Vorbeleg; Bezug bleibt gespeichert |
| Preis, Zuschläge, Mindermengenzuschlag | V | Abschnitt 4.2 |
| Frühester Termin, Terminlast | V | Abschnitt 6 |
| Berechnete Klärungspunkte abhaken, Position nach Artikelfreigabe weiterführen | S | Ereignisse aus `material`; rücknehmbar, weil nur Anzeige |
| Aufgaben aus Abschnitt 8 anlegen und erledigen | S | Fristen in `OVA1` |
| Hinweis doppelte Bestellnummer | P | Kunde + normalisierte Nummer |
| Preisvereinbarung nach bestätigtem Auftrag ohne Angebot | P | wie nach der Annahme eines Angebots (`IPreisvereinbarung`) |
| Interessent → Kunde | P | „fehlt noch“ aus `partner` |
| Status aus Liefermeldung und Rechnung | S | Ableitung; protokolliert |
| Rahmen „Ausgeschöpft“ und „Abgelaufen“ | S | Restmenge 0 bzw. Laufzeitende; per Verlängerung umkehrbar |

Immer ein Mensch: Abweichung entscheiden, Preis ändern, Termin zusagen, bestätigen, „Versendet“, Änderung bestätigen, stornieren.

## 13 Datenmodell, Migration, Mengengerüst

Schema `auftrag`, mandanteneigen (T9), protokolliert (T13), Bezüge nur über fachliche Schlüssel (T5). Nummernkreis `auftrag.auftrag`, Format `{N:7}`, Bereich 3000001–3999999
(Angebote liegen bei 2000001–2999999); Rahmen und Abrufe nutzen denselben Kreis, die Art steht am Auftrag. Positionsnummer in Zehnerschritten, Einteilung 1 bis n, AB-Version 1 bis n:
gedruckt „3000123/2“, Bezug eines Folgebelegs „3000123 / 20 / 1“.

| Tabelle | Inhalt | Schlüssel und Indizes |
|---|---|---|
| `auftrag` | Nummer, Art, Rahmen (Nummer, Position), Kunde, Angebot (Nummer, Version), Bestellnummer roh und normalisiert, Bestellart, Bestelldatum, **Eingang (Stichtag)**, Betreuer, Sprache, Währung, Abbild von Anschriften, Ansprechpartner, Bedingungen, Steuerfall, Texte, Laufzeit (Rahmen), Halt, abgeleiteter Status, Versionsstand | eindeutig (Mandant, Nummer); Index (Mandant, Kunde, Bestellnummer normalisiert); Teilindex (Mandant, Betreuer) für nicht abgeschlossene; (Mandant, Angebot); (Mandant, Rahmen) |
| `position` | Nummer, Art (wie im Angebot), Artikel **und Index**, Kunden-Sachnummer, Zeichnungsnummer, Bezeichnung, Bestellposition des Kunden, Menge mit Einheit, `Preis` des Kerns, Positionswert, Herkunft (jsonb), Kalkulation (Nummer, Version), Angebotsposition, Zuschnittangaben und Belegangaben als Stand von damals (jsonb), Beistellung, Zeugnisart, Status, Halt, Storno | eindeutig (Auftrag, Nummer); Index (Mandant, Artikel, Index); Teilindex (Mandant, Status) für offene |
| `einteilung` | Nummer, Menge, Wunschtermin, bestätigter Termin, geplanter Termin, zugesagt von/am, geliefert, berechnet (Lesemodell) | eindeutig (Position, Nummer); Teilindex (Mandant, bestätigter Termin) für offene |
| `abweichung` | Position oder Kopf, Merkmal, laut Bestellung, unser Wert, Entscheidung, Grund, von/am | (Auftrag) |
| `klaerungspunkt` | nur bestätigte Punkte: Position, Art, Status, Wert (Tage, Datum, Menge), Vermerk, von/am, eigener Versionsstand | eindeutig (Position, Art) |
| `bestaetigung` | AB-Version, Art (Bestätigung, Änderung, Storno), Abbild des Auftrags (jsonb), Abweichungs- und Änderungsblock, Dokumentverweis mit Prüfsumme, ausgegeben und versendet (Weg, Empfänger, von, am), Freigabe | eindeutig (Auftrag, Version) |
| `aenderungsantrag` | laufende Nummer, Auslöser, Grund, neue Werte (jsonb), Stand der Fertigung, Status, von/am | Teilindex: höchstens ein offener je Auftrag |
| `terminhistorie` | Einteilung, Terminart, alt, neu, Grund, Quelle (Mensch, Planung), von/am | (Einteilung) |
| `liefermeldung` | Einteilung, Menge, Datum, Quelle (Hand, `versand`), Belegschlüssel | (Einteilung); eindeutig (Quelle, Belegschlüssel, Einteilung) für Idempotenz |
| `einstellung`, `aenderung`, `ausgang`, `eingang` | wie in jedem Modul | – |

- **Migration:** neues Schema mit eigener Historie; kein Altbestand. `dms`: Dokumentarten „Bestellung“ und „Auftragsbest.“ am Ende des Enums, Spalte `art` von 12 auf 24 Zeichen
  (gespeicherte Werte bleiben). Angebote, die vor diesem Modul angenommen wurden, stehen in `VA05` unter „angenommen, ohne Auftrag“ und werden per Knopf zu Aufträgen. ARCHITEKTUR,
  ENTWICKLUNG, TESTSTRATEGIE und BACKLOG werden im Paket nachgezogen (Q7).
- **Mengengerüst 100.000 Aufträge:** je Auftrag im Mittel 4 Positionen und 1,5 AB-Versionen → 400.000 Positionen, rund 450.000 Einteilungen, 150.000 Abbilder zu 5 bis 20 kB (1 bis
  3 GB, PDFs liegen im `dms`), unter 1 Mio. Zeilen Terminhistorie und Liefermeldungen. Offen sind davon jeweils wenige Tausend; alle Arbeitslisten laufen über Teilindizes auf offene
  Zeilen. Ziele (Lastprobe im Datenbanktest): `VA05` und `VA06` unter 200 ms, Prüfung der Bestellnummer unter 20 ms, Auftrag mit 100 Positionen laden unter 300 ms. Der Kreis reicht
  bei 20.000 Aufträgen im Jahr 50 Jahre; die Warnschwelle aus `SNRO` gilt.

## 14 Richtigkeit: Rechenbeispiele und Tests (Q5)

Alle Werte erfunden, von Hand gerechnet. Angebot 2000123/2 vom 12.01.2027, gültig bis 11.02.2027, Staffel 50 / 200 / 500 Stück zu 18,32 / 15,50 / 13,80 €. Betriebskalender Mo–Fr.

| Nr | Fall | Rechnung | Ergebnis |
|---|---|---|---|
| 1 | Bestellung 300 Stück | größte Staffel ≤ 300 ist 200 → 15,50 × 300 | 4.650,00 €, Hinweis „Menge zwischen zwei Staffeln“ |
| 2 | Bestellung 40 Stück | 40 < kleinste Staffel 50 | kein Angebotspreis, Klärung; nie 18,32 € still |
| 3 | Bestellpreis 15,00 € statt 15,50 € bei 300 Stück | 0,50 ÷ 15,50 = 3,23 % ≤ 5 %; 300 × 0,50 | Abweichung −150,00 €, ohne Freigabe übernehmbar; bei 14,50 € wären es 6,45 % → Freigabe |
| 4 | Stichtag Angebot | Eingang 11.02.2027 ≤ gültig bis → Rang 1; Eingang 12.02.2027 → Rang 2 | 15,50 € bzw. Preis aus `preise` mit Meldung „abgelaufen“; ein Liefertermin im März ändert nichts |
| 5 | Stichtag Kundenblatt (Preise, Beispiele 6 und 7) | Eingang 30.06.2027 → Kundenblatt 302,24 €; Eingang 01.07.2027 → Standard | 302,24 € bzw. 316,20 € mit Warnung |
| 6 | Auftragswert | 4.650,00 + Werkzeug 450,00 | 5.100,00 € netto |
| 7 | Mindestauftragswert 250 €, ein Zuschnitt 79,05 € | 250,00 − 79,05 | Zeile 170,95 €, Summe 250,00 € |
| 8 | Teilstorno: Positionen 180,00 € und 120,00 €, die zweite wird storniert | vorher 300,00 ≥ 250 → keine Zeile; danach 250,00 − 180,00 | neue Zeile 70,00 €, AB Version 2 über 250,00 € |
| 9 | Termin: bestätigt Dienstag 12.01.2027, Lieferzeit 15 Arbeitstage | 13., 14., 15.01. (3), 18.–22.01. (8), 25.–29.01. (13), 01., 02.02. (15) | Dienstag 02.02.2027 |
| 10 | wie 9 mit Beistellung, Materialeingang Mittwoch 20.01.2027 | 21., 22.01. (2), 25.–29.01. (7), 01.–05.02. (12), 08., 09., 10.02. (15) | Mittwoch 10.02.2027 |
| 11 | Teillieferung: 500 Stück, Einteilungen 200 zum 01.03. und 300 zum 15.03.2027; geliefert 200 am 26.02. und 250 am 17.03.; Stichtag Freitag 19.03. | offen 300 − 250 = 50; 50 × 13,80; Arbeitstage 16.–19.03. | Rückstand 50 Stück, 690,00 €, 4 Arbeitstage; Termintreue 1 von 2 = 50 % |
| 12 | wie 11 mit Unterlieferung 10 % | Schwelle 300 × 0,9 = 270; geliefert 250 < 270 → offen; mit 280 ≥ 270 → erledigt | Rest 20 verfällt, kein Rückstand; pünktlich nur, wenn bis 15.03. geliefert |
| 13 | Rahmen 1.200 Stück, Abrufe 300 + 300 + 250, neuer Abruf 400 | Rest 1.200 − 850 = 350; 400 − 350 | 50 über Rest → Entscheidung mit Grund |

**Tests.** Referenztest je Zeile mit Rechenweg im Kommentar. Eigenschaftstests: höherer Rang gewinnt immer; der Preis hängt nie vom Liefertermin ab; Stichtag nach „gültig bis“
liefert nie Rang 1; Staffelwahl ist monoton in der Menge und gleich der Regel in `angebot`; Summe der Einteilungen = Positionsmenge; geliefert ≤ Menge × (1 + Überlieferung); der
Kopfstatus ist eine Funktion der Positionsstatus; Rahmenrest = Menge − Summe der Abrufe und ohne Entscheidung nie negativ; ein verworfener Antrag ändert nichts; eine AB-Version
ist nach jeder Folge von Änderungen an Auftrag, Artikel, Preisliste und Kundenstamm bytegleich lesbar; der früheste Termin ist monoton in Starttag und Lieferzeit und immer ein
Arbeitstag. Mutationstests auf Preisfindung, Statusableitung und Terminrechnung mit der Schwelle der Kalkulation. Datenbanktests (eigenes Schemapräfix): Nummer eindeutig und
unveränderlich, bestätigter Auftrag 409 außerhalb des Antrags, höchstens ein offener Antrag, Liefermeldung idempotent, Mandantentrennung, Löschschutz für Kunde, Artikel und Index,
Ereignisse im Ausgangsbuch ohne Preise, Lastprobe. Host-Tests: Endpunktschutz; Antwort und Ereignis ohne Preisfelder für die AV (generischer Feldfiltertest); Sperrmatrix
(Auftragssperre, Stammsatzsperre, Liefersperre, Interessent); jede Prüfung aus Abschnitt 5 hält einzeln an; Betrieb ohne `angebot`, `preise`, `druck`, `vorgang` (T4). PDF: Text der
AB wird ausgelesen und gegen den Auftrag geprüft (jede Position, Termin, Index, Abweichungsblock, Änderungsblock, Summe), Bildvergleich je Sprache, kein Kostenfeld. E2E: die vier
Messfälle mit gezählten Eingaben, Konflikt (B9) zwischen Vertrieb und AV, Tastatur, a11y und Visual in Hell und Dunkel. Testrunde als Vertrieb und als AV nach Paket 1 und 2, als
Leitung nach Paket 4.

## 15 Pakete, Risiken, Widersprüche

Je Paket ein Agent in einer Welle; nie zwei Pakete desselben Moduls in einer Welle. Voraussetzung für Paket 1: `angebot` 3 (Annahme, `IAngebotAuskunft`) und Belegangaben B1.

| Paket | Inhalt | Berührt | Welle, parallel zu |
|---|---|---|---|
| **1 Kern** (allein nützlich: Auftrag und AB statt Schreibprogramm, Liste offener Aufträge) | Wege A ganz und teilweise, B und C; Preisfindung mit Stichtag, Zuschläge, Mindestauftragswert; Sperrprüfung; Bestell-PDF; doppelte Bestellnummer; Prüfungen Artikel, Index, Werkstoff; Termin mit Vorschlag und Zusage; AB Version 1 mit Ablage und „Versendet“; Status; alle Tabellen aus Abschnitt 13 (Einteilung zunächst genau eine); Ereignisse `angelegt`, `freigegeben`; `VA01`–`VA03`, `VA05`, `OVA1`; Rechte; Demodaten | `auftrag` neu; `dms` (Dokumentarten); `angebot` (Kommando `IAngebotAnnahme`, Abonnent `angelegt`); Oberfläche: gemeinsame Bausteine | 9, neben `partner` 4 und `preise` 4; `angebot` 4 rückt eine Welle weiter |
| **2 Abgleich und Klärung** | Abweichungszeilen mit Entscheidung, Abweichungsblock in der AB, Freigabegrenzen; Klärungspunkte; Aufgaben an AV und Betreuer; Übergabe an die Artikelfreigabe, Abonnent `material.artikel.freigegeben` | `auftrag`; `material` (Ergänzung `IVorartikel`, Automatik enger); `druck` (Hinweisblock im Belegmodell) | 10, neben `angebot` 4 |
| **3 Änderung, Storno, Teillieferung** | Einteilungen in der Oberfläche, Änderungsantrag, AB-Versionen mit Vergleich, Storno, Halt, Liefermeldung von Hand, Terminhistorie, Ereignisse `geaendert`, `storniert`, `abgeschlossen`; Listen zu Indexsperre, Kundensperre und Vorgabenänderung | `auftrag` | 11 |
| **4 Leitung und Wiederholteil** | `VA06`, Nachverfolgung „Termin überschritten“, Vorschlag aus dem letzten Auftrag, Abschnitt „Aufträge“ im Kundenblatt, Preisvereinbarung nach Auftrag | `auftrag` | 12, neben dem Ausbau von `vorgang` |
| **5 Rahmen und Abruf** | Art Rahmen, `VA41`–`VA43`, Abruf mit Restmenge, Rang 0, Laufzeit-Aufgabe | `auftrag` | 13 |
| **6 Anschluss** (nicht jetzt) | `IAuftragAuskunft`, `ILiefertermin`, `IAuftragsbindung`, Lesemodelle aus `versand` und `faktura` | `auftrag`, jeweils mit dem Folgemodul | mit `fertigung`, `versand`, `faktura`, `plantafel` |

| Risiko | Gegenmaßnahme |
|---|---|
| Abgleich wird durchgeklickt („Bestellung entspricht“), Abweichung fällt erst bei der Rechnung auf | Bestätigung mit Namen im Protokoll; Auswertung „Preisreklamationen je Bearbeiter“ später; Auslesen der Bestellung als Vorschlag, sobald verfügbar |
| Termin wirkt genauer, als er ist | Kennzeichnung „Vorschlag aus Lieferzeit“, Zusage nur mit Recht, Terminlast statt Auslastung, Kennzahl Termintreue zeigt die Wahrheit |
| Vorartikel staut Aufträge bei der AV | eine Aufgabe je Auftrag mit Frist, „wartet auf AV“ in `VA05` und `VA06`, Vorschlagswerte aus der Kalkulation |
| Änderungsantrag ist für kleine Korrekturen zu schwer | vor der ersten AB direkte Änderung; Antrag mit einem Feld und einem Klick, wenn nichts gebunden ist |
| Liefermeldung von Hand wird vergessen, Rückstand ist falsch | Aufgabe „Termin überschritten“ fragt nach; mit `versand` entfällt die Handmeldung |
| AB-Abbild und Auftrag laufen auseinander | Auftrag nach Bestätigung nur über den Antrag änderbar; Test liest das PDF gegen das Abbild |
| Rahmen ohne Lager verleitet zur Vorfertigung, die niemand sieht | Rahmen löst kein Ereignis `freigegeben` aus; Vorfertigung erst mit `fertigung` und `lager` |
| Rechtlich falsche oder unwirksame Texte und Abweichungshinweise | vor der ersten echten AB fachkundig prüfen; ab Werk nur gekennzeichnete Beispieltexte |

**Widersprüche und Lücken gegenüber den gelesenen Unterlagen**

1. ARCHITEKTUR nennt für `auftrag` die Abhängigkeiten `lager` und `technik` und unter „Geplant“ „Kundenauftrag bis Lieferschein“. Dieses Konzept braucht beide nicht und lässt den
   Lieferschein bei `versand` (wie das Zielmodell an anderer Stelle). Zeile und Liste werden mit Paket 1 angepasst.
2. BACKLOG (Reihenfolge nach Welle 9) setzt `vorgang`-Ausbau und `technik` vor `auftrag`. Paket 1 bis 3 kommen ohne beide aus; Rückfragen laufen bis dahin als Aufgabe und Notiz.
3. Zielmodell: `AuftragFreigegeben` ohne Festlegung, wann. Hier: Ausgabe der ersten AB. Das Ereignis `angelegt` fehlt im Zielmodell, Angebot (Abschnitt 9) setzt es aber voraus.
4. Partner und Angebot: Mit Auftragssperre ist schon das **Anlegen** gesperrt. Eine eingegangene Bestellung hat dann im Auftrag keinen Platz (Spannung zu F1). Hier gelöst über die
   Annahme am Angebot und eine Aufgabe; alternativ „Erfassen erlaubt, Bestätigen gesperrt“, das wäre eine Änderung der Entscheidung vom 22.12.2026 und der `Sperrregel`.
5. Anfragebearbeitung 3.4 und die gebaute Automatik `material.freigabe.melden` erzeugen je eine Aufgabe zur Artikelfreigabe; mit `auftrag` wären es zwei. Paket 2 fasst sie zusammen
   (im Backlog bereits als „mit `auftrag` enger fassen“ vermerkt).
6. Anfragebearbeitung 3.4 belegt die geführte Anlage „aus der freigegebenen Kalkulation“ vor; `material` darf `kalkulation` nicht kennen. Hier übergibt `auftrag` die Werte.
7. Angebot (Abschnitt 9) regelt die Menge zwischen zwei Staffeln, nicht die Menge unter der kleinsten. Hier: kein Preis, Klärung.
8. Angebot gibt der AV das Recht, Angebote mit Preisen zu sehen; hier sieht die AV Aufträge ohne Preise. Bewusst; das Backlog führt „Rechte der AV überdenken“ ohnehin als offen.
9. Belegangaben legt B2 in „die Welle, die Auftragsbestätigung und Lieferschein baut“. Für die AB genügt B1; B2 gehört zu `versand`.
10. Preise (Rang 1 Vereinbarung) und die Vorgabe „gültiges Angebot vor Kundenpreis“ widersprechen sich nicht: Das Angebot als Beleg steht vor der ganzen Auskunft von `preise`. Liegt
    aber eine jüngere Vereinbarung neben einem noch gültigen älteren Angebot, gewinnt hier das Angebot; die Seite zeigt beide.
11. `druck` hat die Belegart, aber keinen Platz für einen hervorgehobenen Hinweisblock über der Positionstabelle; `dms` begrenzt die Dokumentart auf 12 Zeichen.
12. ~~Eigene Vorgangstypen neben dem Änderungsantrag?~~ Entschieden ([Welle 21](../welle21-vorgang.md)): „Termin vorziehen“ und „Kundenwunsch“ klären vorab, was geht; geändert wird weiter nur mit dem
    Änderungsantrag. Ein zugesagter Termin steht dort als Vorschlag.

## 16 Fragen an den Inhaber

**Entschieden am 28.12.2026, alle nach Empfehlung.** Termin = Versandtag ab Werk als Datum; Zeichnungsteile sagt die Arbeitsvorbereitung zu, Zuschnitte und Lagerartikel der Vertrieb;
telefonische Aufträge ja, mit Name des Bestellers; bis 5 % Preisabweichung im Vertrieb, darüber Freigabe mit Vier-Augen; Mindestauftragswert nicht je Abruf, stattdessen Mindestabrufmenge.

1. **Was sagt der bestätigte Termin aus: Tag des Versands ab Werk oder Eintreffen beim Kunden, als Datum oder als Kalenderwoche?** *Empfehlung: Versandtag ab Werk als Datum; je Kunde
   wählbar der Druck als Kalenderwoche.* Den Versandtag hat der Betrieb in der Hand, und daran lässt sich Termintreue ehrlich messen. Beim Eintrefftermin kommt die Laufzeit des
   Spediteurs dazu, die ohne `versand` niemand kennt; die Kalenderwoche gibt Luft, macht aber Rückstand erst am Wochenende sichtbar.
2. **Wer sagt den Termin zu, und darf ein Auftrag am Telefon ohne schriftliche Bestellung angenommen werden?** *Empfehlung: Zeichnungsteile sagt die Arbeitsvorbereitung zu;
   Zuschnitte und Lagerartikel der Vertrieb selbst innerhalb einer festen Lieferzeit (Vorgabe 5 Arbeitstage); telefonische Aufträge ja, mit Name des Bestellers, die AB ist der
   Beleg.* So wartet das Tagesgeschäft nicht auf die AV, und die AV verantwortet, was Maschinen bindet. Sagt immer die AV zu, dauert jeder Zuschnitt einen Umlauf länger; sagt immer
   der Vertrieb zu, fehlt die Prüfung dort, wo ein Termin am teuersten ist.
3. **Bis zu welcher Preisabweichung darf der Vertrieb den Preis der Bestellung selbst übernehmen?** *Empfehlung: dieselben Grenzen wie im Angebot (bis 5 % unter dem gefundenen
   Preis selbst, darüber und bei abweichender Zahlungsbedingung Freigabe durch den Administrator mit Vier-Augen).* Eine Regel für Angebot und Auftrag ist leicht zu merken. Ohne Grenze
   wird der Angebotspreis über die Bestellung unterlaufen; mit Grenze null bleibt jede Rundungsdifferenz beim Freigeber hängen.
4. **Gilt der Mindestauftragswert für jeden Abruf aus einem Rahmen?** *Empfehlung: nein; stattdessen eine Mindestabrufmenge am Rahmen, und der Mindermengenzuschlag nur, wenn der
   Rahmen ihn ausdrücklich vorsieht.* Der Preis des Rahmens beruht auf der Gesamtmenge; ein Zuschlag je Abruf überrascht den Kunden und führt zu Streit. Ohne Mindestabrufmenge
   können viele kleine Abrufe den Rahmenpreis unwirtschaftlich machen.
5. **Wer entscheidet über Änderung und Storno nach der Bestätigung, und werden angefallene Kosten berechnet?** *Empfehlung: Der Vertrieb stellt den Antrag, die AV nennt den Stand
   (Material bestellt, Teile gefertigt), Termin- und Mengenänderungen bestätigt der Vertrieb, den Storno von Positionen oder Aufträgen der Administrator; das System schlägt eine Position „Stornokosten“ vor,
   über die der Freigeber entscheidet.* So ist bei jeder Kulanz bekannt, was sie kostet. Ob und in welcher Höhe Kosten verlangt werden können, ist fachkundig zu prüfen.

## 17 Gebauter Stand (Pakete 1 bis 5) und Abweichungen

Es gilt der gebaute Code; hier steht nur, wo er vom Text oben abweicht.

1. **Menge zwischen, unter und über den Staffeln:** Die Regel steht einmal, im Modul `angebot` (`IAngebotAuskunft`). Seit der Abnahme des Angebots gilt: Mehrmenge gegenüber dem Angebot zum
   Listenpreis der neuen Menge, nie teurer als angeboten. Bestelldatum, Teilabsage, Teilbestellung und Einmalkosten kommen aus der Annahme.
2. **Auftrag aus dem Angebot:** Der Knopf am Angebot fragt `auftrag`, ob es schon einen Auftrag gibt; `angebot` hört nicht auf `angelegt`. So brauchte `angebot` keine Migration. „Wieder öffnen“ ist
   gesperrt, solange es den Auftrag gibt. `VA01` übernimmt nur ein angenommenes Angebot; ein offenes wird zuerst am Angebot angenommen.
   Je Bestellung zum Angebot entsteht ein Auftrag (Welle 14).
3. **Positionen aus dem Angebot:** Artikel und Menge stehen fest. Bestellposition, Wunschtermin, Lieferzeit, Text, Zeugnis und Preis von Hand sind änderbar, weitere Positionen möglich.
4. **„Bestellung entspricht“** ist kein eigener Klick: Wer einen schriftlich bestellten Auftrag bestätigt, hält es damit fest; der Satz steht auf der Karte „Abgleich mit der Bestellung“, Name und Tag stehen im Protokoll.
   Am Telefon gibt es nichts zu vergleichen. Eine fehlende Bestellung als PDF ist ein Hinweis vor dem Bestätigen, kein Hindernis.
5. **Zusage durch den Vertrieb:** „Bestätigen“ sagt für Zuschnitte und Lagerartikel den Wunschtag zu, frühestens den frühesten Termin. Ein eigener Schritt entfällt.
6. **Beistellung ohne Materialeingang** darf mit Lieferzeit statt Datum bestätigt werden; die Frist beginnt mit dem Eingang des Materials.
7. **Freigabe:** 5 % und 500 € (Preis von Hand ohne Vergleich) sind die Vorgabe und in `OVA1` einstellbar, sichtbar nur mit dem Recht auf Preise. Eine andere als die vereinbarte
   Zahlungs- oder Lieferbedingung braucht immer eine Freigabe (27).
   Der Freigeber bekommt eine Aufgabe und kann mit Grund zurückgeben; der Vertrieb ändert oder legt erneut vor. Freigeben darf niemand, der einen Preis des Auftrags eingetragen hat.
8. **Belege und Bestellung als Dokument** sieht nur, wer Preise sehen darf; die Arbeitsvorbereitung sieht den Auftrag, nicht das PDF.
9. **Löschen** geht nur vor der Bestätigung und ohne Dokumente; die Nummer wird nicht wieder vergeben.
10. **Liste `VA05`:** Mehrere Termine stehen als Spanne mit Anzahl, je Position mit einem Klick; sortiert wird nach dem frühesten. Die Suche findet auch Zeichnung, Bezeichnung, Sachnummer und Besteller. Netto ist nicht sortierbar, eine Kundensperre steht erst im Auftrag. „Menge des letzten Auftrags“ kommt mit Paket 4.
11. **Teil nach Zeichnung ohne Artikel**, ob aus dem Angebot oder frei erfasst: Der Artikel lässt sich an der Position zuordnen, solange der Auftrag nicht bestätigt ist; Preis und Menge bleiben.
12. **Ohne `druck` oder `dms`** lässt sich bestätigen; die Bestätigung steht dann ohne PDF da.
13. **Fremde Währung:** Umgerechnet wird nicht. Ein Preis in anderer Währung gilt nicht als gefunden; ein Preis von Hand ohne Vergleich braucht dann immer eine zweite Person, auch unter 500.
14. **Bestellung ohne Nummer:** Dieselben Positionen desselben Kunden vom selben Tag sind ein Hinweis vor dem Bestätigen.

**Paket 2**

15. **Abgleich als Karte statt Reiter**, ohne Feld „laut Bestellung“ neben jedem Wert: Der Knopf „≠“ an der Position öffnet die Eingabe; das Merkmal Preis ist vorgewählt. Eine Abweichung kostet einen Klick, ein Feld und
    eine Entscheidung. Später anders entscheiden ist ein Klick.
16. **Je Position und Merkmal eine Zeile**, auch bei „Sonstiges“. „Sonstiges“ und interne Gründe stehen nie in der Auftragsbestätigung. Wer keine Preise sehen darf, sieht die Zeilen Preis, Zahlungsbedingung und Sonstiges nicht.
17. **Termin** wird nicht eingetragen, sondern aus Wunsch und Zusage ermittelt. Verfehlt die Zusage den Wunsch, nennt es die Rückfrage vor dem Bestätigen und die Auftragsbestätigung. Sonst fragt nichts nach.
18. **Zeichnung, Werkstoff und Oberfläche** lassen sich nicht übernehmen: Das wäre ein anderes Teil. Übernommener Index: Fehlt er am Artikel, bereitet der Auftrag ihn über `IVorartikel` vor, und die Position wartet auf die Freigabe.
    Die Aufgabe „neuen Index bewerten“ an die Kalkulation gibt es noch nicht.
19. **Artikel zuordnen:** Vorschläge nach Zeichnung, Index, Werkstoff, Kunde; der passende ist ein Klick, auch für die Arbeitsvorbereitung. Weicht Zeichnung oder Werkstoff ab, stehen beide nebeneinander, und es braucht einen
    Grund. Bestellte Zeichnung und Werkstoff bleiben am Auftrag; bestätigt wird das zugeordnete Teil, der Unterschied steht als Abweichung in der Auftragsbestätigung.
    Diese Zeile lässt sich weder entfernen noch umschreiben, solange der Artikel zugeordnet ist.
20. **Zusage bleibt**, wenn sich für den Termin nichts ändert (gleiches Teil, Menge und Lieferzeit). Sonst nennt die Zeile den früheren Tag, und die Arbeitsvorbereitung bekommt wieder eine Aufgabe.
21. **Klärung:** Zeugnis wird nicht abgehakt, die Art steht an der Position. Fremdleistung trägt die Arbeitsvorbereitung selbst ein; zusätzliche Tage zählen zum frühesten Termin. Neu ist die Rückfrage der Arbeitsvorbereitung mit Antwort
    des Vertriebs. Regenerat gegen die Kundenvorgabe hält jetzt an, bis der Vertrieb einen Grund nennt.
22. **Aufgaben:** „Auftrag klären“ (Arbeitsvorbereitung), „Auftrag bestätigen“ (Betreuer), „Auftrag freigeben“ (Freigeber außer dem, der den Preis eingetragen hat). Für einen Artikel, auf den ein Auftrag wartet, entfällt „Vorartikel
    freigeben“. Die Aufgabe „Bestellung trotz Auftragssperre“ gibt es noch nicht.
23. **Text der Auftragsbestätigung:** „Versand am …“, der Zusatz „ab Werk“ nur, wenn die Lieferbedingung so lautet. Der Begleitsatz zum Block ist ein Beispieltext und sagt nichts über die Wirkung einer Abweichung.

**Nach der Testrunde auf v2026.12.33**

24. **Ohne Lieferzeit kein vorbelegter Termin:** Der Wunsch des Kunden steht daneben, zusagen muss ihn jemand bewusst.
25. **Die Freigabe gilt für genau das gesehene Geschäft:** Kunde, Währung, Eingang, Bedingungen, Lieferanschrift, eigene Belegtexte, entfernte Einmalkosten und je Position Artikel, Index, Zeichnung, Sachnummer, Bezeichnung, Text, Werkstoff,
    Oberfläche, Gewicht, Zuschnitt, Zeugnis, Beistellung, Menge, Einheit, gefundener Preis und Preis. Jede Änderung daran lässt sie verfallen, Termine nicht. Freigaben, die beim Update noch an einem unbestätigten Auftrag stehen, sind
    einmal neu zu erteilen.
26. **Werkstoff wird genau verglichen**, nicht als Teil eines Wortes: Bezeichnung, Kurzname oder Nummer ohne Leer- und Trennzeichen, dazu Sorte, Farbe und Zustand, wenn der Artikel sie nennt. Regenerat ist nie Neuware. Nennt die
    Bestellung einen Zustand, den weder Artikel noch Zeichnung kennt, gilt sie als abweichend. Weicht der zugeordnete Artikel ab oder wird sein Werkstoff später geändert, steht es vor dem Bestätigen unter „Vorher prüfen“.
27. **Bedingungen:** Jede Liefer- oder Zahlungsbedingung, die nicht die aus Angebot oder Kundenstamm ist, braucht die zweite Person, gleich auf welchem Weg sie in den Auftrag kam.
28. **500 € gelten auch für die Summe** aller Nachlässe und freien Preise im Auftrag. Ein Nachlass zählt mit dem Betrag, den er kostet, ein freier Preis ohne Vergleich mit seinem vollen Wert; ein Aufschlag gleicht nichts aus. In fremder
    Währung gibt es keinen Betrag zum Vergleichen: Dort braucht jeder Nachlass die zweite Person.
29. **Nachlass auf Nachlass:** Liegt der Preis unter dem angebotenen und zusammen mit dessen Nachlass über der Prozentgrenze, braucht er die Freigabe. Der unveränderte Angebotspreis ist nie ein neuer Fall.
30. **Selbst angelegte Preisvereinbarung:** Hat sie jemand angelegt, der den Auftrag erfasst oder seine Preise bearbeitet hat, und liegt sie über der Grenze unter dem Standardpreis, zählt der Standardpreis als Vergleich. Ohne Standardpreis zählt
    sie als freier Preis, außer sie stammt aus einem angenommenen Angebot (Teile nach Zeichnung haben keinen Standardpreis).
    Seit Welle 16 prüft `preise` jede Vereinbarung mit Standardpreis selbst: Eine wartende liefert keinen Preis, eine geltende ist ein gefundener Preis. Diese Regel greift deshalb nur noch ohne Standardpreis ([Preise, 12a](preise.md)).
31. **Entfernte Einmalkosten** des Angebots sind ein Nachlass in voller Höhe und brauchen immer die zweite Person.
32. **Früherer Eingang:** Gilt ein abgelaufenes Angebot nur, weil der Eingang vor dem Erfassungstag liegt, ist ein Grund Pflicht. Er steht bei den Hinweisen vor dem Bestätigen.
33. **Geänderte Grenzen:** Wer freigeben darf, sieht am Auftrag, wer die Grenzen in `OVA1` zuletzt geändert hat und wann.
34. **Erst fertig, dann zur Freigabe:** Solange ein Preis fehlt oder die Arbeitsvorbereitung dran ist, gibt es keine Freigabeaufgabe. „bei:“ am Auftrag, Filter in `VA05` und Aufgaben folgen derselben Regel.
35. **Preisgrenze bleibt geheim:** Keine dieser Regeln kennt sie; alle Vergleiche laufen gegen Preise, die der Vertrieb sieht.
36. **Ähnliche Treffer** bietet die Suche nur an, wenn es das Wort in keinem Auftrag gibt, und sagt es dazu. Eine Nummer mit einer anderen Ziffer ist nie ähnlich.
37. **Neuer Artikel aus der Position:** `MM05` öffnet mit allem, was Auftrag und Angebot wissen, und führt danach zum Auftrag zurück; der neue Artikel ist dort schon zugeordnet.

**Paket 3: Änderung, Storno, Teillieferung**

38. **„Ändern“ statt eigener Antragsmaske:** Der Knopf am bestätigten Auftrag macht aus der Positionstabelle ein Formular mit den alten Werten daneben. Darunter steht laufend derselbe Vergleich wie später im Beleg.
    Muss niemand gefragt werden, sichert und bestätigt ein Klick. Sonst heißt der Knopf „Änderung vorlegen“, und der Antrag steht mit „bei: …“ am Auftrag und in `VA05`.
39. **Arbeitsvorbereitung wird gefragt**, wenn sich Ware, Menge, Aufteilung oder Wunschtermin eines Teils ändert, das sie zusagt, wenn storniert wird oder ein Tag fehlt. Ein geänderter Preis geht sie nichts an.
    „Stand und Termine melden“ ohne Eingabe nennt, was Lieferungen und Rückmeldungen der Werkstatt hergeben („Teilweise geliefert. Position 10: 40 von 100 gefertigt“), sonst „Noch nicht begonnen“, und übernimmt die vorgeschlagenen Tage. Ohne Lieferzeit gibt es keinen Vorschlag; dann trägt sie den Tag ein.
    Vorgeschlagen wird nie ein Tag vor dem frühesten Termin; früher geht wie in Abschnitt 6 nur mit Grund. Bei mehr Stück, anderem Teil oder neuer Position zählt die Lieferzeit ab heute, sonst ab der ersten Bestätigung.
    „bei:“ nennt erst sie, dann die zweite Person, dann den Vertrieb; Aufgabe, Titel und betonter Knopf folgen dem. Bekommt die Änderung einen Artikel aus anderem Werkstoff (PA66 statt PA6), steht das dabei.
40. **Preis zur neuen Menge** ist eine offene Frage: neuer Preis, alter Preis oder von Hand. Ohne Antwort lässt sich nicht bestätigen.
41. **Freigabe:** Für die Änderung gilt dieselbe Regel und dieselbe Prüfsumme wie vor der ersten Bestätigung (25 und 27 bis 31). Der zuerst vereinbarte Preis bleibt an der Position gespeichert (`vereinbart`) und verschiebt sich durch keine
    Änderung. Gemessen wird an ihm und am gefundenen Preis; der höhere zählt. Bei anderer Menge oder anderem Teil zählt der dafür gefundene. Was schon bestätigt ist, fragt niemand noch einmal: ein höherer Preis, ein früher
    freigegebener Nachlass, abweichende Bedingungen. Die Summe zählt den ganzen Auftrag und verlangt die zweite Person, sobald ein Nachlass größer wird oder dazukommt; ein Storno an anderer Stelle verdeckt das nicht.
    Stornierte Einmalkosten des Angebots sind ein Nachlass, solange ihr Teil bestellt bleibt. Zahlungs- und Lieferbedingung lassen sich nach der Bestätigung nicht ändern.
42. **Teillieferungen:** Die letzte offene trägt immer den Rest, so geht die Summe auf. Sie lassen sich beim Erfassen und in der Änderung eintragen, jede mit eigener Zusage. Der Regelfall mit einer Lieferung sieht aus wie bisher.
43. **Liefermeldung** (Arbeitsvorbereitung, Administrator): Vorbelegt ist der Rest dessen, was als Nächstes fällig ist; einzutragen bleibt der Lieferschein. Mehr als erlaubt wird abgelehnt. „Keine Teillieferung“ laut Kunde verlangt einen
    Vermerk. Zurücknehmen geht mit Grund, die Meldung bleibt durchgestrichen stehen. Kundensperre für Lieferungen und Halt halten sie an.
44. **Geliefertes ist fest.** Storno einer teilweise gelieferten Position setzt ihre Menge auf das Gelieferte. Artikel und Index sind nur änderbar, solange nichts geliefert ist.
45. **Storno** bestätigt nur, wer `auftrag.auftrag.stornieren` hat (ab Werk Administrator und Vertriebsleitung). Kosten sind nur ein Hinweis auf eine mögliche Position „Stornokosten“; ob und wie viel verlangt werden kann, ist fachkundig zu prüfen.
    Ein stornierter Auftrag bleibt an seiner Bestellung zum Angebot, die Menge wird dort nicht noch einmal bestellbar.
46. **Auftragsbestätigung ab Version 2** nennt die Version, die sie ersetzt, und jede Änderung mit altem und neuem Wert. Der Satz darüber ist ein gekennzeichneter Beispieltext. Der Abweichungsblock zur Bestellung steht nur in Version 1. Angaben, die mit der Menge rechnen (Gesamtgewicht, Fläche, Gebinde), gehören zur neuen Menge; alle anderen bleiben, wie sie bestätigt wurden.
47. **Halt** für Auftrag oder Position mit Grund, ohne neue Auftragsbestätigung; Folgemodule erfahren es mit `geaendert`.
48. **`abgeschlossen`** kommt, wenn alles geliefert oder storniert ist, nach einer Rücknahme erneut. Mit `faktura` gehört das Berechnen dazu.
49. **Prüfliste** über `VA05` und am Auftrag: gesperrter Artikel oder Index, gesperrter Kunde, geänderte Vorgabe. Je Zeile „weiter wie bestätigt“ oder anhalten. Grenze: Wird derselbe Index nach einer Freigabe noch einmal aus demselben
    Grund gesperrt, erscheint er nicht erneut.
50. **Noch nicht gebaut:** `IAuftragsbindung` (Paket 6).

**Gezählt:** andere Menge oder anderer Termin, vom Vertrieb selbst zugesagt: 1 Feld, 3 Klicks samt „Versendet“; mit Arbeitsvorbereitung 1 Feld, 4 Klicks und dort 1 Klick; wechselt die Staffel, 1 Klick mehr. Storno einer Position: 4 Klicks,
Arbeitsvorbereitung 1, Administrator 2. Teilmenge melden: 2 Felder, 2 Klicks, ganze Restmenge 1 Feld, 2 Klicks. Der Weg ohne Änderung kostet nichts zusätzlich.

**Paket 4** (29.12.2026):

51. **`VA06`** zeigt jede Teillieferung, die bestätigt und nicht erledigt ist, nach Versandtag, das Überfällige zuerst; vorgegeben ist „bis Ende nächster Woche“. Unbestätigtes steht in `VA05`. Sehen darf sie jeder, der Aufträge sieht, Beträge nur
    mit Preisrecht. Der Wert ist nicht sortierbar. Darüber stehen Rückstand gesamt und je Kunde (höchstens zehn, der älteste zuerst) und die Termintreue der letzten 90 Tage.
    Offen: Auftragsbestand nach Monat, Auftragseingang, Terminverschiebungen und „unbestätigt älter als die Frist“.
52. **Überfällig** ist ein Versandtag, sobald danach ein Arbeitstag begonnen hat (Betriebskalender, ohne ihn Montag bis Freitag). Stichtag ist der letzte Arbeitstag bis heute: Donnerstag Zugesagtes ist am Freitag überfällig, am Samstag nichts Neues. Der Verzug zählt die Arbeitstage nach dem zugesagten Tag bis heute.
53. **Termintreue:** pünktlich ist eine Teillieferung, die erledigt ist (nach Unterlieferung) und deren letzte Lieferung spätestens am bestätigten Tag hinausging. Storniertes zählt nicht. Gemessen wird am zuletzt bestätigten Tag.
54. **Aufgaben zum Termin:** Am ersten Arbeitstag Verzug fragt „Lieferung melden“ die Arbeitsvorbereitung, denn meist fehlt nur die Meldung. Ab dem zweiten bekommt der Betreuer „Termin überschritten“. Bei Halt, Kundensperre oder offener Änderung
    geht es sofort an ihn, und in den drei Arbeitstagen davor als „Termin in Gefahr“. Ohne ein solches Hindernis warnt vor dem Tag niemand; den Stand der Fertigung kennt erst `fertigung`. Je Auftrag gibt es höchstens eine dieser
    Aufgaben und keine, solange die offene Änderung schon bei jemandem liegt. Lieferung oder neuer Termin erledigen sie.
55. **Kunde (`BP03`):** Karte „Aufträge“ mit den nächsten fünf Lieferungen, Zahl der offenen und überfälligen, unbestätigten Aufträgen und Umsatz (noch zu liefern, geliefert in diesem und im vorigen Jahr) aus den Liefermeldungen, ohne
    Zuschläge und Einmalkosten. Mit `faktura` zählt die Rechnung. Frühere Kundennummern zählen mit.
56. **Wiederholteil:** „Noch einmal bestellen“ am Auftrag oder „Übernehmen“ unter „Zuletzt bestellt“ in `VA01`. Übernommen werden Teil, Maß, Menge, Sachnummer, Text, Beistellung und Zeugnis; Preis, Index, Lieferzeit und Bedingungen
    gelten von heute, Bestellnummer und Wunschtermin bleiben leer. Ein Preis von Hand kommt nicht mit. Ein Hinweis nennt jeden Unterschied: Preis, Index, Werkstoff, Zeichnung, Zeugnis, Sperre mit Nachfolger, Anschrift und Bedingungen. Der Bezug
    steht im Protokoll, nicht als Feld. „Lieferzeit des letzten Auftrags“ gilt weiter über die Regel in Abschnitt 7.
57. **Offen aus Paket 4:** Preisvereinbarung aus einem Auftrag heraus anlegen.

**Gezählt:** Wiederholteil am alten Auftrag 2 Klicks und 1 Feld (Bestellnummer), mit anderer Menge 2 Felder; ohne abgelegte Bestellung fragt die Bestätigung wie bisher nach (1 Klick mehr); über `VA01` je Teil 1 Klick. Lieferung aus `VA06` melden: 1 Feld, 2 Klicks. Bisherige Wege kosten nichts zusätzlich.

**Paket 5** (01.01.2027, Einzelheiten in [Welle 20](../welle20-rahmen.md)):

58. **Rahmen** ist ein Auftrag der Art „Rahmen“ ohne Einteilungen, **Abruf** ein eigener Auftrag mit genau einer Ware aus dem Rahmen. Der Preis des Rahmens ist am Abruf nicht änderbar; Bedingungen und Anschriften kommen mit.
59. **Rest** zählt auch erfasste Abrufe ab und wird nie gespeichert. Mehr als der Rest, ein Eingang außerhalb der Laufzeit und weniger als die Mindestabrufmenge gehen nur mit Grund.
60. **Verlängern** ist ein Klick statt einer Änderung mit Antrag; es entsteht trotzdem die nächste Fassung der Auftragsbestätigung. Vorzeitig endet ein Rahmen, indem die Menge auf das Abgerufene sinkt.
61. **Aufgabe „Rahmen läuft aus“** 30 Tage vor dem Ende, solange ein Rest da ist, bis 30 Tage danach.
62. **Doppelte Bestellnummer:** Der eigene Rahmen und verschiedene Abrufe daraus zählen nicht; dieselbe Abrufnummer schon.

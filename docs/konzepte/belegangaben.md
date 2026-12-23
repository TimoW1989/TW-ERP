# Konzept Belegangaben: Was eine Position über ihren Artikel sagt

Stand 23.12.2026. Entwurf zur Entscheidung; die Fragen stehen in Abschnitt 9. Grundlage: [Artikelanlage](artikelanlage.md) (Arten 1–9, Vorlagen, Tabelle 3.2),
[Platten](plattenbearbeitung.md), [Angebot](angebot.md) Abschnitt 8, [Preise](preise.md), [Dokumente](dokumente.md), Leitplanken B7, B14, F3, F5, F7–F12, F15, T2–T5, T12,
S5, S10, Q5. Geprüft gegen den Code: `material` (Artikel, Werkstoff, Index, Charge, Vorlagen), `druck` (Belegmodell mit Prüfliste) und `angebot` (Position).

## 1 Ziel und Befund

Jeder Beleg soll je Position so viel über den Artikel sagen, dass der Empfänger ohne Rückfrage weiß, was gemeint ist, und nicht mehr. Schon entschieden (23.12.2026):
**Zuschnitte nennen auf jedem Beleg Material, Oberfläche (gehobelt oder pressblank), Stückzahl, Maße und Kanten;** fehlt Material oder Oberfläche, gibt es keinen
endgültigen Beleg. Dieses Konzept überträgt das auf alle Artikelarten und alle Belegarten.

| Heute | Folge |
|---|---|
| Das Angebot druckt je Position Bezeichnung, „Zeichnung … Index …“, Kunden-Sachnummer und freien Text. Werkstoff, Oberfläche, Maße und Gewicht stehen nur da, wenn sie zufällig in der Bezeichnung stehen | Zeichnungsteile gehen ohne Werkstoff hinaus |
| Der Belegdienst kennt genau einen Sonderfall, den Zuschnitt, mit eigener Prüfung | jede weitere Artikelart bräuchte einen weiteren Sonderfall |
| Welche Angabe auf welchen Beleg gehört, steht nirgends | jedes Belegmodul (Angebot, später Auftrag, Versand, Einkauf, Faktura) würde es für sich neu festlegen |

**Handgriffe, die entfallen (B14):** Werkstoff, Oberfläche und Maße in den Positionstext tippen; vor dem Lieferschein Chargen und Zeugnisse zusammensuchen; bei der
Bestellung die Zeugnisanforderung von Hand dazuschreiben; beim Fremdbearbeiter Teil, Index und Umfang abtippen.

**Rechtliches:** Welche Angaben eine Rechnung, ein Lieferschein oder ein Ausfuhrbeleg zur Ware enthalten muss (Bezeichnung der Leistung, Ursprung, Warennummer,
Gefahrstoffe, Zeugnisse nach Norm), ist **fachkundig zu prüfen**. „Pflicht“ heißt hier nur: Der Betrieb will den Beleg ohne diese Angabe nicht hinausgeben.

## 2 Legende und Belegarten

| Zeichen | Bedeutung |
|---|---|
| **P** | Pflicht: fehlt die Angabe, gibt es keinen endgültigen Beleg (Entwurf und Vorschau gehen immer) |
| **P\*** | Pflicht unter der Bedingung in der Spalte „Grund“ (z. B. nur wenn chargenpflichtig, nur wenn am Artikel gepflegt) |
| **S** | sinnvoll: wird gedruckt, wenn vorhanden; fehlt sie, hält nichts an |
| **I** | nur intern: wird auf dieser Belegart nie gedruckt, auch wenn das Feld gefüllt ist |
| **–** | nicht nötig oder kommt hier nicht vor |

Belegarten: **LA** Anfrage an Lieferanten · **BE** Bestellung · **AN** Angebot · **AB** Auftragsbestätigung · **LS** Lieferschein · **RE** Rechnung und Gutschrift (die
Gutschrift nennt dieselben Angaben wie die Rechnung, auf die sie sich bezieht, als Stand von damals).

## 3 Matrix

### 3.1 Für jede Position, unabhängig von der Vorlage

| Angabe | LA | BE | AN | AB | LS | RE | Grund |
|---|---|---|---|---|---|---|---|
| Positionsnummer, Menge mit Einheit | P | P | P | P | P | P | ohne sie keine Position |
| Bezeichnung | P | P | P | P | P | P | Klartext; trägt nie allein eine Pflichtangabe |
| Unsere Artikelnummer | S | P | S | P | P | P | Schlüssel für Rückfragen; in Anfrage und Angebot darf ein Vorartikel stehen |
| Kunden-Sachnummer | I | I | S | P\* | P\* | P\* | wenn gepflegt; der Kunde bucht darüber. Nie an Lieferanten |
| Bestellnummer und -position des Kunden | – | – | – | P\* | P\* | P\* | wenn der Kunde eine nennt; hängt am Auftrag |
| Artikelnummer beim Lieferanten | S | P\* | I | I | I | I | wenn gepflegt; Bezugsquellen gehen den Kunden nichts an |
| Zeugnis je Lieferung (Art, z. B. 2.2 oder 3.1) | S | P\* | S | P\* | P\* | – | wenn gefordert (Artikel, Kunde oder Position); in der Bestellung, weil es sich nachträglich kaum beschaffen lässt |
| Charge | – | – | – | – | P\* | – | wenn chargenpflichtig (F12); mehrere Chargen mit Teilmenge |
| Ursprungsland, Zolltarifnummer | – | – | – | – | P\* | P\* | nur bei Ausfuhr; Umfang fachkundig zu prüfen |
| Kosten, Einkaufspreis, Preisherkunft, Nachlass, Kalkulation, Zeiten, Arbeitsplatz, Lagerplatz, Zerspanungsgruppe | I | I | I | I | I | I | Betriebsinterna (T12) |
| Lieferant und Lieferantencharge einer Charge | – | – | I | I | I | I | Bezugsquelle; die Schmelze steht auf dem Zeugnis |
| Name oder Nummer anderer Kunden, Kunde eines Zeichnungsteils | I | I | I | I | I | I | Kundendaten anderer |

### 3.2 Rohstoffe (Art 1)

Rohstoffe stehen fast nur auf Anfrage und Bestellung; werden sie verkauft, gelten die Spalten AN bis RE.

| Vorlage | Angabe | LA | BE | AN | AB | LS | RE | Grund |
|---|---|---|---|---|---|---|---|---|
| Granulat, Masterbatch, Eigenmischung | Werkstoff (Kurzname) mit Sorte | P | P | P | P | P | P | „PE“ allein ist nicht bestellbar |
| | Farbe | P | P | P | P | P | S | gleiche Sorte gibt es in mehreren Farben |
| | Neuware, Rezyklat oder Regranulat | P | P | P | P | P | P | Rezyklatfreiheit muss belegbar sein (F10) |
| | Typ des Herstellers (Hersteller-Teilenummer) | S | P\* | I | I | I | I | wenn gepflegt; gleicher Werkstoff verarbeitet sich je Typ anders |
| | Gebinde (Sack, Oktabin, Big Bag mit Füllmenge) | S | P | S | S | P | – | bestimmt Entladen und Lagerplatz |
| Mahlgut | Werkstoff, Sorte und Farbe | P | P | P | P | P | P | wie Granulat |
| | Kennzeichen „Mahlgut, 100 % Rezyklat“ | P | P | P | P | P | P | F10; nie als Neuware auszugeben |
| | Körnung | S | S | S | S | S | – | nur wenn der Abnehmer sie braucht |
| | Herkunft der Reste (Eltern-Chargen) | – | – | I | I | I | I | Betriebsinternum |
| | Gebinde | S | P | S | S | P | – | wie Granulat |
| Pulverlack | Farbton mit Nummer (z. B. RAL) | P | P | P | P | P | P | der Name allein ist nicht eindeutig |
| | Glanzgrad und Struktur (matt, seidenglänzend, glänzend; glatt, Feinstruktur) | P | P | S | S | S | – | gleicher Farbton in mehreren Glanzgraden |
| | Bindemittel (z. B. Polyester für außen) | S | P\* | – | – | – | – | wenn gepflegt; bestimmt die Eignung |
| | Gebinde (Karton mit Füllmenge) | S | P | – | – | P | – | |
| | Haltbarkeit der Charge | – | – | – | – | I | – | steuert den Verbrauch, nicht den Beleg |

### 3.3 Halbzeuge (Art 2 und 3)

Eigenhalbzeug wird nicht bestellt; LA und BE gelten dort für den seltenen Zukauf derselben Ware.

| Vorlage | Angabe | LA | BE | AN | AB | LS | RE | Grund |
|---|---|---|---|---|---|---|---|---|
| Stange, Rohr, Profil | Werkstoff mit Nummer oder Kurzname | P | P | P | P | P | P | Edelstahl und Aluminium über die Nummer, sonst Kurzname |
| | Zustand (z. B. +C, +QT, T6) | S | P\* | S | P\* | P\* | S | wenn am Artikel gepflegt; gleicher Werkstoff, andere Festigkeit |
| | Form mit Querschnittsmaßen (Ø, SW, B × H, Ø × Wand) | P | P | P | P | P | P | |
| | Ausführung und Toleranzklasse (gezogen h9, geschält, nahtlos oder geschweißt) | S | P\* | S | S | S | – | wenn gepflegt; entscheidet über Aufmaß und Preis |
| | Länge (Herstelllänge oder Fixlänge mit Toleranz) | S | P | S | P | P | S | Stangen kommen in Herstelllängen; Fixlänge kostet |
| | Gewicht (kg je m, Gesamtgewicht) | S | S | S | S | P | P\* | Lieferschein für den Versand; Rechnung, wenn nach kg berechnet wird |
| | Produktnorm | S | S | – | – | – | – | wenn gepflegt |
| Blech | Werkstoff mit Nummer oder Kurzname | P | P | P | P | P | P | |
| | Dicke und Tafelformat | P | P | P | P | P | P | |
| | Ausführung der Oberfläche (z. B. kaltgewalzt, verzinkt, geschliffen, foliert) | P | P | P | P | P | S | bei Edelstahl und beschichtetem Blech preis- und sichtbestimmend |
| | Gewicht je Tafel und gesamt | S | S | S | S | P | P\* | wie Stange |
| Platte zugekauft, Pressplatte | Werkstoff mit Sorte und Farbe | P | P | P | P | P | P | |
| | Neuware oder Rezyklat | P | P | P | P | P | P | F10, F11 |
| | Oberfläche: beidseitig gehobelt oder pressblank | P | P | P | P | P | P | eigener Artikel, eigener Preis, andere Dickentoleranz |
| | Nenndicke und Format | P | P | P | P | P | P | |
| | Dickentoleranz | S | S | S | S | S | – | Vorgabe je Oberfläche und Dickenbereich |
| | Fläche (m²) und Gewicht je Platte und gesamt | – | S | S | S | P | P\* | Verkauf nach m² oder kg; Gewicht aus Maß und Dichte (F9) |
| | Rohdicke, Pressprogramm, Pressformat | I | I | I | I | I | I | Fertigungsdaten |
| Extrusionsprofil | Werkstoff mit Sorte und Farbe, Neuware oder Rezyklat | – | – | P | P | P | P | wie Platte |
| | Profilzeichnung mit Index | – | – | P\* | P\* | P\* | P\* | wenn es eine Zeichnung gibt (F5) |
| | Länge mit Toleranz | – | – | P | P | P | S | |
| | Metergewicht und Gesamtgewicht | – | – | S | S | P | P\* | wie Stange |

### 3.4 Zuschnitt (Art 4 und Zuschnitt nach Maß)

| Angabe | LA | BE | AN | AB | LS | RE | Grund |
|---|---|---|---|---|---|---|---|
| Material: Werkstoff, Sorte, Farbe, Neuware oder Rezyklat | P | P | P | P | P | P | entschieden 23.12.2026 |
| Oberfläche: beidseitig gehobelt oder pressblank; bei Blech die Ausführung | P | P | P | P | P | P | entschieden 23.12.2026 |
| Stückzahl | P | P | P | P | P | P | auch wenn die Menge in m² oder kg zählt |
| Maße Länge × Breite × Dicke; Dicke ist die **Endstärke** | P | P | P | P | P | P | der Kunde bekommt die Endstärke, nicht die Nenndicke |
| Dickentoleranz (± mm) | S | S | S | P\* | P\* | – | wenn vereinbart oder am Standardzuschnitt gepflegt |
| Kanten (sägerau, gefast, gehobelt) | P | P | P | P | P | S | vorbelegt „sägerau“, fehlt deshalb nie |
| Fläche je Stück und gesamt | – | S | P\* | P\* | S | P\* | wenn der Preis je m² gilt: der Beleg muss nachrechenbar sein |
| Gewicht je Stück und gesamt | – | S | S | S | P | P\* | Versand; Rechnung, wenn nach kg berechnet wird |
| Artikelnummer der Platte (Zuschnitt nach Maß) bzw. des Standardzuschnitts | S | S | S | P | P | P | |
| Ausgangsdicke, Abtrag, Reihenfolge Hobeln/Sägen, Teile je Zuschnitt, Reststück | I | I | I | I | I | I | Fertigungs- und Preisgrundlage |

### 3.5 Fertigteile und Baugruppen (Art 5 und 6)

LA und BE gelten für die Fremdfertigung des ganzen Teils; ein einzelner Fremdarbeitsgang ist eine Fremdleistung (3.7).

| Vorlage | Angabe | LA | BE | AN | AB | LS | RE | Grund |
|---|---|---|---|---|---|---|---|---|
| alle | Zeichnungsnummer **und Index** | P | P | P | P | P | P | F5; ohne Index ist unklar, welcher Stand gilt |
| | Werkstoff mit Nummer oder Kurzname und Zustand | P | P | P | P | S | S | im Angebot genügt der Werkstoff laut Zeichnung (Frage 2) |
| | Oberfläche oder Beschichtung laut Zeichnung (z. B. brüniert, eloxiert, pulverbeschichtet mit Farbton und Glanzgrad) | P\* | P\* | P\* | P\* | S | S | wenn die Zeichnung oder der Artikel eine nennt; häufigste Ursache für Rückfragen und Reklamationen |
| | Maße, Toleranzen, Rauheit | – | – | – | – | – | – | „laut Zeichnung“: Die Zeichnung mit Index gilt, eine zweite Quelle im Beleg würde ihr widersprechen können |
| | Stückgewicht und Gesamtgewicht | S | S | – | – | S | – | Versand und Fremdbearbeiter (Preis je kg) |
| | Kunde des Teils | I | I | – | – | – | – | der Fremdfertiger bekommt Zeichnung und Index, nicht den Kunden |
| Drehteil, Frästeil | Wärmebehandlung als Zustand (z. B. vergütet, einsatzgehärtet) | S | P\* | S | P\* | S | – | wenn am Artikel gepflegt |
| Blechteil | Blechdicke | S | S | S | S | – | – | Plausibilität gegen die Zeichnung |
| | Sichtseite, Folie, Schliffrichtung | S | P\* | S | S | – | – | wenn gepflegt |
| Spritzgussteil | Farbe | P | P | P | P | P | S | gleiches Werkzeug, mehrere Farben |
| | Neuware oder Rezyklatanteil | P | P | P | P | P | S | F10, F11 |
| | Verpackungseinheit (Stück je Karton) | – | S | S | S | P\* | – | wenn gepflegt; der Kunde zählt Kartons |
| | Werkzeugnummer | I | I | S | S | I | – | nur an der Werkzeugposition (3.7); Kavitäten und Zyklus bleiben intern |
| Montagebaugruppe | Lieferumfang | – | – | – | – | – | – | laut Zeichnung und Stückliste; Einzelteile werden nicht aufgezählt |
| | Seriennummern | – | – | – | – | P\* | – | wenn der Auftrag sie verlangt |
| Schweißbaugruppe | Ausführungs- oder Bewertungsklasse der Schweißung | S | P\* | S | P\* | S | – | wenn die Zeichnung sie nennt; Umfang fachkundig zu prüfen |
| | Beschichtung mit Farbton und Glanzgrad | P\* | P\* | P\* | P\* | S | S | wie oben |
| | Gewicht je Stück | S | S | S | S | P | – | Verladen und Fracht |

### 3.6 Handelsware und Hilfsstoffe (Art 7 und 8)

| Vorlage | Angabe | LA | BE | AN | AB | LS | RE | Grund |
|---|---|---|---|---|---|---|---|---|
| Handelsware | Norm, Abmessung, Festigkeitsklasse oder Werkstoff, Oberfläche (z. B. verzinkt) | P | P | P | P | P | P | bei Normteilen die ganze Beschreibung; „Schraube M8“ genügt nicht |
| | Hersteller und Hersteller-Teilenummer | S | P\* | S | S | S | – | wenn gepflegt; bei Katalogteilen die eindeutige Angabe |
| | Verpackungseinheit | S | P\* | S | S | S | – | wenn gepflegt |
| Betriebsstoff | Bezeichnung mit Typ oder Spezifikation | P | P | – | – | – | – | wird nicht verkauft |
| | Hersteller-Teilenummer | S | P\* | – | – | – | – | wenn gepflegt |
| | Gebinde mit Füllmenge | S | P | – | – | – | – | Fass, Kanister, Flasche |
| | Gefahrstoff, Sicherheitsdatenblatt | S | S | – | – | – | – | fachkundig zu prüfen |
| Verpackung | Bezeichnung mit Maßen und Tragkraft | P | P | – | – | S | – | auf dem Lieferschein nur als Packmittel oder Leihgut |

### 3.7 Dienstleistungen (Art 9)

| Vorlage | Angabe | LA | BE | AN | AB | LS | RE | Grund |
|---|---|---|---|---|---|---|---|---|
| Fremdleistung (Beschichten, Härten, Verzinken …) | Bezugsteil: Artikelnummer, Zeichnungsnummer und Index | P | P | P\* | P\* | – | P\* | der Bearbeiter muss wissen, woran; beim Kunden nur, wenn die Leistung eine eigene Position ist (sonst steckt sie im Teilepreis) |
| | Umfang: Verfahren, Norm, Schichtdicke oder Härte, Farbton und Glanzgrad | P | P | P\* | P\* | – | P\* | ohne Umfang ist die Leistung nicht prüfbar |
| | Stückzahl, dazu Gewicht oder Fläche | P | P | – | – | – | – | Preisbasis des Bearbeiters |
| | Beigestellte Teile mit Menge und Charge | – | P | – | – | – | – | Rückverfolgung über den Fremdarbeitsgang |
| | Name des Bearbeiters | – | – | I | I | I | I | Bezugsquelle |
| Nebenleistung (Fracht, Werkzeugkostenanteil, Programmierung, Zuschlag) | Bezug: Position, Teil oder Werkzeug | – | – | P | P | – | P | sonst ist unklar, wofür gezahlt wird |
| | Umfang als Text | – | – | P | P | – | P | |
| | Verbleib und Eigentum des Werkzeugs | – | – | S | S | – | S | Text aus dem Baustein; fachkundig zu prüfen |

## 4 Abgleich mit dem Bestand

### 4.1 Was es heute gibt

| Angabe | Stand | Wo |
|---|---|---|
| Werkstoff mit Nummer, Kurzname, Norm, Werkstoffnummer | **Feld** | `material.werkstoff`; der Vertrag `WerkstoffInfo` liefert Kurzname, Norm und Werkstoffnummer aber nicht |
| Sorte, Farbe, Neuware/Rezyklat/Mahlgut | **Feld** | Artikel; Einordnung im Sortenstamm |
| Oberfläche gehobelt/pressblank | **Feld** | Artikel, nur Platten |
| Form und Maße, Nenndicke, Endstärke, Dickentoleranz, Kanten | **Feld** | Artikel; Toleranz und Kanten nur am Standardzuschnitt |
| Zeichnungsnummer, Index mit Status | **Feld** | Artikel und Artikelindex |
| Werkstoff, Oberfläche und Gewicht laut Zeichnung | **Feld** (Text) | `LautZeichnung`; beim Auslesen der Zeichnung vorgeschlagen |
| Kunden-Sachnummer, Kunde | **Feld** | Artikel |
| Hersteller-Teilenummer | **Feld** | Artikel; meint heute „Hersteller oder Lieferant“ zugleich |
| Stückgewicht, Gewicht aus Maß und Dichte | **Feld** bzw. gerechnet | Artikel, `IHalbzeugrechner` |
| Gebinde | **als Umrechnung** | Brücke der Einkaufs- oder Lagereinheit (1 Sack = 25 kg); kein eigener Text |
| Charge, Schmelze, Rezyklatanteil, Haltbarkeit, Maße der Charge | **Feld** | `material.charge` |
| Zeugnis (Art, Nummer, Aussteller) | **Feld** | an der Charge, mit Vorfahren |
| Zustand des Werkstoffs (+QT, T6) | **nur aus Text** | wird aus dem Werkstofftext der Zeichnung erkannt, aber nicht gespeichert |
| Ausführung von Stange und Blech, Glanzgrad, Bindemittel, Körnung, Norm und Festigkeitsklasse der Handelsware, Hersteller | **nur in der Bezeichnung** | Freitext, nicht prüfbar, nicht übersetzbar |
| Beschichtung des Teils mit Farbton und Glanzgrad | **nur Text laut Zeichnung** | ein Feld für alles |
| Geforderte Zeugnisart | **fehlt** | es gibt nur „chargenpflichtig“ ja/nein |
| Verpackungseinheit, Seriennummer, Ursprungsland, Zolltarifnummer, Artikelnummer je Lieferant, englische Bezeichnung | **fehlt** | |
| Bezugsteil und Umfang einer Dienstleistung, Bestellposition des Kunden | **fehlt** | gehört an die Position |

### 4.2 Was am Artikel ergänzt wird

Sparsam: fünf Felder in Paket 1, alle Kann, vorbelegt, je Vorlage nur dort sichtbar, wo die Matrix sie nennt.

| Feld | Vorlagen | Vorbelegung |
|---|---|---|
| `zustand` (Text, 20) | Stange, Rohr, Profil, Blech, Fertigteile | aus dem Werkstofftext der Zeichnung (die Erkennung gibt es), sonst leer |
| `ausfuehrung` (Text, 60) | Stange, Rohr, Profil, Blech, Handelsware; beim Blech ist sie die Oberfläche | Auswahl üblicher Werte je Werkstoffart als Vorschlag, freie Eingabe bleibt |
| `beschichtung` (Text, 60), `farbton` (Text, 30), `glanzgrad` (Auswahl) | Fertigteile, Baugruppen; `glanzgrad` auch am Pulverlack (dort ist `farbe` der Farbton) | aus der Oberfläche laut Zeichnung; nennt sie einen Farbton, wird er herausgelöst und zur Bestätigung angeboten |
| `norm` (Text, 40) | Handelsware, Stange, Rohr, Profil, Blech | leer; bei Handelsware mit der Festigkeitsklasse in einem Feld („ISO 4762, 8.8“) |
| `hersteller` (Text, 60) | Handelsware, Rohstoffe, Hilfsstoffe | leer; trennt den Hersteller von der Teilenummer |

Ohne neues Feld gelöst:

- **Maße, Toleranzen, Rauheit von Zeichnungsteilen:** „laut Zeichnung“, kein Feld (Abschnitt 3.5).
- **Dickentoleranz der Platte:** Vorgabe je Oberfläche und Dickenbereich als Tabelle des Mandanten, leer ausgeliefert; an der Position übersteuerbar.
- **Gebinde:** Text aus der vorhandenen Umrechnung („40 Sack zu 25 kg“); die Einheit „Sack“ ist das Gebinde.
- **Körnung, Bindemittel, Sichtseite:** bleiben in der Bezeichnung oder im Positionstext, bis jemand danach sucht oder prüft.
- **Vertrag:** `WerkstoffInfo` liefert zusätzlich Kurzname, Norm und Werkstoffnummer; `ArtikelInfo` die fünf neuen Felder. Beides am Ende, ohne Bruch.

Später, mit dem Modul, das sie braucht (Paket 2): geforderte Zeugnisart (Vorgabe am Artikel, Vorrang Kunde und Position), Verpackungseinheit, Artikelnummer je
Lieferant (gehört zur Bezugsquelle im Einkauf, nicht an den Artikel), Ursprungsland und Zolltarifnummer (Frage 3), englische Bezeichnung.

### 4.3 Was nicht an den Artikel gehört

| Hängt an | Angaben |
|---|---|
| **Position** (Angebot, Auftrag, Bestellung) | Maße und Endstärke des Zuschnitts nach Maß, Kanten und Toleranz im Einzelfall, Fixlänge, Bestellnummer und -position des Kunden, Bezugsteil und Umfang der Dienstleistung, abweichende Zeugnisanforderung, beigestellte Teile, Stückzahl neben der Menge |
| **Charge** (kommt mit der Lieferung) | Chargennummer mit Teilmenge, Zeugnis, Schmelze, tatsächlicher Rezyklatanteil, tatsächliche Maße und Gewicht, Seriennummern |
| **Kunde** (`partner`) | Rezyklat-Vorgabe, geforderte Zeugnisart als Regel, Belegsprache |
| **Beleg** | Ausfuhr ja/nein (aus dem Steuerfall), daraus die Pflicht für Ursprung und Warennummer |

## 5 Mechanik

**Eine Stelle liefert die Positionsangaben.** `material` kennt Artikel, Werkstoff, Index und Charge und damit alle Quellen; die Belegmodule fragen und drucken nur.

| Baustein | Inhalt |
|---|---|
| Vertrag `IPositionsangaben` (`TwErp.Material.Contracts`) | `AngabenAsync(Anfrage)` → `Positionsangaben`. Anfrage: Belegzweck (eigenes Enum mit den sieben Belegarten, weil ein Vertrag nur den Kern kennen darf, T3), Sprache, Artikelnummer und Index, optional Werte der Position (Zuschnittmaße, Endstärke, Kanten, Stückzahl, Bezugsteil, Umfang, Kundenbestellung, Chargen mit Teilmenge, Ausfuhr). Ohne Artikel (freie Position, Zuschnitt aus einer Preisgruppe) nennt der Aufrufer die Vorlage |
| Ergebnis | geordnete **Angaben** (Kennung, Beschriftung, Wert, Stufe, Zeile) · fertige **Zeilen** in der Sprache des Belegs · **Fehlend** (Kennung, Klartext, Sprungziel) · Katalogstand |
| Katalog der Angaben | feste Liste im Code (`Domain/Belegangaben.cs`): Kennung, Beschriftung deutsch und englisch, Quelle (Artikelfeld, Werkstoff, Index, Position, Charge, gerechnet), Format. Neue Angaben entstehen nur im Code, mit Test |
| Katalog der Regeln | **Daten:** je Vorlage und Belegzweck die Zeilen aus Abschnitt 3 mit Stufe (P, P\*, S, I, –), Reihenfolge und Druckzeile. Vorgabe im Code, je Mandant übersteuerbar in `material.belegangabe` (protokolliert). Pflegeseite `OMB1` „Belegangaben“: Vorlage wählen, Matrix Angabe × Belegart, Stufe und Reihenfolge ändern, „auf Vorgabe zurücksetzen“, daneben die Vorschau einer Musterposition |
| Feste Grenzen | Angaben mit Vorgabe **I** lassen sich nicht auf druckbar stellen (Kosten, Bezugsquellen, fremde Kunden); die entschiedenen Pflichtangaben des Zuschnitts lassen sich nicht abschwächen. Beides prüft der Server |

**Ablauf im Belegmodul**

1. Im Entwurf ruft das Modul je Position `AngabenAsync` und zeigt Zeilen und Fehlendes an der Position. Nichts wird doppelt eingegeben: Was der Artikel weiß, kommt von
   dort; die Position ergänzt nur, was am Einzelfall hängt (B14).
2. Beim Ausgeben speichert das Modul die Angaben **an der Position als Stand von damals** (B7) und gibt die Zeilen an den Belegdienst. Ein ausgegebener Beleg ändert sich
   nie, auch wenn Artikel, Werkstoff oder Katalog später anders sind. Ein Entwurf zeigt Abweichungen zum Stamm und übernimmt sie per Knopf.
3. Folgebelege (Auftragsbestätigung aus Angebot, Lieferschein aus Auftrag) übernehmen die gespeicherten Angaben und fragen nur nach, was neu dazukommt (Charge, Zeugnis,
   Gewicht der Lieferung). So nennt der Lieferschein denselben Werkstoff wie die Auftragsbestätigung.
4. **Fehlt eine Pflichtangabe, gibt es keinen endgültigen Beleg.** Die Meldung nennt Position und Angabe im Klartext und springt zum Feld: am Artikel
   (`#/t/MM02?artikel=…&feld=…`), an der Position oder an der Charge. Entwurf und Vorschau bleiben möglich. Ohne Recht, den Artikel zu ändern, entsteht eine Aufgabe an
   die Stammdatenpflege statt des Sprungs.

**Belegdienst.** `Belegposition` erhält statt des einen Sonderfalls strukturierte Angaben (Beschriftung, Wert, Pflicht, Sprungziel). Der Dienst ordnet sie in Zeilen an,
lehnt den endgültigen Beleg bei leerer Pflichtangabe ab und meldet sie wie fehlende Firmendaten. Er bleibt neutral: Er weiß nicht, was ein Werkstoff ist. Die feste
Reihenfolge des Zuschnitts bleibt erhalten, sie kommt dann aus dem Katalog.

**Lesbarkeit.** Unter der Bezeichnung stehen **höchstens drei Zeilen** je Position, Angaben einer Zeile getrennt durch „ · “:

| Zeile | Inhalt |
|---|---|
| 1 Was | Werkstoff oder Material mit Zustand, Oberfläche oder Beschichtung |
| 2 Welcher Stand, welches Maß | Zeichnung mit Index, Maße, Kanten, Kunden-Sachnummer, Bezugsteil |
| 3 Lieferung | Fläche, Gewicht, Gebinde, Charge, Zeugnis, Artikelnummer |

Leere Zeilen entfallen. Angaben, die schon in derselben Position stehen, werden nicht wiederholt (steht die Artikelnummer in der Nummernspalte, fehlt sie in Zeile 3). Passt
eine Zeile nicht in die Breite, bricht der Belegdienst um; gekürzt wird nie. Mehr als vier Chargen stehen als „Chargen siehe Anlage“ mit einer Chargenliste am Ende des
Lieferscheins. Freier Positionstext bleibt möglich und steht danach; er zählt nicht zu den drei Zeilen.

**Sprache.** Beschriftungen und feste Werte (gehobelt, pressblank, sägerau, Neuware, Rezyklat, Glanzgrade, Formen) sind im Katalog deutsch und englisch hinterlegt. Zahlen
folgen der Belegsprache. Freie Texte (Bezeichnung, Ausführung, Beschichtung) bleiben, wie sie gepflegt sind; eine englische Bezeichnung am Artikel kommt in Paket 2.

**Was nie in einen Beleg gelangt.** Der Vertrag hat keine Felder für Kosten, Einkaufspreise, Zeiten oder Lieferanten; eine Angabe kann also nicht versehentlich dorthin
geraten. Kunde und Kunden-Sachnummer liefert er nur für Belegzwecke an Kunden und nur, wenn der Kunde des Belegs der Kunde des Artikels ist; für Lieferantenbelege liefert
er die Artikelnummer beim Lieferanten nur für den Lieferanten des Belegs. Rechte prüft der Aufrufer wie bisher; die Angaben selbst sind keine sensiblen Felder.

## 6 Beispiele

Erfundene Werte. Jede Position so, wie sie gedruckt würde; Preise sind weggelassen. Dichten: PE 1000 0,93 · PE 500 0,95 · Stahl 7,85 · Edelstahl 7,9 g/cm³.

```text
Granulat (Bestellung)
10  Granulat PE 1000 natur                                              1.000 kg
    PE 1000 natur · Neuware · Ihr Typ G-1000-N
    Gebinde: 40 Sack zu 25 kg · Werkszeugnis 2.2 je Charge · Art.-Nr. 10000001

Mahlgut (Lieferschein)
10  Mahlgut PE 500 Schwarz-Bunt                                           800 kg
    PE 500 Schwarz-Bunt · Mahlgut, 100 % Rezyklat
    Gebinde: 2 Big Bag zu 400 kg · Charge 26-000412 · Art.-Nr. 10000003

Pulverlack (Bestellung)
10  Pulverlack RAL 7016 Anthrazitgrau                                      60 kg
    Farbton RAL 7016 · seidenglänzend, glatt · Polyester · Ihr Typ PL-7016-SG
    Gebinde: 3 Karton zu 20 kg · Art.-Nr. 10000004

Stange (Bestellung)
10  Rundstahl Ø 40 C45                                                      60 m
    C45 (1.0503) +C · gezogen h9 · EN 10278
    10 Stangen, Herstelllänge 6.000 mm · 9,86 kg/m, gesamt 591,88 kg
    Abnahmeprüfzeugnis 3.1 · Art.-Nr. 20000001

Blech (Bestellung)
10  Blech 1.4301 3 mm, Tafel 3000 × 1500                                 5 Tafeln
    1.4301 · kaltgewalzt 2B, einseitig foliert
    Tafel 3000 × 1500 × 3 mm · 106,65 kg/Tafel, gesamt 533,25 kg
    Abnahmeprüfzeugnis 3.1 · Art.-Nr. 20000004

Platte zugekauft (Bestellung)
10  Platte PE 500 natur REIN 30 mm, 2000 × 1000                          4 Stk
    PE 500 natur · Neuware · beidseitig gehobelt
    2000 × 1000 × 30 mm ± 0,5 · 57,00 kg/Stk, gesamt 228,00 kg
    Werkszeugnis 2.2 · Art.-Nr. 20000005

Pressplatte (Angebot)
10  Platte PE 1000 natur REIN 20 mm, 2000 × 1000              5 Stk    10,00 m²
    PE 1000 natur · Neuware · beidseitig gehobelt
    2000 × 1000 × 20 mm ± 0,5
    2,00 m²/Stk · 37,20 kg/Stk, gesamt 186,00 kg · Art.-Nr. 30000005

Extrusionsprofil (Auftragsbestätigung)
10  Führungsprofil PE 500 schwarz                             200 Stk     600 m
    PE 500 schwarz · Neuware
    Zeichnung P-118, Index B · Länge 3.000 mm ± 5 · Ihre Bestellung 4500012345, Pos. 10
    0,42 kg/m, gesamt 252,00 kg · Art.-Nr. 30000004

Zuschnitt nach Maß (Angebot)
10  Zuschnitt PE 1000 schwarz (Rezyklat)                       10 Stk     9,60 m²
    PE 1000 schwarz · Rezyklat · beidseitig gehobelt
    1200 × 800 × 20 mm ± 0,5 · Kanten sägerau
    0,96 m²/Stk · 17,86 kg/Stk, gesamt 178,56 kg · aus Platte 30000003

Standardzuschnitt mit Zwischenstärke (Lieferschein)
20  Zuschnitt PE 1000 natur REIN 23 × 500 × 300                          40 Stk
    PE 1000 natur · Neuware · beidseitig gehobelt
    500 × 300 × 23 mm ± 0,3 · Kanten gefast · Ihre Sachnummer 88-1204
    3,21 kg/Stk, gesamt 128,34 kg · Charge 26-000398 · Art.-Nr. 40000002

Drehteil (Auftragsbestätigung)
10  Achse Ø 38 × 120                                                    200 Stk
    C45 (1.0503) +QT · brüniert
    Zeichnung Z-2041-07, Index C · Ihre Sachnummer 4711-220 · Ihre Bestellung 4500012345, Pos. 20
    Abnahmeprüfzeugnis 3.1 je Lieferung · Art.-Nr. 50000002

Frästeil (Lieferschein)
10  Halteplatte 160 × 90 × 12                                            50 Stk
    EN AW-6082 T6 · eloxiert natur
    Zeichnung H-3310, Index A · Ihre Sachnummer 20-55871
    0,42 kg/Stk, gesamt 21,00 kg · Charge 26-000455 · Zeugnis 3.1 liegt bei · Art.-Nr. 50000008

Blechteil (Angebot)
10  Abdeckblech 600 × 400                                        50 / 100 / 250 Stk
    S235JR, 3 mm · pulverbeschichtet RAL 7016, seidenglänzend
    Zeichnung B-0772, Index 02

Spritzgussteil (Auftragsbestätigung)
10  Schutzkappe Ø 32                                                 10.000 Stk
    PP schwarz · Neuware
    Zeichnung K-1205, Index D · Ihre Sachnummer 77120-03
    Verpackung: 20 Karton zu 500 Stk · Art.-Nr. 50000003

Montagebaugruppe (Lieferschein)
10  Lagerbock montiert                                                   20 Stk
    Zeichnung M-4410, Index B · Ihre Sachnummer 51-0098 · Ihre Bestellung 4500012388, Pos. 10
    3,60 kg/Stk, gesamt 72,00 kg · Art.-Nr. 60000001

Schweißbaugruppe (Angebot)
10  Konsole geschweißt                                               10 / 25 Stk
    S235JR · feuerverzinkt nach EN ISO 1461
    Zeichnung S-2290, Index A · Bewertungsgruppe laut Zeichnung
    2,40 kg/Stk

Handelsware (Bestellung)
10  Zylinderschraube M8 × 30                                          2.000 Stk
    ISO 4762, 8.8 · verzinkt
    Verpackung: 10 Pakete zu 200 Stk · Art.-Nr. 70000001

Betriebsstoff (Bestellung)
10  Kühlschmierstoff, Konzentrat, wassermischbar                          400 l
    Ihr Typ KSS-40
    Gebinde: 2 Fass zu 200 l · Sicherheitsdatenblatt beilegen · Art.-Nr. 80000001

Verpackung (Bestellung)
10  Faltkarton 600 × 400 × 300, zweiwellig                              500 Stk
    Tragkraft 30 kg · Art.-Nr. 80000002

Fremdleistung (Bestellung)
10  Feuerverzinken                                              120 Stk    288 kg
    Zu Teil 60000004 Konsole geschweißt, Zeichnung S-2290, Index A
    Verfahren nach EN ISO 1461 · 2,40 kg/Stk
    Beistellung: 120 Stk, Charge 26-000471 · Art.-Nr. 90000001

Nebenleistung (Angebot)
30  Werkzeugkostenanteil                                                   1 Stk
    Zu Position 20, Schutzkappe Ø 32, Werkzeug W-0815
    Einmalig mit der ersten Lieferung
```

## 7 Rechen- und Richtigkeitsregeln (Q5)

Gerechnet wird ungerundet mit `decimal` über die Kernel-Mengen und den `IHalbzeugrechner`; gerundet wird nur im Druck (F7, F8, F9). Jede Zeile hat einen Referenztest mit
dem Rechenweg im Kommentar.

| Nr | Regel | Beispiel von Hand | Ergebnis |
|---|---|---|---|
| 1 | Fläche je Stück = Länge × Breite; Menge in m² = Stückzahl × Fläche | 1,2 × 0,8 = 0,96; × 10 | 9,60 m² |
| 2 | Gewicht je Zuschnitt = Länge × Breite × **Endstärke** × Dichte | 120 × 80 × 2 cm = 19.200 cm³ × 0,93 | 17,856 kg, gedruckt 17,86 |
| 3 | Gesamtgewicht = Stückzahl × ungerundetes Stückgewicht | 10 × 17,856 (nicht 10 × 17,86) | 178,56 kg |
| 4 | Zwischenstärke: Gewicht mit der Endstärke 23 mm, nicht mit der Ausgangsdicke 25 mm | 50 × 30 × 2,3 = 3.450 cm³ × 0,93 = 3,2085; × 40 | 128,34 kg (mit 25 mm wären es 139,50) |
| 5 | Platte: Gewicht aus Format, Nenndicke und Dichte | 200 × 100 × 2 = 40.000 cm³ × 0,93 | 37,20 kg |
| 6 | Rundstange: kg je m = π ÷ 4 × d² × Dichte | 12,5664 cm² × 100 cm × 7,85 = 9.864,6 g; × 60 m | 9,86 kg/m, gesamt 591,88 kg |
| 7 | Blechtafel | 300 × 150 × 0,3 = 13.500 cm³ × 7,9; × 5 | 106,65 kg, gesamt 533,25 kg |
| 8 | Gebinde: Anzahl × Füllmenge = Menge der Position | 40 × 25 kg | 1.000 kg; 1.010 kg ergäbe „40 Sack und 10 kg lose“, nie stillschweigend 41 |
| 9 | Stückzahl × Länge = Menge in m | 200 × 3 m | 600 m; × 0,42 kg/m = 252,00 kg |
| 10 | Chargen der Position: Summe der Teilmengen = gelieferte Menge | 25 + 15 | 40 Stk; sonst kein endgültiger Lieferschein |
| 11 | Gewicht des Lieferscheins = Summe der ungerundeten Positionsgewichte | 128,34 + 21,00 + 72,00 | 221,34 kg |

Richtigkeit ohne Rechnung:

- **Neuware** steht nur da, wenn der Artikel Neuware ist und, auf dem Lieferschein, jede gelieferte Charge 0 % Rezyklat hat. Sonst nennt der Beleg Rezyklat (F10, F11).
- **Dicke ist immer die Endstärke**; die Ausgangsdicke erscheint nie.
- **Index ist der des Vorgangs** (F5), nicht der aktuelle des Artikels.
- **Werkstoffname** kommt aus einer Regel (Edelstahl und Aluminium über die Nummer, Kunststoff über den Kurznamen, sonst Bezeichnung), nicht aus der Bezeichnung des Artikels.
- **Eine Pflichtangabe gilt nicht als erfüllt, weil das Wort in der Bezeichnung vorkommt.** Geprüft wird das Feld.
- **Maßreihenfolge und Schreibweise** sind eine Regel für alle Belege und Bezeichnungen (Frage 4).

## 8 Tests, Pakete, Wellen, Risiken

**Tests**

- Matrix als datengetriebener Test: je Vorlage × Belegzweck × Angabe die Stufe aus Abschnitt 3; jede Vorlage hat eine Regel für jeden Belegzweck.
- Referenztests je Zeile aus Abschnitt 7; Eigenschaftstests (FsCheck): Menge in m² = Stückzahl × Fläche; Gesamtgewicht = Stückzahl × Stückgewicht; Gewicht mit Endstärke ≤
  Gewicht mit Ausgangsdicke; Summe der Chargenmengen = Liefermenge; Gebinde × Füllmenge + Rest = Menge.
- Beispiele aus Abschnitt 6 als Vergleichstexte je Vorlage, deutsch und englisch; kein Beispiel hat mehr als drei Zeilen (ohne Bezeichnung und freien Text).
- Fehlende Pflichtangabe: je Vorlage ein Fall, endgültiger Beleg abgelehnt mit Position, Klartext und Sprungziel; Entwurf geht; nach dem Nachtragen geht der Beleg.
- Stand von damals: Nach Änderung von Artikel, Werkstoff und Katalog liefert die ausgegebene Position dieselben Zeilen; der Entwurf zeigt die Abweichung.
- Dichtheit: Architekturtest, dass der Vertrag keine Geld-, Kosten- oder Lieferantenfelder hat; Datenbanktest, dass Kunden-Sachnummer und Kunde für Lieferantenzwecke und
  für einen anderen Kunden nicht geliefert werden; PDF-Test, dass kein Beleg eine als intern geführte Angabe enthält, auch nicht nach Übersteuern im Katalog (400).
- Katalog je Mandant: Übersteuern, Zurücksetzen, Mandantentrennung, Protokoll; entschiedene Pflichtangaben des Zuschnitts nicht abschwächbar.
- Oberfläche: `OMB1` mit E2E, a11y und Visual in Hell und Dunkel; im Angebot Sprung von der Meldung zum Feld und zurück (Tastatur).
- PDF: Text des Belegs wird ausgelesen und gegen die gespeicherten Angaben geprüft, je Vorlage eine Position.

**Pakete**

| Paket | Inhalt | Berührt |
|---|---|---|
| **B1 Angaben für Kundenbelege** | Vertrag `IPositionsangaben`, Katalog der Angaben und Regeln mit Vorgabe aus Abschnitt 3, Übersteuerung je Mandant mit `OMB1`, fünf Felder am Artikel mit Vorbelegung, Ergänzung `WerkstoffInfo`, strukturierte Angaben in `Belegposition` (der Sonderfall Zuschnitt geht darin auf), Angebot speichert und druckt die Angaben, Sprung zum Feld, Demodaten je Vorlage | `material`, `druck`, `angebot` |
| **B2 Lieferung, Einkauf, Ausfuhr** | Charge mit Teilmengen und Zeugnis auf dem Lieferschein, Gewichtssumme, Gebinde und Verpackungseinheit, geforderte Zeugnisart, Angaben für Anfrage und Bestellung an Lieferanten samt Bezugsteil und Umfang der Fremdleistung, englische Bezeichnung, je nach Frage 3 Ursprungsland und Zolltarifnummer | `material`, dazu das jeweils erste Modul für Auftrag, Versand, Einkauf |

**Wellen.** B1 gehört in die **nächste Welle zusammen mit `angebot` Paket 2** (Zuschnitt und Lagerartikel): Dort entstehen die Positionen, die diese Angaben am
dringendsten brauchen, und beide ändern die Angebotsposition. Reihenfolge in der Welle: zuerst Vertrag und Katalog in `material` sowie `Belegposition` in `druck`, dann
gleichzeitig `angebot` 2 und die Pflegeseite. B2 kommt mit der Welle, die Auftragsbestätigung und Lieferschein baut; die Regeln für Lieferantenbelege liegen dann schon
als Daten bereit und werden mit dem Einkauf nur angeschlossen.

**Risiken**

| Risiko | Gegenmaßnahme |
|---|---|
| Pflichtangaben halten Angebote auf, weil Altartikel lückenhaft sind | Liste „Artikel mit fehlenden Belegangaben“ je Vorlage vor dem Einschalten; Stufen je Mandant auf „sinnvoll“ stellbar (außer Zuschnitt); Vorbelegung aus Zeichnung und Werkstoff |
| Belege werden zu lang | höchstens drei Zeilen, Test je Vorlage, keine Wiederholung, Chargenliste als Anlage |
| Katalog wird je Mandant verstellt, bis nichts mehr passt | Vorschau neben der Pflege, „auf Vorgabe zurücksetzen“, feste Grenzen für interne Angaben |
| Angabe im Beleg widerspricht der Zeichnung | Maße, Toleranzen und Rauheit stehen nie im Beleg; Werkstoff und Oberfläche laut Zeichnung werden neben dem Stamm gezeigt, die Abweichung ist sichtbar |
| Neue Felder werden nicht gepflegt | alle Kann, je Vorlage sichtbar, vorbelegt; Pflicht entsteht erst über den Katalog |
| Zwei Mechanismen nebeneinander (Sonderfall Zuschnitt im Belegdienst und Katalog) | B1 führt beide zusammen; bis dahin gilt die heutige Prüfung weiter |
| Kundendaten gelangen auf Lieferantenbelege | Vertrag liefert sie für diese Zwecke nicht; Test |
| Rechtlich geforderte Warenangaben fehlen oder sind falsch | vor dem ersten echten Lieferschein und der ersten Rechnung fachkundig prüfen lassen; der Katalog ist dafür ohne Programmänderung anpassbar |

**Widersprüche und Lücken im Bestand**

1. Das Angebot druckt „Zeichnung“ auch dann, wenn es keine Zeichnungsnummer gibt, und setzt dann die Artikelnummer ein. Werkstoff und Oberfläche von Zeichnungsteilen
   druckt es nicht.
2. Ein Standardzuschnitt darf aus Blech sein, die Oberfläche kennt aber nur „gehobelt“ und „pressblank“, und bei der Vorlage Blech entfällt das Feld. Ein Blechzuschnitt
   kann die Pflichtangabe Oberfläche heute nicht erfüllen; `ausfuehrung` schließt die Lücke.
3. Maße stehen in drei Reihenfolgen: Bezeichnung des Standardzuschnitts Dicke × Länge × Breite, Platte „Dicke, Länge × Breite“, Belegmodell Länge, Breite, Dicke.
4. `Oberflaeche` (Platte) und die Oberfläche laut Zeichnung sind zwei Felder mit fast gleichem Namen; mit `beschichtung` kommt ein drittes. Die Pflegeseiten müssen sie
   klar benennen: Plattenoberfläche, Ausführung, Beschichtung.
5. Die Hersteller-Teilenummer meint Hersteller und Lieferant zugleich. Als Nummer des Lieferanten darf sie nicht auf Kundenbelege, als Nummer des Herstellers bei
   Handelsware schon. Bis zur Bezugsquelle im Einkauf gilt sie als Herstellernummer.
6. Der Werkstoff kennt Kurzname, Norm und Werkstoffnummer, der Vertrag liefert sie nicht.
7. Der Zustand des Werkstoffs wird beim Abgleich des Zeichnungstexts erkannt und danach verworfen.

## 9 Fragen an den Nutzer

1. **Steht die Charge auf jedem Lieferschein über chargenpflichtige Ware, und wann liegt ein Zeugnis bei?**
   *Empfehlung: Charge immer, sobald der Artikel chargenpflichtig ist; das Zeugnis nur, wenn Kunde, Artikel oder Position es fordern, dann aber als Pflicht schon in der
   Bestellung an den Lieferanten.* Die Charge kostet eine Zeile und erspart bei jeder Reklamation die Suche. Wird sie nur auf Wunsch gedruckt, bleibt der Lieferschein
   kürzer, aber die Zuordnung muss im Schadensfall aus dem System nachgeliefert werden; wird das Zeugnis immer beigelegt, wächst der Aufwand je Lieferung ohne Nutzen
   für Kunden, die keines verlangen.
2. **Darf ein Angebot über ein Zeichnungsteil hinausgehen, dessen Werkstoff nur als Text von der Zeichnung vorliegt, also noch keinem Werkstoff im Stamm zugeordnet ist?**
   *Empfehlung: ja im Angebot (gedruckt wird „Werkstoff laut Zeichnung: …“), ab der Auftragsbestätigung ist der zugeordnete Werkstoff Pflicht.* So bleibt die
   Anfragebearbeitung schnell, und spätestens beim Auftrag ist der Werkstoff eindeutig. Bei „nein“ muss jeder Vorartikel schon für das Angebot vollständig gepflegt
   sein: sauberer, aber langsamer, und für verlorene Angebote umsonst.
3. **Liefert der Betrieb ins Ausland, und zwar auch außerhalb der EU?**
   *Empfehlung: Ursprungsland und Zolltarifnummer jetzt nicht bauen, sondern erst mit Versand und Faktura, und nur, wenn es solche Lieferungen gibt.* Die Felder müssten
   für jeden Verkaufsartikel gepflegt werden und nützen im Inland nichts. Gibt es Ausfuhren schon beim Start, kommen beide Felder in Paket 2 an den Artikel, werden nur
   bei Ausfuhr gedruckt und sind dann Pflicht; was genau auf den Beleg muss, ist fachkundig zu prüfen.
4. **In welcher Reihenfolge schreibt der Betrieb Plattenmaße: Länge × Breite × Dicke oder Dicke × Länge × Breite?**
   *Empfehlung: Länge × Breite × Dicke in mm auf allen Belegen und in allen Bezeichnungen, die Dicke bei Zwischenstärken als Endstärke.* So steht das Maß überall gleich,
   und Verwechslungen von Dicke und Breite bei kleinen Zuschnitten entfallen. Bei der anderen Reihenfolge ändern sich nur die Vorgabe im Katalog und der
   Bezeichnungsvorschlag; wichtig ist, dass es eine ist. Heute stehen drei Schreibweisen nebeneinander (Abschnitt 8, Widerspruch 3).

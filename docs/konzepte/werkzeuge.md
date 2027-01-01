# Konzept Werkzeugverwaltung für die Zerspanung (`werkzeuge`)

Stand 31.12.2026. **Stufe 1 ist gebaut** ([Welle 18](../welle18-werkzeuge.md)), **Stufe 2 „Rüsten“ ist gebaut** ([Welle 19](../welle19-werkzeuge2.md)); dort stehen auch die Entscheidungen und Abweichungen beim Bau. Die übrigen Stufen sind Konzept. Grundlage: [ARCHITEKTUR](../ARCHITEKTUR.md) (Zeilen `ressourcen`, `technik`, `maschinendaten`, `lager`, `einkauf`, `instandhaltung`, `terminal`), Leitplanken B1, B6, B13, B14, F1, F2, F7, F8, F13, F15, F16, T3, T4, T15, Q5, Konzepte [Fertigungsauftrag](fertigung.md), [Mess- und Prüfmittel](pruefmittel.md) (Vorbild für Aufbau und Abgrenzung), [Detailkalkulation](detailkalkulation-technologien.md), [Kalkulation Ausbau](kalkulation-ausbau.md), [Kern-Datenmodell](kern-datenmodell.md) und der Code der Schnittwerte (`kalkulation`) und Betriebsmittel (`ressourcen`).

Der Marktvergleich mit Namen und Links liegt im privaten Repo; hier steht nur das Ergebnis. Jede Fachaussage trägt Quelle und Sicherheit: **gesichert** (Quelle gelesen), **wahrscheinlich** (Herstellerangabe oder nur Kurzfassung), **unsicher** (Erfahrungswissen oder eigene Schätzung).

**Grundsatz:** CAM, CAD und die Programmiersoftware der Maschinenhersteller bleiben eigenständig. TW-ERP führt, was am Auftrag hängt: welches Werkzeug es gibt, wo es ist, was der Auftrag braucht, was fehlt, was verbraucht wurde und was es gekostet hat. Geometrie für die Kollisionsprüfung und das Vermessen selbst bleiben beim Spezialsystem; deren Ergebnisse werden übernommen.

**Ist-Stand im Code:** Das Betriebsmittel in `ressourcen` kennt die Art „Werkzeug“ als einzelnes, langlebiges Stück mit Frist und Standmenge (gedacht für Formen und Sonderwerkzeuge). In der Detailkalkulation ist das Werkzeug je Bearbeitungselement ein freier Text; gleiche Texte rüsten einmal, jeder Wechsel kostet die Wechselzeit der Maschine. Die Schnittwerttabelle unterscheidet nur die Schneidstoffe HM und HSS. Es fehlen Bestand, Lagerort, Zusammenbau, Werkzeugliste, Standzeit und Werkzeugkosten.

**Handgriffe, die entfallen (B14):** Werkzeug im Schrank und an den Maschinen suchen; Rüstblatt ausdrucken und mit dem Magazin vergleichen; Länge und Radius vom Zettel abtippen; Schubladen zählen, um zu bestellen; nachrechnen, ob der Fräser das Los noch schafft; Schleifaufträge auf Papier; Werkzeugkosten schätzen.

## 1 Begriffe

| Begriff | Bedeutung |
|---|---|
| **Einzelkomponente** | Ein kaufbares Teil: Fräser, Bohrer, Wendeschneidplatte, Plattenträger, Spannzange, Verlängerung, Halter |
| **Halter (Aufnahme)** | Verbindet das Schneidwerkzeug mit der Spindel (Spannzangenfutter, Schrumpffutter, Flächenspannfutter). Langlebig, einzeln kennzeichenbar |
| **Komplettwerkzeug** | Fertig montierte Einheit aus Halter, Zwischenstücken und Schneidwerkzeug, so wie sie in die Spindel kommt. Hier in zwei Ebenen: der **Typ** (Stückliste mit Sollmaßen, eine Nummer) und das **Exemplar** (ein wirklich montiertes Stück mit gemessenen Maßen und Reststandzeit) |
| **Schwesterwerkzeug** | Baugleiches zweites Exemplar desselben Typs. Ist das erste verschlissen, arbeitet das nächste weiter |
| **Voreinstellung** | Messen von Länge und Radius des Komplettwerkzeugs außerhalb der Maschine am Voreinstellgerät; die Werte gehen in die Werkzeugtabelle der Steuerung. Alternative: Messen in der Maschine mit Taster oder Laser |
| **Standzeit** | Zeit im Eingriff, bis die Schneide verschlissen ist. Auch als **Standweg** (Meter Bohr- oder Fräsweg) oder **Standmenge** (Stück). **Reststandzeit** = Standzeit minus Verbrauchtes |
| **Werkzeugliste** | Alle Komplettwerkzeuge, die ein NC-Programm oder Arbeitsgang braucht, mit Platznummer und Eingriffszeit je Teil |
| **Bruttobedarf** | Alles, was die Werkzeugliste verlangt |
| **Nettobedarf** | Bruttobedarf minus das, was schon mit ausreichender Reststandzeit in der Maschine steckt. Das ist die eigentliche Rüstarbeit |
| **Meldebestand** | Bestand, bei dessen Unterschreiten nachbestellt wird |

Solche Software heißt Werkzeugverwaltung oder Werkzeugmanagement (englisch „tool management“, „tool lifecycle management“). In großen ERP-Systemen heißt der verwandte Baustein „Fertigungshilfsmittel“; er ist dort aber für Formen und Vorrichtungen gedacht (unsicher: Erfahrungswissen).

## 2 Nutzen und Urteil je Funktion

Bekannte Lösungen bieten denselben Kern: Stamm, Komplettwerkzeug, Werkzeugliste, Bestand, Netto-Rüstliste, Vermessen mit Datenweg, Standzeit, Nachbestellung (gesichert: Anbieterseiten). Rund 80 % der kleinen und mittleren Zerspaner nutzen dafür keine Software (wahrscheinlich: Fachpresse). Häufigste Kritik an den großen Systemen: Einführung und laufende Datenpflege sind mühsam (wahrscheinlich: Fachpresse). Daraus folgt die wichtigste Regel dieses Konzepts: **wenig Pflichtfelder, nichts doppelt pflegen**.

Urteil: **bauen** (voll), **schlank** (einfache Form reicht), **später**, **nicht** (bleibt beim Spezialsystem).

| Funktion | Nutzen | Urteil | Begründung |
|---|---|---|---|
| Stammdaten der Komponenten | ein Ort für Bestellnummer, Lieferant, Preis, Maße | **bauen**, Merkmale **schlank** | je Klasse 6 bis 10 Merkmale, die man zum Suchen und Kalkulieren braucht; die vollen Merkmallisten der Normen pflegt im Kleinbetrieb niemand |
| Normmerkmale | Austausch mit Herstellerdaten und CAM | **schlank** | **DIN 4000** legt je Werkzeugart eine Merkmalliste fest (eigene Teile für Fräser mit Schaft, mit Bohrung, mit Wechselschneiden; gesichert: Normverzeichnis). **ISO 13399** ist das internationale Vokabular für Werkzeugdaten samt Austauschdatei (gesichert). Dazu gibt es ein herstellerneutrales Katalogpaket, das Klassenbaum, Bilder und 3D-Dateien bündelt (gesichert: Fachpresse). TW-ERP speichert die **Kürzel dieser Normen als Feldnamen** für die wenigen eigenen Merkmale und hängt das Paket des Herstellers als Dokument an. Mehr nicht |
| Komplettwerkzeug aus Komponenten | man weiß, was zu montieren ist und was es kostet | **bauen** | Stückliste mit Sollmaßen (Länge, Durchmesser, Auskraglänge) |
| Werkzeugliste je Arbeitsgang / NC-Programm | Grundlage für Rüsten, Bedarf und Kosten | **bauen** | Herzstück; ohne sie ist alles andere nur Lagerliste |
| Bestand und Lagerort | Suchen entfällt | **bauen**; Magazinplatz **Stufe 2** | Schrank, Fach, Wagen, Maschine; neu / gebraucht / zum Schleifen getrennt |
| Rüstliste „was fehlt noch in der Maschine“ | größter Zeitgewinn im Alltag | **bauen** | Nettobedarf; bei einer bekannten Lösung ausdrücklich Kernfunktion (gesichert: Anbieterseite) |
| Voreinstellung, Datenweg zur Maschine | kein Abtippen, kein Tippfehler mit Crash | Messwerte übernehmen **schlank**, Messen selbst **nicht** | Kamera, Messablauf und Steuerungsformate sind Sache des Geräts; TW-ERP liest dessen Ausgabedatei und zeigt die Werte am Maschinen-PC |
| Standzeit und Restweg | kein Werkzeugende mitten im Los, Schwesterwerkzeug rechtzeitig | **schlank**, genau **später** | erst rechnerisch (Stück × Eingriffszeit aus der Werkzeugliste); die Steuerung zählt genauer, das kommt mit der Maschinenanbindung |
| Nachschleifen | ein Fräser lebt zwei- bis dreimal | **schlank** | Sammelsendung, Zähler „wie oft geschliffen“, geänderter Durchmesser |
| Verbrauch und Nachbestellung | keine leere Schublade, kein Überbestand | **bauen** | Meldebestand, Bestellvorschlag als Aufgabe; Bestellung selbst in `einkauf` |
| Werkzeugkosten je Auftrag, Rückfluss | Nachkalkulation; echte Standzeiten statt Katalogwerte | **bauen** (Stufe 3) | Werkzeugkosten liegen laut Fachpresse bei etwa 3 % der Herstellkosten, beeinflussen aber den Rest stark (wahrscheinlich, keine Studie). Der Nutzen liegt weniger im Betrag als in besseren Schnittwerten |
| 3D-Daten für CAM | Kollisionsprüfung | **nicht**, nur ablegen | 3D-Dateien als Dokument am Typ; Zusammenbau-Modell erzeugt das CAM oder das Voreinstellsystem |
| Schnittdaten optimieren, Verschleißbild auswerten | – | **nicht** | Spezialgebiet |
| Ausgabeschrank steuern | Entnahme ohne Lagerist | **nicht**; Buchungsdatei einlesen **später** | siehe Abschnitt 7 |

## 3 Datenmodell und Abgrenzung

Schema `werkzeuge`, alle Tabellen mandanteneigen und protokolliert, Maße und Mengen `decimal` mit Einheit (F7, F8).

| Objekt | Inhalt |
|---|---|
| **Klasse** (`OWZ1`) | Art (Schaftfräser, Planfräser, Bohrer, Gewindewerkzeug, Reibahle, Wendeschneidplatte, Träger, Halter, Drehhalter, Sägeblatt, Messer, Verschleißteil …), dazu die Merkmale dieser Klasse mit Normkürzel und die übliche Standgröße (Zeit, Weg, Stück). Mitgelieferte Klassen und Standwerte sind Richtwerte (B6) |
| **Komponente** | Nummer (`WK-NNNNNN`, unveränderlich), Bezeichnung, Klasse, Merkmale, Schneidstoff, Schneidenzahl bzw. Schneidkanten je Platte, Hersteller und Bestellnummer (Text), Lieferant (Partnernummer), Preis und Packungseinheit (Feldrecht), Standgröße neu und nach Schliff, höchste Zahl der Nachschliffe, Meldebestand, Bestellmenge, Dokumentverweise (Datenblatt, Katalogpaket, 3D-Datei) |
| **Bestand** | je Komponente, Lagerort und Zustand (neu, gebraucht, zum Schleifen, beim Schleifer, Schrott) eine Menge. Lagerort ist ein kurzer Baum: Schrank / Schublade / Fach, Wagen, Maschine |
| **Buchung** (Journal) | Zugang, Entnahme, Rückgabe, Umlagerung, Bruch, Verschleiß, Schliff, Korrektur; mit Menge, Person, Zeit und optional **Objektbezug** (Fertigungsauftrag, Arbeitsgang) |
| **Komplettwerkzeug (Typ)** | Nummer `T-NNNNN` = **Werkzeugname in CAM, NC-Programm und Steuerung**, Bezeichnung, Stückliste (Komponente, Menge, Reihenfolge), Sollmaße mit Toleranz, Schneidenzahl, Standgröße, passende Maschinen (Aufnahme), eigene Schnittwerte je Werkstoffgruppe (optional) |
| **Exemplar** (ab Stufe 2) | Typ, Halterkennzeichen (dauerhafter Code am Halter), gemessene Länge und Radius mit Datum und Quelle (Voreinstellgerät, Maschine, Hand), Reststandgröße, Zustand (bereit, in Maschine, verschlissen, zerlegt), Ort (Lagerort oder Arbeitsplatz + Magazinplatz) |
| **Werkzeugliste** | Nummer `WL-NNNNN` mit Version; Schlüssel: Arbeitsplatz (Nummer aus `ressourcen`) und Programmname, optional Artikel, Index und Arbeitsgangnummer; Zeilen: Platz, Komplettwerkzeug **oder** Betriebsmittelnummer (Vorrichtung, Spannmittel), Eingriffszeit bzw. Weg je Teil, Bemerkung. Status in Arbeit / freigegeben; freigegebene Versionen sind unveränderlich |
| **Magazin** (ab Stufe 2) | je Arbeitsplatz: Platzzahl, belegte Plätze mit Exemplar, feste Standardwerkzeuge |
| **Schleifsendung** (`WS-JJJJ-NNNNN`) | Schleifdienst, Positionen, Status, Rücktermin, Kosten |

**Abgrenzung** (F15: jede Sache hat genau ein führendes Modul):

| Sache | Wo | Merkmal der Unterscheidung |
|---|---|---|
| Zerspanwerkzeug, Halter, Wendeplatte, Verschleißteil | `werkzeuge` | Verbrauchsgut in Menge, wird montiert, zerlegt, geschliffen, verbraucht |
| Betriebsmittel: Spritzgießwerkzeug, Pressform, Vorrichtung, Gehänge, Spannmittel | `ressourcen` | ein benanntes, langlebiges Stück mit Frist und Eigentum; steht als Zeile in der Werkzeugliste, wird dort aber nicht geführt |
| Mess- und Prüfmittel | `pruefmittel` (Vorschlag) | wird kalibriert. Dazu gehören auch das **Voreinstellgerät selbst und sein Einstelldorn** |
| Lagerartikel (Material, Halbzeug, Hilfsstoff) | `material`, Bestand in `lager` | geht ins Produkt oder steht auf Belegen. Werkzeuge werden **keine Artikel**: kein Index, keine Charge, kein Kundenbeleg |
| Wartung von Maschine und Betriebsmittel | `instandhaltung` | Plan und Frist, nicht Verbrauch |

**Andere Verfahren, kurz eingeordnet** (Schwerpunkt bleibt Fräsen):

| Verfahren | Einordnung |
|---|---|
| Drehen | Klemmhalter + Wendeplatte als Komplettwerkzeug; Platz = Revolverplatz; meist Messen in der Maschine. Wichtig für die Kosten: **Schneidkanten je Platte** |
| Bohren, Gewinde | wie Fräsen; Standgröße als Weg in Metern bzw. Zahl der Gewinde |
| Sägen | Sägeband oder Kreissägeblatt als Komponente mit Standmenge (Schnitte oder Schnittfläche); Blätter mit Hartmetallzähnen gehen in den Schleifkreislauf. Keine Werkzeugliste nötig, nur Bestand, Standmenge, Wechsel |
| Hobeln (Kunststoffplatten) | Messersatz je Hobelwelle; Standmenge in laufenden Metern, Nachschleifen oder Wendemesser. Wie Sägen |
| Stanzen, Abkanten | Stempel und Matrizen sind langlebige, benannte Sätze: **Betriebsmittel** in `ressourcen` mit Standmenge (Hübe) und Nachschliff. Die Stationenliste eines Abkantprogramms kann später eine Werkzeugliste mit Betriebsmittelzeilen sein |
| Laser, Schweißen, Pulver | Düsen, Schutzgläser, Stromdüsen, Filter als Klasse „Verschleißteil“: nur Bestand und Meldebestand |
| Spritzguss | Form = Betriebsmittel; hier nichts |

## 4 Abläufe (klickgenau)

**4.1 Neues Werkzeug anlegen (`WZ01`), Rolle AV oder Werkzeugverwalter.**
1. `WZ01`, Klasse wählen. Die Maske zeigt nur die Merkmale dieser Klasse.
2. Entweder Bestellnummer eintippen und den Rest ausfüllen, oder **Datei des Herstellers hochladen** (Tabelle des Händlers oder Katalogpaket). Das System liest die Merkmale, deren Kürzel es kennt, und zeigt sie als Vorschlag (F16 Stufe „vorschlagen“); Fehlendes bleibt leer und ist gelb markiert. Herstellerdaten sind oft unvollständig (gesichert: Hilfe eines CAM-Systems, Herstellerblog), deshalb nie blind übernehmen.
3. Lieferant, Preis, Packungseinheit, Meldebestand. Strg+S. Etikett für das Fach drucken.
4. Mehrere auf einmal: Tabelle einfügen wie in der Sammelerfassung, Spalten zuordnen, prüfen, anlegen.

**4.2 Zusammenbau und Vermessen (`WZ11`, `WZ31`).**
1. `WZ11`: Typ anlegen, Komponenten aus der Suche in die Stückliste ziehen, Sollmaße eintragen. Die Nummer wird der Werkzeugname im CAM.
2. An der Werkbank: Halter scannen, Typ wählen (oder Rüstliste antippen, 4.3). Das System zeigt die Stückliste mit Fächern und bucht die Entnahme der Komponenten mit einem Tipp.
3. Messen. Ohne Schnittstelle: Länge und Radius eintippen; das System warnt, wenn der Wert außerhalb der Solltoleranz liegt (schützt vor Zahlendreher). Mit Dateiweg (Stufe 4): Das Voreinstellgerät schreibt seine Messdatei in einen Ordner, TW-ERP ordnet sie über das Halterkennzeichen zu.
4. Exemplar ist „bereit“, Ort = Werkzeugwagen. Das Etikett am Halter trägt nur Kennzeichen und Code: Länge und Radius ändern sich mit jeder Messung, die T-Nummer mit jedem Umbau. Beides steht nach dem Scan auf dem Schirm.

**4.3 Rüsten eines Auftrags am Maschinen-PC (`WZ25`), Rolle Werker.**
1. Arbeitsgang über die Materialkarte scannen oder aus dem Arbeitsvorrat wählen, Knopf „Werkzeuge“.
2. Die Rüstliste zeigt drei Blöcke: **„steckt schon“** (grün, mit Platz und Reststandzeit), **„fehlt“** (mit Lagerort oder „bereit auf Wagen 2“), **„reicht nicht“** (Reststandzeit kleiner als der Bedarf des Loses, mit Zahl der nötigen Schwesterwerkzeuge). Darunter Vorrichtungen und Spannmittel.
3. Sind zu wenig Plätze frei, schlägt das System Werkzeuge zum Entladen vor: zuerst solche, die in keiner Werkzeugliste der wartenden Arbeitsgänge dieser Maschine stehen.
4. Je Werkzeug: Halter scannen, Platz antippen (vorbelegt aus der Werkzeugliste). Länge und Radius stehen groß daneben zum Eintragen in die Steuerung, oder die Datei für die Steuerung liegt bereit (Stufe 4). Der Werker bestätigt „in Steuerung eingetragen“.
5. „Liste abschließen“, auf Wunsch auch gleich die Rüstzeit beenden. Abweichungen von der Werkzeugliste (anderes Werkzeug genommen) fragt das System einmal: „nur dieses Mal“ oder „Vorschlag an die AV“.

**4.4 Bruch und Verschleiß.** Am Maschinen-PC „Werkzeug melden“: Platz antippen, Grund (Bruch, verschlissen, Schneide gedreht, Platte gewechselt), fertig. Das System bucht den Verbrauch auf den laufenden Arbeitsgang, setzt die Reststandzeit zurück oder das Exemplar auf „verschlissen“, zeigt das nächste Schwesterwerkzeug mit Ort. Bei Bruch entsteht optional eine Aufgabe „Ursache prüfen“ für die AV. Liegt die erreichte Standzeit deutlich unter dem Soll, wird das beim Typ gezählt (Abschnitt 8, Rechnung 4).

**4.5 Rückgabe (`WZ31`).** Halter scannen, „entladen“. Das System fragt nur: zurück in den Schrank (bereit), zerlegen (Komponenten zurück als „gebraucht“), zum Schleifen, Schrott. Vorbelegt nach Reststandzeit.

**4.6 Nachschleifen (`WZ41`).** Liste „zum Schleifen“ nach Schleifdienst; Sendung bilden, Begleitschein drucken. Beim Rücklauf: Menge bestätigen, Schliffzähler +1, neuer Durchmesser falls geändert, Kosten. Ist die höchste Schliffzahl erreicht, schlägt das System Schrott vor.

**4.7 Nachbestellung (`WZ51`).** Unterschreitet der Bestand an „neu“ den Meldebestand, entsteht eine Aufgabe „nachbestellen“ mit Menge auf volle Packung. `WZ51` sammelt die Vorschläge je Lieferant; ohne `einkauf` als Liste zum Kopieren in den Händler-Shop bzw. als Tabelle zum Hochladen, mit `einkauf` als Bedarf. Bestellt wird nie selbsttätig (F16: bindet nach außen).

## 5 Schnittstellen

**Stufe 1 und 2 brauchen keine einzige Schnittstelle.** Alles Folgende ist Zusatz und nach Aufwand geordnet. Grundregel: **TW-ERP schreibt nie selbst in eine Steuerung.** Eine falsche Werkzeuglänge führt zum Crash; das System stellt Daten bereit, ein Mensch lädt und bestätigt.

| Gegenstelle | Ohne Schnittstelle | Per Datei | Offene Formate | Unsicher |
|---|---|---|---|---|
| **Voreinstellgerät** | Werte vom Bildschirm oder Etikett abtippen | Das Gerät schreibt je Messung oder je Liste eine Datei (meist Text oder Tabelle) in einen Ordner; TW-ERP liest sie. Umgekehrt kann TW-ERP eine Sollliste ablegen | keines; jedes Gerät hat sein Format, aber einfach | welches Gerät gekauft wird; Aufbau der Datei erst mit dem Gerät bekannt |
| **Steuerung: Werte hinein** | abtippen (heute Normalfall im Kleinbetrieb) | Voreinstellgeräte erzeugen über Postprozessoren Dateien je Steuerung, Weg über Datenträger, Netz oder seriell (gesichert: Anbieterseite). TW-ERP kann für die eigenen wenigen Steuerungen dasselbe als Textdatei erzeugen. Ein Etikett mit Code, das die Maschine einliest, ist eine Option einzelner Maschinenhersteller (gesichert: Herstellerblog) | Chip am Halter mit Lese- und Schreibgerät (gesichert: Anbieterseite), teuer | Aufbau der Werkzeugtabelle und ob Teilimport ohne kostenpflichtige Option geht: **je Steuerung prüfen** (unsicher) |
| **Steuerung: Magazin und Reststandzeit heraus** | Werker bestätigt beim Rüsten | Werkzeugtabelle der Steuerung als Datei exportieren und in TW-ERP einlesen („Magazin abgleichen“): Name, Platz, Länge, Radius, verbrauchte Standzeit | offene Maschinenstandards liefern Zustände, Werkzeugdaten nur teilweise (unsicher); lesend über den Adapterdienst und `maschinendaten` (Zielmodell Stufe 3) | Umfang je Maschine, oft kostenpflichtige Option |
| **CAM** | Werkzeugnummer von Hand gleich halten | Werkzeugliste des Programms als Tabelle aus dem CAM (Rüstblatt-Ausgabe) einlesen; Stammliste der Typen als Tabelle ins CAM geben. Verbreitete CAM-Systeme lesen und schreiben Tabellen und lesen Herstellerdaten in den Normformaten (gesichert für ein System: Herstellerhilfe) | Austauschdatei nach ISO 13399 und Katalogpaket für Herstellerdaten | welches CAM; ob das Rüstblatt die Eingriffszeit je Werkzeug liefert (wahrscheinlich) |
| **NC-Programm** | Werkzeugliste von Hand | Programmtext nach Werkzeugaufrufen durchsuchen und daraus eine Werkzeugliste **vorschlagen**; je Steuerungsdialekt eine kleine Leseregel; Programm als versioniertes Dokument (`dms`) | – | Aufruf per Nummer statt Name macht die Zuordnung unsicher; Eingriffszeit steht nicht im Programm |

**Wer führt (F15):** Existenz, Nummer, Bestand, Ort, Preis, Standzeit-Soll und Werkzeugliste führt TW-ERP. Geometrie im Detail, 3D-Modell und Schnittdaten des Programms führt das CAM. Gemessene Maße führt das Exemplar in TW-ERP ab der Messung; in der Steuerung steht eine Kopie. Die Klammer ist **eine Nummer**: der Typ `T-…` heißt in CAM, Programm und Steuerung gleich.

## 6 Architektur

### 6.1 Alternativen

| Lösung | Dafür | Dagegen |
|---|---|---|
| A: Ausbau des Betriebsmittels in `ressourcen` | Art „Werkzeug“ gibt es | Betriebsmittel ist ein einzelnes Stück mit Frist; Zerspanwerkzeuge sind Mengen mit Bewegungen, Stücklisten und Listen je Programm. Das Stammdatenmodul bekäme ein Lager |
| B: als Artikel in `material`, Bestand in `lager`, Liste in `technik` | Bestand und Bestellung „geschenkt“ | drei Module, alle noch nicht gebaut bzw. für anderes gedacht; Artikel bekämen Index- und Chargenlogik, die hier sinnlos ist; Zustände (gebraucht, beim Schleifer, im Magazin Platz 14) kennt ein Lager nicht; `kalkulation` (Schicht 3) dürfte den Bestand in Schicht 4 nicht lesen |
| C: in Schicht 4 vor `fertigung` | dürfte `lager` und `einkauf` nutzen | `kalkulation` könnte Werkzeugkosten und werkzeugeigene Schnittwerte nicht lesen (R1) |
| D: gemeinsames Modul mit `pruefmittel` | Ausgabe per Scan, Etikett, Standort ähneln sich | Kalibrieren mit Rückwirkung und Verbrauchen mit Nachbestellung sind verschiedene Fachlichkeit; ein Modul mit zwei Welten |
| **E: eigenes Modul `werkzeuge` in Schicht 2** | klein anfangen, früh baubar, eine führende Stelle; `kalkulation`, `fertigung`, `einkauf` können lesen | ein Modul mehr; eigener einfacher Bestand neben dem späteren `lager` |

### 6.2 Empfehlung: E

**Entschieden am 28.12.2026 (Frage 1), Stufe 1 gebaut:** Modul `werkzeuge` in Schicht 2, hinter `material`, `ressourcen` und `partner`. Es führt den Werkzeugbestand dauerhaft selbst; `lager` bleibt für Material und Ware. Belege anderer Module kennt es nicht: Der Auftragsbezug einer Buchung ist ein `Objektbezug` als Schlüssel, „wird diese Werkzeugliste noch gebraucht?“ beantwortet `fertigung` über einen Erweiterungspunkt (R3, R4, Muster wie `IIndexverwendung`). Gleiche Bedienmuster wie `pruefmittel` (Scan, Etikett, Standort), aber getrennte Daten. Die Art „Werkzeug“ am Betriebsmittel bleibt und meint künftig nur noch benannte Sonder- und Formwerkzeuge; ein Umzug ist nicht nötig.

| Teil | Inhalt |
|---|---|
| Nutzt | `ressourcen` (Arbeitsplatz, Betriebsmittel als Listenzeile), `material` (Artikel und Index als Schlüssel der Liste, Zerspanungsgruppe), `partner` (Lieferant, Schleifdienst); `dms`, `druck`, `vorgang`; alles optional außer Kern (T4) |
| Auskunft | `IWerkzeugAuskunft`: Komponente, Typ, Werkzeugliste zu Arbeitsplatz + Programm oder Artikel + Arbeitsgang; Rüstbedarf (brutto, netto) je Arbeitsplatz und Menge; Kostensatz je Minute bzw. Meter und gebuchte Werkzeugkosten je Objektbezug (Feldrecht) |
| Kommando | `IWerkzeugeinsatz`: Einsatz buchen (Arbeitsplatz, Werkzeugliste, Stück, Objektbezug), idempotent; Aufrufer `fertigung` nach der Rückmeldung |
| Erweiterungspunkt | `IWerkzeuglistenverwendung`, implementiert von `fertigung` (später `technik`) |
| Ereignisse | `werkzeuge.meldebestand.unterschritten`, `werkzeuge.werkzeugliste.freigegeben`, `werkzeuge.exemplar.verschlissen` |
| Vorgangstypen | `werkzeuge.bestand.nachbestellen`, `werkzeuge.bruch.pruefen`, `werkzeuge.schleifsendung.ueberfaellig` |
| Nummernkreise | Komponente, Typ (mit Bereichen je Klasse, damit die Nummer im Programm sprechend bleibt), Werkzeugliste, Schleifsendung |
| T-Codes (Präfix `WZ` ist frei) | `WZ01`/`WZ02`/`WZ03` Komponente, `WZ05` Bestand und Suche, `WZ11`/`WZ12`/`WZ13` Komplettwerkzeug, `WZ21`/`WZ22`/`WZ23` Werkzeugliste, `WZ25` Rüstliste an der Maschine, `WZ27` Magazin, `WZ31` Ausgabe, Rückgabe, Meldung, `WZ41` Nachschleifen, `WZ51` Bestellvorschläge, `OWZ1` Klassen und Einstellungen |

| Recht | Inhalt | Werker | Meister | AV / Programmierer | Werkzeugverwalter | Einkauf |
|---|---|---|---|---|---|---|
| `werkzeuge.stamm.sehen` (AmTerminal) | Stamm, Bestand, Ort | x | x | x | x | x |
| `werkzeuge.stamm.aendern` | Komponente, Typ, Klassen | | | x | x | |
| `werkzeuge.liste.aendern` / `.freigeben` | Werkzeugliste | | | x | x | |
| `werkzeuge.ruesten.buchen` (AmTerminal) | Rüsten, Entladen, Meldung | x | x | x | x | |
| `werkzeuge.bestand.buchen` (AmTerminal) | Entnahme, Rückgabe, Zugang | x | x | x | x | |
| `werkzeuge.bestand.korrigieren` | Inventur, Korrektur | | x | | x | |
| `werkzeuge.schleifen.bearbeiten` | Sendung, Rücklauf | | | | x | x |
| `werkzeuge.bestellung.vorschlagen` | `WZ51` | | | | x | x |
| `werkzeuge.preis.sehen` (Feldrecht) | Preise, Kosten | | x | x | x | x |

„Werkzeugverwalter“ ist eine neue mitgelieferte Rolle; im Kleinbetrieb trägt sie die AV oder der Meister.

### 6.3 Was `fertigung` Paket 1 und die Kalkulation von Anfang an vorsehen sollten

Kleine Vorkehrungen, die später einen Umbau sparen; keine davon braucht das Modul `werkzeuge`:

| Wo | Vorkehrung |
|---|---|
| `fertigung` | Arbeitsgang trägt die Felder **Programmname** und (optional) **Werkzeugliste mit Version** als Stand von damals |
| `fertigung` | Rückmeldung trennt **Rüsten** und **Fertigen**; nur so lässt sich der Gewinn der Rüstliste später messen |
| `fertigung` | Nach der Rückmeldung gibt es **eine** Stelle für optionale Folgebuchungen in tieferen Modulen (hier später `IWerkzeugeinsatz` mit Stück und Arbeitsgang) |
| `fertigung` | Störgründe „Werkzeugbruch“ und „Werkzeug fehlt“ im Katalog; die Werkerseite ruft Nachbarfunktionen als T-Code mit dem Arbeitsgang auf (Knopf „Werkzeuge“ → `WZ25`), ohne fremde Seiten einzubinden |
| Scan | Ein gemeinsames Codeformat mit Kennung der Objektart (Karte, Prüfmittel, Halter, Fach), damit ein Scan immer richtig aufgelöst wird |
| `kalkulation` | Das Feld „Werkzeug“ am Bearbeitungselement bleibt Text, bekommt aber einen optionalen Schlüssel (Typnummer); „gleiches Werkzeug rüstet einmal“ vergleicht dann den Schlüssel |
| `kalkulation` | Herkunft eines Schnittwerts um die Stufe **„Werkzeug“** erweiterbar halten (Richtwert → Firma → Werkzeug, B6) |
| `kalkulation` | **Werkzeugverbrauch als optionaler Kostenbaustein**, Vorgabe aus. Heute steckt der Verbrauch im Maschinenstundensatz; beides zugleich wäre Doppelzählung |
| `kalkulation` | Die neue Arbeitsplan-Auskunft für `fertigung` gibt die Werkzeuge der Elemente mit, daraus lässt sich eine erste Werkzeugliste vorschlagen |

## 7 Stufen, Aufwand, Einordnung, kaufen oder bauen

Aufwand in Wellen (ein zusammenhängender Arbeitsblock mit Tests); grobe Schätzung, unsicher.

| Stufe | Inhalt | Aufwand | Braucht |
|---|---|---|---|
| **1 Finden und Wissen** | Modul, Klassen, Komponente, Typ mit Stückliste, Werkzeugliste, Bestand je Lagerort mit Buchungen, Meldebestand mit Aufgabe, Tabellen-Import, Fachetikett; `WZ01`–`WZ23`, `WZ51`, `OWZ1` | 1 Welle | `dms`, `vorgang`, `druck` (gebaut) |
| **2 Rüsten** (gebaut, [Welle 19](../welle19-werkzeuge2.md)) | Exemplar mit Halterkennzeichen, Magazin je Maschine, Netto-Rüstliste, Ausgabe / Rückgabe / Meldung per Scan, Verbrauch mit Auftragsbezug; `WZ25`, `WZ27`, `WZ31` | 1 Welle | `fertigung` Paket 1 (Arbeitsgang, Scan, Werkerseite) |
| **3 Standzeit und Kosten** | rechnerische Reststandzeit über `IWerkzeugeinsatz`, Schwesterwerkzeug, Nachschleifen (`WZ41`), Werkzeugkosten je Auftrag, Vorschlag für Standzeit und Schnittwert an die Kalkulation | 1 Welle, dazu je ein kleiner Baustein in `fertigung` und `kalkulation` | `fertigung` Paket 1, besser Paket 5 |
| **4 Dateiwege** | Messdatei des Voreinstellgeräts lesen, Datei für die Steuerung bereitstellen, Werkzeugtabelle der Steuerung einlesen, Werkzeugliste aus Rüstblatt oder Programm vorschlagen, Herstellerdaten einlesen | 1 bis 1½ Wellen, je Gerät und Steuerung ein kleiner Leser | Geräte und Steuerungen müssen feststehen |
| **5 Lebende Daten** | Reststandzeit und Magazin lesend aus der Steuerung, Chip am Halter, Buchungsdatei eines Ausgabeschranks | mit `maschinendaten` | Adapterdienst |

**Bewusst weggelassen:** 3D-Zusammenbau und Kollisionsmodell, Messablauf, Postprozessoren für viele Steuerungen, Schnittdatenoptimierung, Verschleißerkennung, Schranksteuerung, direktes Schreiben in Steuerungen.

**Einordnung in die Reihenfolge:** `auftrag` Paket 4 und Anfragemodul → `fertigung` Paket 1 (mit den Vorkehrungen aus 6.3) → `pruefmittel` Stufe 1 → **`werkzeuge` Stufe 1** → `fertigung` Paket 2 → **`werkzeuge` Stufe 2** → `pruefmittel` Stufen 2 und 3 → `auftrag` Paket 5 → Ausbau `vorgang` → `qualitaet` Stufe 1 → `lager` → `einkauf` → übrige `fertigung` (Pakete 3 bis 5), damit **`werkzeuge` Stufe 3** und `pruefmittel` Stufe 4 → `werkzeuge` Stufe 4, sobald die Maschinen feststehen (maßgeblich: [BACKLOG](../BACKLOG.md), „Jetzt, Danach, Später“). Begründung: Stufe 1 hängt an nichts aus `fertigung` und kann als eigener Zweig laufen; sie sollte fertig sein, **bevor die ersten Werkzeuge gekauft werden**, weil das Erfassen beim Kauf eine Minute kostet und das Nacherfassen voller Schubladen Tage. Prüfmittel gehen vor, weil dort ein Fehler eine Reklamation auslöst, hier nur Zeit kostet.

**Ab welcher Größe sich was lohnt** (eigene Einschätzung, unsicher; Preise wahrscheinlich: Händlerunterlagen und Gebrauchtportale):

| Betrieb | Eigene Stufen | Zukauf |
|---|---|---|
| 1 bis 2 Fräsmaschinen, unter etwa 150 Komplettwerkzeuge, ein Programmierer | Stufe 1 und 2 | nichts. Messen in der Maschine, wenn Taster oder Laser vorhanden |
| 3 bis 6 Maschinen, 300 bis 800 Komplettwerkzeuge, Rüsten soll neben der laufenden Maschine geschehen | Stufe 1 bis 4 | **Voreinstellgerät der Einstiegsklasse** (neu in der Größenordnung 9.000 bis 20.000 €, gebraucht ab etwa 6.500 €) mit mitgelieferter Software; auf Dateiausgabe im offenen Format achten |
| über 6 bis 8 Maschinen, über 1.000 Werkzeuge, eigene Werkzeugausgabe, 5-Achs-Simulation mit Werkzeugmodellen oder automatisierte Zellen | Stufe 1 bis 3 bleiben für Bestand, Auftrag und Kosten | **Werkzeugverwaltung kaufen** (laut einem Anwenderbericht 15.000 bis 20.000 € je System, es gibt auch schlanke Lösungen für wenige hundert Euro je Lizenz; wahrscheinlich). TW-ERP tauscht Stamm, Bestand und Werkzeugliste per Tabelle. Kleine Varianten als Internetdienst scheiden wegen T15 aus |
| Mehrschicht ohne besetzte Ausgabe, viele Entnahmen je Tag | – | Ausgabeschrank prüfen. Die Wirtschaftlichkeitsrechnung kommt meist vom Anbieter; eine unabhängige Quelle zu Folgekosten und Lieferantenbindung wurde nicht gefunden (unsicher) |

**Ehrlich:** Vermessen, 3D und Steuerungsformate kauft man mit dem Gerät. Stamm, Werkzeugliste, Netto-Rüstliste, Verbrauch und Kosten baut man, weil sie am Auftrag hängen und genau das den kleinen Kauflösungen fehlt. Wer Stufe 4 für mehr als drei verschiedene Steuerungen bräuchte, sollte dort kaufen statt bauen.

## 8 Rechenbeispiele, Risiken, Fragen

**Entschieden am 28.12.2026: alle sechs nach Empfehlung.**

### 8.1 Handrechnungen (Q5)

**Rechnung 1, Werkzeugkosten je Teil.** Schaftfräser Hartmetall Ø 12: Preis 48,00 €, zwei Nachschliffe zu je 14,00 €. Standzeit neu 60 min, nach Schliff je 48 min.
- Kosten über das ganze Leben: 48,00 + 2 · 14,00 = 76,00 €. Standzeit gesamt: 60 + 2 · 48 = 156 min. Satz: 76,00 / 156 = 0,4872 €/min.
- Eingriff je Teil 2,4 min → 2,4 · 0,4872 = **1,17 €**.
- Planfräser mit 5 Wendeplatten zu 9,50 €, 4 Schneidkanten je Platte, Standzeit je Kante 45 min: Plattensatz 47,50 €, je Kantensatz 47,50 / 4 = 11,875 €, Satz 11,875 / 45 = 0,2639 €/min. Eingriff 0,9 min → **0,24 €**.
- Summe 1,1692 + 0,2375 = 1,4067 → **1,41 € je Teil**; bei 80 Stück ungerundet gerechnet (F8) 112,54 €. Zum Vergleich: 12 min Maschinenzeit zu 75,00 €/h sind 15,00 €; die Werkzeuge machen hier gut 9 % davon aus.

**Rechnung 2, Nettobedarf beim Rüsten.** Los 80 Stück, Werkzeugliste mit 14 Komplettwerkzeugen (Bruttobedarf). Magazin: 30 Plätze, 24 belegt.
- 9 der 14 Typen stecken schon → 5 fehlen.
- Standzeitprüfung der 9: Fräser `T-00107` braucht 80 · 2,4 = 192 min, Rest 35 min, fehlen 157 min; Standzeit neu 60 min → 157 / 60 = 2,62 → **3 Schwesterwerkzeuge**. Bohrer `T-00212`: 80 Teile · 4 Bohrungen · 22 mm = 7,04 m, Rest 5,00 m, fehlen 2,04 m; Standweg neu 20 m → **1 Schwesterwerkzeug**. Die übrigen 7 reichen.
- Nettobedarf: 5 + 3 + 1 = **9 Werkzeuge**. Frei sind 30 − 24 = 6 Plätze → **3 Werkzeuge entladen**.

**Rechnung 3, Meldebestand.** Wendeplatte: Verbrauch 30 Stück in 20 Arbeitstagen = 1,5 je Tag. Lieferzeit 3 Arbeitstage, Sicherheit 4 Tage.
- Meldebestand = 1,5 · 3 + 1,5 · 4 = 4,5 + 6 = 10,5 → **11 Stück**.
- Höchstbestand 30, Bestand bei Meldung 11 → Bedarf 19, Packung 10 → **Bestellvorschlag 20 Stück**.

**Rechnung 4, Rückfluss der Standzeit.** Drei Fräser eines Typs (je ein Leben) wurden nach zusammen 150 min gebuchtem Eingriff als verschlissen gemeldet → Ist-Standzeit 150 / 3 = 50 min statt Soll 60 min. Vorschlag: Standzeit „Firma“ 50 min; der Satz für das erste Leben steigt von 48,00 / 60 = 0,80 auf 48,00 / 50 = 0,96 €/min (+20 %). Übernommen wird nur per Knopf (B6, F16).

### 8.2 Risiken

| Risiko | Gegenmaßnahme |
|---|---|
| Datenpflege schläft ein, Bestand stimmt nicht mehr | wenige Pflichtfelder; Buchen mit einem Scan; Fach-Inventur in zwei Minuten am Schrank; Kennzahl „Korrekturbuchungen je Monat“ |
| Magazin im System weicht von der Maschine ab → Rüstliste falsch | Rüstliste ist Hilfe, nicht Freigabe; „Magazin abgleichen“ per Tabellenexport der Steuerung; Bestätigung beim Rüsten |
| Rechnerische Reststandzeit täuscht Genauigkeit vor | als „rechnerisch“ gekennzeichnet, Sicherheitsabschlag einstellbar, Meldung des Werkers geht vor |
| Falscher Messwert gelangt in die Steuerung | TW-ERP schreibt nie selbst; Plausibilitätsprüfung gegen Sollmaß; Herkunft und Datum am Wert |
| Doppelte Pflege mit dem CAM | eine Nummer, klare Führung je Angabe (Abschnitt 5), Tabellenaustausch statt Abtippen |
| Werkzeugkosten doppelt gerechnet (Stundensatz und Baustein) | Baustein aus als Vorgabe, Hinweis in der Kalkulation |
| Eigenbau wächst in Richtung Spezialsystem | Liste „bewusst weggelassen“; Stufe 4 nur für vorhandene Geräte |
| Zeiten und Brüche je Person werden auswertbar | Buchung trägt die Person nur im Protokoll, keine Auswertung je Person; vor Änderung fachkundig prüfen |

### 8.3 Fragen an den Inhaber

1. **Eigenes Modul `werkzeuge` in Schicht 2 mit eigenem Bestand?** Empfehlung: ja (Abschnitt 6). Nur so können Kalkulation und Fertigung die Werkzeuge lesen, und Stufe 1 ist sofort baubar.
2. **Eine Nummer für das Komplettwerkzeug in CAM, Programm und Steuerung?** Empfehlung: ja, mit Nummernbereichen je Werkzeugklasse. Beim Maschinen- und CAM-Kauf darauf achten: Werkzeugaufruf über Namen oder frei wählbare Nummer, Export der Werkzeugtabelle als Datei über das Netz, lesender offener Zugriff. Das entscheidet, was Stufe 4 und 5 kosten.
3. **Halter einzeln kennzeichnen?** Empfehlung: ja, ab Stufe 2 mit dauerhaftem Code am Halter; Schneidwerkzeuge und Platten nur als Menge. Ohne Kennzeichen gibt es keine Reststandzeit je Werkzeug und keinen Scan beim Rüsten.
4. **Voreinstellgerät gleich kaufen?** Empfehlung: nein, erst ab der dritten Maschine oder wenn die Maschine beim Rüsten nicht stehen soll; bis dahin in der Maschine messen. Dann Einstiegsklasse, gern gebraucht, mit offener Dateiausgabe.
5. **Werkzeugkosten in der Kalkulation getrennt ausweisen?** Empfehlung: vorerst im Maschinenstundensatz lassen. Nach Stufe 3 den Baustein für werkzeugintensive Teile einschalten (harte oder zähe Werkstoffe, Sonderwerkzeuge) und den Stundensatz dort entsprechend führen.
6. **Nachschleifen?** Empfehlung: Vollhartmetall ab etwa 8 mm Durchmesser sammeln und zum Schleifdienst geben, kleinere als Hartmetallschrott sammeln. Der Zähler dafür ist in Stufe 3 enthalten.

**Architektur** (entschieden am 28.12.2026, in ARCHITEKTUR.md eingetragen): Modul `werkzeuge` in Schicht 2; die Art „Werkzeug“ am Betriebsmittel meint nur benannte Sonder- und Formwerkzeuge.

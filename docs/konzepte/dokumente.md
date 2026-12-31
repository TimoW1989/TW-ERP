# Konzept Dokumente (`dms`)

Stand 23.12.2026, umgesetzt als Minimum mit v2026.12.17, Auslesen mit v2026.12.19. Offenes steht im [Backlog](../BACKLOG.md).

## Umfang

Modul `dms` (Schicht Plattform, Schema `dms`): Dokumente mit Versionen an einem neutralen Objektbezug (Modul, Objektart, fachlicher
Schlüssel). Angebunden: Zeichnungsindex (`material` / `Artikelindex` / `<Artikelnummer>/<Index>`) in MM02, MM03 und MM05, Kalkulation
(`kalkulation` / `Kalkulation` / `<Nummer>`) in KA02.

- **Ablegen** durch Ziehen, Wählen und Strg+V, mehrere Dateien auf einmal; ein Fehler hält die übrigen nicht auf. In MM05 liegt die Zeichnung
  schon beim Erfassen bereit und wird mit dem Anlegen am Index abgelegt.
- **Version statt Überschreiben:** gleicher Name am Objekt oder auf das Dokument gezogen = neue Version, gleicher Inhalt = nichts.
- **Dokumentart** wird aus Endung und Name vorgeschlagen (Zeichnung, STEP, Zeugnis, E-Mail, Sonstiges) und ist änderbar.
- **Freigegebener oder gesperrter Index:** Zeichnung und STEP sind festgeschrieben. Eine fehlende erste Zeichnung darf nachgereicht werden; ersetzen,
  danebenlegen, umwidmen und entfernen nur mit `material.index.freigeben` **und** Grund, die alte Version bleibt.
- **Entfernen** ist ein Kennzeichen mit Grund (`dms.dokument.entfernen`); Inhalt und Versionen bleiben.
- **Verträge:** Auskunft `IDokumente`, Kommando `IDokumentablage` (Ablegen), Erweiterungspunkt `IDokumentobjekt` (das Fachmodul sagt, ob es das Objekt
  gibt und was der Benutzer daran darf).
- **Oberfläche:** Baustein `components/dokumente/Dokumentekarte.tsx`; KA02 hat im Kopf einen Sprung „Dokumente (n)“.
- **Kalkulation:** Dort liegen Lieferantenangebote mit Einkaufspreisen. Sehen, zählen und ablegen geht deshalb nur mit `kalkulation.details.sehen`
  (Festlegung 22.12.2026); ohne dieses Recht antwortet jeder Zugriff mit 404, auch über die Id. Zeichnungen am Artikelindex sieht jeder mit Artikelrecht.

## Speicherort: Datenbank

Inhalte liegen in `dms.dateiblock` (Blöcke zu 256 KB), je Mandant und Prüfsumme (SHA-256) einmal.

| | Datenbank (gewählt) | Dateiablage unter `daten\` |
|---|---|---|
| Sicherung | im bestehenden `.dump` enthalten | eigener Weg nötig; ein `.dump` allein wäre unvollständig |
| Update | keine Änderung an `twerp-betrieb` | das Update führt noch das **alte** Werkzeug aus, es kennt den Ordner nicht |
| Rückfall | Verweise und Inhalte immer vom selben Stand | müssten getrennt zusammenpassen |
| Rechte | keine neuen; der Host schreibt nur in seine Datenbank | Dateien fremder Herkunft auf der Platte des Dienstes |
| Preis | Sicherung und Rückfall dauern länger, jede Sicherung enthält alle Dateien | Sicherung bliebe klein |

Gemessen auf dem Entwicklungsrechner mit 500 MB nicht komprimierbarer Daten: Sichern 43 s (Datei 570 MB), Zurückspielen 18 s, Inhalt danach gleich. 10.000
Zeichnungen zu 100 KB sind rund 1 GB, also etwa anderthalb Minuten je Sicherung. Werden es Dutzende GB, ist der Wechsel auf eine Dateiablage auf
`Dokumentablage` und `Dateiantwort` begrenzt; Verträge und Tabellen `dokument`/`dokumentversion` bleiben.

## Sicherheit

- **Empfang:** Größe (`Dokumente:MaxMegabyte`, Vorgabe 50) und Zahl je Objekt (`Dokumente:MaxJeObjekt`, 200) begrenzt, höchstens acht Empfänge zugleich, Abbruch
  nach 15 Minuten. Gelesen wird blockweise; der Speicherbedarf hängt nicht von der Dateigröße ab. Bricht etwas ab, bleibt nichts zurück.
- **JSON mit Base64-Blöcken** statt eines Datei-Uploads: so gilt Leitplanke T14 (CSRF-Kopf und nur JSON) ohne Ausnahme und ohne Eingriff in den Kern. Preis:
  ein Drittel mehr Übertragung im eigenen Netz.
- **Typ am Inhalt:** Erlaubnisliste PDF, PNG, JPEG, TIFF, STEP, DXF, DWG, EML, MSG, DOCX, XLSX, TXT, CSV; Endung und Dateianfang müssen passen. Kein HTML, SVG,
  ZIP, keine Makrodateien.
- **Auslieferung:** fester Inhaltstyp, `nosniff`, `Content-Disposition`, `Content-Security-Policy: default-src 'none'; sandbox; frame-ancestors 'self'`,
  `no-store`. Im Browser nur PDF, PNG und JPEG. PDF zeigt der Betrachter des Browsers unter dieser Richtlinie (mit Chromium und Edge geprüft); das Attribut `sandbox` am
  Rahmen selbst verträgt der Betrachter nicht.
- **Rechte** laufen immer über das Objekt, auch bei Aufrufen über die Id; ohne Recht, im fremden Mandanten und bei unbekannter Objektart kommt gleich 404.
- **Kein Virenscanner:** Erlaubte Dateien können trotzdem schädlich sein (präparierte PDF, Office-Datei). Der Schutz auf den Arbeitsplätzen bleibt nötig.

## Festlegungen

1. Kalkulator und AV dürfen entfernen, der Vertrieb legt am Zeichnungsindex ab, Werker und „Nur lesen“ sehen.
2. Dokumente werden über ihre Id angesprochen, nicht über eine Nummer (Zielmodell: „Nummer, Version“). Ein Nummernkreis lohnt erst, wenn jemand Dokumente
   nach Nummer sucht.
3. Löscht jemand einen Index, Artikel oder eine Kalkulation, gelten die Dokumente als entfernt; der Inhalt bleibt in der Datenbank.
4. Der Demomandant startet ohne Dokumente; „Demodaten zurücksetzen“ löscht abgelegte samt Inhalt.
5. Kein Ereignis `DokumentAbgelegt`: es gibt noch keinen Abonnenten.
6. MM02 zeigt, wer Indizes freigeben darf, zuerst die Dokumente des Index in Arbeit; MM03 zeigt immer die des aktuellen.

## Zeichnungen auslesen (Paket A5)

Grundlage: [Anfragebearbeitung](anfragebearbeitung.md) §8, Leitplanken F16, S12, Q5. Ein abgelegtes Dokument (PDF, JPG, PNG, STEP) wird gelesen; das Ergebnis sind Vorschläge für
Zeichnungsnummer, Index, Benennung, Werkstofftext, Gewicht, Oberfläche, Allgemeintoleranz und Maßstab (die beiden letzten nur Hinweis). `dms` speichert und übernimmt davon nichts und
kennt weder Artikel noch Kunden: Felder sind Texte, der Kunde ist ein Text als Schlüssel (T5). Einbau und Endpunkte: [ENTWICKLUNG.md](../ENTWICKLUNG.md) „Zeichnungen auslesen“.

**Eingang.** Vor dem Anlegen einer Anfrage gibt es noch kein Objekt, an dem eine Datei hängen könnte. Sie liegt solange im Eingang (`dms` / `Eingang`), je Datei ein eigener Platz, sichtbar
nur für den, der sie hochgeladen hat, auch nicht für Administratoren. Übernehmen legt sie nach den üblichen Regeln an den Artikelindex und räumt den Platz. Weglassen, Verwerfen und
Verlassen der Seite löschen sofort, den Rest löscht der Host stündlich nach `Dokumente:EingangStunden` (72), samt Inhalten, auf die nichts mehr zeigt.

**Seitenbild.** Das Blatt neben den Werten rechnet der Leseprozess (200 dpi, Graustufen), der Host verpackt die Bildpunkte als PNG. Der Browser bekommt die fremde Datei dafür nicht, und die
Fundstelle passt ohne Umrechnen; ein PDF-Betrachter im Browser hätte eine weitere Bibliothek gebraucht.

**Verlässlichkeit**

| Stufe | Bedingung | Vorschlag für die Oberfläche |
|---|---|---|
| Sicher | Text der Datei, im selben Kasten wie die Beschriftung oder gleich daneben, übliche Form, mindestens drei Felder erkannt, kein Widerspruch. Beim Scan nur Nummer und Index, und nur, wenn der Dateiname dasselbe sagt (bei der Nummer samt Trennzeichen) | vorbelegen |
| Wahrscheinlich | eine Unsicherheit: Scan, Feld ohne Rahmen, ungewöhnliche Form, gelernte Lage. Nummer und Index vom Scan nur, wenn zwei getrennte Lesungen gleich sind | vorbelegen und markieren |
| Unsicher | Widerspruch zu Dateiname, Änderungstabelle oder zweiter Fundstelle, schlecht lesbar, nur aus dem Dateinamen | nur anbieten |

Mehrere Nummern in einer Datei: nie sicher, mit Hinweis. „Leer“ gilt beim Scan nur, wenn auch das Bild an der Stelle leer ist.

**Lernen je Kunde**

Tabelle `dms.schriftfeldvorlage`: Kunde (Text), Feld, Blattecke, Abstand in mm, Zahl der Bestätigungen; `dms.schriftfeldbestaetigung` sorgt dafür, dass jedes
Dokument einmal zählt. Gemessen wird von der nächsten Blattecke, damit A4 und A3 dieselbe Vorlage nutzen. Eine Lage wirkt ab zwei Bestätigungen, entscheidet
zwischen mehreren Fundstellen und findet Werte ohne Beschriftung; „sicher“ macht sie nie. Höchstens vier Lagen je Feld, die seltenste weicht.

**Texterkennung:**

Tesseract 5.5.4 als fertiges, statisch gebundenes Programm, dazu die kleinen Sprachdaten Deutsch und Englisch. Läuft auf jedem Prozessor, ohne Grafikkarte, ohne
Netz. Wortgenau gesagt: Auch Tesseract liest seit Version 4 mit einem kleinen neuronalen Netz; es ist aber die übliche klassische Texterkennung, kein Sprachmodell.

| Paket (nuget.org) | Lizenz | im Paket je Plattform | Wofür |
|---|---|---|---|
| `bblanchon.PDFium.Win32` / `.Linux` 162.0.8230 | Apache-2.0, PDFium BSD-3/Apache-2.0 | 7,9 / 8,3 MB | PDF lesen und Seiten rechnen |
| `NAPS2.Tesseract.Binaries` 1.5.0 | Apache-2.0, Leptonica BSD-2 | 5,4 / 5,5 MB | Texterkennung |
| `TesseractOCR.Languages.German` / `.English` 1.0.0 (nur Daten) | Apache-2.0 | 1,5 / 4,1 MB | Sprachdaten |

Zusammen rund 19 MB je Plattform (entpackt). Keine verwaltete Bibliothek kommt dazu, der Host lädt nichts davon. Lizenzhinweise liegen in
`THIRD-PARTY-NOTICES.txt`. Verworfen: `TesseractOCR` (braucht unter Linux ein Dutzend Systempakete, unter Windows die Visual-C++-Laufzeit), Texterkennung über
ONNX (größer, zwei weitere native Bibliotheken).

**Schwachstellen:** NuGet kennt zu den Paketen keine. Das heißt wenig, denn Lücken in PDFium werden bei Chromium gemeldet, nicht bei NuGet. Deshalb das Einsperren
(unten) und die Regel: `bblanchon.PDFium` mit jedem Release auf den neuesten Stand heben. Die Sprachdaten (`PackageDownload`) prüft `check-vulnerable.ps1` nicht;
sie enthalten kein Programm.

**STEP: nur Name und Einheit**

Gelesen werden Dateiname, Schema, Produktkennungen und -namen sowie die Längeneinheit (Zoll wird erkannt). **Außenmaße, Volumen und Gewicht sind offen:** Die Punkte
einer STEP-Datei sind auch Achsen, Kreismitten und Stützpunkte von Freiformflächen, ein Kasten darum ist zu groß oder zu klein; Volumen braucht begrenzte Flächen. Das kann
nur ein Geometriekern richtig, und eine geratene Zahl widerspräche Q5. Der gängige freie Kern (LGPL) wiegt über 50 MB und braucht eine eigene Entscheidung.

**Sicherheit des Lesens**

Der Host öffnet die fremde Datei nie. Er startet je Datei `twerp-auslesen`, gibt die Bytes über die Eingabe hinein und bekommt Wörter mit Lage zurück; diese Antwort
prüft er wie fremden Inhalt (`Rohpruefung`). Es gibt keinen Arbeitsordner und keine Hilfsdatei.

| | Windows | Linux |
|---|---|---|
| Rechte | eingeschränktes Token: Dienstkonto nur für Verbote, keine Vorrechte, Integrität niedrig | Landlock, `no_new_privs` |
| Dateien | nach dem Anlauf geht keine mehr auf | Lesen nur Programmordner und System, Schreiben nirgends |
| Netz | Netzgerät lässt sich nicht öffnen | seccomp sperrt Sockets, Landlock TCP |
| Speicher, Rechenzeit | Job mit einem Prozess | `setrlimit` |
| Host endet | Job beendet den Prozess | Eingabe endet, Rechenzeitgrenze |

Für die Entwicklung unter macOS gibt es einen eigenen, schwächeren Schutz und dieselben Fassungen der Bibliotheken (`bblanchon.PDFium.macOS`); beides kommt in kein Paket
([ENTWICKLUNG.md](../ENTWICKLUNG.md#leseprozess-unter-macos)).

Der Prozess probiert vor dem Lesen, ob ein Socket aufgeht, und liest dann nichts. Lässt sich der Schutz nicht einrichten, meldet der Dienst „nicht verfügbar“; ungeschützt gelesen
wird nie. Die Umgebung des Hosts (Verbindungsdaten) wird nicht weitergegeben.

**Grenze unter Windows:** Die Texterkennung läuft in einem zweiten Prozess, weil sie ihre Sprachdaten selbst öffnet. Er kann nichts schreiben und liest nur, was alle Benutzer lesen
dürfen, Sockets sind ihm aber nicht verboten. Er bekommt nie die Datei, nur vom Leseprozess gerechnete Bildpunkte.

Einstellungen (`twerp.json`, alle mit Vorgabe): `Auslesen:Sekunden` 90, `Auslesen:MaxSpeicherMegabyte` 1024, `Auslesen:MaxSeiten` 5, `Auslesen:Gleichzeitig` 2.

**Messung**

240 erfundene Zeichnungen aus Zufallssaaten, die während der Entwicklung nie angesehen wurden (Saaten 3 bis 5, je 80), jede als PDF mit Text und als Scan; der Regelstand war
davor eingefroren. Vier der neun Aufbauten kommen nur in der Prüfhälfte vor. Angaben in Prozent aller Zeichnungen; „richtig“ schließt richtig leere Felder ein.

| Feld | Text: richtig | ausgelassen | falsch | falsch und „sicher“ | Scan: richtig | ausgelassen | falsch | falsch und „sicher“ |
|---|---|---|---|---|---|---|---|---|
| Zeichnungsnummer | 99,6 | 0 | 0,4 | **0** von 209 | 84,6 | 6,3 | 9,2 | **0** von 98 |
| Index | 100 | 0 | 0 | **0** von 186 | 65,8 | 21,3 | 12,9 | **0** von 25 |
| Benennung | 100 | 0 | 0 | 0 | 85,4 | 14,2 | 0,4 | – |
| Werkstoff | 100 | 0 | 0 | 0 | 80,4 | 13,8 | 5,8 | – |
| Gewicht | 99,6 | 0 | 0,4 | 0 | 82,1 | 16,3 | 1,7 | – |
| Oberfläche | 99,6 | 0,4 | 0 | 0 | 85,0 | 11,3 | 3,8 | – |
| Allgemeintoleranz | 100 | 0 | 0 | 0 | 85,4 | 10,4 | 4,2 | – |
| Maßstab | 100 | 0 | 0 | 0 | 45,8 | 47,5 | 6,7 | – |

- „von n“: so oft hieß es „sicher“. Bei Scans gibt es „sicher“ nur für Nummer und Index; dort ist ein Fünftel der Bilder absichtlich schlecht (rund 105 dpi, unscharf).
- Falsche Werte beim Scan sind fast alle als „unsicher“ gekennzeichnet; als „wahrscheinlich“ galten bei 240 Scans 3 falsche Nummern (alle „A1“ als „Al“ gelesen, seitdem
  unsicher) und kein falscher Index. Einmal hieß ein vorhandener Index „leer“.
- Ein Fehler kam erst mit einer frischen Saat ans Licht: „986.486 405“ statt „986 486 405“ galt als sicher, weil der Dateiname die Ziffern bestätigte. Seitdem müssen auch die Trennzeichen
  belegt sein (Test in `AusleseregelnTests`); die Tabelle ist danach mit neuen Saaten entstanden.
- Null bei 98 und 25 Fällen heißt nicht null im Betrieb: Mit 95 % Sicherheit liegt die Fehlerquote unter etwa 3 % (Nummer) und 12 % (Index) der „sicheren“ Scanwerte, bei Text unter
  etwa 2 %, und das nur für Zeichnungen dieser Machart.
- Die sechs ersten Testzeichnungen: als Text alle Felder richtig; als Scan (nur 96 bis 144 dpi) Nummer bei 3, Index bei 4 von 6, nichts Falsches.
- Dauer: Text rund 0,2 s, Scan 1 bis 3 s je Zeichnung.

Vergleich: Nummer und Index Zeichen für Zeichen; sonst ohne Leerzeichen, beim Gewicht gilt Komma gleich Punkt. Generator: `varianten.cjs` im Ordner der Testzeichnungen (nicht im Repo).

Bekannte Schwäche: Der Doppelpunkt im Maßstab geht beim Scan oft verloren („1:2“ wird „122“); Maßstab vom Scan ist deshalb immer unsicher, ebenso ein Gewicht ohne Komma.

**Aussagekraft:** Alle Zeichnungen sind erfunden und kommen aus einem Generator, dessen Aufbauten derselbe Entwickler geschrieben hat. Echte Zeichnungen werden schlechter
abschneiden. Vor dem Einsatz an 30 bis 50 echten messen (bleiben auf dem Rechner, nie ins Repo): Ordner mit PDF und `sollwerte.json` anlegen, dann
`dotnet run --project tools-dotnet/auslesemessung -c Release -- <Ordner> --einzeln`; eine einzelne Datei zeigt `-- --seite <Datei.pdf>`.

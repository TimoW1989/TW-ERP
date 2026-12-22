# Konzept Dokumente (`dms`)

Stand 22.12.2026, umgesetzt als Minimum mit v2026.12.17. Offenes steht im [Backlog](../BACKLOG.md).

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
